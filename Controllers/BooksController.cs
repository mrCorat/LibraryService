using LibraryService.Data;
using LibraryService.DTOs.Books;
using LibraryService.Models;
using LibraryService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LibraryService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class BooksController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IOpenLibraryService _openLibraryService;

    public BooksController(ApplicationDbContext context, IOpenLibraryService openLibraryService)
    {
        _context = context;
        _openLibraryService = openLibraryService;
    }

    // GET /api/books
    [HttpGet]
    public async Task<ActionResult<BookListResponse>> GetBooks(
        [FromQuery] string? search,
        [FromQuery] string? isbn,
        [FromQuery] Guid? category_id,
        [FromQuery] Guid? author_id,
        [FromQuery] bool? available,
        [FromQuery] int page = 1,
        [FromQuery] int limit = 20)
    {
        if (page < 1) page = 1;
        if (limit < 1 || limit > 100) limit = 20;

        var query = _context.Books
            .Include(b => b.BookAuthors).ThenInclude(ba => ba.Author)
            .Include(b => b.BookCategories).ThenInclude(bc => bc.Category)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchLower = search.ToLower();
            query = query.Where(b => 
                b.Title.ToLower().Contains(searchLower) ||
                (b.Description != null && b.Description.ToLower().Contains(searchLower)));
        }

        if (!string.IsNullOrWhiteSpace(isbn))
            query = query.Where(b => b.Isbn == isbn);

        if (category_id.HasValue)
            query = query.Where(b => b.BookCategories.Any(bc => bc.CategoryId == category_id.Value));

        if (author_id.HasValue)
            query = query.Where(b => b.BookAuthors.Any(ba => ba.AuthorId == author_id.Value));

        if (available.HasValue)
        {
            if (available.Value)
                query = query.Where(b => b.AvailableCopies > 0);
            else
                query = query.Where(b => b.AvailableCopies == 0);
        }

        var total = await query.CountAsync();

        var items = await query
            .OrderByDescending(b => b.CreatedAt)
            .Skip((page - 1) * limit)
            .Take(limit)
            .Select(b => new BookDto
            {
                Id = b.Id,
                Title = b.Title,
                Isbn = b.Isbn,
                Description = b.Description,
                PublicationYear = b.PublicationYear,
                TotalCopies = b.TotalCopies,
                AvailableCopies = b.AvailableCopies,
                Authors = b.BookAuthors.Select(ba => new AuthorDto
                {
                    Id = ba.Author.Id,
                    Name = ba.Author.Name
                }).ToList(),
                Categories = b.BookCategories.Select(bc => new CategoryDto
                {
                    Id = bc.Category.Id,
                    Name = bc.Category.Name
                }).ToList()
            })
            .ToListAsync();

        return Ok(new BookListResponse
        {
            Items = items,
            Total = total,
            Page = page,
            Limit = limit
        });
    }

    // POST /api/books
    [HttpPost]
    [Authorize(Roles = nameof(UserRole.LIBRARIAN))]
    public async Task<ActionResult<BookDto>> CreateBook(CreateBookRequest request)
    {
        string? title = request.Title;
        string? description = request.Description;
        int? publicationYear = request.PublicationYear;
        List<string> authorNames = new();

        if (!string.IsNullOrWhiteSpace(request.Isbn))
        {
            if (await _context.Books.AnyAsync(b => b.Isbn == request.Isbn))
                return Conflict(new { message = "Book with this ISBN already exists" });

            var bookInfo = await _openLibraryService.GetBookInfoAsync(request.Isbn);
            
            if (bookInfo == null) return NotFound(new { message = "Book not found in Open Library" });

            title = bookInfo.Title;
            publicationYear = ParseYear(bookInfo.PublishDate);
            
            if (bookInfo.NumberOfPages.HasValue)
                description = $"Pages: {bookInfo.NumberOfPages}";
            
            authorNames = bookInfo.Authors.Select(a => a.Name).ToList();
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.Title))
                return BadRequest(new { message = "Title is required when ISBN is not provided" });

            title = request.Title;
            description = request.Description;
            publicationYear = request.PublicationYear;
        }

        await using var tx = await _context.Database.BeginTransactionAsync();

        var book = new Book
        {
            Isbn = request.Isbn,
            Title = title!,
            Description = description,
            PublicationYear = publicationYear,
            TotalCopies = request.TotalCopies,
            AvailableCopies = request.TotalCopies,
            CreatedAt = DateTime.UtcNow
        };

        _context.Books.Add(book);
        await _context.SaveChangesAsync();

        if (authorNames.Any())
        {
            foreach (var authorName in authorNames)
            {
                var author = await _context.Authors.FirstOrDefaultAsync(a => a.Name == authorName);
                if (author == null)
                {
                    author = new Author { Name = authorName };
                    _context.Authors.Add(author);
                    await _context.SaveChangesAsync();
                }

                book.BookAuthors.Add(new BookAuthor { BookId = book.Id, AuthorId = author.Id });
            }
        }
        else if (request.AuthorIds != null && request.AuthorIds.Any())
        {
            foreach (var authorId in request.AuthorIds)
            {
                if (await _context.Authors.AnyAsync(a => a.Id == authorId))
                    book.BookAuthors.Add(new BookAuthor { BookId = book.Id, AuthorId = authorId });
            }
        }

        if (request.CategoryIds != null)
        {
            foreach (var categoryId in request.CategoryIds)
            {
                if (await _context.Categories.AnyAsync(c => c.Id == categoryId))
                    book.BookCategories.Add(new BookCategory { BookId = book.Id, CategoryId = categoryId });
            }
        }

        await _context.SaveChangesAsync();
        await tx.CommitAsync();

        var result = await _context.Books
            .Include(b => b.BookAuthors).ThenInclude(ba => ba.Author)
            .Include(b => b.BookCategories).ThenInclude(bc => bc.Category)
            .FirstAsync(b => b.Id == book.Id);

        return Ok(ToDto(result));
    }

    // PUT /api/books/{id}
    [HttpPut("{id:guid}")]
    [Authorize(Roles = nameof(UserRole.LIBRARIAN))]
    public async Task<ActionResult<BookDto>> UpdateBook(Guid id, UpdateBookRequest request)
    {
        var book = await _context.Books
            .Include(b => b.BookAuthors)
            .Include(b => b.BookCategories)
            .FirstOrDefaultAsync(b => b.Id == id);

        if (book == null)
            return NotFound(new { message = "Book not found" });

        var activeLoans = await _context.Loans
            .CountAsync(l => l.BookId == id && l.Status == LoanStatus.ACTIVE);

        var readyReservations = await _context.Reservations
            .CountAsync(r => r.BookId == id && r.Status == ReservationStatus.READY);

        if (request.TotalCopies < activeLoans + readyReservations)
            return Conflict(new 
            { 
                message = $"Cannot set total_copies below {activeLoans + readyReservations} (active loans + ready reservations)" 
            });

        book.Title = request.Title;
        book.Description = request.Description;
        book.PublicationYear = request.PublicationYear;
        book.TotalCopies = request.TotalCopies;

        book.AvailableCopies = Math.Max(0, book.TotalCopies - activeLoans - readyReservations);

        book.BookAuthors.Clear();
        foreach (var authorId in request.AuthorIds)
        {
            if (await _context.Authors.AnyAsync(a => a.Id == authorId)) book.BookAuthors.Add(new BookAuthor { BookId = book.Id, AuthorId = authorId });
        }

        book.BookCategories.Clear();
        foreach (var categoryId in request.CategoryIds)
        {
            if (await _context.Categories.AnyAsync(c => c.Id == categoryId))
                book.BookCategories.Add(new BookCategory { BookId = book.Id, CategoryId = categoryId });
        }

        await _context.SaveChangesAsync();

        await _context.Entry(book).Collection(b => b.BookAuthors).LoadAsync();
        await _context.Entry(book).Collection(b => b.BookCategories).LoadAsync();

        return Ok(ToDto(book));
    }

    private static int? ParseYear(string? publishDate)
    {
        if (string.IsNullOrWhiteSpace(publishDate))
            return null;

        if (int.TryParse(publishDate.Substring(0, 4), out int year))
            return year;

        return null;
    }

    private static BookDto ToDto(Book book) => new()
    {
        Id = book.Id,
        Title = book.Title,
        Isbn = book.Isbn,
        Description = book.Description,
        PublicationYear = book.PublicationYear,
        TotalCopies = book.TotalCopies,
        AvailableCopies = book.AvailableCopies,
        Authors = book.BookAuthors.Select(ba => new AuthorDto
        {
            Id = ba.Author.Id,
            Name = ba.Author.Name
        }).ToList(),
        Categories = book.BookCategories.Select(bc => new CategoryDto
        {
            Id = bc.Category.Id,
            Name = bc.Category.Name
        }).ToList()
    };
}

using LibraryService.Data;
using LibraryService.DTOs.Books;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LibraryService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class BooksController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public BooksController(ApplicationDbContext context)
    {
        _context = context;
    }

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
        {
            query = query.Where(b => b.Isbn == isbn);
        }

        if (category_id.HasValue)
        {
            query = query.Where(b => b.BookCategories.Any(bc => bc.CategoryId == category_id.Value));
        }

        if (author_id.HasValue)
        {
            query = query.Where(b => b.BookAuthors.Any(ba => ba.AuthorId == author_id.Value));
        }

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
}

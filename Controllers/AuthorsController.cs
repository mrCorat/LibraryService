using LibraryService.Data;
using LibraryService.DTOs.Admin;
using LibraryService.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LibraryService.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = nameof(UserRole.LIBRARIAN))]
public class AuthorsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public AuthorsController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<ActionResult<List<AuthorDto>>> GetAll()
    {
        var authors = await _context.Authors
            .OrderBy(a => a.Name)
            .Select(a => new AuthorDto
            {
                Id = a.Id,
                Name = a.Name,
                Bio = a.Bio
            })
            .ToListAsync();

        return Ok(authors);
    }

    [HttpPost]
    public async Task<ActionResult<AuthorDto>> Create(AuthorRequest request)
    {
        if (await _context.Authors.AnyAsync(a => a.Name == request.Name))
            return Conflict(new { message = "Author with this name already exists" });

        var author = new Author
        {
            Name = request.Name,
            Bio = request.Bio
        };

        _context.Authors.Add(author);
        await _context.SaveChangesAsync();

        return Ok(new AuthorDto
        {
            Id = author.Id,
            Name = author.Name,
            Bio = author.Bio
        });
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<AuthorDto>> Update(Guid id, AuthorRequest request)
    {
        var author = await _context.Authors.FindAsync(id);
        if (author == null)
            return NotFound(new { message = "Author not found" });

        if (await _context.Authors.AnyAsync(a => a.Name == request.Name && a.Id != id))
            return Conflict(new { message = "Author with this name already exists" });

        author.Name = request.Name;
        author.Bio = request.Bio;
        await _context.SaveChangesAsync();

        return Ok(new AuthorDto
        {
            Id = author.Id,
            Name = author.Name,
            Bio = author.Bio
        });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var author = await _context.Authors.FindAsync(id);
        if (author == null)
            return NotFound(new { message = "Author not found" });
        var hasBooks = await _context.BookAuthors.AnyAsync(ba => ba.AuthorId == id);
        if (hasBooks)
            return Conflict(new { message = "Cannot delete author: has linked books" });

        _context.Authors.Remove(author);
        await _context.SaveChangesAsync();

        return Ok(new { message = "Author deleted" });
    }
}

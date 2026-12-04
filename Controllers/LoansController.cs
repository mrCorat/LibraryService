using System.Security.Claims;
using LibraryService.Data;
using LibraryService.DTOs.Loans;
using LibraryService.Models;
using LibraryService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LibraryService.Controllers;

[ApiController]
[Authorize]
public class LoansController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IReservationQueueService _queue;

    public LoansController(ApplicationDbContext context, IReservationQueueService queue)
    {
        _context = context;
        _queue = queue;
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string CurrentRole => User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;

    // POST /api/loans
    [HttpPost("api/loans")]
    [Authorize(Roles = nameof(UserRole.READER))]
    public async Task<ActionResult<LoanDto>> CreateLoan(CreateLoanRequest request)
    {
        var userId = CurrentUserId;
        var now = DateTime.UtcNow;

        var bookExists = await _context.Books.AnyAsync(b => b.Id == request.BookId);
        if (!bookExists)
            return NotFound(new { message = "Book not found" });

        var activeCount = await _context.Loans
            .CountAsync(l => l.UserId == userId && l.Status == LoanStatus.ACTIVE);
        if (activeCount >= 5)
            return Conflict(new { message = "Loan limit reached: max 5 active loans" });

        var hasOverdue = await _context.Loans
            .AnyAsync(l => l.UserId == userId && l.Status == LoanStatus.ACTIVE && l.DueAt < now);
        if (hasOverdue)
            return Conflict(new { message = "Blocked: user has overdue loans" });

        var hasActiveLoanForThisBook = await _context.Loans
    		.AnyAsync(l => l.UserId == userId && l.BookId == request.BookId && l.Status == LoanStatus.ACTIVE);

	if (hasActiveLoanForThisBook) return Conflict(new { message = "You already have an active loan for this book" });

	await using var tx = await _context.Database.BeginTransactionAsync();

        await _queue.MaterializeReservationsStateAsync(request.BookId);

        var book = await _context.Books.FirstAsync(b => b.Id == request.BookId);

        var ready = await _context.Reservations
            .FirstOrDefaultAsync(r => r.BookId == request.BookId
                                   && r.UserId == userId
                                   && r.Status == ReservationStatus.READY);

        if (ready != null)
        {
            ready.Status = ReservationStatus.FULFILLED;
        }
        else
        {
            if (book.AvailableCopies == 0)
                return Conflict(new { message = "Book is not available" });

            book.AvailableCopies--;
        }

        var loan = new Loan
        {
            UserId = userId,
            BookId = request.BookId,
            BorrowedAt = now,
            DueAt = now.AddDays(14),
            Status = LoanStatus.ACTIVE
        };

        _context.Loans.Add(loan);
        await _context.SaveChangesAsync();
        await tx.CommitAsync();

        return Ok(new LoanDto
        {
            Id = loan.Id,
            BookId = loan.BookId,
            UserId = loan.UserId,
            BorrowedAt = loan.BorrowedAt,
            DueAt = loan.DueAt,
            ReturnedAt = null,
            Status = loan.Status.ToString(),
            IsOverdue = false
        });
    }

    // POST /api/loans/{id}/return
    [HttpPost("api/loans/{id:guid}/return")]
    public async Task<ActionResult<LoanDto>> ReturnLoan(Guid id)
    {
        var userId = CurrentUserId;
        var now = DateTime.UtcNow;

        var loan = await _context.Loans.FirstOrDefaultAsync(l => l.Id == id);
        if (loan == null)
            return NotFound(new { message = "Loan not found" });

        if (loan.UserId != userId && CurrentRole != nameof(UserRole.LIBRARIAN))
            return Forbid();

        if (loan.Status == LoanStatus.RETURNED)
            return Conflict(new { message = "Loan already returned" });

        await using var tx = await _context.Database.BeginTransactionAsync();

        loan.Status = LoanStatus.RETURNED;
        loan.ReturnedAt = now;
        await _context.SaveChangesAsync(); 
        await _queue.MaterializeReservationsStateAsync(loan.BookId);

        await tx.CommitAsync();

        return Ok(new LoanDto
        {
            Id = loan.Id,
            BookId = loan.BookId,
            UserId = loan.UserId,
            BorrowedAt = loan.BorrowedAt,
            DueAt = loan.DueAt,
            ReturnedAt = loan.ReturnedAt,
            Status = loan.Status.ToString(),
            IsOverdue = false
        });
    }

    // GET /api/users/{id}/loans?filter=active|overdue|history
    [HttpGet("api/users/{id:guid}/loans")]
    public async Task<ActionResult<List<UserLoanDto>>> GetUserLoans(Guid id, [FromQuery] string? filter)
    {
        if (CurrentUserId != id && CurrentRole != nameof(UserRole.LIBRARIAN))
            return Forbid();

        if (!await _context.Users.AnyAsync(u => u.Id == id))
            return NotFound(new { message = "User not found" });

        var now = DateTime.UtcNow;

        var query = _context.Loans.Where(l => l.UserId == id);

        query = filter switch
        {
            "active" => query.Where(l => l.Status == LoanStatus.ACTIVE),
            "overdue" => query.Where(l => l.Status == LoanStatus.ACTIVE && l.DueAt < now),
            "history" => query.Where(l => l.Status == LoanStatus.RETURNED),
            _ => query
        };

        var loans = await query
            .OrderByDescending(l => l.BorrowedAt)
            .Select(l => new UserLoanDto
            {
                Id = l.Id,
                Book = new BookBriefDto { Id = l.Book.Id, Title = l.Book.Title },
                BorrowedAt = l.BorrowedAt,
                DueAt = l.DueAt,
                ReturnedAt = l.ReturnedAt,
                Status = l.Status.ToString(),
                IsOverdue = l.Status == LoanStatus.ACTIVE && l.DueAt < now
            })
            .ToListAsync();

        return Ok(loans);
    }

    //GET api/loans/all
    [HttpGet("api/loans/all")]
    [Authorize(Roles = nameof(UserRole.LIBRARIAN))]
	public async Task<ActionResult<List<UserLoanDto>>> GetAllLoans(
                                             [FromQuery] string? filter,
                                             [FromQuery] int page = 1,
                                             [FromQuery] int limit = 20)
        {
            if (page < 1) page = 1;
	    if (limit < 1 || limit > 100) limit = 20;

	    var now = DateTime.UtcNow;
	    var query = _context.Loans.AsQueryable();

	    query = filter switch
	    {
	        "active" => query.Where(l => l.Status == LoanStatus.ACTIVE),
	        "overdue" => query.Where(l => l.Status == LoanStatus.ACTIVE && l.DueAt < now),
	        "history" => query.Where(l => l.Status == LoanStatus.RETURNED),
	        _ => query
            };

            var loans = await query
                   .OrderByDescending(l => l.BorrowedAt)
                   .Skip((page - 1) * limit)
                   .Take(limit)
                   .Select(l => new UserLoanDto
                   {
            		Id = l.Id,
            		Book = new BookBriefDto { Id = l.Book.Id, Title = l.Book.Title },
            		BorrowedAt = l.BorrowedAt,
            		DueAt = l.DueAt,
            		ReturnedAt = l.ReturnedAt,
            		Status = l.Status.ToString(),
            		IsOverdue = l.Status == LoanStatus.ACTIVE && l.DueAt < now
        	    })
        	    .ToListAsync();

    	     return Ok(loans);
    	}
}

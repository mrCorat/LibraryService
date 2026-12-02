using LibraryService.Data;
using LibraryService.DTOs.Loans;
using LibraryService.Models;
using LibraryService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace LibraryService.Controllers;

[ApiController]
[Route("api/loans")]
[Authorize]
public class LoansController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IReservationQueueService _queueService;

    public LoansController(ApplicationDbContext context, IReservationQueueService queueService)
    {
        _context = context;
        _queueService = queueService;
    }

    [HttpPost]
    public async Task<ActionResult<LoanDto>> CreateLoan(CreateLoanRequest request)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var now = DateTime.UtcNow;

        var userRole = User.FindFirstValue(ClaimTypes.Role);
        if (userRole != nameof(UserRole.READER))
            return Forbid();

        var activeLoansCount = await _context.Loans
            .Where(l => l.UserId == userId && l.Status == LoanStatus.ACTIVE)
            .CountAsync();

        if (activeLoansCount >= 5)
            return Conflict(new { message = "Loan limit reached (max 5 active loans)" });

        var hasOverdue = await _context.Loans
            .AnyAsync(l => l.UserId == userId 
                        && l.Status == LoanStatus.ACTIVE 
                        && l.DueAt < now);

        if (hasOverdue)
            return Conflict(new { message = "Cannot create loan: user has overdue loans" });

        var book = await _context.Books.FindAsync(request.BookId);
        if (book == null)
            return NotFound(new { message = "Book not found" });

        await _queueService.MaterializeReservationsStateAsync(request.BookId);
        await _context.Entry(book).ReloadAsync();

        if (book.AvailableCopies == 0)
        {
            var readyReservation = await _context.Reservations
                .FirstOrDefaultAsync(r => r.BookId == request.BookId 
                                       && r.UserId == userId 
                                       && r.Status == ReservationStatus.READY);

            if (readyReservation == null)
                return Conflict(new { message = "Book is not available" });

            readyReservation.Status = ReservationStatus.FULFILLED;
        }
        else
        {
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

        return Ok(new LoanDto
        {
            Id = loan.Id,
            BookId = loan.BookId,
            UserId = loan.UserId,
            BorrowedAt = loan.BorrowedAt,
            DueAt = loan.DueAt,
            Status = loan.Status.ToString(),
            IsOverdue = false
        });
    }

    [HttpPost("{id}/return")]
    public async Task<ActionResult<LoanDto>> ReturnLoan(Guid id)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var userRole = User.FindFirstValue(ClaimTypes.Role);
        var now = DateTime.UtcNow;

        var loan = await _context.Loans.FindAsync(id);
        if (loan == null)
            return NotFound(new { message = "Loan not found" });

        if (loan.UserId != userId && userRole != nameof(UserRole.LIBRARIAN))
            return Forbid();

        if (loan.Status == LoanStatus.RETURNED)
            return Conflict(new { message = "Loan already returned" });

        loan.Status = LoanStatus.RETURNED;
        loan.ReturnedAt = now;

        await _queueService.MaterializeReservationsStateAsync(loan.BookId);

        await _context.SaveChangesAsync();

        return Ok(new LoanDto
        {
            Id = loan.Id,
            BookId = loan.BookId,
            UserId = loan.UserId,
            BorrowedAt = loan.BorrowedAt,
            DueAt = loan.DueAt,
            ReturnedAt = loan.ReturnedAt,
            Status = loan.Status.ToString(),
            IsOverdue = loan.DueAt < now
        });
    }

    [HttpGet("user/{userId}")]
    public async Task<ActionResult<List<LoanDto>>> GetUserLoans(Guid userId, [FromQuery] string? filter)
    {
        var currentUserId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var userRole = User.FindFirstValue(ClaimTypes.Role);
        var now = DateTime.UtcNow;

        if (currentUserId != userId && userRole != nameof(UserRole.LIBRARIAN))
            return Forbid();

        var query = _context.Loans
            .Where(l => l.UserId == userId)
            .AsQueryable();

        if (filter == "active")
            query = query.Where(l => l.Status == LoanStatus.ACTIVE);
        else if (filter == "overdue")
            query = query.Where(l => l.Status == LoanStatus.ACTIVE && l.DueAt < now);
        else if (filter == "history")
            query = query.Where(l => l.Status == LoanStatus.RETURNED);

        var loans = await query
            .OrderByDescending(l => l.BorrowedAt)
            .Select(l => new LoanDto
            {
                Id = l.Id,
                BookId = l.BookId,
                UserId = l.UserId,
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

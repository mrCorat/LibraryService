using System.Security.Claims;
using LibraryService.Data;
using LibraryService.DTOs.Reservations;
using LibraryService.Models;
using LibraryService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LibraryService.Controllers;

[ApiController]
[Authorize]
public class ReservationsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IReservationQueueService _queue;

    public ReservationsController(ApplicationDbContext context, IReservationQueueService queue)
    {
        _context = context;
        _queue = queue;
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string CurrentRole => User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;

    // POST /api/reservations
    [HttpPost("api/reservations")]
    [Authorize(Roles = nameof(UserRole.READER))]
    public async Task<ActionResult<ReservationDto>> Create(CreateReservationRequest request)
    {
        var userId = CurrentUserId;
        var now = DateTime.UtcNow;

        if (!await _context.Books.AnyAsync(b => b.Id == request.BookId))
            return NotFound(new { message = "Book not found" });

        var hasOverdue = await _context.Loans
            .AnyAsync(l => l.UserId == userId && l.Status == LoanStatus.ACTIVE && l.DueAt < now);
        if (hasOverdue)
            return Conflict(new { message = "Blocked: user has overdue loans" });

        await using var tx = await _context.Database.BeginTransactionAsync();

        await _queue.MaterializeReservationsStateAsync(request.BookId);

        var book = await _context.Books.FirstAsync(b => b.Id == request.BookId);

        if (book.AvailableCopies > 0)
            return Conflict(new { message = "Book is available: reservation not allowed" });

        var hasActive = await _context.Reservations
            .AnyAsync(r => r.BookId == request.BookId && r.UserId == userId
                        && (r.Status == ReservationStatus.WAITING || r.Status == ReservationStatus.READY));
        if (hasActive)
            return Conflict(new { message = "Active reservation already exists" });

        var reservation = new Reservation
        {
            UserId = userId,
            BookId = request.BookId,
            CreatedAt = now,
            ExpiresAt = null,
            Status = ReservationStatus.WAITING
        };

        _context.Reservations.Add(reservation);
        await _context.SaveChangesAsync();
        await tx.CommitAsync();

        return Ok(ToDto(reservation));
    }

    // DELETE /api/reservations/{id}
    [HttpDelete("api/reservations/{id:guid}")]
    public async Task<IActionResult> Cancel(Guid id)
    {
        var userId = CurrentUserId;

        var reservation = await _context.Reservations.FirstOrDefaultAsync(r => r.Id == id);
        if (reservation == null)
            return NotFound(new { message = "Reservation not found" });

        if (reservation.UserId != userId && CurrentRole != nameof(UserRole.LIBRARIAN))
            return Forbid();

        if (reservation.Status == ReservationStatus.FULFILLED)
            return Conflict(new { message = "Reservation already fulfilled" });

        if (reservation.Status != ReservationStatus.WAITING && reservation.Status != ReservationStatus.READY)
            return Conflict(new { message = $"Reservation cannot be cancelled from status {reservation.Status}" });

        await using var tx = await _context.Database.BeginTransactionAsync();

        var wasReady = reservation.Status == ReservationStatus.READY;
        reservation.Status = ReservationStatus.CANCELLED;
        reservation.ExpiresAt = null;
        await _context.SaveChangesAsync();

        if (wasReady)
            await _queue.MaterializeReservationsStateAsync(reservation.BookId);

        await tx.CommitAsync();

        return Ok(new { message = "Reservation cancelled" });
    }

    // GET /api/reservations/my
    [HttpGet("api/reservations/my")]
    public async Task<ActionResult<List<ReservationDto>>> My()
    {
        var userId = CurrentUserId;

        var bookIds = await _context.Reservations
            .Where(r => r.UserId == userId)
            .Select(r => r.BookId)
            .Distinct()
            .ToListAsync();

        foreach (var bookId in bookIds)
            await _queue.MaterializeReservationsStateAsync(bookId);

        var items = await _context.Reservations
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();

        return Ok(items.Select(ToDto).ToList());
    }

    private static ReservationDto ToDto(Reservation r) => new()
    {
        Id = r.Id,
        BookId = r.BookId,
        UserId = r.UserId,
        CreatedAt = r.CreatedAt,
        ExpiresAt = r.ExpiresAt,
        Status = r.Status.ToString()
    };

    // GET /api/reservations/all — только LIBRARIAN
    [HttpGet("api/reservations/all")]
    [Authorize(Roles = nameof(UserRole.LIBRARIAN))]
    public async Task<ActionResult<List<ReservationDto>>> GetAllReservations(
                                              [FromQuery] string? filter,
                                              [FromQuery] int page = 1,
                                              [FromQuery] int limit = 20)
    {
         if (page < 1) page = 1;
         if (limit < 1 || limit > 100) limit = 20;

         var bookIds = await _context.Reservations
             .Where(r => r.Status == ReservationStatus.WAITING || r.Status == ReservationStatus.READY)
             .Select(r => r.BookId)
             .Distinct()
             .ToListAsync();

         foreach (var bookId in bookIds)
         await _queue.MaterializeReservationsStateAsync(bookId);

         var query = _context.Reservations.AsQueryable();

         query = filter switch
        {
              "waiting" => query.Where(r => r.Status == ReservationStatus.WAITING),
              "ready" => query.Where(r => r.Status == ReservationStatus.READY),
              "fulfilled" => query.Where(r => r.Status == ReservationStatus.FULFILLED),
              "cancelled" => query.Where(r => r.Status == ReservationStatus.CANCELLED),
              "expired" => query.Where(r => r.Status == ReservationStatus.EXPIRED),
              _ => query
        };

        var reservations = await query
             .OrderByDescending(r => r.CreatedAt)
             .Skip((page - 1) * limit)
             .Take(limit)
             .Select(r => new ReservationDto
        {
            Id = r.Id,
            BookId = r.BookId,
            UserId = r.UserId,
            CreatedAt = r.CreatedAt,
            ExpiresAt = r.ExpiresAt,
            Status = r.Status.ToString()
        })
             .ToListAsync();

        return Ok(reservations);
    }

}

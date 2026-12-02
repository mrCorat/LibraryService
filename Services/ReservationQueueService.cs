using LibraryService.Data;
using LibraryService.Models;
using Microsoft.EntityFrameworkCore;

namespace LibraryService.Services;

public interface IReservationQueueService
{
    Task MaterializeReservationsStateAsync(Guid bookId);
}

public class ReservationQueueService : IReservationQueueService
{
    private readonly ApplicationDbContext _context;

    public ReservationQueueService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task MaterializeReservationsStateAsync(Guid bookId)
    {
        var now = DateTime.UtcNow;

        var book = await _context.Books.FirstOrDefaultAsync(b => b.Id == bookId);
        if (book == null) return;

        var expired = await _context.Reservations
            .Where(r => r.BookId == bookId
                     && r.Status == ReservationStatus.READY
                     && r.ExpiresAt != null
                     && r.ExpiresAt < now)
            .ToListAsync();

        foreach (var r in expired)
            r.Status = ReservationStatus.EXPIRED;

        if (expired.Count > 0)
            await _context.SaveChangesAsync();

        var activeLoans = await _context.Loans
            .CountAsync(l => l.BookId == bookId && l.Status == LoanStatus.ACTIVE);

        var readyCount = await _context.Reservations
            .CountAsync(r => r.BookId == bookId && r.Status == ReservationStatus.READY);

        while (activeLoans + readyCount < book.TotalCopies)
        {
            var next = await _context.Reservations
                .Where(r => r.BookId == bookId && r.Status == ReservationStatus.WAITING)
                .OrderBy(r => r.CreatedAt)
                .ThenBy(r => r.Id)
                .FirstOrDefaultAsync();

            if (next == null) break;

            next.Status = ReservationStatus.READY;
            next.ExpiresAt = now.AddHours(48);
            readyCount++;
        }

        book.AvailableCopies = Math.Max(0, book.TotalCopies - activeLoans - readyCount);

        await _context.SaveChangesAsync();
    }
}


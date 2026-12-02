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

        var expiredReservations = await _context.Reservations
            .Where(r => r.BookId == bookId 
                     && r.Status == ReservationStatus.READY 
                     && r.ExpiresAt < now)
            .ToListAsync();

        foreach (var reservation in expiredReservations)
        {
            reservation.Status = ReservationStatus.EXPIRED;
        }

        var readyCount = await _context.Reservations
            .Where(r => r.BookId == bookId && r.Status == ReservationStatus.READY)
            .CountAsync();

        var book = await _context.Books.FindAsync(bookId);
        if (book == null) return;

        var activeLoansCount = await _context.Loans
            .Where(l => l.BookId == bookId && l.Status == LoanStatus.ACTIVE)
            .CountAsync();
        while (true)
        {
            if (activeLoansCount + readyCount >= book.TotalCopies)
                break;

            var nextWaiting = await _context.Reservations
                .Where(r => r.BookId == bookId && r.Status == ReservationStatus.WAITING)
                .OrderBy(r => r.CreatedAt)
                .FirstOrDefaultAsync();

            if (nextWaiting == null)
            {
                var expectedAvailable = book.TotalCopies - activeLoansCount - readyCount;
                if (book.AvailableCopies < expectedAvailable)
                {
                    book.AvailableCopies = expectedAvailable;
                }
                break;
            }

            nextWaiting.Status = ReservationStatus.READY;
            nextWaiting.ExpiresAt = now.AddHours(48);
            readyCount++;
        }

        await _context.SaveChangesAsync();
    }
}


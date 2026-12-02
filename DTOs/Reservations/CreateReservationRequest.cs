using System.ComponentModel.DataAnnotations;

namespace LibraryService.DTOs.Reservations;

public class CreateReservationRequest
{
    [Required]
    public Guid BookId { get; set; }
}

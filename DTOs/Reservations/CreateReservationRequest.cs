using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace LibraryService.DTOs.Reservations;

public class CreateReservationRequest
{
    [Required]
    [JsonPropertyName("book_id")]
    public Guid BookId { get; set; }
}

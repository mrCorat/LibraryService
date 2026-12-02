using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace LibraryService.DTOs.Loans;

public class CreateLoanRequest
{
    [Required]
    [JsonPropertyName("book_id")]
    public Guid BookId { get; set; }
}

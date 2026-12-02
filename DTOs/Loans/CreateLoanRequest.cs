using System.ComponentModel.DataAnnotations;

namespace LibraryService.DTOs.Loans;

public class CreateLoanRequest
{
    [Required]
    public Guid BookId { get; set; }
}

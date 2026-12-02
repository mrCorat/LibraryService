namespace LibraryService.DTOs.Loans;

public class UserLoanDto
{
    public Guid Id { get; set; }
    public BookBriefDto Book { get; set; } = null!;
    public DateTime BorrowedAt { get; set; }
    public DateTime DueAt { get; set; }
    public DateTime? ReturnedAt { get; set; }
    public string Status { get; set; } = string.Empty;
    public bool IsOverdue { get; set; }
}

public class BookBriefDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
}

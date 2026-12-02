namespace LibraryService.DTOs.Books;

public class BookListResponse
{
    public List<BookDto> Items { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int Limit { get; set; }
}

using System.Text.Json.Serialization;

namespace LibraryService.DTOs.Books;

public class CreateBookRequest
{
    [JsonPropertyName("isbn")]
    public string? Isbn { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("publication_year")]
    public int? PublicationYear { get; set; }

    [JsonPropertyName("total_copies")]
    public int TotalCopies { get; set; }

    [JsonPropertyName("author_ids")]
    public List<Guid>? AuthorIds { get; set; }

    [JsonPropertyName("category_ids")]
    public List<Guid>? CategoryIds { get; set; }
}

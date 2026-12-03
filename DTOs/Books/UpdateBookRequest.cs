using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace LibraryService.DTOs.Books;

public class UpdateBookRequest
{
    [Required]
    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("publication_year")]
    public int? PublicationYear { get; set; }

    [Required]
    [JsonPropertyName("total_copies")]
    public int TotalCopies { get; set; }

    [JsonPropertyName("author_ids")]
    public List<Guid> AuthorIds { get; set; } = new();

    [JsonPropertyName("category_ids")]
    public List<Guid> CategoryIds { get; set; } = new();
}

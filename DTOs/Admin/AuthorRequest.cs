using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace LibraryService.DTOs.Admin;

public class AuthorRequest
{
    [Required]
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("bio")]
    public string? Bio { get; set; }
}

public class AuthorDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Bio { get; set; }
}

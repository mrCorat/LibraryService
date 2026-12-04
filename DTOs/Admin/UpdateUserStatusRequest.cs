using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace LibraryService.DTOs.Admin;

public class UpdateUserStatusRequest
{
    [Required]
    [JsonPropertyName("is_active")]
    public bool IsActive { get; set; }
}

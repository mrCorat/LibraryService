using System.Text.Json;
using System.Text.Json.Serialization;

namespace LibraryService.Services;

public class OpenLibraryBookInfo
{
    public string Title { get; set; } = string.Empty;
    public string? PublishDate { get; set; }
    public int? NumberOfPages { get; set; }
    public List<OpenLibraryAuthor> Authors { get; set; } = new();
}

public class OpenLibraryAuthor
{
    public string Name { get; set; } = string.Empty;
}

public interface IOpenLibraryService
{
    Task<OpenLibraryBookInfo?> GetBookInfoAsync(string isbn);
}

public class OpenLibraryService : IOpenLibraryService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<OpenLibraryService> _logger;

    public OpenLibraryService(HttpClient httpClient, ILogger<OpenLibraryService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<OpenLibraryBookInfo?> GetBookInfoAsync(string isbn)
    {
        var url = $"https://openlibrary.org/isbn/{isbn}.json";
        
        try
        {
            var response = await _httpClient.GetAsync(url);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                _logger.LogWarning("Book with ISBN {Isbn} not found in Open Library", isbn);
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Open Library returned status {StatusCode} for ISBN {Isbn}", 
                    response.StatusCode, isbn);
                throw new OpenLibraryUnavailableException("Open Library service is unavailable");
            }

            var json = await response.Content.ReadAsStringAsync();
            
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            var bookInfo = JsonSerializer.Deserialize<OpenLibraryBookInfo>(json, options);
            
            if (bookInfo == null)
            {
                _logger.LogError("Failed to deserialize Open Library response for ISBN {Isbn}", isbn);
                throw new OpenLibraryUnavailableException("Invalid response from Open Library");
            }

            return bookInfo;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "HTTP error while calling Open Library for ISBN {Isbn}", isbn);
            throw new OpenLibraryUnavailableException("Open Library service is unavailable", ex);
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "Timeout while calling Open Library for ISBN {Isbn}", isbn);
            throw new OpenLibraryUnavailableException("Open Library service timeout", ex);
        }
    }
}

public class OpenLibraryUnavailableException : Exception
{
    public OpenLibraryUnavailableException(string message) : base(message) { }
    public OpenLibraryUnavailableException(string message, Exception inner) : base(message, inner) { }
}

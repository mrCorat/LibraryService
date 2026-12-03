using System.Net;
using System.Text.Json;
using LibraryService.Services;

namespace LibraryService.Middleware;

public class OpenLibraryExceptionMiddleware
{
    private readonly RequestDelegate _next;

    public OpenLibraryExceptionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OpenLibraryUnavailableException ex)
        {
            context.Response.StatusCode = (int)HttpStatusCode.ServiceUnavailable;
            context.Response.ContentType = "application/json";
            
            var response = new { message = ex.Message };
            await context.Response.WriteAsync(JsonSerializer.Serialize(response));
        }
    }
}

using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Mgc.Api.Middleware;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title, detail) = exception switch
        {
            UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "Unauthorized", "The supplied credentials or access are not valid."),
            KeyNotFoundException => (StatusCodes.Status404NotFound, "Not Found", exception.Message),
            ArgumentException => (StatusCodes.Status400BadRequest, "Invalid Request", exception.Message),
            InvalidOperationException => (StatusCodes.Status409Conflict, "Conflict", exception.Message),
            SqlException { Number: 2601 or 2627 } => (StatusCodes.Status409Conflict, "Duplicate Record", "A record with the same unique identifier already exists."),
            SqlException { Number: 547 } => (StatusCodes.Status409Conflict, "Related Records Exist", "The requested change conflicts with related records."),
            SqlException => (StatusCodes.Status503ServiceUnavailable, "Database Unavailable", "The database request could not be completed."),
            _ => (StatusCodes.Status500InternalServerError, "Server Error", "The request could not be completed.")
        };

        if (statusCode == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled API error for {Path}", httpContext.Request.Path);
        }
        else
        {
            logger.LogWarning(exception, "API request failed with {StatusCode} for {Path}", statusCode, httpContext.Request.Path);
        }

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        }, cancellationToken);

        return true;
    }
}

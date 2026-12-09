using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LuminaBeauty.API.Middleware;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An unhandled exception occurred during request processing.");
            await HandleExceptionAsync(context, ex);
        }
    }

    private Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        context.Response.ContentType = "application/json";

        // A concurrent edit or a duplicate unique value (SKU, coupon code, email, request id) is the
        // client's conflict to resolve, not a server fault.
        if (IsConflict(exception))
        {
            context.Response.StatusCode = (int)HttpStatusCode.Conflict;
            return context.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                succeeded = false,
                message = "This change conflicts with data saved at the same time (for example a duplicate SKU or code). Please reload and try again.",
                errors = new[] { "Conflict." }
            }));
        }

        context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;

        var response = new
        {
            succeeded = false,
            message = "An unexpected error occurred. Please try again later.",
            errors = _env.IsDevelopment()
                ? new[] { exception.Message }
                : new[] { "Internal server error." }
        };

        return context.Response.WriteAsync(JsonSerializer.Serialize(response));
    }

    private static bool IsConflict(Exception exception) => exception switch
    {
        DbUpdateConcurrencyException => true,
        // SQLITE_CONSTRAINT (19) covers UNIQUE violations
        DbUpdateException { InnerException: SqliteException { SqliteErrorCode: 19 } sqlite }
            when sqlite.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) => true,
        _ => false
    };
}

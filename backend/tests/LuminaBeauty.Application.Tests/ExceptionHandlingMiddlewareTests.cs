using System.Text.Json;
using LuminaBeauty.API.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace LuminaBeauty.Application.Tests;

public class ExceptionHandlingMiddlewareTests
{
    private sealed class FakeEnv : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static async Task<(int Status, JsonElement Body)> RunAsync(Exception toThrow)
    {
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw toThrow,
            NullLogger<ExceptionHandlingMiddleware>.Instance,
            new FakeEnv());
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        var body = await JsonSerializer.DeserializeAsync<JsonElement>(context.Response.Body);
        return (context.Response.StatusCode, body);
    }

    [Fact]
    public async Task UniqueConstraintViolation_Returns409()
    {
        var ex = new DbUpdateException("save failed", new SqliteException("UNIQUE constraint failed: Products.Sku", 19));

        var (status, body) = await RunAsync(ex);

        Assert.Equal(StatusCodes.Status409Conflict, status);
        Assert.False(body.GetProperty("succeeded").GetBoolean());
    }

    [Fact]
    public async Task ConcurrencyConflict_Returns409()
    {
        var (status, _) = await RunAsync(new DbUpdateConcurrencyException("changed by someone else"));
        Assert.Equal(StatusCodes.Status409Conflict, status);
    }

    [Fact]
    public async Task OtherErrors_Return500WithoutDetailsInProduction()
    {
        var (status, body) = await RunAsync(new InvalidOperationException("secret internals"));

        Assert.Equal(StatusCodes.Status500InternalServerError, status);
        Assert.DoesNotContain("secret internals", body.ToString());
    }
}

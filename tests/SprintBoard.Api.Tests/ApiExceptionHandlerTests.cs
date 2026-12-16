using System.Text.Json;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using SprintBoard.Api.Errors;
using Xunit;

namespace SprintBoard.Api.Tests;

public sealed class ApiExceptionHandlerTests
{
    [Fact]
    public async Task UnexpectedExceptionsReturnSafeProblemDetails()
    {
        var context = new DefaultHttpContext();
        await using var responseBody = new MemoryStream();
        context.Response.Body = responseBody;
        context.TraceIdentifier = "trace-test-123";
        context.Request.Path = "/api/projects";
        var handler = new ApiExceptionHandler(NullLogger<ApiExceptionHandler>.Instance);

        var handled = await handler.TryHandleAsync(
            context,
            new InvalidOperationException("private connection string content"),
            CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        responseBody.Position = 0;
        var responseBytes = responseBody.ToArray();
        using var problem = JsonDocument.Parse(responseBytes);
        Assert.Equal("An unexpected error occurred", problem.RootElement.GetProperty("title").GetString());
        Assert.Equal("trace-test-123", problem.RootElement.GetProperty("traceId").GetString());
        Assert.DoesNotContain("private connection string content", Encoding.UTF8.GetString(responseBytes));
    }
}

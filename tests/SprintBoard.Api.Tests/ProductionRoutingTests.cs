using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace SprintBoard.Api.Tests;

public sealed class ProductionRoutingTests(SprintBoardApiFactory factory) : IClassFixture<SprintBoardApiFactory>
{
    [Fact]
    public async Task UnknownApiRoutesReturnProblemDetailsInsteadOfTheSpa()
    {
        using var production = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = production.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        var cancellationToken = TestContext.Current.CancellationToken;

        using var missing = await client.GetAsync("/api/unknown-endpoint", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await missing.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal(404, problem.RootElement.GetProperty("status").GetInt32());

        using var protectedRoute = await client.GetAsync("/api/projects", cancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, protectedRoute.StatusCode);
    }
}

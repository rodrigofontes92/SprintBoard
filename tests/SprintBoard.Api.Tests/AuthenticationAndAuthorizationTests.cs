using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using SprintBoard.Api.Data;
using Xunit;

namespace SprintBoard.Api.Tests;

public sealed class AuthenticationAndAuthorizationTests(SprintBoardApiFactory factory)
    : IClassFixture<SprintBoardApiFactory>
{
    [Fact]
    public async Task ProtectedApiEndpointReturnsProblemDetailsForAnonymousRequests()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        using var response = await client.GetAsync("/api/projects", cancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal("Authentication required", json.RootElement.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task InvalidCredentialsReturnAGenericProblemDetailsResponse()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        var token = await GetAntiforgeryToken(client, cancellationToken);
        using var response = await SendWithToken(
            client,
            HttpMethod.Post,
            "/api/auth/login",
            token,
            new { email = "missing-user@example.test", password = TestCredentials.Password },
            cancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var problem = JsonDocument.Parse(body);
        Assert.Equal("Invalid credentials", problem.RootElement.GetProperty("title").GetString());
        Assert.DoesNotContain("missing-user@example.test", body);
    }

    [Fact]
    public async Task AntiforgeryTokenCanBeIssuedOverHttpInDevelopment()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        using var response = await client.GetAsync("/api/auth/antiforgery", cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("requestToken").GetString()));

        var cookies = string.Join("; ", response.Headers.GetValues("Set-Cookie"));
        Assert.Contains("SprintBoard.Antiforgery=", cookies);
        Assert.DoesNotContain("; secure", cookies.ToLowerInvariant());
    }

    [Fact]
    public async Task RegistrationRequiresAnAntiforgeryToken()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        using var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new { email = "missing-token@example.test", password = TestCredentials.Password },
            cancellationToken: cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal((int)HttpStatusCode.BadRequest, problem.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task ProjectReadsAreLimitedToTheSignedInOwner()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var ownerClient = factory.CreateApiClient();
        var ownerToken = await GetAntiforgeryToken(ownerClient, cancellationToken);
        using var registrationResponse = await SendWithToken(
            ownerClient,
            HttpMethod.Post,
            "/api/auth/register",
            ownerToken,
            new { email = "owner@example.test", password = TestCredentials.Password },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Created, registrationResponse.StatusCode);

        ownerToken = await GetAntiforgeryToken(ownerClient, cancellationToken);
        using var createResponse = await SendWithToken(
            ownerClient,
            HttpMethod.Post,
            "/api/projects",
            ownerToken,
            new { name = "Private project", description = "Owned by the first user." },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        using var projectJson = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync(cancellationToken));
        var projectId = projectJson.RootElement.GetProperty("id").GetGuid();

        using var otherUserClient = factory.CreateApiClient();
        var otherUserToken = await GetAntiforgeryToken(otherUserClient, cancellationToken);
        using var otherRegistrationResponse = await SendWithToken(
            otherUserClient,
            HttpMethod.Post,
            "/api/auth/register",
            otherUserToken,
            new { email = "other-user@example.test", password = TestCredentials.Password },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Created, otherRegistrationResponse.StatusCode);

        using var listResponse = await otherUserClient.GetAsync("/api/projects", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        using var projectList = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync(cancellationToken));
        Assert.Empty(projectList.RootElement.EnumerateArray());

        using var readResponse = await otherUserClient.GetAsync($"/api/projects/{projectId}", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, readResponse.StatusCode);
    }

    [Fact]
    public async Task ProjectOwnerCanCreateReadUpdateAndDeleteProjects()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        await Register(client, "crud-owner@example.test", cancellationToken);

        var createToken = await GetAntiforgeryToken(client, cancellationToken);
        using var createResponse = await SendWithToken(
            client,
            HttpMethod.Post,
            "/api/projects",
            createToken,
            new { name = "  Release plan  ", description = "  First draft  " },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        using var createdJson = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync(cancellationToken));
        var created = createdJson.RootElement;
        var projectId = created.GetProperty("id").GetGuid();
        Assert.Equal("Release plan", created.GetProperty("name").GetString());
        Assert.Equal("First draft", created.GetProperty("description").GetString());
        var createdAt = created.GetProperty("createdAt").GetDateTimeOffset();
        var originalUpdatedAt = created.GetProperty("updatedAt").GetDateTimeOffset();
        Assert.Equal(createdAt, originalUpdatedAt);

        using var listResponse = await client.GetAsync("/api/projects", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        using var listJson = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync(cancellationToken));
        Assert.Single(listJson.RootElement.EnumerateArray());

        var updateToken = await GetAntiforgeryToken(client, cancellationToken);
        using var updateResponse = await SendWithToken(
            client,
            HttpMethod.Put,
            $"/api/projects/{projectId}",
            updateToken,
            new { name = "Release plan 2", description = "Updated scope" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        using var updatedJson = JsonDocument.Parse(await updateResponse.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal("Release plan 2", updatedJson.RootElement.GetProperty("name").GetString());
        Assert.Equal("Updated scope", updatedJson.RootElement.GetProperty("description").GetString());
        Assert.Equal(createdAt, updatedJson.RootElement.GetProperty("createdAt").GetDateTimeOffset());
        Assert.True(updatedJson.RootElement.GetProperty("updatedAt").GetDateTimeOffset() > originalUpdatedAt);

        using var readResponse = await client.GetAsync($"/api/projects/{projectId}", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, readResponse.StatusCode);
        using var readJson = JsonDocument.Parse(await readResponse.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal("Release plan 2", readJson.RootElement.GetProperty("name").GetString());

        var deleteToken = await GetAntiforgeryToken(client, cancellationToken);
        using var deleteResponse = await SendWithToken(
            client,
            HttpMethod.Delete,
            $"/api/projects/{projectId}",
            deleteToken,
            new { },
            cancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        using var missingResponse = await client.GetAsync($"/api/projects/{projectId}", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
    }

    [Fact]
    public async Task ProjectOwnerCannotEditOrDeleteAnotherUsersProject()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var ownerClient = factory.CreateApiClient();
        await Register(ownerClient, "authorization-owner@example.test", cancellationToken);

        var ownerToken = await GetAntiforgeryToken(ownerClient, cancellationToken);
        using var createResponse = await SendWithToken(
            ownerClient,
            HttpMethod.Post,
            "/api/projects",
            ownerToken,
            new { name = "Owner only", description = "Original description" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        using var createdJson = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync(cancellationToken));
        var projectId = createdJson.RootElement.GetProperty("id").GetGuid();

        using var otherClient = factory.CreateApiClient();
        await Register(otherClient, "authorization-other@example.test", cancellationToken);
        var otherToken = await GetAntiforgeryToken(otherClient, cancellationToken);

        using var updateResponse = await SendWithToken(
            otherClient,
            HttpMethod.Put,
            $"/api/projects/{projectId}",
            otherToken,
            new { name = "Stolen", description = "Should not persist" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, updateResponse.StatusCode);

        using var deleteResponse = await SendWithToken(
            otherClient,
            HttpMethod.Delete,
            $"/api/projects/{projectId}",
            otherToken,
            new { },
            cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, deleteResponse.StatusCode);

        using var ownerReadResponse = await ownerClient.GetAsync($"/api/projects/{projectId}", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, ownerReadResponse.StatusCode);
        using var ownerJson = JsonDocument.Parse(await ownerReadResponse.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal("Owner only", ownerJson.RootElement.GetProperty("name").GetString());
        Assert.Equal("Original description", ownerJson.RootElement.GetProperty("description").GetString());
    }

    [Fact]
    public async Task DuplicateProjectNamesAreRejectedForTheSameOwner()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        await Register(client, "duplicate-owner@example.test", cancellationToken);

        var firstToken = await GetAntiforgeryToken(client, cancellationToken);
        using var firstResponse = await SendWithToken(
            client,
            HttpMethod.Post,
            "/api/projects",
            firstToken,
            new { name = "Same name", description = (string?)null },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);

        var secondToken = await GetAntiforgeryToken(client, cancellationToken);
        using var secondResponse = await SendWithToken(
            client,
            HttpMethod.Post,
            "/api/projects",
            secondToken,
            new { name = "Same name", description = (string?)null },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
        Assert.Equal("application/problem+json", secondResponse.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await secondResponse.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal("Project name already exists", problem.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task ProjectNamesContainingOnlyWhitespaceReturnValidationProblemDetails()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        await Register(client, "blank-project-name@example.test", cancellationToken);

        var token = await GetAntiforgeryToken(client, cancellationToken);
        using var response = await SendWithToken(
            client,
            HttpMethod.Post,
            "/api/projects",
            token,
            new { name = "   ", description = "" },
            cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.True(problem.RootElement.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("Name", out _));
    }

    [Fact]
    public async Task DemoSeedCanBeAppliedMoreThanOnce()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        var email = $"demo-{Guid.NewGuid():N}@example.test";
        var password = TestCredentials.Password;
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DemoSeed:Enabled"] = "true",
                ["DemoSeed:Email"] = email,
                ["DemoSeed:Password"] = password
            })
            .Build();

        await DemoDataSeeder.SeedAsync(factory.Services, configuration, cancellationToken);
        await DemoDataSeeder.SeedAsync(factory.Services, configuration, cancellationToken);

        var token = await GetAntiforgeryToken(client, cancellationToken);
        using var loginResponse = await SendWithToken(
            client,
            HttpMethod.Post,
            "/api/auth/login",
            token,
            new { email, password },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        using var projectsResponse = await client.GetAsync("/api/projects", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, projectsResponse.StatusCode);
        using var projectsJson = JsonDocument.Parse(await projectsResponse.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal(2, projectsJson.RootElement.GetArrayLength());

        var demoProject = projectsJson.RootElement.EnumerateArray()
            .Single(project => project.GetProperty("name").GetString() == "SprintBoard demo");
        var projectId = demoProject.GetProperty("id").GetGuid();
        using var tasksResponse = await client.GetAsync($"/api/projects/{projectId}/tasks", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, tasksResponse.StatusCode);
        using var tasksJson = JsonDocument.Parse(await tasksResponse.Content.ReadAsStringAsync(cancellationToken));
        var statuses = tasksJson.RootElement.EnumerateArray()
            .Select(task => task.GetProperty("status").GetString()).OrderBy(status => status).ToArray();
        Assert.Equal(new[] { "done", "inProgress", "todo" }, statuses);
    }

    [Fact]
    public async Task OpenApiDocumentsTaskOperationsAndAccessErrors()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateApiClient();
        using var response = await client.GetAsync("/openapi/v1.json", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var operation = document.RootElement.GetProperty("paths")
            .GetProperty("/api/projects/{projectId}/tasks").GetProperty("post");
        Assert.Equal("Create a task in an owned project", operation.GetProperty("summary").GetString());
        var responses = operation.GetProperty("responses");
        Assert.True(responses.TryGetProperty("201", out _));
        Assert.True(responses.TryGetProperty("401", out _));
        Assert.True(responses.TryGetProperty("404", out _));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        Assert.Contains(schemas.EnumerateObject(), schema =>
            schema.Value.TryGetProperty("enum", out var values) &&
            values.ValueKind == JsonValueKind.Array &&
            values.EnumerateArray().Any(value => value.ValueKind == JsonValueKind.String && value.GetString() == "inProgress"));
    }

    private static async Task<string> GetAntiforgeryToken(HttpClient client, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync("/api/auth/antiforgery", cancellationToken);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return json.RootElement.GetProperty("requestToken").GetString()
            ?? throw new InvalidOperationException("The API returned an empty antiforgery token.");
    }

    private static async Task Register(HttpClient client, string email, CancellationToken cancellationToken)
    {
        var token = await GetAntiforgeryToken(client, cancellationToken);
        using var response = await SendWithToken(
            client,
            HttpMethod.Post,
            "/api/auth/register",
            token,
            new { email, password = TestCredentials.Password },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendWithToken(
        HttpClient client,
        HttpMethod method,
        string url,
        string token,
        object body,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add("X-CSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await client.SendAsync(request, cancellationToken);
    }
}

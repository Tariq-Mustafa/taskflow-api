using System.Net.Http.Headers;
using System.Net.Http.Json;
using TaskFlow.Api.Dtos;
using Xunit;

namespace TaskFlow.IntegrationTests;

public abstract class IntegrationTestBase : IClassFixture<TaskFlowApiFactory>, IDisposable
{
    protected readonly HttpClient Client;
    private readonly TaskFlowApiFactory _factory;

    protected IntegrationTestBase(TaskFlowApiFactory factory)
    {
        _factory = factory;
        Client = factory.CreateClient();
    }

    protected async Task<string> RegisterAndGetTokenAsync(string? usernamePrefix = null)
    {
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];
        var username = $"{usernamePrefix ?? "user"}_{uniqueSuffix}";

        var registerDto = new RegisterDto
        {
            Username = username,
            Email = $"{username}@example.com",
            Password = "SecurePass123"
        };

        var response = await Client.PostAsJsonAsync("/api/auth/register", registerDto);
        response.EnsureSuccessStatusCode();

        var auth = await response.Content.ReadFromJsonAsync<AuthResponseDto>();
        return auth!.Token;
    }

    protected void AuthenticateAs(string token)
    {
        Client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);
    }

    public void Dispose()
    {
        Client.Dispose();
    }
}

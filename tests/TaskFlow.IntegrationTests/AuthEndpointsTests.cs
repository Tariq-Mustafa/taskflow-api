using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using TaskFlow.Api.Dtos;
using Xunit;

namespace TaskFlow.IntegrationTests;

public class AuthEndpointsTests : IntegrationTestBase
{
    public AuthEndpointsTests(TaskFlowApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Register_WithValidData_Returns201AndToken()
    {
        var dto = new RegisterDto
        {
            Username = $"newuser_{Guid.NewGuid():N}",
            Email = $"newuser_{Guid.NewGuid():N}@example.com",
            Password = "SecurePass123"
        };

        var response = await Client.PostAsJsonAsync("/api/auth/register", dto);

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content.ReadFromJsonAsync<AuthResponseDto>();
        body!.Token.Should().NotBeNullOrWhiteSpace();
        body.Username.Should().Be(dto.Username);
    }

    [Fact]
    public async Task Register_WithDuplicateUsername_Returns409()
    {
        var username = $"dupe_{Guid.NewGuid():N}";
        var firstDto = new RegisterDto
        {
            Username = username,
            Email = $"{username}_a@example.com",
            Password = "SecurePass123"
        };
        var secondDto = new RegisterDto
        {
            Username = username,
            Email = $"{username}_b@example.com",
            Password = "AnotherPass456"
        };

        await Client.PostAsJsonAsync("/api/auth/register", firstDto);
        var response = await Client.PostAsJsonAsync("/api/auth/register", secondDto);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Login_WithCorrectCredentials_Returns200AndToken()
    {
        var username = $"loginuser_{Guid.NewGuid():N}";
        var registerDto = new RegisterDto
        {
            Username = username,
            Email = $"{username}@example.com",
            Password = "SecurePass123"
        };
        await Client.PostAsJsonAsync("/api/auth/register", registerDto);

        var loginDto = new LoginDto { Username = username, Password = "SecurePass123" };
        var response = await Client.PostAsJsonAsync("/api/auth/login", loginDto);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<AuthResponseDto>();
        body!.Token.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        var username = $"wrongpass_{Guid.NewGuid():N}";
        var registerDto = new RegisterDto
        {
            Username = username,
            Email = $"{username}@example.com",
            Password = "CorrectPass123"
        };
        await Client.PostAsJsonAsync("/api/auth/register", registerDto);

        var loginDto = new LoginDto { Username = username, Password = "WrongPassword" };
        var response = await Client.PostAsJsonAsync("/api/auth/login", loginDto);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutToken_Returns401()
    {
        var response = await Client.GetAsync("/api/tasks");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithValidToken_Returns200()
    {
        var token = await RegisterAndGetTokenAsync();
        AuthenticateAs(token);

        var response = await Client.GetAsync("/api/tasks");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}

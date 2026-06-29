using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using TaskFlow.Api.Controllers;
using TaskFlow.Api.Data;
using TaskFlow.Api.Dtos;
using TaskFlow.Api.Services;
using TaskFlow.Api.Validators;
using TaskFlow.Tests.Helpers;
using Xunit;

namespace TaskFlow.Tests.Controllers;

public class AuthControllerTests : IDisposable
{
    private readonly TaskFlowDbContext _context;
    private readonly AuthController _controller;

    public AuthControllerTests()
    {
        _context = TestDbContextFactory.Create();

        var settings = new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "TaskFlow.Api.Tests",
            ["Jwt:Audience"] = "TaskFlow.Client.Tests",
            ["Jwt:Key"] = "this-is-a-test-only-secret-key-1234567890",
            ["Jwt:AccessTokenExpirationMinutes"] = "60"
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        ITokenService tokenService = new TokenService(configuration);

        _controller = new AuthController(
            _context,
            tokenService,
            new RegisterDtoValidator(),
            new LoginDtoValidator())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    [Fact]
    public async Task Register_WithValidData_ReturnsCreatedWithToken()
    {
        var dto = new RegisterDto
        {
            Username = "newuser",
            Email = "newuser@example.com",
            Password = "SecurePass123"
        };

        var result = await _controller.Register(dto);

        var created = result.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
        var response = created.Value.Should().BeOfType<AuthResponseDto>().Subject;
        response.Token.Should().NotBeNullOrWhiteSpace();
        response.Username.Should().Be("newuser");
    }

    [Fact]
    public async Task Register_WithDuplicateUsername_ReturnsConflict()
    {
        var dto = new RegisterDto
        {
            Username = "duplicate",
            Email = "first@example.com",
            Password = "SecurePass123"
        };
        await _controller.Register(dto);

        var secondDto = new RegisterDto
        {
            Username = "duplicate",
            Email = "second@example.com",
            Password = "AnotherPass456"
        };
        var result = await _controller.Register(secondDto);

        result.Result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task Login_WithCorrectCredentials_ReturnsOkWithToken()
    {
        var registerDto = new RegisterDto
        {
            Username = "loginuser",
            Email = "loginuser@example.com",
            Password = "SecurePass123"
        };
        await _controller.Register(registerDto);

        var loginDto = new LoginDto { Username = "loginuser", Password = "SecurePass123" };
        var result = await _controller.Login(loginDto);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<AuthResponseDto>().Subject;
        response.Token.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsUnauthorized()
    {
        var registerDto = new RegisterDto
        {
            Username = "wrongpassuser",
            Email = "wrongpass@example.com",
            Password = "CorrectPass123"
        };
        await _controller.Register(registerDto);

        var loginDto = new LoginDto { Username = "wrongpassuser", Password = "WrongPassword" };
        var result = await _controller.Login(loginDto);

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
    }

    [Fact]
    public async Task Login_WithUnknownUsername_ReturnsUnauthorized()
    {
        var loginDto = new LoginDto { Username = "ghost", Password = "DoesNotMatter1" };

        var result = await _controller.Login(loginDto);

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
    }

    public void Dispose()
    {
        _context.Dispose();
    }
}

using FluentAssertions;
using Microsoft.Extensions.Configuration;
using TaskFlow.Api.Models;
using TaskFlow.Api.Services;
using Xunit;

namespace TaskFlow.Tests.Services;

public class TokenServiceTests
{
    private static ITokenService CreateTokenService()
    {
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

        return new TokenService(configuration);
    }

    [Fact]
    public void GenerateToken_ReturnsNonEmptyToken()
    {
        var tokenService = CreateTokenService();
        var user = new User { Id = 1, Username = "alex", Email = "alex@example.com" };

        var (token, _) = tokenService.GenerateToken(user);

        token.Should().NotBeNullOrWhiteSpace();
        token.Split('.').Should().HaveCount(3, "a JWT consists of header, payload, and signature");
    }

    [Fact]
    public void GenerateToken_SetsExpirationInTheFuture()
    {
        var tokenService = CreateTokenService();
        var user = new User { Id = 2, Username = "sam", Email = "sam@example.com" };

        var (_, expiresAt) = tokenService.GenerateToken(user);

        expiresAt.Should().BeAfter(DateTime.UtcNow);
        expiresAt.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(60), precision: TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void GenerateToken_DifferentUsers_ProduceDifferentTokens()
    {
        var tokenService = CreateTokenService();
        var firstUser = new User { Id = 1, Username = "alex", Email = "alex@example.com" };
        var secondUser = new User { Id = 2, Username = "sam", Email = "sam@example.com" };

        var (firstToken, _) = tokenService.GenerateToken(firstUser);
        var (secondToken, _) = tokenService.GenerateToken(secondUser);

        firstToken.Should().NotBe(secondToken);
    }

    [Fact]
    public void GenerateToken_MissingKey_ThrowsInvalidOperationException()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = "TaskFlow.Api.Tests"
            })
            .Build();

        var tokenService = new TokenService(configuration);
        var user = new User { Id = 1, Username = "alex", Email = "alex@example.com" };

        Action act = () => tokenService.GenerateToken(user);

        act.Should().Throw<InvalidOperationException>();
    }
}

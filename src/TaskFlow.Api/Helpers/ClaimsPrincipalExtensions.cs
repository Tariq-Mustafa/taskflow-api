using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace TaskFlow.Api.Helpers;

public static class ClaimsPrincipalExtensions
{
    public static int GetUserId(this ClaimsPrincipal user)
    {
        var subjectClaim = user.FindFirst(JwtRegisteredClaimNames.Sub)
            ?? user.FindFirst(ClaimTypes.NameIdentifier);

        if (subjectClaim is null || !int.TryParse(subjectClaim.Value, out var userId))
        {
            throw new InvalidOperationException("Unable to determine the current user id from the token.");
        }

        return userId;
    }
}

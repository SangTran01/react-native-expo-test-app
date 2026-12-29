using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace CommuteGuardian.Api.Commutes;

/// <summary>
/// Identifies a device by the random secret it sends as a bearer token. There are no accounts:
/// whoever holds the secret owns the commutes saved with it.
/// </summary>
public sealed class DeviceAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Device";

    private const string Prefix = "Bearer ";

    // 32 random bytes are 43 characters in Base64 and 64 in hexadecimal.
    private const int MinSecretLength = 43;
    private const int MaxSecretLength = 128;

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var secret = header[Prefix.Length..].Trim();
        if (secret.Length is < MinSecretLength or > MaxSecretLength)
        {
            return Task.FromResult(AuthenticateResult.Fail("The device secret has the wrong length."));
        }

        // A plain hash is enough because the secret is random, unlike a password.
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, hash)], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}

public static class DevicePrincipalExtensions
{
    public static string GetDeviceHash(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("This endpoint must require authorization.");
}

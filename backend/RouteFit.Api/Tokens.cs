using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace RouteFit.Api;

/// <summary>Issues and validates short-lived JWT access tokens and opaque refresh tokens.</summary>
public sealed class Tokens
{
    private readonly string _issuer;
    private readonly string _audience;
    private readonly SymmetricSecurityKey _key;
    public TimeSpan AccessLifetime { get; } = TimeSpan.FromMinutes(15);
    public TimeSpan RefreshLifetime { get; } = TimeSpan.FromDays(30);

    public Tokens(string signingKey, string issuer = "routefit", string audience = "routefit-clients")
    {
        if (signingKey.Length < 32) throw new ArgumentException("signing key must be >= 32 chars");
        _key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
        _issuer = issuer;
        _audience = audience;
    }

    public string CreateAccessToken(string userId, string deviceId)
    {
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId),
            new Claim("device", deviceId),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        var creds = new SigningCredentials(_key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(_issuer, _audience, claims,
            notBefore: DateTime.UtcNow, expires: DateTime.UtcNow.Add(AccessLifetime), signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public TokenValidationParameters ValidationParameters => new()
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = _issuer,
        ValidAudience = _audience,
        IssuerSigningKey = _key,
        ClockSkew = TimeSpan.FromSeconds(30),
    };

    /// <summary>Creates an opaque refresh token; returns the raw token and its SHA-256 hash to store.</summary>
    public (string Raw, string Hash) CreateRefreshToken()
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        return (raw, HashRefresh(raw));
    }

    public static string HashRefresh(string raw)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
}

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace CODGuard.Core.Helpers;

/// <summary>
/// R7 dispute tokens: 32 random bytes from a cryptographic RNG, URL-safe Base64 (43 characters).
/// Only the SHA-256 hash is stored, so a database leak does not reveal working links.
/// </summary>
public static class DisputeToken
{
    public const int ByteLength = 32;

    public static (string Token, string Hash) Create()
    {
        var bytes = RandomNumberGenerator.GetBytes(ByteLength);
        var token = Base64Url.EncodeToString(bytes);
        return (token, Hash(token));
    }

    /// <summary>Lower-case hex SHA-256 of the token (64 characters), as stored in RefusalDispute.TokenHash.</summary>
    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Cheap shape check before touching the database (43 URL-safe characters).</summary>
    public static bool LooksValid(string? token) =>
        token is { Length: 43 } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}

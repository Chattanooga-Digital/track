using System.Security.Cryptography;
using System.Text;

namespace Track.Website.Services;

/// <summary>The SHA-256 of an agent's token. The central stores only this, and an administrator enters it to add the agent.</summary>
public static class AgentFingerprint
{
    public const int Length = 64;

    public static string Of(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Lower-case hex, or null when the text isn't a fingerprint.</summary>
    public static string? Normalize(string? text)
    {
        var fingerprint = text?.Trim().ToLowerInvariant();
        return fingerprint is { Length: Length } && fingerprint.All(char.IsAsciiHexDigit) ? fingerprint : null;
    }
}

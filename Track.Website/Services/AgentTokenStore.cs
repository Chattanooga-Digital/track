using System.Security.Cryptography;
using Track.Configuration;
using Microsoft.Extensions.Options;

namespace Track.Website.Services;

/// <summary>Agent: the random token that proves this node to the central once an administrator has added its fingerprint.</summary>
public sealed class AgentTokenStore(IOptions<TrackOptions> options, ILogger<AgentTokenStore> logger)
{
    public const string Header = "X-Track-Agent-Token";

    private readonly Lazy<string> _token = new(() => LoadOrCreate(options.Value.AgentTokenPath, logger));

    public string Token => _token.Value;

    public string Fingerprint => AgentFingerprint.Of(Token);

    public static string? FromRequest(HttpRequest request) =>
        request.Headers.TryGetValue(Header, out var token) && token.Count == 1 ? token[0] : null;

    private static string LoadOrCreate(string path, ILogger logger)
    {
        try
        {
            if (File.Exists(path) && File.ReadAllText(path).Trim() is { Length: >= 32 } existing)
                return existing;

            var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, token);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            return token;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Can't keep the agent token at {Path}; this agent gets a new fingerprint on every restart", path);
            return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        }
    }
}

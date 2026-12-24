using Track.Data;
using Track.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Track.Website.Services.Backups;

public enum AgentAddResult
{
    Added,
    NameTaken,
    FingerprintTaken,
}

/// <summary>
/// Central: the agents an administrator has added, each a node name tied to one token fingerprint. Nothing an
/// agent sends is accepted, stored or answered unless its token matches, and an agent can't add itself.
/// </summary>
public sealed class AgentEnrollmentRegistry(IServiceScopeFactory scopeFactory)
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, AgentEnrollment> _byNode = [];

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<TrackContext>();
        _byNode = await context.AgentEnrollments.AsNoTracking().ToDictionaryAsync(e => e.NodeName, cancellationToken);
    }

    public bool IsEnrolled(string nodeName) => _byNode.ContainsKey(nodeName);

    public bool Accepts(string nodeName, string? token) =>
        !string.IsNullOrWhiteSpace(token)
        && _byNode.TryGetValue(nodeName, out var enrollment)
        && enrollment.TokenHash == AgentFingerprint.Of(token);

    /// <summary>The node a token belongs to, or null.</summary>
    public string? NodeFor(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;
        var fingerprint = AgentFingerprint.Of(token);
        return _byNode.Values.FirstOrDefault(e => e.TokenHash == fingerprint)?.NodeName;
    }

    public IReadOnlyCollection<AgentEnrollment> All() => _byNode.Values;

    public async Task<AgentAddResult> AddAsync(string nodeName, string fingerprint, string? addedBy, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_byNode.ContainsKey(nodeName))
                return AgentAddResult.NameTaken;
            if (_byNode.Values.Any(e => e.TokenHash == fingerprint))
                return AgentAddResult.FingerprintTaken;

            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<TrackContext>();
            var enrollment = new AgentEnrollment
            {
                NodeName = nodeName,
                TokenHash = fingerprint,
                AddedAt = DateTime.UtcNow,
                AddedBy = addedBy,
            };
            context.AgentEnrollments.Add(enrollment);
            await context.SaveChangesAsync(cancellationToken);
            context.Entry(enrollment).State = EntityState.Detached;

            // Readers enumerate the dictionary without the gate, so swap in a new one rather than mutating it.
            _byNode = new Dictionary<string, AgentEnrollment>(_byNode) { [nodeName] = enrollment };
            return AgentAddResult.Added;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RemoveAsync(string nodeName, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<TrackContext>();
            await context.AgentEnrollments.Where(e => e.NodeName == nodeName).ExecuteDeleteAsync(cancellationToken);
            var copy = new Dictionary<string, AgentEnrollment>(_byNode);
            copy.Remove(nodeName);
            _byNode = copy;
        }
        finally
        {
            _gate.Release();
        }
    }
}

using Track.Data;
using Track.Website.Services;
using Track.Website.Services.Backups;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Track.Tests;

public class AgentEnrollmentRegistryTests
{
    private SqliteConnection _connection = null!;
    private ServiceProvider _services = null!;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _services = new ServiceCollection()
            .AddDbContext<TrackContext>(options => options.UseSqlite(_connection))
            .BuildServiceProvider();
        using var scope = _services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<TrackContext>().Database.EnsureCreatedAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private AgentEnrollmentRegistry NewRegistry() => new(_services.GetRequiredService<IServiceScopeFactory>());

    private async Task<int> StoredRowsAsync()
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<TrackContext>().AgentEnrollments.CountAsync();
    }

    [Test]
    public async Task AnAgentNobodyAddedIsRefusedAndLeavesNothingBehind()
    {
        var registry = NewRegistry();

        Assert.That(registry.Accepts("node-1", "token-a"), Is.False);
        Assert.That(registry.NodeFor("token-a"), Is.Null);
        Assert.That(registry.All(), Is.Empty);
        Assert.That(await StoredRowsAsync(), Is.Zero);
    }

    [Test]
    public async Task OnlyTheAddedTokenSpeaksForItsNode()
    {
        var registry = NewRegistry();
        await registry.AddAsync("node-1", AgentFingerprint.Of("token-a"), "admin", default);
        await registry.AddAsync("node-2", AgentFingerprint.Of("token-b"), "admin", default);

        Assert.That(registry.Accepts("node-1", "token-a"), Is.True);
        Assert.That(registry.NodeFor("token-a"), Is.EqualTo("node-1"));
        Assert.That(registry.Accepts("node-1", "token-b"), Is.False, "another agent's token");
        Assert.That(registry.Accepts("node-2", "token-a"), Is.False, "another node's name");
        Assert.That(registry.Accepts("node-1", "token-c"), Is.False);
        Assert.That(registry.Accepts("node-1", null), Is.False);
        Assert.That(registry.Accepts("node-1", ""), Is.False);
    }

    [Test]
    public async Task ANameOrFingerprintCanOnlyBeAddedOnce()
    {
        var registry = NewRegistry();
        var fingerprint = AgentFingerprint.Of("token-a");

        Assert.That(await registry.AddAsync("node-1", fingerprint, "admin", default), Is.EqualTo(AgentAddResult.Added));
        Assert.That(await registry.AddAsync("node-1", AgentFingerprint.Of("token-b"), "admin", default), Is.EqualTo(AgentAddResult.NameTaken));
        Assert.That(await registry.AddAsync("node-2", fingerprint, "admin", default), Is.EqualTo(AgentAddResult.FingerprintTaken));
        Assert.That(registry.Accepts("node-1", "token-a"), Is.True, "the first token keeps working");
    }

    [Test]
    public async Task RemovingAnAgentStopsItsToken()
    {
        var registry = NewRegistry();
        await registry.AddAsync("node-1", AgentFingerprint.Of("token-a"), "admin", default);

        await registry.RemoveAsync("node-1", default);

        Assert.That(registry.Accepts("node-1", "token-a"), Is.False);
        Assert.That(registry.NodeFor("token-a"), Is.Null);
        Assert.That(await StoredRowsAsync(), Is.Zero);
    }

    [Test]
    public async Task AddedAgentsSurviveARestart()
    {
        var registry = NewRegistry();
        await registry.AddAsync("node-1", AgentFingerprint.Of("token-a"), "admin", default);

        var reloaded = NewRegistry();
        await reloaded.LoadAsync(default);

        Assert.That(reloaded.Accepts("node-1", "token-a"), Is.True);
    }

    [Test]
    public void AFingerprintIsSixtyFourHexCharacters()
    {
        var fingerprint = AgentFingerprint.Of("token-a");

        Assert.That(AgentFingerprint.Normalize($"  {fingerprint.ToUpperInvariant()}\n"), Is.EqualTo(fingerprint));
        Assert.That(AgentFingerprint.Normalize(fingerprint[..63]), Is.Null);
        Assert.That(AgentFingerprint.Normalize(fingerprint[..63] + "g"), Is.Null);
        Assert.That(AgentFingerprint.Normalize("token-a"), Is.Null);
        Assert.That(AgentFingerprint.Normalize(null), Is.Null);
    }
}

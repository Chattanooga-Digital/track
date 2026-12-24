using Track.Data;
using Track.Data.Models;
using Track.Enums;
using Track.Services;
using Track.Services.Ingest;
using Track.Website.Api.v0.Controllers;
using Track.Website.Hubs;
using Track.Website.Services;
using Track.Website.Services.Backups;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Track.Tests;

public class IngestControllerTests
{
    private SqliteConnection _connection = null!;
    private ServiceProvider _services = null!;
    private TrackContext _context = null!;
    private CurrentStateHolder _state = null!;
    private AgentEnrollmentRegistry _enrollment = null!;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _services = new ServiceCollection()
            .AddDbContext<TrackContext>(options => options.UseSqlite(_connection))
            .BuildServiceProvider();
        _context = _services.CreateScope().ServiceProvider.GetRequiredService<TrackContext>();
        await _context.Database.EnsureCreatedAsync();
        _state = new CurrentStateHolder();
        _enrollment = new AgentEnrollmentRegistry(_services.GetRequiredService<IServiceScopeFactory>());
        await _enrollment.AddAsync("node-1", AgentFingerprint.Of("token-a"), "admin", default);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _context.DisposeAsync();
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private IngestController Controller(string? token)
    {
        var http = new DefaultHttpContext();
        if (token is not null)
            http.Request.Headers[AgentTokenStore.Header] = token;

        return new IngestController(
            _state,
            new ContainerInventoryHolder(),
            new VolumeInventoryHolder(),
            new SwarmInventoryHolder(),
            new IdentityEnvVarStore(),
            _enrollment,
            _context,
            TestSnapshotBuilder.Create(_context, _state),
            new SilentHub())
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
    }

    private static StatsReport Stats(string nodeName, string sampleNodeName) => new(
        nodeName,
        DateTime.UtcNow,
        new NodeCapacity(sampleNodeName, 4, 8_000_000_000),
        [
            new ContainerSample
            {
                NodeName = sampleNodeName,
                ContainerId = "c1",
                ContainerName = "web.1",
                StackName = "web",
                Timestamp = DateTime.UtcNow,
            },
        ],
        []);

    [TestCase(null)]
    [TestCase("token-b")]
    public async Task AnUnknownTokenIsRefusedAndNothingIsKept(string? token)
    {
        var result = await Controller(token).PostStats(Stats("node-1", "node-1"), default);

        Assert.That(result, Is.InstanceOf<UnauthorizedResult>());
        Assert.That(await _context.ContainerSamples.CountAsync(), Is.Zero);
        Assert.That(_state.GetCurrent().Nodes, Is.Empty);
    }

    [Test]
    public async Task ATokenCantReportAsANodeNobodyAdded()
    {
        var result = await Controller("token-a").PostStats(Stats("node-2", "node-2"), default);

        Assert.That(result, Is.InstanceOf<UnauthorizedResult>());
        Assert.That(await _context.ContainerSamples.CountAsync(), Is.Zero);
        Assert.That(await _context.AgentEnrollments.Select(e => e.NodeName).ToListAsync(), Is.EqualTo(new[] { "node-1" }));
    }

    [Test]
    public async Task AnAddedAgentsSamplesAreStoredUnderItsOwnNode()
    {
        var result = await Controller("token-a").PostStats(Stats("node-1", "node-2"), default);

        Assert.That(result, Is.InstanceOf<OkObjectResult>());
        Assert.That(await _context.ContainerSamples.Select(s => s.NodeName).ToListAsync(), Is.EqualTo(new[] { "node-1" }));
        Assert.That(_state.GetCurrent().Samples.Select(s => s.NodeName), Is.EqualTo(new[] { "node-1" }));
    }

    [Test]
    public async Task DiskAndSwarmReportsNeedTheSameToken()
    {
        var disk = new DiskReport("node-1", DateTime.UtcNow,
            [new DiskSample { NodeName = "node-1", Kind = DiskUsageKind.Volume, Name = "data", SizeBytes = 10, Timestamp = DateTime.UtcNow }]);
        var swarm = new SwarmReport("node-1", DateTime.UtcNow, [], []);

        Assert.That(await Controller("token-b").PostDisk(disk, default), Is.InstanceOf<UnauthorizedResult>());
        Assert.That(Controller("token-b").PostSwarm(swarm), Is.InstanceOf<UnauthorizedResult>());
        Assert.That(await _context.DiskSamples.CountAsync(), Is.Zero);

        Assert.That(await Controller("token-a").PostDisk(disk, default), Is.InstanceOf<OkResult>());
        Assert.That(Controller("token-a").PostSwarm(swarm), Is.InstanceOf<OkResult>());
    }

    private sealed class SilentHub : IHubContext<TrackHub>
    {
        public IHubClients Clients { get; } = new SilentClients();
        public IGroupManager Groups => throw new NotSupportedException();
    }

    private sealed class SilentClients : IHubClients, IClientProxy
    {
        public IClientProxy All => this;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => this;
        public IClientProxy Client(string connectionId) => this;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => this;
        public IClientProxy Group(string groupName) => this;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => this;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => this;
        public IClientProxy User(string userId) => this;
        public IClientProxy Users(IReadOnlyList<string> userIds) => this;

        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}

using Track.Data;
using Track.Enums;
using Track.Services;
using Track.Services.Ingest;
using Track.Website.Hubs;
using Track.Website.Queries;
using Track.Website.Services;
using Track.Website.Services.Backups;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace Track.Website.Api.v0.Controllers;

/// <summary>
/// Receives pushes from agents (one per node) and merges them into the central state. The caller is a service,
/// so it proves itself with its agent token, which must match the fingerprint an administrator added for the
/// node it reports as. Anything else gets a 401 and leaves no trace.
/// </summary>
[ApiController]
[Route("/api/v0/ingest")]
public class IngestController(
    CurrentStateHolder currentStateHolder,
    ContainerInventoryHolder inventoryHolder,
    VolumeInventoryHolder volumeInventoryHolder,
    SwarmInventoryHolder swarmInventoryHolder,
    IdentityEnvVarStore identityEnvVarStore,
    AgentEnrollmentRegistry enrollment,
    TrackContext metricsContext,
    SnapshotBuilder snapshotBuilder,
    IHubContext<TrackHub> hubContext) : ControllerBase
{
    protected CurrentStateHolder CurrentStateHolder { get; } = currentStateHolder;
    protected ContainerInventoryHolder InventoryHolder { get; } = inventoryHolder;
    protected VolumeInventoryHolder VolumeInventoryHolder { get; } = volumeInventoryHolder;
    protected SwarmInventoryHolder SwarmInventoryHolder { get; } = swarmInventoryHolder;
    protected IdentityEnvVarStore IdentityEnvVarStore { get; } = identityEnvVarStore;
    protected AgentEnrollmentRegistry Enrollment { get; } = enrollment;
    protected TrackContext TrackContext { get; } = metricsContext;
    protected SnapshotBuilder SnapshotBuilder { get; } = snapshotBuilder;
    protected IHubContext<TrackHub> HubContext { get; } = hubContext;

    [HttpPost("stats")]
    public async Task<IActionResult> PostStats([FromBody] StatsReport report, CancellationToken cancellationToken)
    {
        if (!IsFromEnrolledAgent(report.NodeName))
            return Unauthorized();

        // A token speaks for its own node only, whatever the samples claim.
        foreach (var sample in report.Samples)
        {
            sample.Id = 0;
            sample.NodeName = report.NodeName;
        }

        CurrentStateHolder.SetNodeSamples(
            report.NodeName,
            new NodeCollection(
                report.Capacity with { NodeName = report.NodeName }, report.Samples, report.Inventory, report.Mounts, report.Role),
            report.Timestamp,
            report.AgentVersion);
        InventoryHolder.SetNodeInventory(report.NodeName, report.Inventory);
        VolumeInventoryHolder.SetMounts(report.NodeName, report.Mounts ?? []);

        TrackContext.ContainerSamples.AddRange(report.Samples);
        await TrackContext.SaveChangesAsync(cancellationToken);

        await BroadcastAsync(cancellationToken);

        var jobIds = await BackupScheduler.JobIdsForNodeAsync(TrackContext, report.NodeName, cancellationToken);

        // Hand the agent the authoritative identity env-var list so grouping is driven from the central UI.
        return Ok(new IngestResponse([.. IdentityEnvVarStore.Current], AppVersion.Build, jobIds));
    }

    [HttpPost("disk")]
    public async Task<IActionResult> PostDisk([FromBody] DiskReport report, CancellationToken cancellationToken)
    {
        if (!IsFromEnrolledAgent(report.NodeName))
            return Unauthorized();

        foreach (var sample in report.Samples)
        {
            sample.Id = 0;
            sample.NodeName = report.NodeName;
        }

        CurrentStateHolder.SetNodeDisk(report.NodeName, report.Samples);
        VolumeInventoryHolder.SetVolumes(report.NodeName, report.Samples
            .Where(s => s.Kind == DiskUsageKind.Volume)
            .Select(s => new NodeVolume(s.Name, s.StackName, s.SizeBytes))
            .ToList());

        TrackContext.DiskSamples.AddRange(report.Samples);
        await TrackContext.SaveChangesAsync(cancellationToken);

        await BroadcastAsync(cancellationToken);
        return Ok();
    }

    [HttpPost("swarm")]
    public IActionResult PostSwarm([FromBody] SwarmReport report)
    {
        if (!IsFromEnrolledAgent(report.NodeName))
            return Unauthorized();

        SwarmInventoryHolder.Set(report);
        return Ok();
    }

    private bool IsFromEnrolledAgent(string nodeName) =>
        Enrollment.Accepts(nodeName, AgentTokenStore.FromRequest(Request));

    private async Task BroadcastAsync(CancellationToken cancellationToken)
    {
        var snapshot = await SnapshotBuilder.BuildAsync(cancellationToken);
        await HubContext.Clients.All.SendAsync(TrackHub.SnapshotEvent, snapshot, cancellationToken);
    }
}

using Track.Data.Models;
using Track.Services;
using Track.Website.Hubs;
using Track.Website.Api.v0.Models.Agents;
using Track.Website.Queries;
using Track.Website.Services;
using Track.Website.Services.Backups;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace Track.Website.Api.v0.Controllers;

/// <summary>
/// The agents the central accepts pushes from. An administrator adds each one by node name and token
/// fingerprint; removing one stops its pushes at once.
/// </summary>
[ApiController]
[Authorize(Roles = Role.Administrator)]
[Route("/api/v0/agents")]
public class AgentsController(
    CurrentStateHolder currentStateHolder,
    ContainerInventoryHolder inventoryHolder,
    VolumeInventoryHolder volumeInventoryHolder,
    AgentEnrollmentRegistry enrollment,
    SnapshotBuilder snapshotBuilder,
    IHubContext<TrackHub> hubContext
) : ControllerBase
{
    protected CurrentStateHolder CurrentStateHolder { get; } = currentStateHolder;
    protected ContainerInventoryHolder InventoryHolder { get; } = inventoryHolder;
    protected VolumeInventoryHolder VolumeInventoryHolder { get; } = volumeInventoryHolder;
    protected AgentEnrollmentRegistry Enrollment { get; } = enrollment;
    protected SnapshotBuilder SnapshotBuilder { get; } = snapshotBuilder;
    protected IHubContext<TrackHub> HubContext { get; } = hubContext;

    [HttpPost]
    public async Task<IActionResult> Add([FromBody] AddAgentModel model, CancellationToken cancellationToken)
    {
        var name = model.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200)
            return BadRequest("Enter the agent's node name.");
        if (AgentFingerprint.Normalize(model.Fingerprint) is not { } fingerprint)
            return BadRequest($"A fingerprint is {AgentFingerprint.Length} hex characters.");

        switch (await Enrollment.AddAsync(name, fingerprint, User.Identity?.Name, cancellationToken))
        {
            case AgentAddResult.NameTaken:
                return Conflict($"{name} is already added. Remove it first to change its fingerprint.");
            case AgentAddResult.FingerprintTaken:
                return Conflict("Another agent already has that fingerprint.");
        }

        await BroadcastAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("{name}")]
    public async Task<IActionResult> Delete([FromRoute] string name, CancellationToken cancellationToken)
    {
        await Enrollment.RemoveAsync(name, cancellationToken);
        CurrentStateHolder.RemoveNode(name);
        InventoryHolder.RemoveNodes([name]);
        VolumeInventoryHolder.RemoveNode(name);

        await BroadcastAsync(cancellationToken);
        return NoContent();
    }

    private async Task BroadcastAsync(CancellationToken cancellationToken)
    {
        // Rebroadcast so every client's agent list updates immediately.
        var snapshot = await SnapshotBuilder.BuildAsync(cancellationToken);
        await HubContext.Clients.All.SendAsync(TrackHub.SnapshotEvent, snapshot, cancellationToken);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Track.Data.Models;

/// <summary>An agent an administrator added: the only source the central accepts pushes from.</summary>
public class AgentEnrollment : IEntityTypeConfiguration<AgentEnrollment>
{
    public int Id { get; set; }
    public required string NodeName { get; set; }

    /// <summary>SHA-256 of the agent's token, hex. The token itself never reaches the database.</summary>
    public required string TokenHash { get; set; }

    public DateTime AddedAt { get; set; }
    public string? AddedBy { get; set; }

    public void Configure(EntityTypeBuilder<AgentEnrollment> builder)
    {
        builder.Property(e => e.NodeName).HasMaxLength(200);
        builder.HasIndex(e => e.NodeName).IsUnique();
        builder.Property(e => e.TokenHash).HasMaxLength(64);
        builder.Property(e => e.AddedBy).HasMaxLength(256);
    }
}

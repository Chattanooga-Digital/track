using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Track.Data.Migrations
{
    /// <inheritdoc />
    public partial class AgentEnrollmentByFingerprint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Status 1 was Approved. Pending and revoked rows were created by agents, so they don't carry over.
            migrationBuilder.Sql("DELETE FROM AgentEnrollments WHERE Status <> 1;");
            migrationBuilder.Sql("UPDATE AgentEnrollments SET FirstSeenAt = ApprovedAt WHERE ApprovedAt IS NOT NULL;");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "AgentEnrollments");

            migrationBuilder.DropColumn(
                name: "PendingTokenHash",
                table: "AgentEnrollments");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "AgentEnrollments");

            migrationBuilder.RenameColumn(
                name: "FirstSeenAt",
                table: "AgentEnrollments",
                newName: "AddedAt");

            migrationBuilder.RenameColumn(
                name: "ApprovedBy",
                table: "AgentEnrollments",
                newName: "AddedBy");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "AddedBy",
                table: "AgentEnrollments",
                newName: "ApprovedBy");

            migrationBuilder.RenameColumn(
                name: "AddedAt",
                table: "AgentEnrollments",
                newName: "FirstSeenAt");

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "AgentEnrollments",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PendingTokenHash",
                table: "AgentEnrollments",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "AgentEnrollments",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.Sql("UPDATE AgentEnrollments SET ApprovedAt = FirstSeenAt;");
        }
    }
}

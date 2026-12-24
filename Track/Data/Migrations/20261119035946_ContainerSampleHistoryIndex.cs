using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Track.Data.Migrations
{
    /// <inheritdoc />
    public partial class ContainerSampleHistoryIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ContainerSamples_StackName_Timestamp",
                table: "ContainerSamples");

            migrationBuilder.CreateIndex(
                name: "IX_ContainerSamples_History",
                table: "ContainerSamples",
                columns: new[] { "StackName", "Timestamp", "CpuPercent", "MemoryUsedBytes", "MemoryLimitBytes" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ContainerSamples_History",
                table: "ContainerSamples");

            migrationBuilder.CreateIndex(
                name: "IX_ContainerSamples_StackName_Timestamp",
                table: "ContainerSamples",
                columns: new[] { "StackName", "Timestamp" });
        }
    }
}

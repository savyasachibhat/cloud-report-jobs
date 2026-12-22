using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReportJobs.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExportBlobName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExportBlobName",
                table: "ReportRequests",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExportBlobName",
                table: "ReportRequests");
        }
    }
}

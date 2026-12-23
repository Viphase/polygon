using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polygon.Data.Migrations.Main
{
    /// <inheritdoc />
    public partial class ActivityJournal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "detail",
                table: "content_events",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "project_id",
                table: "content_events",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_content_events_created_at_id",
                table: "content_events",
                columns: new[] { "created_at", "id" },
                descending: new[] { true, false });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_content_events_created_at_id",
                table: "content_events");

            migrationBuilder.DropColumn(
                name: "detail",
                table: "content_events");

            migrationBuilder.DropColumn(
                name: "project_id",
                table: "content_events");
        }
    }
}

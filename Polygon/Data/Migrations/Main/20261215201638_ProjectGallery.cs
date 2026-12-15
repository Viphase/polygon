using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polygon.Data.Migrations.Main
{
    /// <inheritdoc />
    public partial class ProjectGallery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "cover",
                table: "projects",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "website",
                table: "projects",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "project_interests",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supported = table.Column<bool>(type: "boolean", nullable: false),
                    following = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_interests", x => new { x.project_id, x.profile_id });
                    table.ForeignKey(
                        name: "fk_project_interests_profiles_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_project_interests_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_updates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    stage = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_updates", x => x.id);
                    table.ForeignKey(
                        name: "fk_project_updates_profiles_author_id",
                        column: x => x.author_id,
                        principalTable: "profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_project_updates_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_project_interests_profile_id",
                table: "project_interests",
                column: "profile_id");

            migrationBuilder.CreateIndex(
                name: "ix_project_updates_author_id",
                table: "project_updates",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "ix_project_updates_project_id_created_at",
                table: "project_updates",
                columns: new[] { "project_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_interests");

            migrationBuilder.DropTable(
                name: "project_updates");

            migrationBuilder.DropColumn(
                name: "cover",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "website",
                table: "projects");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polygon.Data.Migrations.Main
{
    /// <inheritdoc />
    public partial class ProjectCollaboration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "help_id",
                table: "projects",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "help_url",
                table: "projects",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "trailer_url",
                table: "projects",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "feedback_id",
                table: "project_updates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "headline",
                table: "project_updates",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "link",
                table: "project_updates",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "help_id",
                table: "feedback",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "help_topic",
                table: "feedback",
                type: "text",
                nullable: true);

            migrationBuilder.Sql("UPDATE projects SET help_id = id WHERE NULLIF(btrim(help_needed), '') IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_project_updates_feedback_id",
                table: "project_updates",
                column: "feedback_id");

            migrationBuilder.AddForeignKey(
                name: "fk_project_updates_feedbacks_feedback_id",
                table: "project_updates",
                column: "feedback_id",
                principalTable: "feedback",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_project_updates_feedbacks_feedback_id",
                table: "project_updates");

            migrationBuilder.DropIndex(
                name: "ix_project_updates_feedback_id",
                table: "project_updates");

            migrationBuilder.DropColumn(
                name: "help_id",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "help_url",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "trailer_url",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "feedback_id",
                table: "project_updates");

            migrationBuilder.DropColumn(
                name: "headline",
                table: "project_updates");

            migrationBuilder.DropColumn(
                name: "link",
                table: "project_updates");

            migrationBuilder.DropColumn(
                name: "help_id",
                table: "feedback");

            migrationBuilder.DropColumn(
                name: "help_topic",
                table: "feedback");
        }
    }
}

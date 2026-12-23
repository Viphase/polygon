using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polygon.Data.Migrations.Main
{
    /// <inheritdoc />
    public partial class TeamRecovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "team_recoveries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    members = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    invitations = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    projects = table.Column<Guid[]>(type: "uuid[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_team_recoveries", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "team_recoveries");
        }
    }
}

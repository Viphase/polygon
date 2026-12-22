using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polygon.Data.Migrations.Main
{
    /// <inheritdoc />
    public partial class RewardLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "supported_at",
                table: "project_interests",
                type: "timestamp with time zone",
                nullable: true);

            // Existing votes start their waiting period at migration, without assuming an earlier date.
            migrationBuilder.Sql("UPDATE project_interests SET supported_at = CURRENT_TIMESTAMP WHERE supported");

            migrationBuilder.AddColumn<long>(
                name: "experience",
                table: "profiles",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTime>(
                name: "registered_at",
                table: "profiles",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "CURRENT_TIMESTAMP");

            migrationBuilder.AddColumn<bool>(
                name: "spending_frozen",
                table: "profiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "vertices",
                table: "profiles",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "reward_claims",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    recipient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    confirmed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    reviewed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reviewer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reward_claims", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "reward_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reverses_id = table.Column<Guid>(type: "uuid", nullable: true),
                    profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "text", nullable: false),
                    experience = table.Column<long>(type: "bigint", nullable: false),
                    vertices = table.Column<long>(type: "bigint", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reward_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_reward_entries_reward_claims_claim_id",
                        column: x => x.claim_id,
                        principalTable: "reward_claims",
                        principalColumn: "id");
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_reward_balance",
                table: "profiles",
                sql: "experience >= 0 AND vertices >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_reward_claims_kind_source_id",
                table: "reward_claims",
                columns: new[] { "kind", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reward_claims_recipient_id_kind_reviewed_at",
                table: "reward_claims",
                columns: new[] { "recipient_id", "kind", "reviewed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_reward_claims_source_id",
                table: "reward_claims",
                column: "source_id",
                unique: true,
                filter: "kind IN ('Feedback','Bug','Testing')");

            migrationBuilder.CreateIndex(
                name: "ix_reward_claims_status_created_at",
                table: "reward_claims",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_reward_entries_claim_id_profile_id",
                table: "reward_entries",
                columns: new[] { "claim_id", "profile_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reward_entries_profile_id_created_at",
                table: "reward_entries",
                columns: new[] { "profile_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_reward_entries_reverses_id",
                table: "reward_entries",
                column: "reverses_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reward_entries");

            migrationBuilder.DropTable(
                name: "reward_claims");

            migrationBuilder.DropCheckConstraint(
                name: "ck_reward_balance",
                table: "profiles");

            migrationBuilder.DropColumn(
                name: "supported_at",
                table: "project_interests");

            migrationBuilder.DropColumn(
                name: "experience",
                table: "profiles");

            migrationBuilder.DropColumn(
                name: "registered_at",
                table: "profiles");

            migrationBuilder.DropColumn(
                name: "spending_frozen",
                table: "profiles");

            migrationBuilder.DropColumn(
                name: "vertices",
                table: "profiles");
        }
    }
}

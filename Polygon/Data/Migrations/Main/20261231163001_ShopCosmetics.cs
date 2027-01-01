using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polygon.Data.Migrations.Main
{
    /// <inheritdoc />
    public partial class ShopCosmetics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "item_code",
                table: "reward_entries",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "card_skin",
                table: "projects",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "task_skin",
                table: "projects",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "avatar_frame",
                table: "profiles",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_reward_entries_profile_id_item_code",
                table: "reward_entries",
                columns: new[] { "profile_id", "item_code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_reward_entries_profile_id_item_code",
                table: "reward_entries");

            migrationBuilder.DropColumn(
                name: "item_code",
                table: "reward_entries");

            migrationBuilder.DropColumn(
                name: "card_skin",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "task_skin",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "avatar_frame",
                table: "profiles");
        }
    }
}

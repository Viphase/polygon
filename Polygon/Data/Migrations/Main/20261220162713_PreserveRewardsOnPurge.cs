using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polygon.Data.Migrations.Main
{
    /// <inheritdoc />
    public partial class PreserveRewardsOnPurge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_point_events_type",
                table: "point_events");

            migrationBuilder.AddCheckConstraint(
                name: "ck_point_events_type",
                table: "point_events",
                sql: "(event_type = 'TaskReward' AND delta > 0 AND task_id IS NOT NULL AND item_id IS NULL) OR (event_type = 'ArchivedTaskReward' AND delta > 0 AND task_id IS NULL AND item_id IS NULL) OR (event_type = 'CosmeticPurchase' AND delta < 0 AND task_id IS NULL AND item_id IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_point_events_type",
                table: "point_events");

            migrationBuilder.AddCheckConstraint(
                name: "ck_point_events_type",
                table: "point_events",
                sql: "(event_type = 'TaskReward' AND delta > 0 AND task_id IS NOT NULL AND item_id IS NULL) OR (event_type = 'CosmeticPurchase' AND delta < 0 AND task_id IS NULL AND item_id IS NOT NULL)");
        }
    }
}

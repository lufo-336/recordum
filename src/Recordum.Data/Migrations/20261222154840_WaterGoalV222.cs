using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1861 // Prefer static readonly fields over constant array arguments

namespace Recordum.Data.Migrations
{
    /// <inheritdoc />
    public partial class WaterGoalV222 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "app_settings",
                keyColumn: "key",
                keyValue: "schema_version",
                columns: new[] { "updated_at", "value" },
                values: new object[] { new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Utc), "2.22" });

            migrationBuilder.UpdateData(
                table: "habit_templates",
                keyColumn: "id",
                keyValue: new Guid("00000003-0000-0000-0000-000000000004"),
                columns: new[] { "payload_json", "updated_at", "updated_at_ms" },
                values: new object[] { "{\"node\":{\"name\":\"Water intake\",\"node_type\":\"Habit\",\"habit_type\":\"Counter\",\"color\":\"#5bc8f5\"},\"config\":{\"schedule_type\":\"Daily\",\"streak_mode\":\"Daily\",\"streak_recovery\":\"GraceDay\"},\"metrics\":[{\"name\":\"Amount\",\"type\":\"Decimal\",\"unit\":\"l\"}],\"segments\":[],\"goal\":{\"target\":2,\"unit\":\"l\",\"period_type\":\"Rolling\",\"rolling_days\":1}}", new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Utc), 1797897600000L });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "app_settings",
                keyColumn: "key",
                keyValue: "schema_version",
                columns: new[] { "updated_at", "value" },
                values: new object[] { new DateTime(2026, 11, 22, 0, 0, 0, 0, DateTimeKind.Utc), "2.21" });

            migrationBuilder.UpdateData(
                table: "habit_templates",
                keyColumn: "id",
                keyValue: new Guid("00000003-0000-0000-0000-000000000004"),
                columns: new[] { "payload_json", "updated_at", "updated_at_ms" },
                values: new object[] { "{\"node\":{\"name\":\"Water intake\",\"node_type\":\"Habit\",\"habit_type\":\"Counter\",\"color\":\"#5bc8f5\"},\"config\":{\"schedule_type\":\"Daily\",\"streak_mode\":\"Daily\",\"streak_recovery\":\"GraceDay\"},\"metrics\":[{\"name\":\"Amount\",\"type\":\"Decimal\",\"unit\":\"l\"}],\"segments\":[],\"goal\":{\"target\":2,\"unit\":\"l\",\"period_type\":\"Open\"}}", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L });
        }
    }
}

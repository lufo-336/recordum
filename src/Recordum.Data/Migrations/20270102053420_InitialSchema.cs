using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1825, CA1861

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Recordum.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "app_settings",
                columns: table => new
                {
                    key = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    value = table.Column<string>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_settings", x => x.key);
                });

            migrationBuilder.CreateTable(
                name: "backup_log",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    kind = table.Column<string>(type: "TEXT", nullable: false),
                    path = table.Column<string>(type: "TEXT", nullable: false),
                    size_bytes = table.Column<long>(type: "INTEGER", nullable: false),
                    schema_version = table.Column<string>(type: "TEXT", nullable: false),
                    app_version = table.Column<string>(type: "TEXT", nullable: false),
                    notes = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_backup_log", x => x.id);
                    table.CheckConstraint("ck_backup_log_kind", "kind IN ('Manual','Auto','PreRestore')");
                });

            migrationBuilder.CreateTable(
                name: "blocks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    repeat_kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    repeat_count = table.Column<int>(type: "INTEGER", nullable: true),
                    origin_block_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    removed_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_blocks", x => x.id);
                    table.CheckConstraint("ck_block_repeat", "(repeat_kind = 'Usual' AND repeat_count IS NOT NULL AND repeat_count >= 1) OR (repeat_kind IN ('Once','Free') AND repeat_count IS NULL)");
                    table.ForeignKey(
                        name: "fk_blocks_blocks_origin_block_id",
                        column: x => x.origin_block_id,
                        principalTable: "blocks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "charts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    chart_type = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    config_json = table.Column<string>(type: "TEXT", nullable: false),
                    created_by_plugin_id = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_charts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "export_templates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    layout_json = table.Column<string>(type: "TEXT", nullable: false),
                    is_official = table.Column<bool>(type: "INTEGER", nullable: false),
                    created_by_plugin_id = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_export_templates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "habit_nodes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    parent_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    node_type = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    habit_type = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                    name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    color = table.Column<string>(type: "TEXT", maxLength: 7, nullable: false),
                    icon = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    sort_order = table.Column<int>(type: "INTEGER", nullable: false),
                    is_archived = table.Column<bool>(type: "INTEGER", nullable: false),
                    pin_scope = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false, defaultValue: "None"),
                    priority = table.Column<int>(type: "INTEGER", nullable: false),
                    is_locked = table.Column<bool>(type: "INTEGER", nullable: false),
                    ai_data_sharing = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    reset_time = table.Column<TimeOnly>(type: "TEXT", nullable: true),
                    created_by_plugin_id = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ui_prefs_json = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_habit_nodes", x => x.id);
                    table.CheckConstraint("ck_habit_node_ai_data_sharing", "ai_data_sharing IN ('None','LocalOnly','ApiAllowed')");
                    table.CheckConstraint("ck_habit_node_group_has_no_habit_type", "(node_type = 'Habit' AND habit_type IS NOT NULL) OR (node_type = 'Group' AND habit_type IS NULL)");
                    table.CheckConstraint("ck_habit_node_habit_type", "habit_type IS NULL OR habit_type IN ('Action','Counter','Resistance','Journal','State')");
                    table.CheckConstraint("ck_habit_node_node_type", "node_type IN ('Habit','Group')");
                    table.CheckConstraint("ck_habit_node_pin_scope", "pin_scope IN ('None','Local','Global')");
                    table.ForeignKey(
                        name: "fk_habit_nodes_habit_nodes_parent_id",
                        column: x => x.parent_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "habit_templates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    category = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    payload_json = table.Column<string>(type: "TEXT", nullable: false),
                    is_official = table.Column<bool>(type: "INTEGER", nullable: false),
                    created_by_plugin_id = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_habit_templates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "scale_templates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    code = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    min_value = table.Column<int>(type: "INTEGER", nullable: false),
                    max_value = table.Column<int>(type: "INTEGER", nullable: false),
                    precision = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false, defaultValue: "Integer"),
                    is_official = table.Column<bool>(type: "INTEGER", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scale_templates", x => x.id);
                    table.CheckConstraint("ck_scale_templates_precision", "precision IN ('Integer','Decimal')");
                });

            migrationBuilder.CreateTable(
                name: "sync_base",
                columns: table => new
                {
                    peer_device_id = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    entity = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    entity_id = table.Column<string>(type: "TEXT", nullable: false),
                    row_json = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sync_base", x => new { x.peer_device_id, x.entity, x.entity_id });
                });

            migrationBuilder.CreateTable(
                name: "sync_field_ms",
                columns: table => new
                {
                    entity = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    entity_id = table.Column<string>(type: "TEXT", nullable: false),
                    field = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sync_field_ms", x => new { x.entity, x.entity_id, x.field });
                });

            migrationBuilder.CreateTable(
                name: "sync_meta",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    device_id = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    device_name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    last_sync_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sync_meta", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sync_tombstone",
                columns: table => new
                {
                    entity = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    entity_id = table.Column<string>(type: "TEXT", nullable: false),
                    deleted_at_ms = table.Column<long>(type: "INTEGER", nullable: false),
                    device_id = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    alias_of = table.Column<string>(type: "TEXT", nullable: true),
                    owner_id = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sync_tombstone", x => new { x.entity, x.entity_id });
                });

            migrationBuilder.CreateTable(
                name: "tags",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, collation: "NOCASE"),
                    color = table.Column<string>(type: "TEXT", maxLength: 7, nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tags", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "units_of_measure",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    code = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    symbol = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                    nature = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                    is_official = table.Column<bool>(type: "INTEGER", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_units_of_measure", x => x.id);
                    table.CheckConstraint("ck_unit_nature", "nature IN ('Adds','Reads')");
                });

            migrationBuilder.CreateTable(
                name: "export_jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    export_template_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    format = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    file_path = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    filter_json = table.Column<string>(type: "TEXT", nullable: true),
                    generated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_export_jobs", x => x.id);
                    table.ForeignKey(
                        name: "fk_export_jobs_export_templates_export_template_id",
                        column: x => x.export_template_id,
                        principalTable: "export_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "abstinence_period",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    started_at_ms = table.Column<long>(type: "INTEGER", nullable: false),
                    ended_at_ms = table.Column<long>(type: "INTEGER", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_abstinence_period", x => x.id);
                    table.ForeignKey(
                        name: "fk_abstinence_period_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ai_insights",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    insight_type = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    body_md = table.Column<string>(type: "TEXT", nullable: false),
                    payload_json = table.Column<string>(type: "TEXT", nullable: true),
                    generated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    valid_until = table.Column<DateTime>(type: "TEXT", nullable: false),
                    user_rating = table.Column<int>(type: "INTEGER", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ai_insights", x => x.id);
                    table.CheckConstraint("ck_ai_insight_user_rating", "user_rating IS NULL OR (user_rating BETWEEN 1 AND 5)");
                    table.ForeignKey(
                        name: "fk_ai_insights_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "completions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    completed_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    completed_at_ms = table.Column<long>(type: "INTEGER", nullable: false),
                    label = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    is_retroactive = table.Column<bool>(type: "INTEGER", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_completions", x => x.id);
                    table.ForeignKey(
                        name: "fk_completions_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "habit_blocks",
                columns: table => new
                {
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    block_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    sort_order = table.Column<int>(type: "INTEGER", nullable: false),
                    removed_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_habit_blocks", x => new { x.habit_node_id, x.block_id });
                    table.ForeignKey(
                        name: "fk_habit_blocks_blocks_block_id",
                        column: x => x.block_id,
                        principalTable: "blocks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_habit_blocks_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "habit_config_histories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    valid_from = table.Column<DateTime>(type: "TEXT", nullable: false),
                    valid_until = table.Column<DateTime>(type: "TEXT", nullable: true),
                    schedule_type = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    schedule_days_json = table.Column<string>(type: "TEXT", nullable: true),
                    schedule_weekly_target = table.Column<int>(type: "INTEGER", nullable: true),
                    schedule_every_x_days = table.Column<int>(type: "INTEGER", nullable: true),
                    schedule_monthly_days_json = table.Column<string>(type: "TEXT", nullable: true),
                    streak_mode = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    streak_recovery = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    streak_tolerance_minutes = table.Column<int>(type: "INTEGER", nullable: true),
                    repeatable = table.Column<bool>(type: "INTEGER", nullable: false),
                    series_labels_json = table.Column<string>(type: "TEXT", nullable: true),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_habit_config_histories", x => x.id);
                    table.ForeignKey(
                        name: "fk_habit_config_histories_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "habit_configs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    schedule_type = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    schedule_days_json = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    schedule_weekly_target = table.Column<int>(type: "INTEGER", nullable: true),
                    schedule_every_x_days = table.Column<int>(type: "INTEGER", nullable: true),
                    schedule_monthly_days_json = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    streak_mode = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    streak_recovery = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    streak_tolerance_minutes = table.Column<int>(type: "INTEGER", nullable: true),
                    note_marker_color = table.Column<string>(type: "TEXT", maxLength: 7, nullable: true),
                    quick_complete = table.Column<bool>(type: "INTEGER", nullable: false),
                    ai_data_sharing = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    streak_broken_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    repeatable = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    series_labels_json = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_habit_configs", x => x.id);
                    table.CheckConstraint("ck_habit_config_repeatable", "repeatable IN (0,1)");
                    table.ForeignKey(
                        name: "fk_habit_configs_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notifications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    notify_type = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    notify_time = table.Column<TimeOnly>(type: "TEXT", nullable: true),
                    is_enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notifications", x => x.id);
                    table.ForeignKey(
                        name: "fk_notifications_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "record_drafts",
                columns: table => new
                {
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    payload_json = table.Column<string>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_record_drafts", x => x.habit_node_id);
                    table.ForeignKey(
                        name: "fk_record_drafts_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "streak_pauses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    pause_from = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    pause_to = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    reason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_streak_pauses", x => x.id);
                    table.CheckConstraint("ck_streak_pause_to_gte_from", "pause_to >= pause_from");
                    table.ForeignKey(
                        name: "fk_streak_pauses_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "habit_node_tags",
                columns: table => new
                {
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    tag_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_habit_node_tags", x => new { x.habit_node_id, x.tag_id });
                    table.ForeignKey(
                        name: "fk_habit_node_tags_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_habit_node_tags_tags_tag_id",
                        column: x => x.tag_id,
                        principalTable: "tags",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "scale_anchors",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    scale_template_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    value = table.Column<int>(type: "INTEGER", nullable: false),
                    label = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    tag_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scale_anchors", x => x.id);
                    table.ForeignKey(
                        name: "fk_scale_anchors_scale_templates_scale_template_id",
                        column: x => x.scale_template_id,
                        principalTable: "scale_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_scale_anchors_tags_tag_id",
                        column: x => x.tag_id,
                        principalTable: "tags",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "elements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    block_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    unit_of_measure_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    scale_template_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    look = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                    is_counted = table.Column<bool>(type: "INTEGER", nullable: false),
                    step = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: true),
                    has_decimals = table.Column<bool>(type: "INTEGER", nullable: false),
                    sort_order = table.Column<int>(type: "INTEGER", nullable: false),
                    origin_element_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    removed_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_elements", x => x.id);
                    table.CheckConstraint("ck_element_kind", "kind IN ('Time','Quantity','Rating','Text','Elapsed')");
                    table.CheckConstraint("ck_element_kind_fields", "(kind = 'Rating') = (scale_template_id IS NOT NULL) AND (kind = 'Rating' OR look IS NULL) AND (look IS NULL OR look IN ('Steps','Slider','List')) AND (kind IN ('Time','Quantity') OR unit_of_measure_id IS NULL) AND (kind = 'Quantity' OR (is_counted = 0 AND step IS NULL AND has_decimals = 0)) AND (kind <> 'Elapsed' OR block_id IS NULL)");
                    table.CheckConstraint("ck_element_owner", "(habit_node_id IS NULL) <> (block_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_elements_blocks_block_id",
                        column: x => x.block_id,
                        principalTable: "blocks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_elements_elements_origin_element_id",
                        column: x => x.origin_element_id,
                        principalTable: "elements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_elements_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_elements_scale_templates_scale_template_id",
                        column: x => x.scale_template_id,
                        principalTable: "scale_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_elements_units_of_measure_unit_of_measure_id",
                        column: x => x.unit_of_measure_id,
                        principalTable: "units_of_measure",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "completion_rounds",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    completion_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    block_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    round_index = table.Column<int>(type: "INTEGER", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_completion_rounds", x => x.id);
                    table.ForeignKey(
                        name: "fk_completion_rounds_blocks_block_id",
                        column: x => x.block_id,
                        principalTable: "blocks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_completion_rounds_completions_completion_id",
                        column: x => x.completion_id,
                        principalTable: "completions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "active_timer",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    element_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    round_index = table.Column<int>(type: "INTEGER", nullable: false),
                    started_at_ms = table.Column<long>(type: "INTEGER", nullable: false),
                    paused_at_ms = table.Column<long>(type: "INTEGER", nullable: true),
                    accumulated_paused_ms = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 0L),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_active_timer", x => x.id);
                    table.ForeignKey(
                        name: "fk_active_timer_elements_element_id",
                        column: x => x.element_id,
                        principalTable: "elements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_active_timer_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "chart_series",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    chart_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    element_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    block_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    label = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    color = table.Column<string>(type: "TEXT", maxLength: 7, nullable: true),
                    sort_order = table.Column<int>(type: "INTEGER", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chart_series", x => x.id);
                    table.CheckConstraint("ck_chart_series_everywhere", "habit_node_id IS NOT NULL OR element_id IS NOT NULL OR block_id IS NOT NULL");
                    table.CheckConstraint("ck_chart_series_target", "element_id IS NULL OR block_id IS NULL");
                    table.ForeignKey(
                        name: "fk_chart_series_blocks_block_id",
                        column: x => x.block_id,
                        principalTable: "blocks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chart_series_charts_chart_id",
                        column: x => x.chart_id,
                        principalTable: "charts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_chart_series_elements_element_id",
                        column: x => x.element_id,
                        principalTable: "elements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chart_series_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "goals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    element_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    block_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    target_value = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    period_type = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    period_start = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    period_end = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    rolling_days = table.Column<int>(type: "INTEGER", nullable: true),
                    counted_habits_json = table.Column<string>(type: "TEXT", nullable: true),
                    required_count = table.Column<int>(type: "INTEGER", nullable: true),
                    is_closed = table.Column<bool>(type: "INTEGER", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    closed_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goals", x => x.id);
                    table.CheckConstraint("ck_goal_period_consistency", "(period_type = 'Fixed' AND period_start IS NOT NULL AND period_end IS NOT NULL) OR (period_type = 'Rolling' AND rolling_days IS NOT NULL) OR (period_type = 'Open')");
                    table.CheckConstraint("ck_goal_period_type", "period_type IN ('Fixed','Rolling','Open')");
                    table.CheckConstraint("ck_goal_target", "element_id IS NULL OR block_id IS NULL");
                    table.ForeignKey(
                        name: "fk_goals_blocks_block_id",
                        column: x => x.block_id,
                        principalTable: "blocks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goals_elements_element_id",
                        column: x => x.element_id,
                        principalTable: "elements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goals_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "completion_values",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    completion_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    element_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    completion_round_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    value_decimal = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: true),
                    value_seconds = table.Column<int>(type: "INTEGER", nullable: true),
                    started_at_ms = table.Column<long>(type: "INTEGER", nullable: true),
                    ended_at_ms = table.Column<long>(type: "INTEGER", nullable: true),
                    paused_seconds = table.Column<int>(type: "INTEGER", nullable: true),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_completion_values", x => x.id);
                    table.CheckConstraint("ck_completion_value_one", "(value_decimal IS NOT NULL) + (value_seconds IS NOT NULL) = 1");
                    table.ForeignKey(
                        name: "fk_completion_values_completion_rounds_completion_round_id",
                        column: x => x.completion_round_id,
                        principalTable: "completion_rounds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_completion_values_completions_completion_id",
                        column: x => x.completion_id,
                        principalTable: "completions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_completion_values_elements_element_id",
                        column: x => x.element_id,
                        principalTable: "elements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    habit_node_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    completion_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    completion_round_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    element_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    body_md = table.Column<string>(type: "TEXT", nullable: false),
                    last_edited_device_name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    is_sensitive = table.Column<bool>(type: "INTEGER", nullable: false),
                    target_date = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notes", x => x.id);
                    table.ForeignKey(
                        name: "fk_notes_completion_rounds_completion_round_id",
                        column: x => x.completion_round_id,
                        principalTable: "completion_rounds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_notes_completions_completion_id",
                        column: x => x.completion_id,
                        principalTable: "completions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_notes_elements_element_id",
                        column: x => x.element_id,
                        principalTable: "elements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_notes_habit_nodes_habit_node_id",
                        column: x => x.habit_node_id,
                        principalTable: "habit_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attachment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    note_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    filename = table.Column<string>(type: "TEXT", nullable: false),
                    mime_type = table.Column<string>(type: "TEXT", nullable: false),
                    file_size_bytes = table.Column<long>(type: "INTEGER", nullable: false),
                    content = table.Column<byte[]>(type: "BLOB", nullable: true),
                    thumbnail = table.Column<byte[]>(type: "BLOB", nullable: true),
                    is_missing = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    origin_device_name = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attachment", x => x.id);
                    table.CheckConstraint("ck_attachment_size", "file_size_bytes >= 0");
                    table.ForeignKey(
                        name: "fk_attachment_note_id",
                        column: x => x.note_id,
                        principalTable: "notes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "note_histories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    note_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    body_md = table.Column<string>(type: "TEXT", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_note_histories", x => x.id);
                    table.ForeignKey(
                        name: "fk_note_histories_notes_note_id",
                        column: x => x.note_id,
                        principalTable: "notes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "note_tag",
                columns: table => new
                {
                    note_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    tag_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    source = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    updated_at_ms = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_note_tag", x => new { x.note_id, x.tag_id, x.source });
                    table.CheckConstraint("ck_note_tag_source", "source IN ('Inline','Property')");
                    table.ForeignKey(
                        name: "fk_note_tag_note_id",
                        column: x => x.note_id,
                        principalTable: "notes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_note_tag_tag_id",
                        column: x => x.tag_id,
                        principalTable: "tags",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "app_settings",
                columns: new[] { "key", "updated_at", "updated_at_ms", "value" },
                values: new object[,]
                {
                    { "ai_default_sharing", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "none" },
                    { "ai_mode", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "disabled" },
                    { "app_lock_enabled", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "false" },
                    { "app_lock_type", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "pin" },
                    { "backup.auto.enabled", new DateTime(2026, 5, 28, 0, 0, 0, 0, DateTimeKind.Utc), 1779926400000L, "true" },
                    { "backup.auto.frequency_days", new DateTime(2026, 5, 28, 0, 0, 0, 0, DateTimeKind.Utc), 1779926400000L, "7" },
                    { "backup.auto.last_run_utc", new DateTime(2026, 5, 28, 0, 0, 0, 0, DateTimeKind.Utc), 1779926400000L, "" },
                    { "backup.auto.path", new DateTime(2026, 5, 28, 0, 0, 0, 0, DateTimeKind.Utc), 1779926400000L, "" },
                    { "backup.auto.retention_count", new DateTime(2026, 5, 28, 0, 0, 0, 0, DateTimeKind.Utc), 1779926400000L, "8" },
                    { "daily_reset_time", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "00:00" },
                    { "inactivity_timeout_minutes", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "5" },
                    { "language", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "en" },
                    { "monthly_summary_day", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "1" },
                    { "monthly_summary_time", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "09:00" },
                    { "notifications_enabled", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "true" },
                    { "onboarding_complete", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "false" },
                    { "schema_version", new DateTime(2027, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), 1798761600000L, "3.0" },
                    { "theme", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L, "system" }
                });

            migrationBuilder.InsertData(
                table: "export_templates",
                columns: new[] { "id", "created_at", "created_by_plugin_id", "description", "is_official", "layout_json", "name", "updated_at", "updated_at_ms" },
                values: new object[,]
                {
                    { new Guid("00000004-0000-0000-0000-000000000001"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "Full journal export covering all journal-type habits across a chosen date range.", true, "{\"blocks\":[{\"type\":\"title\",\"text\":\"Global Journal\"},{\"type\":\"date_range_picker\"},{\"type\":\"habit_list\",\"filter\":\"journal\"},{\"type\":\"completion_timeline\",\"include_notes\":true},{\"type\":\"attachment_gallery\"}]}", "Global Journal", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L },
                    { new Guid("00000004-0000-0000-0000-000000000002"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "Performance report for Fitness category habits with metric charts and streak summaries.", true, "{\"blocks\":[{\"type\":\"title\",\"text\":\"Fitness Report\"},{\"type\":\"date_range_picker\"},{\"type\":\"habit_list\",\"filter\":\"category:Fitness\"},{\"type\":\"metric_chart\",\"chart_type\":\"line\"},{\"type\":\"streak_summary\"},{\"type\":\"goal_progress\"}]}", "Fitness Report", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L },
                    { new Guid("00000004-0000-0000-0000-000000000003"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "Clinical-style report for Health category habits, suitable for sharing with a practitioner.", true, "{\"blocks\":[{\"type\":\"title\",\"text\":\"Health Report\"},{\"type\":\"date_range_picker\"},{\"type\":\"habit_list\",\"filter\":\"category:Health\"},{\"type\":\"completion_heatmap\"},{\"type\":\"metric_chart\",\"chart_type\":\"bar\"},{\"type\":\"note_list\"}]}", "Health Report", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L },
                    { new Guid("00000004-0000-0000-0000-000000000004"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "Compact overview of all habits with streak indicators for a chosen date range.", true, "{\"blocks\":[{\"type\":\"title\",\"text\":\"Summary\"},{\"type\":\"date_range_picker\"},{\"type\":\"habit_list\",\"filter\":\"all\",\"show_streaks\":true},{\"type\":\"completion_timeline\"}]}", "Minimal Summary", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), 1778716800000L }
                });

            migrationBuilder.InsertData(
                table: "habit_templates",
                columns: new[] { "id", "category", "created_at", "created_by_plugin_id", "description", "is_official", "name", "payload_json", "updated_at", "updated_at_ms" },
                values: new object[,]
                {
                    { new Guid("00000003-0000-0000-0000-000000000001"), "Daily routines", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "One tap a day to anchor your morning routine.", true, "Morning routine", "{\"version\":3,\"node\":{\"name\":\"Morning routine\",\"color\":\"#f5a623\",\"elements\":[],\"blocks\":[],\"rules\":{\"schedule_type\":\"Daily\",\"streak_mode\":\"Daily\",\"streak_recovery\":\"GraceDay\"}},\"blocks\":[],\"units\":[],\"scales\":[]}", new DateTime(2027, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), 1798848000000L },
                    { new Guid("00000003-0000-0000-0000-000000000002"), "Fitness", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "Timed work and rest rounds, then sets with reps and weight.", true, "Workout log", "{\"version\":3,\"node\":{\"name\":\"Workout log\",\"color\":\"#e85d4a\",\"elements\":[],\"blocks\":[{\"id\":\"00000005-0000-0000-0000-000000000001\",\"sort_order\":0},{\"id\":\"00000005-0000-0000-0000-000000000002\",\"sort_order\":1}],\"rules\":{\"schedule_type\":\"WeeklyX\",\"schedule_weekly_target\":3,\"streak_mode\":\"Weekly\",\"streak_recovery\":\"None\"}},\"blocks\":[{\"id\":\"00000005-0000-0000-0000-000000000001\",\"name\":\"Round\",\"repeat\":\"Free\",\"elements\":[{\"id\":\"00000006-0000-0000-0000-000000000001\",\"kind\":\"Time\",\"sort_order\":0,\"name\":\"Work\",\"unit\":\"minutes\"},{\"id\":\"00000006-0000-0000-0000-000000000002\",\"kind\":\"Time\",\"sort_order\":1,\"name\":\"Rest\",\"unit\":\"minutes\"}]},{\"id\":\"00000005-0000-0000-0000-000000000002\",\"name\":\"Sets\",\"repeat\":\"Free\",\"elements\":[{\"id\":\"00000006-0000-0000-0000-000000000003\",\"kind\":\"Quantity\",\"sort_order\":0,\"name\":\"Reps\"},{\"id\":\"00000006-0000-0000-0000-000000000004\",\"kind\":\"Quantity\",\"sort_order\":1,\"name\":\"Weight\",\"unit\":\"kg\",\"has_decimals\":true}]}],\"units\":[],\"scales\":[]}", new DateTime(2027, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), 1798848000000L },
                    { new Guid("00000003-0000-0000-0000-000000000003"), "Daily routines", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "A free-form Markdown journal entry, one per day.", true, "Daily journal", "{\"version\":3,\"node\":{\"name\":\"Daily journal\",\"color\":\"#4a90e2\",\"elements\":[{\"id\":\"00000006-0000-0000-0000-000000000005\",\"kind\":\"Text\",\"sort_order\":0,\"name\":\"Entry\"}],\"blocks\":[],\"rules\":{\"schedule_type\":\"Daily\",\"streak_mode\":\"Daily\",\"streak_recovery\":\"GraceDay\"},\"prefs\":{\"journal_gesture\":\"Diary\"}},\"blocks\":[],\"units\":[],\"scales\":[]}", new DateTime(2027, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), 1798848000000L },
                    { new Guid("00000003-0000-0000-0000-000000000004"), "Health", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "Track daily water consumption in litres with a 2L goal.", true, "Water intake", "{\"version\":3,\"node\":{\"name\":\"Water intake\",\"color\":\"#5bc8f5\",\"elements\":[{\"id\":\"00000006-0000-0000-0000-000000000006\",\"kind\":\"Quantity\",\"sort_order\":0,\"name\":\"Water\",\"unit\":\"l\",\"is_counted\":true,\"step\":0.25,\"has_decimals\":true}],\"blocks\":[],\"rules\":{\"schedule_type\":\"Daily\",\"streak_mode\":\"Daily\",\"streak_recovery\":\"GraceDay\"},\"goal\":{\"target\":2,\"period\":\"Rolling\",\"rolling_days\":1,\"element_id\":\"00000006-0000-0000-0000-000000000006\"}},\"blocks\":[],\"units\":[],\"scales\":[]}", new DateTime(2027, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), 1798848000000L },
                    { new Guid("00000003-0000-0000-0000-000000000005"), "Health", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "Log hours slept and subjective sleep quality each morning.", true, "Sleep tracker", "{\"version\":3,\"node\":{\"name\":\"Sleep tracker\",\"color\":\"#7b68ee\",\"elements\":[{\"id\":\"00000006-0000-0000-0000-000000000007\",\"kind\":\"Quantity\",\"sort_order\":0,\"name\":\"Hours slept\",\"unit\":\"hours\",\"has_decimals\":true},{\"id\":\"00000006-0000-0000-0000-000000000008\",\"kind\":\"Rating\",\"sort_order\":1,\"name\":\"Sleep quality\",\"scale\":\"sleep-quality\"}],\"blocks\":[],\"rules\":{\"schedule_type\":\"Daily\",\"streak_mode\":\"Daily\",\"streak_recovery\":\"GraceDay\",\"repeatable\":true,\"series_labels\":[\"Night\",\"Nap\"]}},\"blocks\":[],\"units\":[],\"scales\":[]}", new DateTime(2027, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), 1798848000000L },
                    { new Guid("00000003-0000-0000-0000-000000000006"), "Health", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "Tracks the time since your last cigarette.", true, "Stop smoking", "{\"version\":3,\"node\":{\"name\":\"Stop smoking\",\"color\":\"#27ae60\",\"elements\":[{\"id\":\"00000006-0000-0000-0000-000000000009\",\"kind\":\"Elapsed\",\"sort_order\":0}],\"blocks\":[],\"rules\":{\"schedule_type\":\"Daily\",\"streak_mode\":\"Daily\",\"streak_recovery\":\"None\"}},\"blocks\":[],\"units\":[],\"scales\":[]}", new DateTime(2027, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), 1798848000000L },
                    { new Guid("00000003-0000-0000-0000-000000000007"), "Wellbeing", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "Daily mood state on a 1–5 labelled scale.", true, "Mood tracker", "{\"version\":3,\"node\":{\"name\":\"Mood tracker\",\"color\":\"#f39c12\",\"elements\":[{\"id\":\"00000006-0000-0000-0000-000000000010\",\"kind\":\"Rating\",\"sort_order\":0,\"name\":\"Mood\",\"scale\":\"mood-5\"}],\"blocks\":[],\"rules\":{\"schedule_type\":\"Daily\",\"streak_mode\":\"Daily\",\"streak_recovery\":\"GraceDay\"}},\"blocks\":[],\"units\":[],\"scales\":[]}", new DateTime(2027, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), 1798848000000L },
                    { new Guid("00000003-0000-0000-0000-000000000008"), "Health", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), null, "Log each meal in seconds: a short note and a photo, as many times a day as you eat.", true, "Food diary", "{\"version\":3,\"node\":{\"name\":\"Food diary\",\"color\":\"#e67e22\",\"elements\":[{\"id\":\"00000006-0000-0000-0000-000000000011\",\"kind\":\"Text\",\"sort_order\":0,\"name\":\"Meal\"}],\"blocks\":[],\"rules\":{\"schedule_type\":\"Daily\",\"streak_mode\":\"Daily\",\"streak_recovery\":\"GraceDay\",\"repeatable\":true},\"prefs\":{\"journal_gesture\":\"QuickNote\"}},\"blocks\":[],\"units\":[],\"scales\":[]}", new DateTime(2027, 1, 2, 0, 0, 0, 0, DateTimeKind.Utc), 1798848000000L }
                });

            migrationBuilder.InsertData(
                table: "scale_templates",
                columns: new[] { "id", "code", "created_at", "is_official", "max_value", "min_value", "name", "updated_at_ms" },
                values: new object[,]
                {
                    { new Guid("00000002-0000-0000-0000-000000000001"), "bristol", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, 7, 1, "Bristol Stool Scale", 1778716800000L },
                    { new Guid("00000002-0000-0000-0000-000000000002"), "mayo-rectal-bleeding", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, 3, 0, "Mayo Rectal Bleeding Score", 1778716800000L },
                    { new Guid("00000002-0000-0000-0000-000000000003"), "nrs-pain", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, 10, 0, "NRS Pain Scale", 1778716800000L },
                    { new Guid("00000002-0000-0000-0000-000000000004"), "likert-5", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, 5, 1, "Likert Scale (1–5)", 1778716800000L },
                    { new Guid("00000002-0000-0000-0000-000000000005"), "sleep-quality", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, 5, 1, "Sleep Quality (1–5)", 1778716800000L },
                    { new Guid("00000002-0000-0000-0000-000000000006"), "stress-10", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, 10, 1, "Stress Level (1–10)", 1778716800000L },
                    { new Guid("00000002-0000-0000-0000-000000000007"), "mood-5", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, 5, 1, "Mood Scale (1–5)", 1778716800000L }
                });

            migrationBuilder.InsertData(
                table: "units_of_measure",
                columns: new[] { "id", "code", "created_at", "is_official", "name", "nature", "symbol", "updated_at_ms" },
                values: new object[,]
                {
                    { new Guid("00000001-0000-0000-0000-000000000001"), "km", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Kilometre", "Adds", "km", 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000002"), "m", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Metre", "Adds", "m", 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000003"), "kg", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Kilogram", "Reads", "kg", 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000004"), "g", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Gram", "Adds", "g", 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000005"), "ml", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Millilitre", "Adds", "ml", 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000006"), "l", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Litre", "Adds", "l", 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000007"), "kcal", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Kilocalorie", "Adds", "kcal", 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000008"), "steps", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Steps", "Adds", null, 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000009"), "hours", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Hours", "Adds", "h", 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000010"), "minutes", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Minutes", "Adds", "min", 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000011"), "seconds", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Seconds", "Adds", "s", 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000012"), "pages", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Pages", "Adds", null, 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000013"), "reps", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Repetitions", "Adds", null, 1778716800000L },
                    { new Guid("00000001-0000-0000-0000-000000000014"), "sets", new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), true, "Sets", "Adds", null, 1778716800000L }
                });

            migrationBuilder.InsertData(
                table: "scale_anchors",
                columns: new[] { "id", "created_at", "label", "scale_template_id", "tag_id", "updated_at_ms", "value" },
                values: new object[,]
                {
                    { new Guid("00000003-0001-0000-0000-000000000001"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Hard pellets", new Guid("00000002-0000-0000-0000-000000000001"), null, 1778716800000L, 1 },
                    { new Guid("00000003-0001-0000-0000-000000000002"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Lumpy sausage", new Guid("00000002-0000-0000-0000-000000000001"), null, 1778716800000L, 2 },
                    { new Guid("00000003-0001-0000-0000-000000000003"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Cracked sausage", new Guid("00000002-0000-0000-0000-000000000001"), null, 1778716800000L, 3 },
                    { new Guid("00000003-0001-0000-0000-000000000004"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Smooth sausage", new Guid("00000002-0000-0000-0000-000000000001"), null, 1778716800000L, 4 },
                    { new Guid("00000003-0001-0000-0000-000000000005"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Soft blobs", new Guid("00000002-0000-0000-0000-000000000001"), null, 1778716800000L, 5 },
                    { new Guid("00000003-0001-0000-0000-000000000006"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Mushy", new Guid("00000002-0000-0000-0000-000000000001"), null, 1778716800000L, 6 },
                    { new Guid("00000003-0001-0000-0000-000000000007"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Liquid", new Guid("00000002-0000-0000-0000-000000000001"), null, 1778716800000L, 7 },
                    { new Guid("00000003-0002-0000-0000-000000000000"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "No bleeding", new Guid("00000002-0000-0000-0000-000000000002"), null, 1778716800000L, 0 },
                    { new Guid("00000003-0002-0000-0000-000000000001"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Streaks on tissue", new Guid("00000002-0000-0000-0000-000000000002"), null, 1778716800000L, 1 },
                    { new Guid("00000003-0002-0000-0000-000000000002"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Visible blood with stool", new Guid("00000002-0000-0000-0000-000000000002"), null, 1778716800000L, 2 },
                    { new Guid("00000003-0002-0000-0000-000000000003"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Bleeding without stool", new Guid("00000002-0000-0000-0000-000000000002"), null, 1778716800000L, 3 },
                    { new Guid("00000003-0003-0000-0000-000000000000"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "No pain", new Guid("00000002-0000-0000-0000-000000000003"), null, 1778716800000L, 0 },
                    { new Guid("00000003-0003-0000-0000-000000000001"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "1", new Guid("00000002-0000-0000-0000-000000000003"), null, 1778716800000L, 1 },
                    { new Guid("00000003-0003-0000-0000-000000000002"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "2", new Guid("00000002-0000-0000-0000-000000000003"), null, 1778716800000L, 2 },
                    { new Guid("00000003-0003-0000-0000-000000000003"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "3", new Guid("00000002-0000-0000-0000-000000000003"), null, 1778716800000L, 3 },
                    { new Guid("00000003-0003-0000-0000-000000000004"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "4", new Guid("00000002-0000-0000-0000-000000000003"), null, 1778716800000L, 4 },
                    { new Guid("00000003-0003-0000-0000-000000000005"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "5", new Guid("00000002-0000-0000-0000-000000000003"), null, 1778716800000L, 5 },
                    { new Guid("00000003-0003-0000-0000-000000000006"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "6", new Guid("00000002-0000-0000-0000-000000000003"), null, 1778716800000L, 6 },
                    { new Guid("00000003-0003-0000-0000-000000000007"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "7", new Guid("00000002-0000-0000-0000-000000000003"), null, 1778716800000L, 7 },
                    { new Guid("00000003-0003-0000-0000-000000000008"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "8", new Guid("00000002-0000-0000-0000-000000000003"), null, 1778716800000L, 8 },
                    { new Guid("00000003-0003-0000-0000-000000000009"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "9", new Guid("00000002-0000-0000-0000-000000000003"), null, 1778716800000L, 9 },
                    { new Guid("00000003-0003-0000-0000-000000000010"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Worst pain", new Guid("00000002-0000-0000-0000-000000000003"), null, 1778716800000L, 10 },
                    { new Guid("00000003-0004-0000-0000-000000000001"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Strongly disagree", new Guid("00000002-0000-0000-0000-000000000004"), null, 1778716800000L, 1 },
                    { new Guid("00000003-0004-0000-0000-000000000002"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Disagree", new Guid("00000002-0000-0000-0000-000000000004"), null, 1778716800000L, 2 },
                    { new Guid("00000003-0004-0000-0000-000000000003"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Neutral", new Guid("00000002-0000-0000-0000-000000000004"), null, 1778716800000L, 3 },
                    { new Guid("00000003-0004-0000-0000-000000000004"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Agree", new Guid("00000002-0000-0000-0000-000000000004"), null, 1778716800000L, 4 },
                    { new Guid("00000003-0004-0000-0000-000000000005"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Strongly agree", new Guid("00000002-0000-0000-0000-000000000004"), null, 1778716800000L, 5 },
                    { new Guid("00000003-0005-0000-0000-000000000001"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Very poor", new Guid("00000002-0000-0000-0000-000000000005"), null, 1778716800000L, 1 },
                    { new Guid("00000003-0005-0000-0000-000000000002"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Poor", new Guid("00000002-0000-0000-0000-000000000005"), null, 1778716800000L, 2 },
                    { new Guid("00000003-0005-0000-0000-000000000003"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Fair", new Guid("00000002-0000-0000-0000-000000000005"), null, 1778716800000L, 3 },
                    { new Guid("00000003-0005-0000-0000-000000000004"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Good", new Guid("00000002-0000-0000-0000-000000000005"), null, 1778716800000L, 4 },
                    { new Guid("00000003-0005-0000-0000-000000000005"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Excellent", new Guid("00000002-0000-0000-0000-000000000005"), null, 1778716800000L, 5 },
                    { new Guid("00000003-0006-0000-0000-000000000001"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Calm", new Guid("00000002-0000-0000-0000-000000000006"), null, 1778716800000L, 1 },
                    { new Guid("00000003-0006-0000-0000-000000000002"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "2", new Guid("00000002-0000-0000-0000-000000000006"), null, 1778716800000L, 2 },
                    { new Guid("00000003-0006-0000-0000-000000000003"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "3", new Guid("00000002-0000-0000-0000-000000000006"), null, 1778716800000L, 3 },
                    { new Guid("00000003-0006-0000-0000-000000000004"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "4", new Guid("00000002-0000-0000-0000-000000000006"), null, 1778716800000L, 4 },
                    { new Guid("00000003-0006-0000-0000-000000000005"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "5", new Guid("00000002-0000-0000-0000-000000000006"), null, 1778716800000L, 5 },
                    { new Guid("00000003-0006-0000-0000-000000000006"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "6", new Guid("00000002-0000-0000-0000-000000000006"), null, 1778716800000L, 6 },
                    { new Guid("00000003-0006-0000-0000-000000000007"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "7", new Guid("00000002-0000-0000-0000-000000000006"), null, 1778716800000L, 7 },
                    { new Guid("00000003-0006-0000-0000-000000000008"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "8", new Guid("00000002-0000-0000-0000-000000000006"), null, 1778716800000L, 8 },
                    { new Guid("00000003-0006-0000-0000-000000000009"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "9", new Guid("00000002-0000-0000-0000-000000000006"), null, 1778716800000L, 9 },
                    { new Guid("00000003-0006-0000-0000-000000000010"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Overwhelmed", new Guid("00000002-0000-0000-0000-000000000006"), null, 1778716800000L, 10 },
                    { new Guid("00000003-0007-0000-0000-000000000001"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Very low", new Guid("00000002-0000-0000-0000-000000000007"), null, 1778716800000L, 1 },
                    { new Guid("00000003-0007-0000-0000-000000000002"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Low", new Guid("00000002-0000-0000-0000-000000000007"), null, 1778716800000L, 2 },
                    { new Guid("00000003-0007-0000-0000-000000000003"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Neutral", new Guid("00000002-0000-0000-0000-000000000007"), null, 1778716800000L, 3 },
                    { new Guid("00000003-0007-0000-0000-000000000004"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Good", new Guid("00000002-0000-0000-0000-000000000007"), null, 1778716800000L, 4 },
                    { new Guid("00000003-0007-0000-0000-000000000005"), new DateTime(2026, 5, 14, 0, 0, 0, 0, DateTimeKind.Utc), "Very good", new Guid("00000002-0000-0000-0000-000000000007"), null, 1778716800000L, 5 }
                });

            migrationBuilder.CreateIndex(
                name: "ix_abstinence_period_habit_started",
                table: "abstinence_period",
                columns: new[] { "habit_node_id", "started_at_ms" });

            migrationBuilder.CreateIndex(
                name: "ix_active_timer_element_id",
                table: "active_timer",
                column: "element_id");

            migrationBuilder.CreateIndex(
                name: "ux_active_timer_habit_node_id",
                table: "active_timer",
                column: "habit_node_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ai_insights_habit_node_id_valid_until",
                table: "ai_insights",
                columns: new[] { "habit_node_id", "valid_until" });

            migrationBuilder.CreateIndex(
                name: "ix_attachment_note_id",
                table: "attachment",
                column: "note_id");

            migrationBuilder.CreateIndex(
                name: "ix_backup_log_created_at",
                table: "backup_log",
                column: "created_at",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_blocks_origin_block_id",
                table: "blocks",
                column: "origin_block_id");

            migrationBuilder.CreateIndex(
                name: "ix_chart_series_block_id",
                table: "chart_series",
                column: "block_id");

            migrationBuilder.CreateIndex(
                name: "ix_chart_series_chart_id_sort_order",
                table: "chart_series",
                columns: new[] { "chart_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_chart_series_element_id",
                table: "chart_series",
                column: "element_id");

            migrationBuilder.CreateIndex(
                name: "ix_chart_series_habit_node_id",
                table: "chart_series",
                column: "habit_node_id");

            migrationBuilder.CreateIndex(
                name: "ix_charts_created_by_plugin_id",
                table: "charts",
                column: "created_by_plugin_id");

            migrationBuilder.CreateIndex(
                name: "ix_completion_rounds_block_id",
                table: "completion_rounds",
                column: "block_id");

            migrationBuilder.CreateIndex(
                name: "ix_completion_rounds_completion_id_round_index",
                table: "completion_rounds",
                columns: new[] { "completion_id", "round_index" });

            migrationBuilder.CreateIndex(
                name: "ix_completion_values_completion_id",
                table: "completion_values",
                column: "completion_id");

            migrationBuilder.CreateIndex(
                name: "ix_completion_values_completion_round_id",
                table: "completion_values",
                column: "completion_round_id");

            migrationBuilder.CreateIndex(
                name: "ix_completion_values_element_id",
                table: "completion_values",
                column: "element_id");

            migrationBuilder.CreateIndex(
                name: "ix_completions_habit_node_id_completed_at",
                table: "completions",
                columns: new[] { "habit_node_id", "completed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_completions_habit_node_id_completed_at_ms",
                table: "completions",
                columns: new[] { "habit_node_id", "completed_at_ms" });

            migrationBuilder.CreateIndex(
                name: "ix_elements_block_id_sort_order",
                table: "elements",
                columns: new[] { "block_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_elements_habit_node_id_sort_order",
                table: "elements",
                columns: new[] { "habit_node_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_elements_origin_element_id",
                table: "elements",
                column: "origin_element_id");

            migrationBuilder.CreateIndex(
                name: "ix_elements_scale_template_id",
                table: "elements",
                column: "scale_template_id");

            migrationBuilder.CreateIndex(
                name: "ix_elements_unit_of_measure_id",
                table: "elements",
                column: "unit_of_measure_id");

            migrationBuilder.CreateIndex(
                name: "ix_export_jobs_created_at",
                table: "export_jobs",
                column: "created_at",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_export_jobs_export_template_id",
                table: "export_jobs",
                column: "export_template_id");

            migrationBuilder.CreateIndex(
                name: "ix_export_templates_created_by_plugin_id",
                table: "export_templates",
                column: "created_by_plugin_id");

            migrationBuilder.CreateIndex(
                name: "ix_goals_block_id",
                table: "goals",
                column: "block_id");

            migrationBuilder.CreateIndex(
                name: "ix_goals_element_id",
                table: "goals",
                column: "element_id");

            migrationBuilder.CreateIndex(
                name: "ix_goals_habit_node_id",
                table: "goals",
                column: "habit_node_id");

            migrationBuilder.CreateIndex(
                name: "ix_habit_blocks_block_id",
                table: "habit_blocks",
                column: "block_id");

            migrationBuilder.CreateIndex(
                name: "ix_habit_config_histories_habit_node_id_valid_from",
                table: "habit_config_histories",
                columns: new[] { "habit_node_id", "valid_from" });

            migrationBuilder.CreateIndex(
                name: "ix_habit_configs_habit_node_id",
                table: "habit_configs",
                column: "habit_node_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_habit_node_tags_tag_id",
                table: "habit_node_tags",
                column: "tag_id");

            migrationBuilder.CreateIndex(
                name: "ix_habit_nodes_created_by_plugin_id",
                table: "habit_nodes",
                column: "created_by_plugin_id");

            migrationBuilder.CreateIndex(
                name: "ix_habit_nodes_deleted_at",
                table: "habit_nodes",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "ix_habit_nodes_node_type",
                table: "habit_nodes",
                column: "node_type");

            migrationBuilder.CreateIndex(
                name: "ix_habit_nodes_parent_id",
                table: "habit_nodes",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_habit_nodes_pin_scope",
                table: "habit_nodes",
                column: "pin_scope");

            migrationBuilder.CreateIndex(
                name: "ix_habit_templates_created_by_plugin_id",
                table: "habit_templates",
                column: "created_by_plugin_id");

            migrationBuilder.CreateIndex(
                name: "ix_note_histories_note_id_created_at",
                table: "note_histories",
                columns: new[] { "note_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_note_tag_tag_id",
                table: "note_tag",
                column: "tag_id");

            migrationBuilder.CreateIndex(
                name: "ix_notes_completion_id",
                table: "notes",
                column: "completion_id");

            migrationBuilder.CreateIndex(
                name: "ix_notes_completion_round_id",
                table: "notes",
                column: "completion_round_id");

            migrationBuilder.CreateIndex(
                name: "ix_notes_element_id",
                table: "notes",
                column: "element_id");

            migrationBuilder.CreateIndex(
                name: "ix_notes_habit_node_id_created_at",
                table: "notes",
                columns: new[] { "habit_node_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_notes_habit_node_id_target_date",
                table: "notes",
                columns: new[] { "habit_node_id", "target_date" });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_habit_node_id",
                table: "notifications",
                column: "habit_node_id");

            migrationBuilder.CreateIndex(
                name: "ix_scale_anchors_scale_value",
                table: "scale_anchors",
                columns: new[] { "scale_template_id", "value" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_scale_anchors_tag_id",
                table: "scale_anchors",
                column: "tag_id");

            migrationBuilder.CreateIndex(
                name: "ix_scale_templates_code",
                table: "scale_templates",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_streak_pause_habit_node_id_pause_from",
                table: "streak_pauses",
                columns: new[] { "habit_node_id", "pause_from" });

            migrationBuilder.CreateIndex(
                name: "ix_sync_meta_device_id",
                table: "sync_meta",
                column: "device_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sync_tombstone_owner_id",
                table: "sync_tombstone",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ix_tag_name",
                table: "tags",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_units_of_measure_code",
                table: "units_of_measure",
                column: "code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "abstinence_period");

            migrationBuilder.DropTable(
                name: "active_timer");

            migrationBuilder.DropTable(
                name: "ai_insights");

            migrationBuilder.DropTable(
                name: "app_settings");

            migrationBuilder.DropTable(
                name: "attachment");

            migrationBuilder.DropTable(
                name: "backup_log");

            migrationBuilder.DropTable(
                name: "chart_series");

            migrationBuilder.DropTable(
                name: "completion_values");

            migrationBuilder.DropTable(
                name: "export_jobs");

            migrationBuilder.DropTable(
                name: "goals");

            migrationBuilder.DropTable(
                name: "habit_blocks");

            migrationBuilder.DropTable(
                name: "habit_config_histories");

            migrationBuilder.DropTable(
                name: "habit_configs");

            migrationBuilder.DropTable(
                name: "habit_node_tags");

            migrationBuilder.DropTable(
                name: "habit_templates");

            migrationBuilder.DropTable(
                name: "note_histories");

            migrationBuilder.DropTable(
                name: "note_tag");

            migrationBuilder.DropTable(
                name: "notifications");

            migrationBuilder.DropTable(
                name: "record_drafts");

            migrationBuilder.DropTable(
                name: "scale_anchors");

            migrationBuilder.DropTable(
                name: "streak_pauses");

            migrationBuilder.DropTable(
                name: "sync_base");

            migrationBuilder.DropTable(
                name: "sync_field_ms");

            migrationBuilder.DropTable(
                name: "sync_meta");

            migrationBuilder.DropTable(
                name: "sync_tombstone");

            migrationBuilder.DropTable(
                name: "charts");

            migrationBuilder.DropTable(
                name: "export_templates");

            migrationBuilder.DropTable(
                name: "notes");

            migrationBuilder.DropTable(
                name: "tags");

            migrationBuilder.DropTable(
                name: "completion_rounds");

            migrationBuilder.DropTable(
                name: "elements");

            migrationBuilder.DropTable(
                name: "completions");

            migrationBuilder.DropTable(
                name: "blocks");

            migrationBuilder.DropTable(
                name: "scale_templates");

            migrationBuilder.DropTable(
                name: "units_of_measure");

            migrationBuilder.DropTable(
                name: "habit_nodes");
        }
    }
}

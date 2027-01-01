using Recordum.Core.Models;

namespace Recordum.Data.SeedData;

public static class AppSettingSeed
{
    private static readonly DateTime SeedDate = new(2026, 5, 14, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime SeedDateV27 = new(2026, 5, 28, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime SeedDateV30 = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static IReadOnlyList<AppSetting> All { get; } =
    [
        Seed("language",                     "en",       SeedDate),
        Seed("daily_reset_time",             "00:00",    SeedDate),
        Seed("theme",                        "system",   SeedDate),
        Seed("onboarding_complete",          "false",    SeedDate),
        Seed("ai_mode",                      "disabled", SeedDate),
        Seed("ai_default_sharing",           "none",     SeedDate),
        Seed("notifications_enabled",        "true",     SeedDate),
        Seed("app_lock_enabled",             "false",    SeedDate),
        Seed("app_lock_type",                "pin",      SeedDate),
        Seed("inactivity_timeout_minutes",   "5",        SeedDate),
        Seed("monthly_summary_day",          "1",        SeedDate),
        Seed("monthly_summary_time",         "09:00",    SeedDate),
        Seed("backup.auto.enabled",          "true",     SeedDateV27),
        Seed("backup.auto.frequency_days",   "7",        SeedDateV27),
        Seed("backup.auto.retention_count",  "8",        SeedDateV27),
        Seed("backup.auto.last_run_utc",     "",         SeedDateV27),
        Seed("backup.auto.path",             "",         SeedDateV27),
        Seed("schema_version",               "3.0",      SeedDateV30),
    ];

    private static AppSetting Seed(string key, string value, DateTime at) =>
        new() { Key = key, Value = value, UpdatedAt = at, UpdatedAtMs = new DateTimeOffset(at).ToUnixTimeMilliseconds() };
}

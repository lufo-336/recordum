using Recordum.Core.Models;

namespace Recordum.Data.SeedData;

/// <summary>Gli otto modelli ufficiali. Id, testi e date sono costanti, come vuole HasData di EF: <c>TimestampInterceptor</c> qui non passa.</summary>
/// <remarks>Il formato è quello di <see cref="Core.Templates.TemplatePayloadJson"/>. I blocchi hanno un id fisso: due abitudini nate da «Workout log», anche su
/// dispositivi diversi, usano gli stessi «Round» e «Sets».</remarks>
public static class HabitTemplateSeed
{
    private static readonly DateTime SeedDate = new(2026, 5, 14, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Un modello che cambia porta la data nuova: fra due dispositivi che si uniscono vince quello aggiornato, e la riga è la stessa su tutti.</summary>
    private static readonly DateTime Changed = new(2027, 1, 2, 0, 0, 0, DateTimeKind.Utc);
    private static readonly long ChangedMs = new DateTimeOffset(Changed).ToUnixTimeMilliseconds();

    /// <summary>Il modello del diario: «Diario» nella barra lo propone a chi non ne ha ancora uno.</summary>
    public static readonly Guid DailyJournalId = Guid.Parse("00000003-0000-0000-0000-000000000003");

    private const string MorningRoutinePayload = """
        {"version":3,"node":{"name":"Morning routine","color":"#f5a623","elements":[],"blocks":[],"rules":{"schedule_type":"Daily","streak_mode":"Daily","streak_recovery":"GraceDay"}},"blocks":[],"units":[],"scales":[]}
        """;

    private const string WorkoutLogPayload = """
        {"version":3,"node":{"name":"Workout log","color":"#e85d4a","elements":[],"blocks":[{"id":"00000005-0000-0000-0000-000000000001","sort_order":0},{"id":"00000005-0000-0000-0000-000000000002","sort_order":1}],"rules":{"schedule_type":"WeeklyX","schedule_weekly_target":3,"streak_mode":"Weekly","streak_recovery":"None"}},"blocks":[{"id":"00000005-0000-0000-0000-000000000001","name":"Round","repeat":"Free","elements":[{"id":"00000006-0000-0000-0000-000000000001","kind":"Time","sort_order":0,"name":"Work","unit":"minutes"},{"id":"00000006-0000-0000-0000-000000000002","kind":"Time","sort_order":1,"name":"Rest","unit":"minutes"}]},{"id":"00000005-0000-0000-0000-000000000002","name":"Sets","repeat":"Free","elements":[{"id":"00000006-0000-0000-0000-000000000003","kind":"Quantity","sort_order":0,"name":"Reps"},{"id":"00000006-0000-0000-0000-000000000004","kind":"Quantity","sort_order":1,"name":"Weight","unit":"kg","has_decimals":true}]}],"units":[],"scales":[]}
        """;

    private const string DailyJournalPayload = """
        {"version":3,"node":{"name":"Daily journal","color":"#4a90e2","elements":[{"id":"00000006-0000-0000-0000-000000000005","kind":"Text","sort_order":0,"name":"Entry"}],"blocks":[],"rules":{"schedule_type":"Daily","streak_mode":"Daily","streak_recovery":"GraceDay"},"prefs":{"journal_gesture":"Diary"}},"blocks":[],"units":[],"scales":[]}
        """;

    private const string WaterIntakePayload = """
        {"version":3,"node":{"name":"Water intake","color":"#5bc8f5","elements":[{"id":"00000006-0000-0000-0000-000000000006","kind":"Quantity","sort_order":0,"name":"Water","unit":"l","is_counted":true,"step":0.25,"has_decimals":true}],"blocks":[],"rules":{"schedule_type":"Daily","streak_mode":"Daily","streak_recovery":"GraceDay"},"goal":{"target":2,"period":"Rolling","rolling_days":1,"element_id":"00000006-0000-0000-0000-000000000006"}},"blocks":[],"units":[],"scales":[]}
        """;

    private const string SleepTrackerPayload = """
        {"version":3,"node":{"name":"Sleep tracker","color":"#7b68ee","elements":[{"id":"00000006-0000-0000-0000-000000000007","kind":"Quantity","sort_order":0,"name":"Hours slept","unit":"hours","has_decimals":true},{"id":"00000006-0000-0000-0000-000000000008","kind":"Rating","sort_order":1,"name":"Sleep quality","scale":"sleep-quality"}],"blocks":[],"rules":{"schedule_type":"Daily","streak_mode":"Daily","streak_recovery":"GraceDay","repeatable":true,"series_labels":["Night","Nap"]}},"blocks":[],"units":[],"scales":[]}
        """;

    private const string StopSmokingPayload = """
        {"version":3,"node":{"name":"Stop smoking","color":"#27ae60","elements":[{"id":"00000006-0000-0000-0000-000000000009","kind":"Elapsed","sort_order":0}],"blocks":[],"rules":{"schedule_type":"Daily","streak_mode":"Daily","streak_recovery":"None"}},"blocks":[],"units":[],"scales":[]}
        """;

    private const string MoodTrackerPayload = """
        {"version":3,"node":{"name":"Mood tracker","color":"#f39c12","elements":[{"id":"00000006-0000-0000-0000-000000000010","kind":"Rating","sort_order":0,"name":"Mood","scale":"mood-5"}],"blocks":[],"rules":{"schedule_type":"Daily","streak_mode":"Daily","streak_recovery":"GraceDay"}},"blocks":[],"units":[],"scales":[]}
        """;

    private const string FoodDiaryPayload = """
        {"version":3,"node":{"name":"Food diary","color":"#e67e22","elements":[{"id":"00000006-0000-0000-0000-000000000011","kind":"Text","sort_order":0,"name":"Meal"}],"blocks":[],"rules":{"schedule_type":"Daily","streak_mode":"Daily","streak_recovery":"GraceDay","repeatable":true},"prefs":{"journal_gesture":"QuickNote"}},"blocks":[],"units":[],"scales":[]}
        """;

    public static IReadOnlyList<HabitTemplate> All { get; } =
    [
        new HabitTemplate
        {
            Id = Guid.Parse("00000003-0000-0000-0000-000000000001"),
            Name = "Morning routine",
            Description = "One tap a day to anchor your morning routine.",
            Category = "Daily routines",
            PayloadJson = MorningRoutinePayload,
            IsOfficial = true,
            CreatedAt = SeedDate,
            UpdatedAt = Changed,
            UpdatedAtMs = ChangedMs,
        },
        new HabitTemplate
        {
            Id = Guid.Parse("00000003-0000-0000-0000-000000000002"),
            Name = "Workout log",
            Description = "Timed work and rest rounds, then sets with reps and weight.",
            Category = "Fitness",
            PayloadJson = WorkoutLogPayload,
            IsOfficial = true,
            CreatedAt = SeedDate,
            UpdatedAt = Changed,
            UpdatedAtMs = ChangedMs,
        },
        new HabitTemplate
        {
            Id = DailyJournalId,
            Name = "Daily journal",
            Description = "A free-form Markdown journal entry, one per day.",
            Category = "Daily routines",
            PayloadJson = DailyJournalPayload,
            IsOfficial = true,
            CreatedAt = SeedDate,
            UpdatedAt = Changed,
            UpdatedAtMs = ChangedMs,
        },
        new HabitTemplate
        {
            Id = Guid.Parse("00000003-0000-0000-0000-000000000004"),
            Name = "Water intake",
            Description = "Track daily water consumption in litres with a 2L goal.",
            Category = "Health",
            PayloadJson = WaterIntakePayload,
            IsOfficial = true,
            CreatedAt = SeedDate,
            UpdatedAt = Changed,
            UpdatedAtMs = ChangedMs,
        },
        new HabitTemplate
        {
            Id = Guid.Parse("00000003-0000-0000-0000-000000000005"),
            Name = "Sleep tracker",
            Description = "Log hours slept and subjective sleep quality each morning.",
            Category = "Health",
            PayloadJson = SleepTrackerPayload,
            IsOfficial = true,
            CreatedAt = SeedDate,
            UpdatedAt = Changed,
            UpdatedAtMs = ChangedMs,
        },
        new HabitTemplate
        {
            Id = Guid.Parse("00000003-0000-0000-0000-000000000006"),
            Name = "Stop smoking",
            Description = "Tracks the time since your last cigarette.",
            Category = "Health",
            PayloadJson = StopSmokingPayload,
            IsOfficial = true,
            CreatedAt = SeedDate,
            UpdatedAt = Changed,
            UpdatedAtMs = ChangedMs,
        },
        new HabitTemplate
        {
            Id = Guid.Parse("00000003-0000-0000-0000-000000000007"),
            Name = "Mood tracker",
            Description = "Daily mood state on a 1–5 labelled scale.",
            Category = "Wellbeing",
            PayloadJson = MoodTrackerPayload,
            IsOfficial = true,
            CreatedAt = SeedDate,
            UpdatedAt = Changed,
            UpdatedAtMs = ChangedMs,
        },
        new HabitTemplate
        {
            Id = Guid.Parse("00000003-0000-0000-0000-000000000008"),
            Name = "Food diary",
            Description = "Log each meal in seconds: a short note and a photo, as many times a day as you eat.",
            Category = "Health",
            PayloadJson = FoodDiaryPayload,
            IsOfficial = true,
            CreatedAt = SeedDate,
            UpdatedAt = Changed,
            UpdatedAtMs = ChangedMs,
        },
    ];
}

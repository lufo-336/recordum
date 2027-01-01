using System.Text.Json.Serialization;
using Recordum.Core.Bridge;
using Recordum.Core.Enums;

namespace Recordum.Plugins.Contracts.Export;

/// <summary>What to export, as data: names as the user wrote them, numbers, instants in the user's time zone, unit
/// codes. Nothing here is a sentence: the words are in <see cref="Reading"/>.</summary>
public sealed record ExportModel(
    ExportSubject Subject,
    string Title,
    DateOnly From,
    DateOnly To,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<ExportHabitModel> Habits)
{
    /// <summary>The same export already written in the app's language, for the formats a person reads. The host adds
    /// it; the machine format (JSON) ignores it.</summary>
    [JsonIgnore]
    public ExportReading? Reading { get; init; }
}

public sealed record ExportHabitModel(
    Guid HabitNodeId,
    string Name,
    HabitType HabitType,
    string? ColorHex,
    ExportSummary Summary,
    IReadOnlyList<ExportCompletionRow> Completions,
    IReadOnlyList<ExportNoteRow> Notes,
    [property: JsonIgnore] ExportHeatmap? Heatmap)
{
    /// <summary>The first day this habit covers in the export: the start of the range or of the habit, the later one.</summary>
    public DateOnly From { get; init; }

    /// <summary>The groups the habit lives in, outermost first.</summary>
    public IReadOnlyList<string> Groups { get; init; } = [];

    public string? Description { get; init; }

    public bool Archived { get; init; }

    /// <summary>What the habit measures, in the order of its fields, with the figures over the range.</summary>
    public IReadOnlyList<ExportMeasure> Measures { get; init; } = [];

    /// <summary>Abstinence periods. Empty for every other habit type.</summary>
    public IReadOnlyList<ExportPeriodRow> Periods { get; init; } = [];
}

/// <summary>One measured field. The figures are in <paramref name="Unit"/>, like the values of the rows.</summary>
public sealed record ExportMeasure(Guid Id, string Name, MetricType Type, string? Unit)
{
    [JsonIgnore] public Guid? UnitId { get; init; }
    [JsonIgnore] public Guid? ScaleId { get; init; }

    public int Count { get; init; }
    public decimal? Total { get; init; }
    public decimal? Average { get; init; }
    public decimal? Minimum { get; init; }
    public decimal? Maximum { get; init; }
}

/// <param name="CurrentStreak">Over the habit's whole history, never cut by the chosen range.</param>
/// <param name="LongestStreak">Over the habit's whole history, never cut by the chosen range.</param>
/// <param name="TotalCompletions">Records in the range; for an abstinence, its periods.</param>
/// <param name="GoalActual">How far the active goal is, over the goal's own period.</param>
/// <param name="GoalTarget">What the active goal asks for; null without a goal.</param>
public sealed record ExportSummary(
    int CurrentStreak,
    int LongestStreak,
    int TotalCompletions,
    decimal? GoalActual,
    decimal? GoalTarget)
{
    /// <summary>Unit <see cref="GoalActual"/>/<see cref="GoalTarget"/> are expressed in, resolved the
    /// same way as <see cref="ExportMeasure.Unit"/>. Null for a goal that counts completions —
    /// there is no unit — and for a metric that declares none.</summary>
    public string? GoalUnit { get; init; }

    public string? GoalName { get; init; }

    [JsonIgnore] public Guid? GoalMeasureId { get; init; }

    /// <summary>Time recorded with the timer in the range, in seconds; null when no record carries one.</summary>
    public long? TotalSeconds { get; init; }

    /// <summary>The streaks count weeks that met their target, not days.</summary>
    public bool StreakInWeeks { get; init; }

    /// <summary>Days of the range with a record; for an abstinence, days without a relapse.</summary>
    public int DaysDone { get; init; }

    /// <summary>Days of the range the schedule asked for. Null when the habit has no schedule.</summary>
    public int? DaysExpected { get; init; }

    /// <summary>Of the expected days, those with a record.</summary>
    public int? ExpectedDaysDone { get; init; }
}

/// <summary>One record: a tick, a value, a set list, a session.</summary>
/// <param name="Day">The habit's day it belongs to (its own day start).</param>
/// <param name="CompletedAt">The instant, in the user's time zone.</param>
/// <param name="Retroactive">Added afterwards: the day is right, the time of <paramref name="CompletedAt"/> is a placeholder.</param>
public sealed record ExportCompletionRow(DateOnly Day, DateTimeOffset CompletedAt, bool Retroactive)
{
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
    public int? DurationSeconds { get; init; }
    public string? Note { get; init; }

    /// <summary>Every value of the record, by series and then in the order of the fields.</summary>
    public IReadOnlyList<ExportValueRow> Values { get; init; } = [];
}

/// <param name="Series">0-based.</param>
/// <param name="Value">The number, in <paramref name="Unit"/>. Null for a text.</param>
/// <param name="Unit">Unit code the value is actually expressed in — the metric's own unit once a duration has been
/// converted into it, or "seconds" for a duration the metric gave no time unit to convert into. Null when the metric
/// declares no unit. Without it a duration exports as a bare number that means hours in one file and seconds in the next.</param>
public sealed record ExportValueRow(Guid MeasureId, string Measure, int Series, decimal? Value, string? Unit)
{
    /// <summary>The name the user gave the series; null for an unnamed one.</summary>
    public string? SeriesName { get; init; }

    /// <summary>A duration as it was recorded.</summary>
    public int? Seconds { get; init; }

    public string? Text { get; init; }
}

/// <summary>A diary entry or a note. The day is the one it was written for, not the one it was last edited.</summary>
/// <param name="At">When the entry was recorded, in the user's time zone. Null for a note and for an entry added later.</param>
public sealed record ExportNoteRow(DateOnly Day, DateTimeOffset? At, bool IsEntry, string BodyMd)
{
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Photos/files attached to this note. Empty for notes without attachments.</summary>
    public IReadOnlyList<ExportAttachmentRef> Attachments { get; init; } = [];
}

/// <summary>One photo/file attached to a note, described for export purposes. <paramref name="Id"/> is the id
/// the note text refers to (<c>photo:&lt;id&gt;</c>); <paramref name="RelativePath"/> is <c>images/&lt;id:N&gt;.&lt;ext&gt;</c>.</summary>
public sealed record ExportAttachmentRef(Guid Id, string Filename, string MimeType, string RelativePath)
{
    /// <summary>The photo bytes, read from the database at model-build time so HTML/PDF formatters can
    /// embed them without depending on <c>IAttachmentService</c>. Never serialized: it would bloat (and
    /// duplicate) the JSON export. Null when the row has no content (legacy, missing file) and when the
    /// export was asked without photos.</summary>
    [JsonIgnore]
    public byte[]? Content { get; init; }
}

/// <summary>One abstinence period: start, optional end (open = still running), elapsed span.</summary>
public sealed record ExportPeriodRow(DateTimeOffset StartedAt, DateTimeOffset? EndedAt, TimeSpan Duration, bool IsOpen);

/// <summary>The map of the days, one column per week: the last year of the range, or the whole range when it is shorter.</summary>
/// <param name="FirstMonday">The Monday of column 0.</param>
/// <param name="Cells">Only the days with a record.</param>
public sealed record ExportHeatmap(DateOnly FirstMonday, int Weeks, IReadOnlyList<ExportHeatmapCell> Cells);

/// <summary>One day of the map: column (week, from 0), row (weekday 0=Mon..6=Sun), intensity step 1..4.</summary>
public readonly record struct ExportHeatmapCell(int Week, int Weekday, int Step);

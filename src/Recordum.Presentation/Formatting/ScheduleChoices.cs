using System.Globalization;
using System.Text.Json;
using Recordum.Core.Enums;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Formatting;

/// <summary>I programmi che si possono scegliere, i loro nomi (F0-11: mai quello dell'enum) e i loro giorni. Un posto solo per il
/// creatore e Configura. «Personalizzato» non c'è: non aveva niente da personalizzare e valeva ogni giorno, e chi ce l'ha legge
/// così.</summary>
public static class ScheduleChoices
{
    /// <summary>L'ultimo giorno che c'è in ogni mese.</summary>
    private const int EveryMonthHas = 28;

    public static IReadOnlyList<ScheduleType> All { get; } =
        [ScheduleType.Daily, ScheduleType.SpecificDays, ScheduleType.WeeklyX, ScheduleType.EveryXDays, ScheduleType.Monthly, ScheduleType.Free];

    public static ScheduleType Read(ScheduleType stored) => stored == ScheduleType.Custom ? ScheduleType.Daily : stored;

    public static string For(ScheduleType type) => Read(type) switch
    {
        ScheduleType.Daily => Strings.HabitBuilder_Schedule_Daily,
        ScheduleType.SpecificDays => Strings.HabitBuilder_Schedule_SpecificDays,
        ScheduleType.WeeklyX => Strings.HabitBuilder_Schedule_WeeklyX,
        ScheduleType.EveryXDays => Strings.HabitBuilder_Schedule_EveryXDays,
        ScheduleType.Monthly => Strings.Editor_Schedule_Monthly,
        ScheduleType.Free => Strings.Schedule_Free,
        _ => string.Empty,
    };

    /// <summary>I giorni della settimana: la chiave è quella di <c>ScheduleDaysJson</c>, il nome quello della lingua.</summary>
    public static IReadOnlyList<(string Key, string Label)> WeekDays =>
    [
        ("Mon", Strings.Day_Mon), ("Tue", Strings.Day_Tue), ("Wed", Strings.Day_Wed), ("Thu", Strings.Day_Thu),
        ("Fri", Strings.Day_Fri), ("Sat", Strings.Day_Sat), ("Sun", Strings.Day_Sun),
    ];

    /// <summary>I giorni del mese, da 1 a 31.</summary>
    public static IReadOnlyList<string> MonthDays { get; } = [.. Enumerable.Range(1, 31).Select(d => d.ToString(CultureInfo.InvariantCulture))];

    /// <summary>Quello che un giorno oltre il 28 fa nei mesi che non ce l'hanno; null se non serve dirlo.</summary>
    public static string? MonthDaysHelp(IEnumerable<int> days) => days.Any(d => d > EveryMonthHas) ? Strings.Editor_Schedule_MonthDays_Help : null;

    /// <summary>I giorni del mese come li legge <c>ScheduleEvaluator</c> (<c>[1,15]</c>); null senza nessuno.</summary>
    public static string? WriteMonthDays(IEnumerable<int> days)
    {
        int[] sorted = [.. days.Distinct().Order()];
        return sorted.Length == 0 ? null : JsonSerializer.Serialize(sorted);
    }

    /// <summary>Un elenco illeggibile è un programma da completare, non un errore.</summary>
    public static IReadOnlyList<int> ReadMonthDays(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return [.. (JsonSerializer.Deserialize<int[]>(json) ?? []).Where(d => d is >= 1 and <= 31).Distinct().Order()]; }
        catch (JsonException) { return []; }
    }
}

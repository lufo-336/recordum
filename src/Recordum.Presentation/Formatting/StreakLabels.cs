using System.Globalization;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Formatting;

/// <summary>Come si contano i giorni di fila e che cosa succede quando si salta, a parole: il nome di ogni scelta (F0-11: mai
/// quello dell'enum) e la riga che la spiega. Un posto solo per il creatore, Configura e i loro riassunti.</summary>
public static class StreakLabels
{
    public static string For(StreakMode mode) => mode switch
    {
        StreakMode.Daily => Strings.HabitBuilder_StreakMode_Daily,
        StreakMode.Weekly => Strings.HabitBuilder_StreakMode_Weekly,
        StreakMode.Occurrences => Strings.HabitBuilder_StreakMode_Occurrences,
        StreakMode.Both => Strings.HabitBuilder_StreakMode_Both,
        _ => string.Empty,
    };

    public static string For(StreakRecovery recovery) => recovery switch
    {
        StreakRecovery.None => Strings.HabitBuilder_Recovery_None,
        StreakRecovery.GraceDay => Strings.HabitBuilder_Recovery_GraceDay,
        StreakRecovery.Manual => Strings.HabitBuilder_Recovery_Manual,
        StreakRecovery.Retroactive => Strings.HabitBuilder_Recovery_Retroactive,
        _ => string.Empty,
    };

    public static string Help(StreakMode mode) => mode switch
    {
        StreakMode.Daily => Strings.StreakHelp_Daily,
        StreakMode.Weekly => Strings.StreakHelp_Weekly,
        StreakMode.Occurrences => Strings.StreakHelp_Occurrences,
        StreakMode.Both => Strings.StreakHelp_Both,
        _ => string.Empty,
    };

    public static string Help(StreakRecovery recovery) => recovery switch
    {
        StreakRecovery.None => Strings.StreakHelp_None,
        StreakRecovery.GraceDay => Strings.StreakHelp_GraceDay,
        StreakRecovery.Manual => Strings.StreakHelp_Manual,
        StreakRecovery.Retroactive => Strings.StreakHelp_Retroactive,
        _ => string.Empty,
    };

    /// <summary>Le parole sotto la cifra dei giorni (o delle settimane) di fila: il primo giorno è uno solo.</summary>
    public static string InARow(int count, bool weeks) => (weeks, count) switch
    {
        (true, 1) => Strings.Figures_CurrentStreakWeeks_One,
        (true, _) => Strings.Figures_CurrentStreakWeeks,
        (false, 1) => Strings.Figures_CurrentStreak_One,
        _ => Strings.Figures_CurrentStreak,
    };

    /// <summary>Lo stesso per i giorni di fila che hanno raggiunto l'obiettivo.</summary>
    public static string OnGoal(int count) => count == 1 ? Strings.Figures_GoalStreak_One : Strings.Figures_GoalStreak;

    /// <summary>Che cosa vale nei giorni di fila una registrazione aggiunta un altro giorno, e dove si cambia: un giorno pieno sulla
    /// mappa e «0 giorni di fila» accanto non si spiegano da soli. Null quando vale come le altre, o quando non c'è niente di fila.</summary>
    public static string? LateHelp(HabitConfig? config) =>
        config is { ScheduleType: ScheduleType.Free } or { StreakRecovery: StreakRecovery.Retroactive }
            ? null
#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
            : string.Format(CultureInfo.CurrentCulture, Strings.CompletionRow_AddedLaterHelp, Strings.HabitBuilder_Recovery_Retroactive, Strings.Editor_Field_Recovery);
#pragma warning restore CA1863
}

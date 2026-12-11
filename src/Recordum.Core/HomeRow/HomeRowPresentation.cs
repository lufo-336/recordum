using Recordum.Core.Enums;
using Recordum.Core.Models;

namespace Recordum.Core.HomeRow;

/// <summary>
/// The kind of key figure shown in a Home row's right zone, resolved from the habit
/// type + per-habit <see cref="HabitUiPrefs"/>. Pure presentation logic (no I/O), so it
/// is reused by the row VM and the builder preview.
/// </summary>
public enum KeyFigureKind
{
    None,
    Streak,
    DoneToday,
    CounterTotal,
    LiveClock,
    StateValue,
    JournalToday,
    JournalEntriesWeek,
    StateAverage7,
    LastSeen,
    SessionsToday,
}

/// <summary>
/// The fixed per-type visual of the Home-row strip (2.1-bis, spec wave-2 §1). Unlike the key
/// figure and the strip length, the style is not a user knob: each type has one shape.
/// </summary>
public enum StripStyle
{
    /// <summary>Action: filled/empty squares (done vs not).</summary>
    Squares,
    /// <summary>Counter: value-height mini-bars vs the period max.</summary>
    Bars,
    /// <summary>Resistance: continuous abstinence band with tears at relapses.</summary>
    Band,
    /// <summary>Journal: a dot on days with an entry/note.</summary>
    Dots,
    /// <summary>State: cells tinted by the scale value (ramp).</summary>
    Ramp,
}

/// <summary>
/// Resolves the per-type Home-row key figure and strip length from a habit's
/// <see cref="HabitType"/> and its (optional) <see cref="HabitUiPrefs"/>. Per-type
/// defaults come from the Onda 2.1 matrix (spec §1); an explicit, type-allowed pref
/// wins, anything unknown or disallowed falls back to the default.
/// </summary>
public static class HomeRowPresentation
{
    /// <summary>The fixed strip visual for a habit type (spec wave-2 §1, "stile fisso").</summary>
    public static StripStyle ResolveStripStyle(HabitType type) => type switch
    {
        HabitType.Counter => StripStyle.Bars,
        HabitType.Resistance => StripStyle.Band,
        HabitType.Journal => StripStyle.Dots,
        HabitType.State => StripStyle.Ramp,
        _ => StripStyle.Squares,
    };

    /// <summary>Maps a persisted key-figure id to its kind. Ids are the stable strings written to <see cref="HabitUiPrefs.KeyFigure"/>.</summary>
    private static readonly Dictionary<string, KeyFigureKind> IdToKind =
        new Dictionary<string, KeyFigureKind>(StringComparer.Ordinal)
        {
            ["none"] = KeyFigureKind.None,
            ["streak"] = KeyFigureKind.Streak,
            ["doneToday"] = KeyFigureKind.DoneToday,
            ["counterTotal"] = KeyFigureKind.CounterTotal,
            ["clock"] = KeyFigureKind.LiveClock,
            ["stateValue"] = KeyFigureKind.StateValue,
            ["stateAvg7"] = KeyFigureKind.StateAverage7,
            ["journalToday"] = KeyFigureKind.JournalToday,
            ["journalWeek"] = KeyFigureKind.JournalEntriesWeek,
            ["lastSeen"] = KeyFigureKind.LastSeen,
            ["sessionsToday"] = KeyFigureKind.SessionsToday,
        };

    /// <summary>The key figures each type may show — the first entry is the default. Drives both resolution and the Configure option list.</summary>
    public static IReadOnlyList<KeyFigureKind> AllowedKeyFigures(HabitType type)
        => AllowedKeyFigures(type, isFreeSchedule: false, isSessionCounter: false);

    /// <summary>The key figures each type may show — when <paramref name="isFreeSchedule"/> is true, Streak is replaced by LastSeen.</summary>
    public static IReadOnlyList<KeyFigureKind> AllowedKeyFigures(HabitType type, bool isFreeSchedule)
        => AllowedKeyFigures(type, isFreeSchedule, isSessionCounter: false);

    /// <summary>The key figures each type may show; for a session counter, <see cref="KeyFigureKind.SessionsToday"/> is offered and becomes the default.</summary>
    public static IReadOnlyList<KeyFigureKind> AllowedKeyFigures(HabitType type, bool isFreeSchedule, bool isSessionCounter) =>
        (type, isFreeSchedule, isSessionCounter) switch
        {
            (HabitType.Counter, true, true) => new[] { KeyFigureKind.SessionsToday, KeyFigureKind.CounterTotal, KeyFigureKind.LastSeen, KeyFigureKind.None },
            (HabitType.Counter, false, true) => new[] { KeyFigureKind.SessionsToday, KeyFigureKind.CounterTotal, KeyFigureKind.Streak, KeyFigureKind.None },
            _ => AllowedKeyFiguresCore(type, isFreeSchedule),
        };

    private static KeyFigureKind[] AllowedKeyFiguresCore(HabitType type, bool isFreeSchedule) => (type, isFreeSchedule) switch
    {
        (HabitType.Action, true) => new[] { KeyFigureKind.LastSeen, KeyFigureKind.DoneToday, KeyFigureKind.None },
        (HabitType.Action, false) => new[] { KeyFigureKind.Streak, KeyFigureKind.DoneToday, KeyFigureKind.None },
        (HabitType.Counter, true) => new[] { KeyFigureKind.CounterTotal, KeyFigureKind.LastSeen, KeyFigureKind.None },
        (HabitType.Counter, false) => new[] { KeyFigureKind.CounterTotal, KeyFigureKind.Streak, KeyFigureKind.None },
        (HabitType.Resistance, _) => new[] { KeyFigureKind.LiveClock, KeyFigureKind.None },
        (HabitType.Journal, true) => new[] { KeyFigureKind.JournalToday, KeyFigureKind.JournalEntriesWeek, KeyFigureKind.LastSeen, KeyFigureKind.None },
        (HabitType.Journal, false) => new[] { KeyFigureKind.JournalToday, KeyFigureKind.JournalEntriesWeek, KeyFigureKind.None },
        // StateAverage7 is intentionally not offered yet: no cheap 7-day state-average field
        // exists in the perf-budgeted home query. The enum value + id mapping are kept for
        // forward-compat; a later wave can add the backing aggregate and list it here.
        (HabitType.State, true) => new[] { KeyFigureKind.StateValue, KeyFigureKind.LastSeen, KeyFigureKind.None },
        (HabitType.State, false) => new[] { KeyFigureKind.StateValue, KeyFigureKind.None },
        _ => new[] { KeyFigureKind.None },
    };

    /// <summary>Resolves the key figure a row shows: explicit type-allowed pref wins; otherwise the type default (first allowed).</summary>
    public static KeyFigureKind ResolveKeyFigure(HabitType type, HabitUiPrefs? prefs)
        => ResolveKeyFigure(type, prefs, isFreeSchedule: false, isSessionCounter: false);

    /// <summary>Resolves the key figure a row shows: for a free schedule, Streak maps to LastSeen.</summary>
    public static KeyFigureKind ResolveKeyFigure(HabitType type, HabitUiPrefs? prefs, bool isFreeSchedule)
        => ResolveKeyFigure(type, prefs, isFreeSchedule, isSessionCounter: false);

    /// <summary>Resolves the key figure a row shows, accounting for free schedule and session counter defaults.</summary>
    public static KeyFigureKind ResolveKeyFigure(HabitType type, HabitUiPrefs? prefs, bool isFreeSchedule, bool isSessionCounter)
    {
        var allowed = AllowedKeyFigures(type, isFreeSchedule, isSessionCounter);
        if (prefs?.KeyFigure is { } id && IdToKind.TryGetValue(id, out var kind))
        {
            if (isFreeSchedule && kind == KeyFigureKind.Streak && allowed.Contains(KeyFigureKind.LastSeen))
                return KeyFigureKind.LastSeen;
            if (allowed.Contains(kind))
                return kind;
        }
        return allowed[0];
    }

    /// <summary>The persisted id for a kind (inverse of the id→kind map), for writing <see cref="HabitUiPrefs.KeyFigure"/>.</summary>
    public static string IdFor(KeyFigureKind kind) => kind switch
    {
        KeyFigureKind.None => "none",
        KeyFigureKind.Streak => "streak",
        KeyFigureKind.DoneToday => "doneToday",
        KeyFigureKind.CounterTotal => "counterTotal",
        KeyFigureKind.LiveClock => "clock",
        KeyFigureKind.StateValue => "stateValue",
        KeyFigureKind.StateAverage7 => "stateAvg7",
        KeyFigureKind.JournalToday => "journalToday",
        KeyFigureKind.JournalEntriesWeek => "journalWeek",
        KeyFigureKind.LastSeen => "lastSeen",
        KeyFigureKind.SessionsToday => "sessionsToday",
        _ => "none",
    };

    /// <summary>Se la riga ha la striscia (GIO-3, 2026-11-13): quanti giorni si vedono lo decide la Home dalla sua
    /// larghezza, uguale per tutte le righe; l'abitudine dice solo sì (<see cref="HomeStrip.Days14"/>, i giorni caricati)
    /// o no. Un <see cref="HomeStrip.Days7"/> salvato prima vale come sì.</summary>
    public static HomeStrip ResolveStrip(HabitUiPrefs? prefs) =>
        prefs?.Strip == HomeStrip.None ? HomeStrip.None : HomeStrip.Days14;
}

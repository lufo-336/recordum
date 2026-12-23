using System.Text.Json;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;

namespace Recordum.Core.Services;

/// <summary>Un giorno di fronte all'obiettivo di un gruppo: quante ne sono state fatte e quante ne servivano.</summary>
/// <param name="Needed">Zero = quel giorno non c'era niente da fare: non conta né a favore né contro.</param>
public readonly record struct GroupGoalDay(int Done, int Needed)
{
    public bool Counts => Needed > 0;
    public bool Met => Needed > 0 && Done >= Needed;
}

/// <summary>Quando un giorno vale per un gruppo, scritto una volta sola: sono fatte almeno N delle abitudini che contano. Nei
/// giorni in cui ne sono previste di meno bastano quelle, così «almeno 5 di 5» e «tutte» dicono la stessa cosa. Un'abitudine
/// senza programma conta quando è stata scelta, e da allora vale ogni giorno.</summary>
public sealed class GroupGoalRule
{
    private readonly bool _whole;

    private GroupGoalRule(IReadOnlyList<GroupChildHistory> counted, int? required, bool isChosen, bool whole = false)
        => (Counted, Required, IsChosen, _whole) = (counted, required, isChosen, whole);

    /// <summary>Le abitudini che contano, fra quelle che ci sono; vuoto = le scelte non stanno più nel gruppo.</summary>
    public IReadOnlyList<GroupChildHistory> Counted { get; }

    /// <summary>Quante ne servono; null = tutte.</summary>
    public int? Required { get; }

    /// <summary>Le abitudini sono state scelte una per una; altrimenti contano tutte, comprese quelle che verranno.</summary>
    public bool IsChosen { get; }

    /// <summary>Il giorno completo del gruppo: tutto ciò che era previsto.</summary>
    public static GroupGoalRule Whole(IReadOnlyList<GroupChildHistory> habits)
    {
        ArgumentNullException.ThrowIfNull(habits);
        return new(habits, null, isChosen: false, whole: true);
    }

    public static GroupGoalRule Of(Goal goal, IReadOnlyList<GroupChildHistory> habits)
    {
        ArgumentNullException.ThrowIfNull(goal);
        ArgumentNullException.ThrowIfNull(habits);
        var chosen = ReadHabits(goal.CountedHabitsJson);
        var allFree = habits.All(h => h.IsFree);
        return new(
            [.. habits.Where(h => chosen?.Contains(h.HabitNodeId) ?? CountsUnasked(h.IsFree, allFree))],
            goal.RequiredCount is > 0 and var n ? n : null,
            chosen is not null);
    }

    /// <summary>Chi conta quando non si è scelto niente: ciò che ha un programma, o tutte se nessuna ce l'ha.</summary>
    public static bool CountsUnasked(bool isFree, bool everyoneIsFree) => !isFree || everyoneIsFree;

    public GroupGoalDay On(DateOnly day)
    {
        int open = 0, openDone = 0, done = 0;
        foreach (var h in Counted)
        {
            var isDone = h.Done.Contains(day);
            if (isDone) done++;
            if (!(h.IsFree ? !_whole && day >= h.StartsOn : h.Scheduled.Contains(day))) continue;
            open++;
            if (isDone) openDone++;
        }
        if (Required is not { } n) return new(openDone, open);
        // Fuori programma vale lo stesso, ma in un giorno di riposo solo se arriva da solo alla quantità chiesta.
        if (open == 0) return done >= n ? new(done, n) : default;
        return new(done, Math.Min(n, open));
    }

    /// <summary>Gli id salvati; null = nessuna scelta, cioè tutte.</summary>
    public static IReadOnlyList<Guid>? ReadHabits(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<Guid[]>(json); }
        catch (JsonException) { return null; }
    }

    public static string? WriteHabits(IReadOnlyCollection<Guid>? habits) => habits is null ? null : JsonSerializer.Serialize(habits);
}

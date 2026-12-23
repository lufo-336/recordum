#pragma warning disable CA1863 // CompositeFormat caching not worth complexity for low-frequency UI strings
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Services;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.Goals;

/// <summary>Un'abitudine del gruppo, da spuntare se conta per il suo obiettivo.</summary>
public sealed partial class GoalHabitViewModel(GroupHabit habit) : ObservableObject
{
    [ObservableProperty] private bool _counts;

    internal GroupHabit Habit => habit;
    public Guid HabitNodeId => habit.HabitNodeId;
    public string Name => habit.Name;
    public string ColorHex => habit.ColorHex;

    /// <summary>Il sottogruppo in cui sta; vuoto per una figlia diretta.</summary>
    public string Subgroup => habit.Subgroup ?? string.Empty;

    public string AccessibleName => habit.Subgroup is null ? Name : $"{Name}, {habit.Subgroup}";
}

/// <summary>Una voce di «Quante ne devi fare»; <paramref name="AtLeast"/> null = tutte.</summary>
public sealed record GoalHowMany(int? AtLeast)
{
    public static GoalHowMany All { get; } = new((int?)null);

    public string Label => AtLeast is { } n
        ? string.Format(CultureInfo.CurrentCulture, Strings.Editor_Goal_HowMany_AtLeast, n)
        : Strings.Editor_Goal_HowMany_All;
}

/// <summary>Quali abitudini di un gruppo contano per il suo obiettivo e quante ne servono in un giorno. Finché sono spuntate
/// tutte quelle con un programma non c'è una scelta, e contano anche le nuove; dalla prima tolta l'elenco è quello spuntato.
/// La regola con cui poi si contano i giorni è <see cref="GroupGoalRule"/>.</summary>
public sealed partial class GoalHabitsViewModel : ObservableObject
{
    private HashSet<Guid>? _chosen;   // null = nessuna scelta; tiene anche chi adesso non si vede (cestino, archivio)
    private int? _required;           // quello scelto, anche quando le spuntate sono di meno
    private bool _quiet;

    /// <summary>L'utente ha cambiato qualcosa.</summary>
    public event EventHandler? Changed;

    [ObservableProperty] private IReadOnlyList<GoalHabitViewModel> _items = [];
    [ObservableProperty] private IReadOnlyList<GoalHowMany> _howManyOptions = [GoalHowMany.All];
    [ObservableProperty] private GoalHowMany? _howMany = GoalHowMany.All;

    private int Ticked => Items.Count(i => i.Counts);

    /// <summary>Contano tutte, e conteranno anche quelle aggiunte dopo.</summary>
    public bool TakesNewOnes => _chosen is null;

    public bool ShowsHowMany => Ticked > 1;

    /// <summary>C'è una scelta, ma nel gruppo non ne resta nessuna.</summary>
    public bool IsMissing => _chosen is not null && Ticked == 0;

    public string NewOnesHelp => Items.Count == 0 && TakesNewOnes ? Strings.Editor_Goal_Habits_Empty
        : TakesNewOnes ? Strings.Editor_Goal_Habits_NewIn : Strings.Editor_Goal_Habits_NewOut;

    internal string? CountedJson => GroupGoalRule.WriteHabits(_chosen);
    internal int? Required => _required;

    /// <summary>Vero se un giorno vale solo quando è fatto tutto: il «giorno completo» del gruppo.</summary>
    internal bool IsWholeGroup => TakesNewOnes && Effective is null;

    /// <summary>La quantità che conta davvero: «almeno 2» di due spuntate è «tutte».</summary>
    private int? Effective => _required is { } n && n < Ticked ? n : null;

    /// <summary>La regola in parole, per la riga chiusa: «almeno 2 di 3».</summary>
    internal string Rule
    {
        get
        {
            if (IsMissing) return Strings.Editor_Goal_Rule_None;
            if (Effective is { } n) return Format(TakesNewOnes ? Strings.Editor_Goal_Rule_AtLeast : Strings.Editor_Goal_Rule_AtLeastChosen, n, Ticked);
            if (TakesNewOnes) return Strings.Editor_Goal_Rule_All;
            return Ticked == 1 ? Items.First(i => i.Counts).Name : Format(Strings.Editor_Goal_Rule_Chosen, Ticked);
        }
    }

    internal void Load(IReadOnlyList<GroupHabit> habits, string? countedJson, int? required)
    {
        _chosen = GroupGoalRule.ReadHabits(countedJson) is { } ids ? [.. ids] : null;
        _required = required is > 0 ? required : null;
        Show(habits);
    }

    /// <summary>Il gruppo è cambiato: l'elenco si rifà, le scelte restano. Uguale a prima = non si tocca niente.</summary>
    internal bool Refresh(IReadOnlyList<GroupHabit> habits)
    {
        if (habits.SequenceEqual(Items.Select(i => i.Habit))) return false;
        Show(habits);
        return true;
    }

    private void Show(IReadOnlyList<GroupHabit> habits)
    {
        foreach (var old in Items) old.PropertyChanged -= OnTicked;
        var everyoneIsFree = habits.All(h => h.IsFree);
        Items = [.. habits.Select(h => new GoalHabitViewModel(h)
        {
            Counts = _chosen?.Contains(h.HabitNodeId) ?? GroupGoalRule.CountsUnasked(h.IsFree, everyoneIsFree),
        })];
        foreach (var item in Items) item.PropertyChanged += OnTicked;
        ShowHowMany();
    }

    private void OnTicked(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(GoalHabitViewModel.Counts)) return;
        var everyoneIsFree = Items.All(i => i.Habit.IsFree);
        _chosen = Items.All(i => i.Counts == GroupGoalRule.CountsUnasked(i.Habit.IsFree, everyoneIsFree)) ? null
            : [.. Items.Where(i => i.Counts).Select(i => i.HabitNodeId), .. (_chosen ?? []).Except(Items.Select(i => i.HabitNodeId))];
        ShowHowMany();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // Le voci sono quante ne sono spuntate: un numero impossibile non si può scegliere.
    private void ShowHowMany()
    {
        _quiet = true;
        HowManyOptions = [GoalHowMany.All, .. Enumerable.Range(1, Math.Max(0, Ticked - 1)).Reverse().Select(n => new GoalHowMany(n))];
        HowMany = Effective is { } n ? new(n) : GoalHowMany.All;
        _quiet = false;
        OnPropertyChanged(nameof(HowMany));   // la casella ha appena cambiato elenco: rilegge la scelta anche se è la stessa
        OnPropertyChanged(nameof(ShowsHowMany));
        OnPropertyChanged(nameof(TakesNewOnes));
        OnPropertyChanged(nameof(NewOnesHelp));
    }

    partial void OnHowManyChanged(GoalHowMany? value)
    {
        if (_quiet) return;
        if (value is null) { ShowHowMany(); return; }   // una casella a cui cambia l'elenco scrive null
        if (value.AtLeast == Effective) return;
        _required = value.AtLeast;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string Format(string format, params object[] args) => string.Format(CultureInfo.CurrentCulture, format, args);
}

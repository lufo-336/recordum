#pragma warning disable CA1863 // CompositeFormat caching not worth complexity for low-frequency UI strings
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Goals;

namespace Recordum.Presentation.ViewModels.HabitEditor.Sections;

/// <summary>L'obiettivo in Configura: un traguardo, che cosa conta, in quanto tempo, un nome facoltativo. Esiste quando c'è un
/// traguardo sopra lo zero; svuotarlo (o «Togli l'obiettivo») lo toglie. Ciò che un periodo chiede (quanti giorni, le due date)
/// compare quando lo si sceglie.
/// <para>Un gruppo non si registra: il suo obiettivo dice quando un giorno vale (<see cref="Habits"/>: quali abitudini, quante) e
/// in quanti giorni deve succedere. Non c'è un numero da cui nasca da solo, quindi si accende con una casella
/// (<see cref="IsOn"/>) e parte già completo: tutte, ogni giorno.</para></summary>
public sealed partial class GoalSectionViewModel : SectionViewModelBase
{
    private readonly IGoalService _goals;
    private readonly IMetricDefinitionService? _metrics;
    private readonly IReferenceDataQueryService? _refData;
    private readonly IGroupHistoryQueryService? _groups;
    private Task _writes = Task.CompletedTask;
    private bool _loading;
    private int _refresh;
    private HabitNode? _node;
    private GoalMeasure _lastMeasure = GoalMeasure.Times;
    internal Guid NodeId => _node?.Id ?? Guid.Empty;

    public GoalSectionViewModel(IGoalService goals, IMetricDefinitionService? metrics = null, IReferenceDataQueryService? refData = null, IGroupHistoryQueryService? groups = null)
    {
        (_goals, _metrics, _refData, _groups) = (goals, metrics, refData, groups);
        Habits.Changed += (_, _) =>
        {
            NotifySummary();
            Save();
        };
    }

    public static IReadOnlyList<GoalPeriodChoice> Periods { get; } = Enum.GetValues<GoalPeriodChoice>();

    /// <summary>Solo per un gruppo: quali abitudini contano e quante ne servono.</summary>
    public GoalHabitsViewModel Habits { get; } = new();

    public override string Title => Strings.Editor_Section_Goal;

    public override string Summary
    {
        get
        {
            if (IsGroup) return IsOn ? GroupSummary() : Strings.Editor_Summary_NoGoal;
            if (TargetValue is not { } target || target <= 0) return Strings.Editor_Summary_NoGoal;
            return Named(Over(_lastMeasure.Write(target)));
        }
    }

    private string Named(string text) => string.IsNullOrWhiteSpace(GoalName) ? text : $"{GoalName} · {text}";

    private string GroupSummary()
    {
        if (!AsksTargetDays) return Named($"{Strings.Editor_GoalPeriod_EachDay} · {Habits.Rule}");
        var days = Over((Habits.IsWholeGroup ? GoalMeasure.CompleteDays : GoalMeasure.Days).Write(TargetValue ?? 0));
        return Named(Habits.IsWholeGroup ? days : $"{days} · {Habits.Rule}");
    }

    private string Over(string amount) => Period switch
    {
        // L'ultimo giorno da solo è ogni giorno (così si rilegge), e finché la casella è vuota i giorni non si dicono.
        GoalPeriodChoice.LastDays when RollingDays is null or <= 0 => amount,
        GoalPeriodChoice.LastDays when RollingDays > 1 => $"{amount} · {Lower(Format(Strings.Detail_GoalCard_Period_LastNDays, RollingDays))}",
        GoalPeriodChoice.LastDays or GoalPeriodChoice.EachDay => Format(Strings.Editor_Goal_PerDay, amount),
        GoalPeriodChoice.Dates => PeriodStart is { } s && PeriodEnd is { } e ? $"{amount} · {DayText.Range(s, e)}" : amount,
        _ => $"{amount} · {Lower(Strings.Detail_GoalCard_Period_AllTime)}",
    };

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowsFields), nameof(AsksTargetDays), nameof(CanRemoveHere))] private bool _isGroup;

    /// <summary>Solo per un gruppo: la casella che gli dà un obiettivo.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary), nameof(ShowsFields))] private bool _isOn;

    /// <summary>Il nome dato all'obiettivo; vuoto = quello dell'abitudine (<see cref="NamePlaceholder"/>), come nel creatore.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private string _goalName = string.Empty;
    [ObservableProperty] private string _namePlaceholder = string.Empty;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary), nameof(TargetUnit))] private decimal? _targetValue;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary), nameof(AsksDays), nameof(AsksDates), nameof(AsksTargetDays))] private GoalPeriodChoice _period;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private int? _rollingDays = 1;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private DateOnly? _periodStart;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private DateOnly? _periodEnd;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowsMeasures))] private IReadOnlyList<GoalMeasure> _measures = [GoalMeasure.Times];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary), nameof(TargetUnit))] private GoalMeasure? _measure = GoalMeasure.Times;

    /// <summary>Vero se nel DB c'è un obiettivo da poter togliere (anche quello di zero che la vecchia Configura creava da un nome solo).</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RemoveGoalCommand)), NotifyPropertyChangedFor(nameof(CanRemoveHere))] private bool _hasGoal;

    /// <summary>I campi si vedono sempre per un'abitudine, per un gruppo da quando ha un obiettivo.</summary>
    public bool ShowsFields => !IsGroup || IsOn;
    public bool CanRemoveHere => HasGoal && !IsGroup;

    /// <summary>Un gruppo con un periodo più lungo di un giorno vuole sapere in quanti giorni.</summary>
    public bool AsksTargetDays => IsGroup && Period != GoalPeriodChoice.EachDay;
    public bool ShowsMeasures => Measures.Count > 1;
    public bool AsksDays => Period == GoalPeriodChoice.LastDays;
    public bool AsksDates => Period == GoalPeriodChoice.Dates;
    public string TargetUnit => _lastMeasure.UnitFor(TargetValue);

    // Un'astinenza conta da sola i suoi giorni: di un obiettivo non mostra niente nessuna schermata.
    public override bool IsApplicable(NodeType node, HabitType? habit) => habit != HabitType.Resistance;

    public async Task LoadAsync(HabitNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        _refresh++;
        var isGroup = node.NodeType == NodeType.Group;
        var active = await _goals.GetActiveAsync(node.Id);
        var habits = await ListHabitsAsync(node);
        var measures = await ListMeasuresAsync(node, active?.ElementId);
        Quietly(() =>
        {
            _node = node;
            NamePlaceholder = node.Name;
            IsGroup = isGroup;
            HasGoal = active is not null;
            IsOn = isGroup && active is { TargetValue: > 0m };
            GoalName = active is null || active.Name == node.Name ? string.Empty : active.Name;
            TargetValue = active is { TargetValue: > 0m } ? active.TargetValue : null;
            (Period, RollingDays) = active is null ? (GoalPeriodChoice.EachDay, 1) : (GoalPeriods.Read(active.PeriodType, active.RollingDays), active.RollingDays);
            if (isGroup && Period == GoalPeriodChoice.EachDay) TargetValue = null;   // «ogni giorno» non chiede in quanti
            Habits.Load(habits, active?.CountedHabitsJson, active?.RequiredCount);
            (PeriodStart, PeriodEnd) = (active?.PeriodStart, active?.PeriodEnd);
            Measures = measures;
            // Un obiettivo scritto conta ciò che contava; uno nuovo parte da ciò che l'abitudine misura, come nel creatore.
            Measure = active is null ? measures[0] : measures.FirstOrDefault(m => m.MetricId == active.ElementId) ?? measures[^1];
        });
        NotifySummary();
    }

    /// <summary>Il gruppo è cambiato mentre Configura è aperta (un'abitudine nuova, spostata, rinominata): l'elenco lo segue, le
    /// scelte restano, e non si salva niente.</summary>
    public async Task RefreshHabitsAsync()
    {
        if (_node is not { NodeType: NodeType.Group } node) return;
        var turn = ++_refresh;
        var habits = await ListHabitsAsync(node);
        if (turn == _refresh && ReferenceEquals(node, _node) && Habits.Refresh(habits)) NotifySummary();
    }

    private async Task<IReadOnlyList<GroupHabit>> ListHabitsAsync(HabitNode node)
        => node.NodeType == NodeType.Group && _groups is not null ? await _groups.ListHabitsAsync(node.Id) : [];

    /// <summary>I campi dell'abitudine sono cambiati (Configura › Metriche): l'elenco si rilegge, l'obiettivo resta quello.</summary>
    public async Task RefreshMeasuresAsync()
    {
        if (_node is not { } node) return;
        var turn = ++_refresh;
        var kept = _lastMeasure.MetricId;
        var measures = await ListMeasuresAsync(node, kept);
        if (turn != _refresh || measures.SequenceEqual(Measures)) return;
        // Tolto il campo contato, con lui è andato via anche l'obiettivo.
        if (kept is not null && measures.All(m => m.MetricId != kept)) { await LoadAsync(node); return; }
        Quietly(() =>
        {
            Measures = measures;
            Measure = !HasGoal && kept is null ? measures[0] : measures.FirstOrDefault(m => m.MetricId == kept) ?? measures[^1];
        });
        NotifySummary();
    }

    private async Task<IReadOnlyList<GoalMeasure>> ListMeasuresAsync(HabitNode node, Guid? current)
    {
        if (node.NodeType == NodeType.Group) return [GoalMeasure.Days];
        if (_metrics is null || _refData is null) return [GoalMeasure.Times];
        var fields = await _metrics.ListByHabitAsync(node.Id);
        if (fields.Count == 0) return [GoalMeasure.Times];
        var units = await _refData.ListUnitsAsync();
        return [.. fields.OrderBy(f => f.SortOrder)
            .Select(f => (Field: f, Unit: f.UnitOfMeasureId is { } id ? units.FirstOrDefault(u => u.Id == id) : null))
            .Where(x => x.Field.Id == current || GoalMeasure.CanAddUp(x.Field, x.Unit))
            .Select(x => GoalMeasure.Of(x.Field, x.Unit)), GoalMeasure.Times];
    }

    private void Quietly(Action change)
    {
        var was = _loading;
        _loading = true;
        try { change(); }
        finally { _loading = was; }
    }

    // Ogni modifica scrive l'obiettivo intero dal suo stato in memoria: un periodo rifiutato non deve lasciare DB e schermata
    // divergenti (ck_goal_period_consistency). Una combinazione non valida è un errore del ViewModel, non un'eccezione del DB.
    private void Save()
    {
        if (_loading || NodeId == Guid.Empty || (IsGroup && !IsOn)) return;
        var target = IsGroup && !AsksTargetDays ? 1m : TargetValue ?? 0m;
        if (target == 0 && !IsGroup)
        {
            if (HasGoal) _ = RemoveAsync();
            else (Status, ErrorMessage) = (EditorStatus.Idle, null);
            return;
        }
        var problem = IsGroup && Habits.IsMissing ? Strings.Editor_Error_GoalHabits
            : IsGroup && target <= 0 ? Strings.Editor_Error_RollingDaysPositive
            : target < 0 ? Strings.Editor_Error_TargetNonNegative
            : AsksDays && RollingDays is null or <= 0 ? Strings.Editor_Error_RollingDaysPositive
            : AsksDates && (PeriodStart is null || PeriodEnd is null) ? Strings.Editor_Error_FixedDatesRequired
            : AsksDates && PeriodEnd < PeriodStart ? Strings.Editor_Error_FixedDatesOrder
            : null;
        if (problem is not null)
        {
            ErrorMessage = problem;
            Status = EditorStatus.Error;
            return;
        }
        var name = string.IsNullOrWhiteSpace(GoalName) ? NamePlaceholder : GoalName.Trim();
        var (type, days) = GoalPeriods.Write(Period, RollingDays);
        var (start, end) = AsksDates ? (PeriodStart, PeriodEnd) : (null, null);
        var metric = _lastMeasure.MetricId;
        var (counted, required) = IsGroup ? (Habits.CountedJson, Habits.Required) : (null, null);
        _ = WriteAsync(hasGoal: true, id => _goals.UpsertActiveAsync(id, g =>
        {
            (g.Name, g.TargetValue, g.ElementId) = (name, target, metric);
            if (metric is not null) g.BlockId = null;   // si conta una cosa sola (ck_goal_target)
            (g.PeriodType, g.PeriodStart, g.PeriodEnd, g.RollingDays) = (type, start, end, days);
            (g.CountedHabitsJson, g.RequiredCount) = (counted, required);
        }));
    }

    // Una scrittura alla volta, nell'ordine dei gesti: due spunte di fila non devono creare due obiettivi né salvare la prima per
    // ultima. Mentre aspetta si può aprire un'altra abitudine: si scrive su quella del gesto, e lo stato dell'altra non si tocca.
    private Task WriteAsync(bool hasGoal, Func<Guid, ValueTask> persist)
    {
        var (before, node) = (_writes, NodeId);
        return _writes = ApplyAsync(async () =>
        {
            await before;
            await persist(node);
            if (node == NodeId) HasGoal = hasGoal;
        });
    }

    /// <summary>Se l'obiettivo è andato via; null = nel frattempo la sezione è passata a un'altra abitudine.</summary>
    private async Task<bool?> RemoveAsync()
    {
        var node = NodeId;
        await WriteAsync(hasGoal: false, id => _goals.RemoveActiveAsync(id));
        return node == NodeId ? !HasGoal : null;
    }

    partial void OnIsOnChanged(bool value)
    {
        if (_loading) return;
        if (value) Save();
        else _ = TurnOffAsync();
    }

    // Spenta, le scelte restano in memoria: riaccesa per ripensamento, l'obiettivo è quello di prima.
    private async Task TurnOffAsync()
    {
        if (await RemoveAsync() == false) Quietly(() => IsOn = true);   // non riuscito: resta acceso, con l'errore accanto
    }

    [RelayCommand(CanExecute = nameof(HasGoal))]
    private async Task RemoveGoalAsync()
    {
        if (!HasGoal || NodeId == Guid.Empty) return;
        if (await RemoveAsync() != true) return;   // non riuscito: resta scritto com'era, con l'errore accanto
        Quietly(() =>
        {
            (GoalName, TargetValue, IsOn) = (string.Empty, null, false);
            (Period, RollingDays) = (GoalPeriodChoice.EachDay, 1);
            (PeriodStart, PeriodEnd, Measure) = (null, null, Measures[0]);
        });
        NotifySummary();
    }

    partial void OnGoalNameChanged(string value) => Save();
    partial void OnTargetValueChanged(decimal? value) => Save();
    partial void OnRollingDaysChanged(int? value) => Save();
    partial void OnPeriodStartChanged(DateOnly? value) => Save();
    partial void OnPeriodEndChanged(DateOnly? value) => Save();

    partial void OnPeriodChanged(GoalPeriodChoice value)
    {
        // «Negli ultimi giorni» nasce già completo: una settimana, da correggere nella casella che compare.
        if (!_loading && value == GoalPeriodChoice.LastDays && RollingDays is null or <= 1) Quietly(() => RollingDays = GoalPeriods.DefaultWindow);
        if (!_loading && AsksTargetDays && TargetValue is null or <= 0) Quietly(() => TargetValue = GoalPeriods.DefaultWindow);
        Save();
    }

    partial void OnMeasureChanged(GoalMeasure? value)
    {
        // Una casella a cui cambia l'elenco scrive null: la scelta non si perde.
        if (value is null) { Quietly(() => Measure = _lastMeasure); return; }
        _lastMeasure = value;
        Save();
    }

    private static string Format(string format, object value) => string.Format(CultureInfo.CurrentCulture, format, value);

    private static string Lower(string text) => text.Length == 0 ? text : char.ToLower(text[0], CultureInfo.CurrentCulture) + text[1..];
}

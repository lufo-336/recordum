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
/// compare quando lo si sceglie.</summary>
public sealed partial class GoalSectionViewModel(IGoalService goals, IMetricDefinitionService? metrics = null, IReferenceDataQueryService? refData = null) : SectionViewModelBase
{
    private static readonly GoalPeriodChoice[] ForHabits = Enum.GetValues<GoalPeriodChoice>();
    // Un gruppo conta giorni completi: «uno ogni giorno» non è un traguardo.
    private static readonly GoalPeriodChoice[] ForGroups = [GoalPeriodChoice.LastDays, GoalPeriodChoice.Dates, GoalPeriodChoice.AllTime];

    private readonly IGoalService _goals = goals;
    private bool _loading;
    private int _refresh;
    private HabitNode? _node;
    private GoalMeasure _lastMeasure = GoalMeasure.Times;
    internal Guid NodeId => _node?.Id ?? Guid.Empty;

    public override string Title => Strings.Editor_Section_Goal;

    public override string Summary
    {
        get
        {
            if (TargetValue is not { } target || target <= 0) return Strings.Editor_Summary_NoGoal;
            var amount = _lastMeasure.Write(target);
            var text = Period switch
            {
                GoalPeriodChoice.EachDay => Format(Strings.Editor_Goal_PerDay, amount),
                GoalPeriodChoice.LastDays => $"{amount} · {Lower(Format(Strings.Detail_GoalCard_Period_LastNDays, RollingDays ?? 0))}",
                GoalPeriodChoice.Dates => PeriodStart is { } s && PeriodEnd is { } e ? $"{amount} · {DayText.Range(s, e)}" : amount,
                _ => $"{amount} · {Lower(Strings.Detail_GoalCard_Period_AllTime)}",
            };
            return string.IsNullOrWhiteSpace(GoalName) ? text : $"{GoalName} · {text}";
        }
    }

    /// <summary>Il nome dato all'obiettivo; vuoto = quello dell'abitudine (<see cref="NamePlaceholder"/>), come nel creatore.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private string _goalName = string.Empty;
    [ObservableProperty] private string _namePlaceholder = string.Empty;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary), nameof(TargetUnit))] private decimal? _targetValue;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary), nameof(AsksDays), nameof(AsksDates))] private GoalPeriodChoice _period;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private int? _rollingDays = 1;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private DateOnly? _periodStart;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private DateOnly? _periodEnd;
    [ObservableProperty] private IReadOnlyList<GoalPeriodChoice> _periods = ForHabits;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowsMeasures))] private IReadOnlyList<GoalMeasure> _measures = [GoalMeasure.Times];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary), nameof(TargetUnit))] private GoalMeasure? _measure = GoalMeasure.Times;

    /// <summary>Vero se nel DB c'è un obiettivo da poter togliere (anche quello di zero che la vecchia Configura creava da un nome solo).</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RemoveGoalCommand))] private bool _hasGoal;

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
        var measures = await ListMeasuresAsync(node, active?.MetricDefinitionId);
        Quietly(() =>
        {
            _node = node;
            NamePlaceholder = node.Name;
            Periods = isGroup ? ForGroups : ForHabits;
            HasGoal = active is not null;
            GoalName = active is null || active.Name == node.Name ? string.Empty : active.Name;
            TargetValue = active is { TargetValue: > 0m } ? active.TargetValue : null;
            (Period, RollingDays) = active is null ? FirstPeriod(isGroup) : (GoalPeriods.Read(active.PeriodType, active.RollingDays), active.RollingDays);
            if (isGroup && Period == GoalPeriodChoice.EachDay) Period = GoalPeriodChoice.LastDays;
            (PeriodStart, PeriodEnd) = (active?.PeriodStart, active?.PeriodEnd);
            Measures = measures;
            // Un obiettivo scritto conta ciò che contava; uno nuovo parte da ciò che l'abitudine misura, come nel creatore.
            Measure = active is null ? measures[0] : measures.FirstOrDefault(m => m.MetricId == active.MetricDefinitionId) ?? measures[^1];
        });
        OnPropertyChanged(nameof(Period));   // una casella a cui cambia l'elenco perde la voce scelta, anche se il valore è lo stesso
        NotifySummary();
    }

    private static (GoalPeriodChoice, int?) FirstPeriod(bool isGroup) =>
        isGroup ? (GoalPeriodChoice.LastDays, GoalPeriods.DefaultWindow) : (GoalPeriodChoice.EachDay, 1);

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
        if (node.NodeType == NodeType.Group) return [GoalMeasure.CompleteDays];
        if (metrics is null || refData is null) return [GoalMeasure.Times];
        var fields = await metrics.ListByHabitAsync(node.Id);
        if (fields.Count == 0) return [GoalMeasure.Times];
        var units = await refData.ListUnitsAsync();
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
        if (_loading || NodeId == Guid.Empty) return;
        if (TargetValue is not { } target || target == 0)
        {
            if (HasGoal) _ = RemoveAsync();
            else (Status, ErrorMessage) = (EditorStatus.Idle, null);
            return;
        }
        var problem = target < 0 ? Strings.Editor_Error_TargetNonNegative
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
        _ = ApplyAsync(async () =>
        {
            await _goals.UpsertActiveAsync(NodeId, g =>
            {
                (g.Name, g.TargetValue, g.MetricDefinitionId) = (name, target, metric);
                (g.PeriodType, g.PeriodStart, g.PeriodEnd, g.RollingDays) = (type, start, end, days);
            });
            HasGoal = true;
        });
    }

    private Task RemoveAsync() => ApplyAsync(async () =>
    {
        await _goals.RemoveActiveAsync(NodeId);
        HasGoal = false;
    });

    [RelayCommand(CanExecute = nameof(HasGoal))]
    private async Task RemoveGoalAsync()
    {
        if (!HasGoal || NodeId == Guid.Empty) return;
        await RemoveAsync();
        if (HasGoal) return;   // non riuscito: resta scritto com'era, con l'errore accanto
        Quietly(() =>
        {
            (GoalName, TargetValue) = (string.Empty, null);
            (Period, RollingDays) = FirstPeriod(_node?.NodeType == NodeType.Group);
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

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Presentation.Charts;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.HabitScreen.Detail;

/// <summary>Il Dettaglio di un'abitudine: obiettivo, andamento, periodi, ore. Legge solo mentre lo si guarda: aprire un'abitudine
/// non paga ciò che nessuno ha chiesto di vedere.</summary>
public sealed partial class DetailViewModel : ObservableObject, IDisposable
{
    private readonly IGoalService _goals;
    private readonly IHabitConfigService _configs;
    private readonly IMetricDefinitionService _metrics;
    private readonly IReferenceDataQueryService _refData;
    private readonly IHabitStartQueryService? _starts;
    private readonly IClock _clock;
    private readonly List<IDisposable> _subs = [];

    // Il confine ricevuto dallo schermo: i pannelli lo prendono da qui, anche nelle riletture partite dal bus.
    private DayBoundary _day = DayBoundary.Utc;
    private DetailSubject? _subject;
    private bool _stale;
    private int _generation;

    [ObservableProperty] private HabitNode? _node;
    [ObservableProperty] private bool _showGoal;
    [ObservableProperty] private bool _showTrend;
    [ObservableProperty] private bool _showRuns;
    [ObservableProperty] private bool _showHours;

    public GoalProgressCardViewModel Goal { get; }
    public DetailTrendViewModel Trend { get; }
    public DetailRunsViewModel Runs { get; }
    public DetailHoursViewModel Hours { get; }

    /// <summary>Qualcuno lo sta guardando. Accenderlo non legge: chi apre la colonna chiama <see cref="RefreshAsync"/>.</summary>
    public bool IsOpen { get; set; }

    /// <summary>L'utente vuole mettere un obiettivo: si fa in Configura.</summary>
    public event EventHandler? GoalRequested;

    public DetailViewModel(
        IGoalService goals,
        IStreakAggregator streaks,
        IHabitSeriesQueryService series,
        IHourlyDistributionQueryService hourly,
        ICompletionService completions,
        IMetricDefinitionService metrics,
        IReferenceDataQueryService refData,
        IHabitConfigService configs,
        IAbstinenceService abstinence,
        IClock clock,
        IEventBus bus,
        ITickSourceFactory? ticks = null,
        IHabitStartQueryService? starts = null)
    {
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(bus);
        (_goals, _configs, _metrics, _refData, _starts, _clock) = (goals, configs, metrics, refData, starts, clock);
        Goal = new GoalProgressCardViewModel(goals, completions, metrics, refData, clock);
        Trend = new DetailTrendViewModel(series);
        Runs = new DetailRunsViewModel(streaks, abstinence, clock, ticks);
        Hours = new DetailHoursViewModel(hourly);
        Trend.RangeChanged += OnRangeChanged;
        // Una voce del diario è una registrazione: per il Dettaglio le note da sole non cambiano niente. I periodi di
        // un'astinenza non sono registrazioni: li rilegge lo schermo, che li ascolta già per la testa e la Cronologia.
        foreach (var e in new[] { WellKnownEvents.CompletionRecorded, WellKnownEvents.CompletionUpdated, WellKnownEvents.CompletionDeleted })
            _subs.Add(bus.SubscribeOnUi(e, OnCompletionEvent));
    }

    /// <summary>Questa è l'abitudine, e qualcosa di lei può essere cambiato: si legge subito, o quando la colonna si apre.</summary>
    public Task LoadAsync(HabitNode node, DayBoundary day, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (Node?.Id != node.Id) (ShowGoal, ShowTrend, ShowRuns, ShowHours) = (false, false, false, false);   // i pannelli di quella di prima
        (Node, _day, _stale) = (node, day, true);
        return RefreshAsync(ct);
    }

    /// <summary>Rilegge, se la colonna è aperta e c'è qualcosa di nuovo.</summary>
    public async Task RefreshAsync(CancellationToken ct = default)
    {
        if (!IsOpen || !_stale || Node is not { NodeType: NodeType.Habit } node) return;
        _stale = false;
        var generation = ++_generation;
        try
        {
            var config = await _configs.GetAsync(node.Id, ct).ConfigureAwait(true);
            var fields = await _metrics.ListByHabitAsync(node.Id, ct).ConfigureAwait(true);
            var units = await _refData.ListUnitsAsync(ct).ConfigureAwait(true);
            var scales = await _refData.ListScalesAsync(ct).ConfigureAwait(true);
            var goal = await _goals.GetActiveAsync(node.Id, ct).ConfigureAwait(true);
            var start = _starts is null ? _day.DayOf(node.CreatedAt) : await _starts.GetStartDayAsync(node.Id, ct).ConfigureAwait(true);
            if (generation != _generation) return;

            var type = node.HabitType ?? HabitType.Action;
            var (isAbstinence, isFree) = (type == HabitType.Resistance, config?.ScheduleType == ScheduleType.Free);
            var today = _day.Today(_clock);
            var subject = _subject = new DetailSubject(node, config, _day, start < today ? start : today, today,
                ChartMeasures.Of(type, config, fields, units, scales), isFree ? null : goal);
            if (isFree) Goal.Clear();
            await Task.WhenAll(
                isFree || isAbstinence ? Task.CompletedTask : Goal.LoadAsync(node, _day, start, ct),
                isAbstinence ? Task.CompletedTask : Trend.LoadAsync(subject, ct),
                isFree && !isAbstinence ? Task.CompletedTask : Runs.LoadAsync(subject, ct),
                isAbstinence ? Task.CompletedTask : ReadHoursAsync(subject, ct)).ConfigureAwait(true);
            if (generation != _generation) return;
            (ShowGoal, ShowTrend, ShowRuns, ShowHours) = (!isFree && !isAbstinence, !isAbstinence, !isFree || isAbstinence, !isAbstinence);
        }
        catch
        {
            if (generation == _generation) _stale = true;   // la prossima apertura riprova
            throw;
        }
    }

    // La finestra delle ore è quella dell'andamento, che la sa dopo aver ricevuto l'abitudine.
    private Task ReadHoursAsync(DetailSubject subject, CancellationToken ct = default)
        => Hours.LoadAsync(subject, Trend.WindowOf(subject), ct);

    private async void OnRangeChanged(object? sender, EventArgs e)
    {
        try { if (_subject is { } s && ShowHours) await ReadHoursAsync(s).ConfigureAwait(true); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Detail hours failed: {ex}"); }
    }

    private async void OnCompletionEvent(EventEnvelope envelope)
    {
        var habitId = envelope.Payload switch
        {
            CompletionRecordedPayload r => r.HabitNodeId,
            CompletionUpdatedPayload u => u.HabitNodeId,
            CompletionDeletedPayload d => d.HabitNodeId,
            _ => Guid.Empty,
        };
        if (Node is not { } node || habitId != node.Id) return;
        try { await LoadAsync(node, _day).ConfigureAwait(true); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Detail reload failed: {ex}"); }
    }

    [RelayCommand]
    private void SetGoal() => GoalRequested?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        Trend.RangeChanged -= OnRangeChanged;
        Runs.Dispose();
        foreach (var s in _subs) s.Dispose();
        _subs.Clear();
    }
}

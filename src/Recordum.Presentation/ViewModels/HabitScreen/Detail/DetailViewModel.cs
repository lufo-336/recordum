using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Presentation.Services;
using Recordum.Core.Time;

namespace Recordum.Presentation.ViewModels.HabitScreen.Detail;

public sealed partial class DetailViewModel : ObservableObject, IDisposable
{
    private readonly IGoalService _goals;
    private readonly IHabitConfigService _configs;
    private readonly List<IDisposable> _subs = [];

    [ObservableProperty] private HabitNode? _node;
    [ObservableProperty] private bool _isGroup;
    [ObservableProperty] private bool _isHabit;

    /// <summary>Completion-based charts (trend + hourly distribution) don't apply to Resistance
    /// abstinence habits (no completions), so they're hidden for them.</summary>
    [ObservableProperty] private bool _showCompletionCharts;

    /// <summary>Pannelli di serie (riepilogo + linea temporale): nascosti per frequenza Libera.</summary>
    [ObservableProperty] private bool _showStreakPanels = true;

    /// <summary>Scheda obiettivo: nascosta per frequenza Libera anche se un obiettivo resta salvato.</summary>
    [ObservableProperty] private bool _showGoal = true;

    public GoalProgressCardViewModel Goal { get; }
    public YearHeatmapViewModel YearHeatmap { get; }
    public StreakSummaryViewModel StreakSummary { get; }
    public StreakTimelineViewModel StreakTimeline { get; }
    public TrendChartViewModel Trend { get; }
    public HourlyHistogramViewModel Hourly { get; }

    public DetailViewModel(
        IGoalService goals,
        IStreakAggregator streaks,
        ITrendQueryService trend,
        IHourlyDistributionQueryService hourly,
        ICompletionService completions,
        IMetricDefinitionService metrics,
        IReferenceDataQueryService refData,
        IIntensityRampResolver ramp,
        IHabitConfigService configs,
        IAbstinenceService abstinence,
        IClock clock,
        IEventBus bus,
        ITickSourceFactory? ticks = null)
    {
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(bus);
        _goals = goals;
        _configs = configs;
        Goal = new GoalProgressCardViewModel(goals, completions, metrics, refData, clock);
        YearHeatmap = new YearHeatmapViewModel(completions, metrics, ramp, abstinence, clock);
        StreakSummary = new StreakSummaryViewModel(streaks, abstinence, clock, ticks);
        StreakTimeline = new StreakTimelineViewModel(streaks, clock);
        Trend = new TrendChartViewModel(trend, clock);
        Hourly = new HourlyHistogramViewModel(hourly, clock);
        Trend.RangeChanged += OnTrendRangeChanged;

        _subs.Add(bus.SubscribeOnUi(WellKnownEvents.CompletionRecorded, OnCompletionEvent));
        _subs.Add(bus.SubscribeOnUi(WellKnownEvents.CompletionUpdated, OnCompletionEvent));
        _subs.Add(bus.SubscribeOnUi(WellKnownEvents.CompletionDeleted, OnCompletionEvent));
        _subs.Add(bus.SubscribeOnUi(WellKnownEvents.NoteCreated, OnNoteEvent));
        _subs.Add(bus.SubscribeOnUi(WellKnownEvents.NoteUpdated, OnNoteEvent));
        _subs.Add(bus.SubscribeOnUi(WellKnownEvents.NoteDeleted, OnNoteEvent));
    }

    /// <summary>Il confine ricevuto dallo screen: i sei pannelli del Dettaglio lo prendono da qui,
    /// e i reload interni (eventi bus, cambio range) lo riusano invece di ricalcolarlo.</summary>
    private DayBoundary _day = DayBoundary.Utc;

    public async Task LoadAsync(HabitNode node, DayBoundary day, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        Node = node;
        _day = day;
        IsGroup = node.NodeType == NodeType.Group;
        IsHabit = node.NodeType == NodeType.Habit;
        ShowCompletionCharts = IsHabit && node.HabitType != HabitType.Resistance;
        if (IsGroup)
        {
            ShowStreakPanels = false;
            ShowGoal = true;
            await Goal.LoadAsync(node, day, ct).ConfigureAwait(true);
            return;
        }
        var config = await _configs.GetAsync(node.Id, ct).ConfigureAwait(true);
        var isFree = config?.ScheduleType == ScheduleType.Free;
        ShowStreakPanels = !isFree;
        ShowGoal = !isFree;
        var activeGoal = isFree ? null : await _goals.GetActiveAsync(node.Id, ct).ConfigureAwait(true);
        if (isFree)
        {
            Goal.Clear();
            StreakSummary.Clear();
            StreakTimeline.Runs.Clear();
        }
        await Task.WhenAll(
            isFree ? Task.CompletedTask : Goal.LoadAsync(node, day, ct),
            YearHeatmap.LoadAsync(node, config, activeGoal, day, ct),
            isFree ? Task.CompletedTask : StreakSummary.LoadAsync(node, day, ct),
            isFree ? Task.CompletedTask : StreakTimeline.LoadAsync(node, day, ct),
            Trend.LoadAsync(node, day, ct),
            Hourly.LoadAsync(node, day, ct)
        ).ConfigureAwait(true);
    }

    private async void OnTrendRangeChanged(object? sender, TrendRange range)
    {
        await Hourly.SetRangeAsync(range).ConfigureAwait(true);
    }

    private async void OnCompletionEvent(EventEnvelope envelope)
    {
        if (Node is null) return;
        Guid habitId = envelope.Payload switch
        {
            CompletionRecordedPayload r => r.HabitNodeId,
            CompletionUpdatedPayload u => u.HabitNodeId,
            CompletionDeletedPayload d => d.HabitNodeId,
            _ => Guid.Empty,
        };
        if (habitId != Node.Id) return;
        await LoadAsync(Node, _day).ConfigureAwait(true);
    }

    private async void OnNoteEvent(EventEnvelope envelope)
    {
        if (Node is null || !IsHabit || Node.HabitType != HabitType.Journal) return;
        Guid habitId = envelope.Payload switch
        {
            NoteCreatedPayload r => r.HabitNodeId,
            NoteUpdatedPayload u => u.HabitNodeId,
            NoteDeletedPayload d => d.HabitNodeId,
            _ => Guid.Empty,
        };
        if (habitId != Node.Id) return;
        await Task.WhenAll(Trend.LoadAsync(Node, _day), Goal.LoadAsync(Node, _day)).ConfigureAwait(true);
    }

    public void Dispose()
    {
        Trend.RangeChanged -= OnTrendRangeChanged;
        StreakSummary.Dispose(); // stops the abstinence live clock (its tick source)
        foreach (var s in _subs) s.Dispose();
        _subs.Clear();
    }
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.HabitEditor.Sections;

public sealed partial class TimerSectionViewModel(IHabitConfigService configs) : SectionViewModelBase
{
    public override string Title => Strings.Editor_Section_Timer;

    // GIO-21: ciò che sarebbe avanzato (riposo, richiesta automatica, obiettivo in secondi) si salva ma il timer non lo legge.
    public override bool HasAdvanced => false;

    public override string Summary => !HasIntegratedTimer ? Strings.Editor_Summary_Off
        : TimerMode == Recordum.Core.Bridge.TimerMode.Session ? Strings.Editor_TimerMode_Session
        : Strings.Editor_TimerMode_Stopwatch;

    /// <summary>Le modalità che si possono scegliere: quelle che il cronometro sa fare. Il conto alla rovescia e il «cronometro
    /// principale» si salvavano, ma il tempo saliva come sempre e l'obiettivo in secondi non lo leggeva nessuno.</summary>
    public static IReadOnlyList<TimerMode> Modes { get; } =
        [Recordum.Core.Bridge.TimerMode.Stopwatch, Recordum.Core.Bridge.TimerMode.Session];

    private readonly IHabitConfigService _configs = configs;
    private bool _loading;
    private bool _awaitsSegment;   // «A intervalli» scelto senza segmenti: si salva quando arriva il primo
    internal Guid NodeId { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary), nameof(AsksSegments))] private bool _hasIntegratedTimer;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary), nameof(AsksSegments))] private TimerMode? _timerMode;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private int? _timerTargetSeconds;
    [ObservableProperty] private bool _timerAutoPrompt;
    [ObservableProperty] private int? _restTimerSeconds;
    [ObservableProperty] private bool _sessionBaseTimer;
    [ObservableProperty] private int? _sessionCountdownSeconds;

    public ObservableCollection<SegmentRowViewModel> Segments { get; } = new();

    /// <summary>Solo «A intervalli» scorre i segmenti: è lì che si scrivono.</summary>
    public bool AsksSegments => HasIntegratedTimer && TimerMode == Recordum.Core.Bridge.TimerMode.Session;

    public async Task LoadAsync(HabitNode node, HabitConfig? cfg)
    {
        _loading = true;
        _awaitsSegment = false;
        try
        {
            NodeId = node.Id;
            HasIntegratedTimer = cfg?.HasIntegratedTimer ?? false;
            // Una modalità salvata che non è mai stata costruita fa il cronometro: si dice quello, senza riscriverla.
            TimerMode = cfg?.TimerMode is { } saved && !Modes.Contains(saved) ? Recordum.Core.Bridge.TimerMode.Stopwatch : cfg?.TimerMode;
            TimerTargetSeconds = cfg?.TimerTargetSeconds;
            TimerAutoPrompt = cfg?.TimerAutoPrompt ?? false;
            RestTimerSeconds = cfg?.RestTimerSeconds;
            SessionBaseTimer = cfg?.SessionBaseTimer ?? false;
            SessionCountdownSeconds = cfg?.SessionCountdownSeconds;

            Segments.Clear();
            foreach (var s in await _configs.ListSegmentsAsync(node.Id))
                Segments.Add(new SegmentRowViewModel(s, _configs));
        }
        finally { _loading = false; }
    }

    public override bool IsApplicable(NodeType node, HabitType? habit) =>
        node == NodeType.Habit && habit == HabitType.Counter;

    partial void OnHasIntegratedTimerChanged(bool value)
    {
        if (_loading || NodeId == Guid.Empty) return;
        if (value && TimerMode is null)
        {
            // Senza una modalità il cronometro non compare: accenderlo dà subito quello semplice.
            _loading = true;
            try { TimerMode = Recordum.Core.Bridge.TimerMode.Stopwatch; }
            finally { _loading = false; }
        }
        // La modalità salvata può essere quella degli intervalli messi da parte: vale quella a schermo, tranne «A intervalli» che aspetta il primo.
        var mode = _awaitsSegment ? Recordum.Core.Bridge.TimerMode.Stopwatch : TimerMode;
        _ = ApplyAsync(() => _configs.UpsertAsync(NodeId, c =>
        {
            c.HasIntegratedTimer = value;
            if (value) c.TimerMode = mode;
        }).AsTask());
    }

    partial void OnTimerModeChanged(TimerMode? value)
    {
        if (_loading || NodeId == Guid.Empty) return;
        if (value == Recordum.Core.Bridge.TimerMode.Session && Segments.Count == 0)
        {
            _awaitsSegment = true;
            ErrorMessage = Strings.Editor_Error_SessionRequiresSegment;
            Status = EditorStatus.Error;
            return;
        }
        _ = SaveModeAsync(value);
    }

    private Task SaveModeAsync(TimerMode? value)
    {
        _awaitsSegment = false;
        return ApplyAsync(() => _configs.UpsertAsync(NodeId, c =>
        {
            c.TimerMode = value;
            // Session implies SessionBaseTimer per data invariant (HabitConfigService.ValidateCrossFields).
            if (value == Recordum.Core.Bridge.TimerMode.Session) c.SessionBaseTimer = true;
        }).AsTask());
    }

    partial void OnTimerTargetSecondsChanged(int? value)
    {
        if (_loading || NodeId == Guid.Empty) return;
        _ = ApplyAsync(() => _configs.UpsertAsync(NodeId, c => c.TimerTargetSeconds = value).AsTask());
    }

    partial void OnTimerAutoPromptChanged(bool value)
    {
        if (_loading || NodeId == Guid.Empty) return;
        _ = ApplyAsync(() => _configs.UpsertAsync(NodeId, c => c.TimerAutoPrompt = value).AsTask());
    }

    partial void OnRestTimerSecondsChanged(int? value)
    {
        if (_loading || NodeId == Guid.Empty) return;
        _ = ApplyAsync(() => _configs.UpsertAsync(NodeId, c => c.RestTimerSeconds = value).AsTask());
    }

    partial void OnSessionBaseTimerChanged(bool value)
    {
        if (_loading || NodeId == Guid.Empty) return;
        _ = ApplyAsync(() => _configs.UpsertAsync(NodeId, c => c.SessionBaseTimer = value).AsTask());
    }

    partial void OnSessionCountdownSecondsChanged(int? value)
    {
        if (_loading || NodeId == Guid.Empty) return;
        _ = ApplyAsync(() => _configs.UpsertAsync(NodeId, c => c.SessionCountdownSeconds = value).AsTask());
    }

    [RelayCommand]
    private async Task AddSegmentAsync()
    {
        if (NodeId == Guid.Empty) return;
        var seg = new SegmentDefinition
        {
            Id = Guid.NewGuid(),
            HabitNodeId = NodeId,
            Name = Strings.Editor_Default_NewSegment,
            SortOrder = Segments.Count,
        };
        await ApplyAsync(() => _configs.AddSegmentAsync(NodeId, seg).AsTask());
        Segments.Add(new SegmentRowViewModel(seg, _configs));
        if (_awaitsSegment && TimerMode == Recordum.Core.Bridge.TimerMode.Session) await SaveModeAsync(TimerMode);
    }

    [RelayCommand]
    private async Task RemoveSegmentAsync(SegmentRowViewModel row)
    {
        if (row is null) return;
        await ApplyAsync(() => _configs.RemoveSegmentAsync(row.Id).AsTask());
        Segments.Remove(row);
        // Un timer a intervalli senza intervalli è un cronometro con un «Segmento successivo» che non va da nessuna parte.
        if (Segments.Count == 0 && TimerMode == Recordum.Core.Bridge.TimerMode.Session) TimerMode = Recordum.Core.Bridge.TimerMode.Stopwatch;
    }
}

public sealed partial class SegmentRowViewModel(SegmentDefinition seg, IHabitConfigService configs) : ObservableObject
{
    private readonly IHabitConfigService _configs = configs;
    public Guid Id { get; } = seg.Id;

    [ObservableProperty] private string _name = seg.Name;
    [ObservableProperty] private int _sortOrder = seg.SortOrder;

    partial void OnNameChanged(string value) => _ = _configs.UpdateSegmentAsync(Id, s => s.Name = value).AsTask();
    partial void OnSortOrderChanged(int value) => _ = _configs.UpdateSegmentAsync(Id, s => s.SortOrder = value).AsTask();
}

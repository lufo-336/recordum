using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.HomeRow;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Templates;
using Recordum.Presentation.ViewModels.Quick;

namespace Recordum.Presentation.ViewModels;

public sealed partial class HomeRowViewModel : ObservableObject
{
    private readonly IHabitNodeService _nodes;
    private readonly IPurgeService _purge;
    private readonly IConfirmationDialog? _confirm;
    private readonly IStreakAggregator? _streaks;
    private readonly IClock? _clock;
    private QuickActionHandlerSelector? _quickActionSelector;
    private string _originalName = string.Empty;

    /// <summary>
    /// Raised after an operation that changes this row's membership or position
    /// in the tree (soft-delete, archive, restore, purge, move, pin). The Home
    /// list listens and reloads so the change is reflected without a tab switch.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>Raised when the ▾/▸ toggle changes (HomeViewModel rebuilds the visible rows).</summary>
    public event EventHandler? ExpandToggled;

    partial void OnIsExpandedChanged(bool value) => ExpandToggled?.Invoke(this, EventArgs.Empty);

    public bool CanQuickAction => CurrentTab == HomeTab.Active && !IsGroup && HabitType is not null && _quickActionSelector is not null;

    /// <summary>Vero quando il contatore a sessioni espone il gesto separato ▶/■ sulla riga (solo su oggi).</summary>
    public bool ShowSessionToggle => CurrentTab == HomeTab.Active && !IsGroup
        && HabitType == Core.Bridge.HabitType.Counter && HasSessionTimer && RecordDay is null;

    /// <summary>Vero quando il pulsante singolo a destra fa il log rapido (tutto tranne le righe a sessioni su oggi,
    /// dove quel posto lo prende ▶/■ e il +1 sta sulla cella di oggi).</summary>
    public bool ShowQuickLogButton => CanQuickAction && !ShowSessionToggle;

    /// <summary>Vero quando il +1 si tocca sulla cella di oggi della striscia (riga a sessioni, giorno di oggi).</summary>
    public bool ShowTodayIncrement => ShowSessionToggle && CanQuickAction;

    /// <summary>Vero quando oggi ha zero sessioni registrate, o la striscia è nascosta da Configura: il +1 mostra il «+»
    /// centrato su un fondo pieno invece del «+» piccolo sopra una cella che non c'è.</summary>
    public bool TodayIncrementIsEmpty => _todaySessionCount == 0 || StripLength == HomeStrip.None;

    public bool CanSessionToggle => ShowSessionToggle && _quickActionSelector is not null;

    public QuickLogGlyph SessionToggleGlyph => IsSessionTimerRunning ? QuickLogGlyph.Stop : QuickLogGlyph.Play;

    /// <summary>Il nome del log rapido della riga per l'accessibilità (TEL5-22): senza, TalkBack leggeva il tipo dell'icona.</summary>
    public static string QuickLogName => Strings.Home_QuickAction;

    /// <summary>Il nome che legge l'accessibilità per ▶/■ (TEL5-22: senza, TalkBack leggeva il tipo dell'icona).</summary>
    public string SessionToggleName => IsSessionTimerRunning ? Strings.Sessions_Toggle_Stop : Strings.Sessions_Toggle_Start;

    private IRowSelectionHost? _selectionHost;
    public void AttachSelectionHost(IRowSelectionHost host) => _selectionHost = host;

    // Row actions go bulk when this row is part of a multi-selection (spec §C.3): the host
    // runs the op over every selected row with a single reload; otherwise fall through.
    private async Task<bool> HandledAsBulkAsync(RowBulkAction action)
        => _selectionHost is not null && await _selectionHost.TryBulkAsync(this, action);

    public void AttachQuickActionSelector(QuickActionHandlerSelector selector)
    {
        _quickActionSelector = selector;
        OnPropertyChanged(nameof(CanQuickAction));
        OnPropertyChanged(nameof(ShowQuickLogButton));
        OnPropertyChanged(nameof(ShowTodayIncrement));
        QuickActionCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanSessionToggle));
        SessionToggleCommand.NotifyCanExecuteChanged();
    }

    public Guid HabitNodeId { get; }
    public Guid? ParentId { get; }
    public string ColorHex { get; }
    /// <summary>Lucide icon resource key (e.g. "Icon.Heart"), or null/free-text for no icon.</summary>
    public string? Icon { get; }
    public HabitType? HabitType { get; }
    public bool IsGroup => HabitType is null;

    /// <summary>Contatore senza campi con un timer integrato (onda 5).</summary>
    public bool HasSessionTimer { get; }

    /// <summary>Il timer della sessione corre adesso.</summary>
    public bool IsSessionTimerRunning { get; }

    /// <summary>Frequenza «Libera» (solo storico): mai da fare, fuori dal progresso, niente serie.</summary>
    public bool IsFreeSchedule { get; }

    /// <summary>La testa accende ▶/■ sulla riga (<c>QuickActionOptions.SessionTimerFromHome</c>: mantenuto per compatibilità UI;
    /// dal Task 4 TEL5-1 sia +1 che ▶/■ vivono insieme su entrambe le teste).</summary>
    public bool SessionToggleFromHome { get; init; }

    /// <summary>L'icona del log rapido (+1 per tutti i contatori, compresi quelli a sessioni che hanno ▶/■ separato).</summary>
    public QuickLogGlyph QuickLogGlyph => HabitType switch
    {
        Core.Bridge.HabitType.Action => QuickLogGlyph.Check,
        Core.Bridge.HabitType.Counter => QuickLogGlyph.Plus,
        Core.Bridge.HabitType.State => QuickLogGlyph.Sliders,
        Core.Bridge.HabitType.Journal => QuickLogGlyph.Pen,
        Core.Bridge.HabitType.Resistance => QuickLogGlyph.RotateCcw,
        _ => QuickLogGlyph.None,
    };
    public int ChildCount { get; }
    public ImmutableArray<int> CompletionsLast7Days { get; }

    // ---- Onda 2.1: per-type key figure + strip (right zone of the row) ----

    /// <summary>The resolved key figure this row shows (per type + prefs). None for groups.</summary>
    public KeyFigureKind KeyFigureKind { get; }

    /// <summary>The resolved strip length. None hides the strip entirely.</summary>
    public HomeStrip StripLength { get; }

    /// <summary>Daily completion counts for the strip: every loaded day (14), empty for None.</summary>
    public ImmutableArray<int> StripCounts { get; }

    /// <summary>The fixed per-type strip visual (2.1-bis, spec wave-2 §1).</summary>
    public StripStyle StripVisual { get; }

    /// <summary>Le celle della striscia da scrivere (direzione visiva §5), allineate a <see cref="StripCounts"/>: dal più
    /// vecchio al più nuovo, oggi ultimo.</summary>
    public ImmutableArray<StripCell> StripCells { get; }

    /// <summary>Per-cell intensity 0..1, same slice as <see cref="StripCounts"/>: Bars/Ramp =
    /// day value ÷ period max (from <see cref="HomeTreeRow.ValuesLast14Days"/>); Squares/Dots/Band
    /// = binary done/covered. The strip control renders shape from <see cref="StripVisual"/> +
    /// these fractions.</summary>
    public ImmutableArray<double> StripFractions { get; }

    /// <summary>True when this row's key figure is the live abstinence clock (drives the shared ticker in Task 4).</summary>
    public bool IsResistanceClock => KeyFigureKind == KeyFigureKind.LiveClock;

    /// <summary>Vero quando la riga mostra il cronometro della sessione che corre adesso (non in pausa).</summary>
    public bool IsSessionClock =>
        KeyFigureKind == KeyFigureKind.SessionsToday
        && _cellBack == 0
        && _sessionTimerStartedAtMs is not null
        && _sessionTimerPausedAtMs is null;

    /// <summary>Unix-ms the open abstinence period started, when abstaining; else null. Feeds the live clock.</summary>
    public long? AbstinenceOpenSinceMs { get; }

    private readonly int _todaySessionCount;
    private readonly long _todaySessionSeconds;
    private readonly long? _sessionTimerStartedAtMs;
    private readonly long _sessionTimerAccumulatedPausedMs;
    private readonly long? _sessionTimerPausedAtMs;

    /// <summary>The displayed key figure text. Empty when there is nothing to show (hides the chip).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowKeyFigure))]
    private string _keyFigureText = string.Empty;

    /// <summary>True when a key-figure chip should render (non-group, non-None kind, non-empty text).</summary>
    public bool ShowKeyFigure => !IsGroup && KeyFigureKind != KeyFigureKind.None && !string.IsNullOrEmpty(KeyFigureText);

    /// <summary>True when the key figure is a zero-state (×0 streak, 0 counter total): the view
    /// mutes the chip instead of hiding it, so the row never reads as "empty" (A13a).</summary>
    [ObservableProperty] private bool _isKeyFigureZero;

    /// <summary>Visible children, populated by HomeViewModel.Rebuild (hierarchical view rendering).
    /// Empty for habits and for collapsed groups.</summary>
    public ObservableCollection<HomeRowViewModel> Children { get; } = new();

    /// <summary>True when expanded children are actually rendered (drives the group frame chrome).</summary>
    public bool HasVisibleChildren => Children.Count > 0;

    /// <summary>The frames of the expanded groups that cross this row, outermost first, for a view
    /// that draws the tree as one flat list (Avalonia, F1-PERF1). Set by HomeViewModel.Rebuild.</summary>
    public IReadOnlyList<GroupFrameSlice> FrameSlices { get; init; } = [];
    public DateTime? LastCompletionAt { get; }
    public bool IsCompletedToday { get; }

    /// <summary>Il giorno scelto nella Home ha una registrazione (per oggi è <see cref="IsCompletedToday"/>).</summary>
    public bool IsDoneOnDay { get; }

    /// <summary>Il log rapido di un'azione fatta nel giorno scelto si distingue da quello di una da fare (GIO-4). Gli
    /// altri tipi hanno un comando uguale ogni giorno (ricaduta, +, stato, matita).</summary>
    public bool IsQuickLogDone => HabitType == Core.Bridge.HabitType.Action && IsDoneOnDay;

    /// <summary>Il giorno che il log rapido passa all'handler: null = oggi, altrimenti il giorno scelto nella Home.</summary>
    public DateOnly? RecordDay { get; init; }

    // Di quante celle indietro sta il giorno scelto nella striscia di questa abitudine (0 = l'ultima).
    private readonly int _cellBack;

    /// <summary>Per un gruppo: quante abitudini discendenti sono completate oggi, e quante sono (direzione visiva §5).</summary>
    public int ChildrenDoneToday { get; private set; }

    /// <inheritdoc cref="ChildrenDoneToday"/>
    public int ChildrenTotal { get; private set; }

    /// <summary>"{0} di {1}" della riga del gruppo.</summary>
#pragma warning disable CA1863 // CompositeFormat caching not worth complexity for a once-per-rebuild group label
    public string GroupProgressText => string.Format(System.Globalization.CultureInfo.CurrentCulture,
        Resources.Strings.Home_Group_Progress, ChildrenDoneToday, ChildrenTotal);
#pragma warning restore CA1863

    /// <summary>Il conto "x di y" ha senso solo per un gruppo con abitudini, fra le Attive.</summary>
    public bool ShowGroupProgress => IsGroup && ChildrenTotal > 0 && CurrentTab == HomeTab.Active;

    internal void SetGroupProgress(int done, int total)
    {
        ChildrenDoneToday = done;
        ChildrenTotal = total;
        OnPropertyChanged(nameof(ChildrenDoneToday));
        OnPropertyChanged(nameof(ChildrenTotal));
        OnPropertyChanged(nameof(GroupProgressText));
        OnPropertyChanged(nameof(ShowGroupProgress));
    }
    public int IndentLevel { get; }

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPinned))]
    private PinScope _pinScope;

    /// <summary>True when the habit is pinned (Local or Global) — drives the row's pin glyph.</summary>
    public bool IsPinned => PinScope != PinScope.None;
    [ObservableProperty] private bool _isArchived;
    [ObservableProperty] private bool _isExpanded = true;
    [ObservableProperty] private bool _isRenaming;
    [ObservableProperty] private string _pendingName = string.Empty;
    [ObservableProperty] private bool _isSelected;

    /// <summary>True while a dragged row hovers this group's "into" zone (drop highlight).</summary>
    [ObservableProperty] private bool _isDropTarget;

    /// <summary>True for the row currently being dragged (drives the lifted/ghosted look).</summary>
    [ObservableProperty] private bool _isBeingDragged;

    /// <summary>Insertion indicator edge while a drag hovers this row (reorder affordance).</summary>
    [ObservableProperty] private RowDropEdge _dropEdge;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRenameMenu))]
    [NotifyPropertyChangedFor(nameof(ShowPinMenu))]
    [NotifyPropertyChangedFor(nameof(ShowArchive))]
    [NotifyPropertyChangedFor(nameof(ShowUnarchive))]
    [NotifyPropertyChangedFor(nameof(ShowSoftDelete))]
    [NotifyPropertyChangedFor(nameof(ShowRestore))]
    [NotifyPropertyChangedFor(nameof(ShowPurge))]
    [NotifyPropertyChangedFor(nameof(CanOpen))]
    [NotifyPropertyChangedFor(nameof(ShowBringBack))]
    [NotifyPropertyChangedFor(nameof(BringBackLabel))]
    [NotifyPropertyChangedFor(nameof(CanQuickAction))]
    [NotifyPropertyChangedFor(nameof(ShowQuickLogButton))]
    [NotifyPropertyChangedFor(nameof(ShowSessionToggle))]
    [NotifyPropertyChangedFor(nameof(ShowTodayIncrement))]
    [NotifyPropertyChangedFor(nameof(CanSessionToggle))]
    [NotifyCanExecuteChangedFor(nameof(QuickActionCommand))]
    [NotifyCanExecuteChangedFor(nameof(SessionToggleCommand))]
    private HomeTab _currentTab = HomeTab.Active;

    public bool ShowRenameMenu => CurrentTab != HomeTab.Trash;
    public bool ShowPinMenu    => CurrentTab == HomeTab.Active && !IsGroup;
    public bool ShowArchive    => CurrentTab == HomeTab.Active;
    public bool ShowUnarchive  => CurrentTab == HomeTab.Archived;
    public bool ShowSoftDelete => CurrentTab is HomeTab.Active or HomeTab.Archived;
    public bool ShowRestore    => CurrentTab == HomeTab.Trash;
    public bool ShowPurge      => CurrentTab == HomeTab.Trash;

    /// <summary>Di ciò che è nel cestino non c'è una schermata: prima si ripristina.</summary>
    public bool CanOpen => CurrentTab != HomeTab.Trash;

    /// <summary>Archivio e Cestino: al posto dei comandi per registrare la riga ha quello che la riporta in Home.</summary>
    public bool ShowBringBack => CurrentTab != HomeTab.Active;

    /// <summary>Archivio e Cestino: il più esterno dei suoi gruppi che sta nello stesso elenco. È lì per lui, e da sola non può tornare.</summary>
    public HomeTreeRow? BroughtBackWith { get; init; }

    /// <summary>Che cosa torna in Home da questa riga: lei, o il gruppo in cui è finita nell'elenco.</summary>
    public Guid BringBackTarget => BroughtBackWith?.HabitNodeId ?? HabitNodeId;

    public string RestoreLabel => LabelFor(Strings.Home_ContextMenu_Restore);
    public string UnarchiveLabel => LabelFor(Strings.Home_ContextMenu_Unarchive);
    public string BringBackLabel => ShowUnarchive ? UnarchiveLabel : RestoreLabel;

#pragma warning disable CA1863 // stringa localizzata, una volta per riga
    private string LabelFor(string alone) => BroughtBackWith is { } group
        ? string.Format(CultureInfo.CurrentCulture, Strings.Home_ContextMenu_RestoreGroup, group.Name)
        : alone;
#pragma warning restore CA1863

    public HomeRowViewModel(
        HomeTreeRow row, int indentLevel, IHabitNodeService nodes, IPurgeService purge,
        HabitUiPrefs? uiPrefs = null, IStreakAggregator? streaks = null, IClock? clock = null, int daysBack = 0,
        IConfirmationDialog? confirm = null)
    {
        _confirm = confirm;
        _nodes = nodes;
        _purge = purge;
        _streaks = streaks;
        _clock = clock;
        HabitNodeId = row.HabitNodeId;
        ParentId = row.ParentId;
        ColorHex = row.ColorHex;
        Icon = row.Icon;
        HabitType = row.HabitType;
        HasSessionTimer = row.HasSessionTimer;
        IsSessionTimerRunning = row.IsSessionTimerRunning;
        IsFreeSchedule = row.IsFreeSchedule;
        ChildCount = row.ChildCount;
        CompletionsLast7Days = row.CompletionsLast7Days;
        LastCompletionAt = row.LastCompletionAt;
        IsCompletedToday = row.IsCompletedToday;
        _cellBack = GroupProgress.CellBack(row, daysBack, clock);
        IsDoneOnDay = GroupProgress.HasEntryOn(row, _cellBack);
        _habitDay = row.HabitDay;
        _appDay = row.AppDay;
        RefreshDayLag();
        AbstinenceOpenSinceMs = row.AbstinenceOpenSinceMs;
        _todaySessionCount = row.TodaySessionCount;
        _todaySessionSeconds = row.TodaySessionSeconds;
        _sessionTimerStartedAtMs = row.SessionTimerStartedAtMs;
        _sessionTimerAccumulatedPausedMs = row.SessionTimerAccumulatedPausedMs;
        _sessionTimerPausedAtMs = row.SessionTimerPausedAtMs;
        IndentLevel = indentLevel;
        _name = row.Name;
        _originalName = row.Name;
        _pinScope = row.PinScope;
        _isArchived = row.IsArchived;

        // Resolve the per-type presentation (groups get None/None).
        if (HabitType is { } type)
        {
            KeyFigureKind = HomeRowPresentation.ResolveKeyFigure(type, uiPrefs, row.IsFreeSchedule, row.HasSessionTimer);
            StripLength = HomeRowPresentation.ResolveStrip(uiPrefs);
            StripVisual = HomeRowPresentation.ResolveStripStyle(type);
        }
        StripCounts = SliceStrip(row, StripLength);
        StripFractions = ComputeStripFractions(row);
        StripCells = ComputeStripCells(row);
        _keyFigureText = ComputeSynchronousKeyFigure(row);
        _isKeyFigureZero = !row.IsFreeSchedule && (
            (KeyFigureKind == KeyFigureKind.CounterTotal && DayCounterTotal(row) == 0m)
            || (KeyFigureKind == KeyFigureKind.SessionsToday && _cellBack == 0 && _todaySessionCount == 0 && _sessionTimerStartedAtMs is null));

        // Children are filled by Rebuild right after construction; keep the frame chrome in sync.
        Children.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasVisibleChildren));
    }

    private static ImmutableArray<int> SliceStrip(HomeTreeRow row, HomeStrip length)
    {
        if (length == HomeStrip.None) return ImmutableArray<int>.Empty;
        var src14 = row.CompletionsLast14Days.IsDefaultOrEmpty ? ImmutableArray<int>.Empty : row.CompletionsLast14Days;
        return length switch
        {
            // Tutti i giorni caricati: quanti se ne vedono lo decide la Home dalla larghezza (GIO-3).
            _ => src14.IsEmpty ? row.CompletionsLast7Days : src14,
        };
    }

    /// <summary>The glyphs of the strip: a check mark for yes/no types (Squares, Dots, Band), the day's value for counters
    /// and states (Bars, Ramp; a duration counter in minutes or hours), a middle dot for an empty day, "×" for the day of
    /// a lapse. Today is last.</summary>
    private ImmutableArray<StripCell> ComputeStripCells(HomeTreeRow row)
    {
        if (StripCounts.IsDefaultOrEmpty) return ImmutableArray<StripCell>.Empty;
        var n = StripCounts.Length;
        var values = row.ValuesLast14Days.IsDefaultOrEmpty || row.ValuesLast14Days.Length < n
            ? ImmutableArray<decimal?>.Empty : row.ValuesLast14Days[^n..];
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        var cells = ImmutableArray.CreateBuilder<StripCell>(n);
        for (var i = 0; i < n; i++)
        {
            var count = StripCounts[i];
            var value = values.IsEmpty ? null : values[i];
            var lapse = GroupProgress.IsLapseOn(row, n - 1 - i);
            var on = !lapse && (count > 0 || value is not null);
            string glyph;
            if (lapse) glyph = "×";
            else if (!on) glyph = "·";
            else if (StripVisual is StripStyle.Bars or StripStyle.Ramp)
            {
                var v = value ?? count;
                // Uno Stato e' una lettura, non una quantita': si arrotonda (1,37 → 1,4; 37,5 → 38), Compact poi non tronca piu'.
                if (row.StateScale is not null) v = Math.Round(v, Math.Abs(v) < 10m ? 1 : 0, MidpointRounding.AwayFromZero);
                glyph = row.TodayCounterIsDuration ? StripValueFormat.Duration(v, culture) : StripValueFormat.Compact(v, culture);
            }
            else glyph = "✓";
            cells.Add(new StripCell(glyph, on, i == n - 1, i == n - 1 - _cellBack, lapse));
        }
        return cells.MoveToImmutable();
    }

    /// <summary>Per-cell 0..1 intensity aligned with <see cref="StripCounts"/>. Value-driven styles
    /// (Bars, Ramp) normalize each day's value against the max of the visible slice; the binary
    /// styles map count&gt;0 (or band coverage) to 1.</summary>
    private ImmutableArray<double> ComputeStripFractions(HomeTreeRow row)
    {
        if (StripCounts.IsDefaultOrEmpty) return ImmutableArray<double>.Empty;

        // A State reads its intensity from where the value sits on its scale (0 on −3…+3 is the middle, a recorded 0
        // on 0…10 is intensity 0 but still a recorded cell: StripCells.On carries the presence).
        if (row.StateScale is { } scale && !row.ValuesLast14Days.IsDefaultOrEmpty)
            return ImmutableArray.CreateRange(row.ValuesLast14Days.Select(v => v is { } d ? ScaleText.Fraction(scale, d) : 0d));

        if (StripVisual is StripStyle.Bars or StripStyle.Ramp && !row.ValuesLast14Days.IsDefaultOrEmpty)
        {
            var values14 = row.ValuesLast14Days;
            var slice = values14;
            var max = slice.Max(v => v ?? 0m);
            if (max > 0m)
                return ImmutableArray.CreateRange(slice.Select(v => v is { } d && d > 0m ? (double)(d / max) : 0d));
            // fall through: no values in the window → binary from counts below
        }

        return ImmutableArray.CreateRange(StripCounts.Select(c => c > 0 ? 1d : 0d));
    }

    /// <summary>Builds the key-figure text for the kinds whose value is already in the DTO.
    /// Streak (and any future async kind) stays empty here and is filled by <see cref="LoadKeyFigureAsync"/>.</summary>
    private string ComputeSynchronousKeyFigure(HomeTreeRow row) => KeyFigureKind switch
    {
        KeyFigureKind.DoneToday or KeyFigureKind.JournalToday => IsDoneOnDay ? "✓" : "—",
        KeyFigureKind.CounterTotal => FormatCounterTotal(row, DayCounterTotal(row)),
        KeyFigureKind.StateValue when _cellBack > 0 => StateText(row, GroupProgress.ValueOn(row, _cellBack)),
        KeyFigureKind.StateValue => StateText(row, row.TodayStateValue),
        KeyFigureKind.JournalEntriesWeek => (row.JournalEntriesThisWeek ?? 0) > 0
#pragma warning disable CA1863 // CompositeFormat caching not worth it for a once-per-build UI string
            ? string.Format(CultureInfo.CurrentCulture, Strings.Home_KeyFigure_EntriesWeek, row.JournalEntriesThisWeek)
#pragma warning restore CA1863
            : string.Empty,
        KeyFigureKind.LiveClock => FormatClock(),
        KeyFigureKind.LastSeen => FormatLastSeen(row),
        KeyFigureKind.SessionsToday => _cellBack == 0
            ? (_sessionTimerStartedAtMs is not null ? FormatSessionClock() : FormatSessionsCompact(_todaySessionCount, _todaySessionSeconds))
            : FormatSessionsCompact(GroupProgress.CountOn(row, _cellBack), 0),
        _ => string.Empty, // Streak / None: async or nothing
    };

    private string FormatSessionClock()
    {
        if (_sessionTimerStartedAtMs is not { } startedAtMs) return string.Empty;
        var referenceMs = _sessionTimerPausedAtMs ?? _clock?.UtcNowMs ?? startedAtMs;
        var totalSeconds = Math.Max(0, referenceMs - startedAtMs - _sessionTimerAccumulatedPausedMs) / 1000;
        long h = totalSeconds / 3600, m = totalSeconds % 3600 / 60, s = totalSeconds % 60;
        var inv = CultureInfo.InvariantCulture;
        return h > 0
            ? string.Create(inv, $"● {h}h{m:00}")
            : string.Create(inv, $"● {m}:{s:00}");
    }

    /// <summary>Il riassunto corto della riga Home (mockup R1, Task 5; TEL5-19): «3 · 4 h 10», «2 · 40 min», «1 · 14 s», «1», «0». A 360 px la forma
    /// lunga di <see cref="FormatSessionsSummary"/> schiacciava il nome e spingeva ▶/■ fuori dallo schermo.</summary>
    internal static string FormatSessionsCompact(int count, long totalSeconds)
    {
        var inv = CultureInfo.InvariantCulture;
        if (count <= 0) return "0";
        if (totalSeconds <= 0) return count.ToString(inv);
        long h = totalSeconds / 3600, m = totalSeconds % 3600 / 60;
        var duration = h > 0
            ? (m > 0 ? string.Create(inv, $"{h} h {m:00}") : string.Create(inv, $"{h} h"))
            : m > 0 ? string.Create(inv, $"{m} min") : string.Create(inv, $"{totalSeconds} s");
        return string.Create(inv, $"{count} · {duration}");
    }

    internal static string FormatSessionsSummary(int count, long totalSeconds)
    {
        if (count <= 0) return Strings.Sessions_Count_None;
#pragma warning disable CA1863
        var countText = count == 1
            ? Strings.Sessions_Count_One
            : string.Format(CultureInfo.CurrentCulture, Strings.Sessions_Count_Many, count);
#pragma warning restore CA1863
        if (totalSeconds <= 0) return countText;
        var clamped = (int)Math.Min(int.MaxValue, totalSeconds);
        return $"{countText} · {DurationFormat.FormatWords(clamped)}";
    }

    private string FormatLastSeen(HomeTreeRow row)
    {
        if (row.LastCompletionAt is not { } at) return Strings.Home_KeyFigure_LastSeen_Never;
        if (_clock is null) return string.Empty;
        var boundary = row.HabitDay ?? row.AppDay ?? DayBoundary.Utc;
        var today = boundary.Today(_clock);
        var lastDay = at.Kind == DateTimeKind.Local
            ? boundary.DayOf(new DateTimeOffset(at))
            : boundary.DayOf(at);
        return LastSeenFormat.Format(today, lastDay);
    }

    /// <summary>The reading of a State value: the scale's name (or "name · number"), else the bare number.</summary>
    private static string StateText(HomeTreeRow row, decimal? v) =>
        v is not { } d ? string.Empty
        : row.StateScale is { } scale ? ScaleText.Short(scale, d)
        : d.ToString("0.##", CultureInfo.CurrentCulture);

    /// <summary>Il totale del contatore nel giorno scelto, nell'unità della metrica. I valori dei giorni passati sono grezzi
    /// (secondi, per una durata) e si convertono come la query converte quello di oggi; un contatore senza metriche conta
    /// le registrazioni.</summary>
    private decimal DayCounterTotal(HomeTreeRow row)
    {
        if (_cellBack == 0) return row.TodayCounterTotal ?? 0m;
        if (row.ValuesLast14Days.IsDefaultOrEmpty) return GroupProgress.CountOn(row, _cellBack);
        return Recordum.Core.Formatting.SecondsDisplay.ConvertTotal(
            GroupProgress.ValueOn(row, _cellBack) ?? 0m, row.TodayCounterIsDuration, row.TodayCounterUnitCode);
    }

    private static string FormatCounterTotal(HomeTreeRow row, decimal total)
    {
        // A duration total that no time unit converted is still raw seconds: show it as h:mm:ss so the
        // row agrees with the records list, and skip the unit label (the format carries the meaning).
        if (CounterTotalDisplay.AsRawDuration(row.TodayCounterIsDuration, row.TodayCounterUnitCode, total) is { } duration)
            return duration;
        var value = total.ToString("0.##", CultureInfo.CurrentCulture);
        var label = row.TodayCounterUnitCode is { Length: > 0 } code
            ? UnitLabel.For(code, row.TodayCounterUnitSymbol, row.TodayCounterUnitName ?? code, row.TodayCounterUnitIsOfficial)
            : null;
        return UnitLabel.WithValue(value, label);
    }

    /// <summary>Current elapsed-abstinence display, computed from the open-period start and the clock.
    /// Recomputed on each shared-timer tick (Task 4). Seconds are shown so the in-row clock visibly
    /// ticks (consistent with the U9.1 detail/quick-add stopwatch). Empty when not currently abstaining.</summary>
    private string FormatClock()
    {
        if (AbstinenceOpenSinceMs is not { } sinceMs || _clock is null) return string.Empty;
        var elapsed = _clock.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(sinceMs);
        return DurationFormat.FormatStopwatch(elapsed);
    }

    private readonly DayBoundary? _habitDay, _appDay;

    /// <summary>Vero se il giorno di questa abitudine finisce più tardi di quello dell'app: solo allora la riga può dire "reset"
    /// e vale la pena registrarla al battito.</summary>
    public bool TracksDayLag => _habitDay is { } h && _appDay is { } a && h.ResetTime > a.ResetTime;

    /// <summary>Vero finché il giorno dell'abitudine è prima di quello dell'app: l'ultima casella è ancora ieri.</summary>
    [ObservableProperty] private bool _isDayBehindApp;

#pragma warning disable CA1863 // stringa localizzata che cambia con la cultura
    /// <summary>"reset 5:00" mentre <see cref="IsDayBehindApp"/>, altrimenti null.</summary>
    public string? ResetPendingText => IsDayBehindApp ? string.Format(CultureInfo.CurrentCulture, Resources.Strings.Home_Row_ResetPending, ResetTimeText) : null;

    public string? ResetPendingTip => IsDayBehindApp ? string.Format(CultureInfo.CurrentCulture, Resources.Strings.Home_Row_ResetPending_Tip, ResetTimeText) : null;

#pragma warning restore CA1863

    private string ResetTimeText => (_habitDay?.ResetTime ?? default).ToString("t", CultureInfo.CurrentCulture);

    /// <summary>Rilegge se il giorno dell'abitudine è ancora indietro. Chiamata dal battito della Home, senza ricaricare.</summary>
    public void RefreshDayLag()
    {
        var behind = TracksDayLag && _clock is not null && _habitDay!.Today(_clock) < _appDay!.Today(_clock);
        if (behind == IsDayBehindApp) return;
        IsDayBehindApp = behind;
        OnPropertyChanged(nameof(ResetPendingText));
        OnPropertyChanged(nameof(ResetPendingTip));
    }

    /// <summary>Recomputes the live abstinence or running session clock text. Called by the shared Home ticker each second.</summary>
    public void RefreshClock()
    {
        if (KeyFigureKind == KeyFigureKind.LiveClock)
            KeyFigureText = FormatClock();
        else if (IsSessionClock)
            KeyFigureText = FormatSessionClock();
    }

    /// <summary>Computes the off-critical-path key figures (currently: Streak) after the row is rendered.
    /// No-op for the synchronous kinds. Safe to call in parallel for the visible rows.</summary>
    public async Task LoadKeyFigureAsync(DayBoundary day, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(day);
        if (KeyFigureKind != KeyFigureKind.Streak || _streaks is null || _clock is null) return;
        var today = day.Today(_clock);
        var runs = await _streaks.GetHistoryAsync(HabitNodeId, today.AddYears(-1), today, ct).ConfigureAwait(true);
        var length = runs.FirstOrDefault(r => r.IsCurrent)?.Length ?? 0;
        // Zero-state shows a muted ×0 instead of hiding the chip: an empty right zone made the
        // row read as broken during author verification (A13a, 2.1-bis).
#pragma warning disable CA1863 // CompositeFormat caching not worth it for a once-per-load UI string
        KeyFigureText = string.Format(CultureInfo.CurrentCulture, Strings.Home_KeyFigure_Streak, length);
#pragma warning restore CA1863
        IsKeyFigureZero = length == 0;
    }

    [RelayCommand]
    private void BeginRename()
    {
        if (!ShowRenameMenu) return;
        PendingName = Name;
        IsRenaming = true;
    }

    [RelayCommand]
    private async Task CommitRenameAsync()
    {
        if (!IsRenaming) return;
        var newName = PendingName?.Trim();
        // La casella si chiude prima di scrivere: salvare ricarica l'elenco, la casella che sparisce perde il fuoco e confermerebbe
        // una seconda volta a metà del ricaricamento, lasciando la Home vuota.
        IsRenaming = false;
        if (string.IsNullOrEmpty(newName) || newName == _originalName) return;
        try
        {
            await _nodes.UpdateAsync(HabitNodeId, n => n.Name = newName);
            _originalName = newName;
            Name = newName;
        }
        catch
        {
            Name = _originalName;
        }
    }

    [RelayCommand]
    private void CancelRename()
    {
        IsRenaming = false;
        PendingName = string.Empty;
    }

    [RelayCommand]
    private async Task SetPinScopeAsync(PinScope scope)
    {
        if (PinScope == scope) return;
        await _nodes.SetPinScopeAsync(HabitNodeId, scope);
        PinScope = scope;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task ArchiveAsync()
    {
        if (await HandledAsBulkAsync(RowBulkAction.Archive)) return;
        await _nodes.SetArchivedAsync(HabitNodeId, true);
        IsArchived = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task UnarchiveAsync()
    {
        if (await HandledAsBulkAsync(RowBulkAction.Unarchive)) return;
        await _nodes.SetArchivedAsync(BringBackTarget, false);
        IsArchived = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task SoftDeleteAsync()
    {
        if (await HandledAsBulkAsync(RowBulkAction.SoftDelete)) return;
        await _nodes.SoftDeleteAsync(HabitNodeId);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task RestoreAsync()
    {
        if (await HandledAsBulkAsync(RowBulkAction.Restore)) return;
        await _nodes.RestoreAsync(BringBackTarget);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private Task BringBackAsync() => ShowUnarchive ? UnarchiveAsync() : RestoreAsync();

    [RelayCommand]
    private async Task PurgeAsync()
    {
        if (await HandledAsBulkAsync(RowBulkAction.Purge)) return;
        if (!await ConfirmPurgeAsync(_confirm, IsGroup ? Strings.Home_Confirm_PurgeGroupMessage : Strings.Home_Confirm_PurgeMessage, Name)) return;
        await _purge.PurgeSubtreeAsync(HabitNodeId);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Cancellare per sempre si chiede sempre: senza un modo di chiedere, la risposta è no.</summary>
    internal static async Task<bool> ConfirmPurgeAsync(IConfirmationDialog? confirm, string message, object what) => confirm is not null
        && await confirm.ConfirmAsync(Strings.Home_Confirm_PurgeTitle, string.Format(CultureInfo.CurrentCulture, message, what), Strings.Confirm_Delete);

    public event EventHandler<QuickActionExecutedEventArgs>? QuickActionExecuted;

    [RelayCommand(CanExecute = nameof(CanQuickAction))]
    private async Task QuickActionAsync(CancellationToken ct)
    {
        if (_quickActionSelector is null || HabitType is null) return;
        var handler = _quickActionSelector.For(HabitType.Value);
        if (handler is null) return;
        var result = await handler.ExecuteAsync(HabitNodeId, RecordDay, ct).ConfigureAwait(true);
        QuickActionExecuted?.Invoke(this, new QuickActionExecutedEventArgs(HabitNodeId, result));
    }

    [RelayCommand(CanExecute = nameof(CanSessionToggle))]
    private async Task SessionToggleAsync(CancellationToken ct)
    {
        if (!CanSessionToggle) return;
        if (_quickActionSelector!.For(Core.Bridge.HabitType.Counter) is not CounterQuickActionHandler handler) return;
        var result = await handler.ToggleSessionTimerAsync(HabitNodeId, RecordDay, ct).ConfigureAwait(true);
        QuickActionExecuted?.Invoke(this, new QuickActionExecutedEventArgs(HabitNodeId, result));
    }

    public async Task MoveToAsync(Guid? newParent)
    {
        await _nodes.MoveAsync(HabitNodeId, newParent);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

public sealed class QuickActionExecutedEventArgs(Guid habitNodeId, QuickActionResult result) : EventArgs
{
    public Guid HabitNodeId { get; } = habitNodeId;

    /// <summary>Che cosa ha fatto il tocco, con ciò che "Annulla" deve togliere (onda 5).</summary>
    public QuickActionResult Result { get; } = result ?? throw new ArgumentNullException(nameof(result));

    /// <summary>Vero se il tocco è bastato; falso se serve il foglio o la schermata.</summary>
    public bool Recorded => Result.Handled;
}

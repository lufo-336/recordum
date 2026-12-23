using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Charts;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.Charts;

/// <summary>Il modulo di un grafico, nuovo o da cambiare: si sceglie a sinistra e si vede subito a destra. Niente si scrive
/// finché non si preme Salva.</summary>
public sealed partial class ChartBuilderViewModel : ObservableObject, IDisposable
{
    private readonly IChartService _charts;
    private readonly IHabitTreeQueryService _tree;
    private readonly ChartComposer _composer;
    private readonly IResetTimeResolver _resetTimes;
    private readonly IClock _clock;
    // Un'anteprima per raffica di modifiche. Null = nessun orologio: chi prova chiama RefreshPreviewAsync.
    private readonly ITickSource? _tick;

    private Guid? _editingId;
    private DateOnly _today;
    private bool _proposing;          // è l'app che scrive il tipo o il raggruppamento, non l'utente
    private bool _kindChosen, _spanChosen;
    private int _generation;

    /// <summary>Il nome dato dall'utente; vuoto = <see cref="AutoName"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private string _name = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesSpan))]
    private ChartKind _kind = ChartKind.Bar;

    [ObservableProperty] private SeriesSpan _span = SeriesSpan.Week;
    [ObservableProperty] private DateOnly? _from;
    [ObservableProperty] private DateOnly? _to;
    [ObservableProperty] private string? _errorMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustom))]
    private ChartPeriod _period = ChartPeriod.Days90;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNew))]
    private bool _isEditing;

    /// <summary>Il grafico come verrebbe salvato adesso; null senza un'abitudine scelta.</summary>
    [ObservableProperty] private ChartPicture? _preview;

    public ChartBuilderViewModel(IChartService charts, IHabitTreeQueryService tree, ChartComposer composer, IResetTimeResolver resetTimes, IClock clock, ITickSourceFactory? ticks = null)
    {
        (_charts, _tree, _composer, _resetTimes, _clock) = (charts, tree, composer, resetTimes, clock);
        _tick = ticks?.Create(TimeSpan.FromMilliseconds(250));
        if (_tick is not null) _tick.Tick += OnTick;
    }

    public ObservableCollection<ChartSeriesRowViewModel> Series { get; } = [];

    /// <summary>Le abitudini, senza i gruppi; null finché non si sono lette.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoHabits))]
    private IReadOnlyList<HomeTreeRow>? _habits;

    public bool IsNew => !IsEditing;

    /// <summary>Una torta dice il totale del periodo: giorni, settimane e mesi non c'entrano.</summary>
    public bool UsesSpan => Kind != ChartKind.Pie;

    public bool HasNoHabits => Habits is { Count: 0 };
    public bool IsCustom => Period == ChartPeriod.Custom;
    public bool CanRemoveSeries => Series.Count > 1;

    /// <summary>Il nome del grafico se l'utente non ne scrive uno: ciò che mostra.</summary>
    public string AutoName => string.Join(", ", Series.Select(r => string.IsNullOrWhiteSpace(r.Label) ? r.AutoName : r.Label.Trim()).Where(n => n.Length > 0).Distinct());

    /// <summary>Come si chiamerà il grafico salvato adesso.</summary>
    public string Title => string.IsNullOrWhiteSpace(Name) ? AutoName : Name.Trim();

    public bool CanSave => Series.Any(r => r.HasHabit);

    /// <summary>L'ultima anteprima partita.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    public event EventHandler<Guid>? Saved;
    public event EventHandler? Cancelled;

    // ---- aprire ----

    public Task LoadNewAsync(CancellationToken ct = default) => OpenAsync(null, ct);

    public async Task LoadAsync(Guid chartId, CancellationToken ct = default)
        => await OpenAsync(await _charts.GetAsync(chartId, ct).ConfigureAwait(true), ct).ConfigureAwait(true);

    private async Task OpenAsync(Chart? chart, CancellationToken ct)
    {
        var config = chart is null ? new ChartConfig(Bucket: "weekly") : ChartConfig.Parse(chart.ConfigJson);
        _editingId = chart?.Id;
        IsEditing = chart is not null;
        _generation++;
        Preview = null;
        ErrorMessage = null;
        foreach (var row in Series) row.Changed -= OnRowChanged;
        Series.Clear();
        Propose(() =>
        {
            Name = chart?.Name ?? "";
            Kind = chart is null ? ChartKind.Bar : ChartKindParser.Parse(chart.ChartType);
            Period = ChartTokens.Period(config.Range);
            Span = ChartTokens.Span(config.Bucket);
            (From, To) = (Day(config.FromIso), Day(config.ToIso));
        });
        _kindChosen = _spanChosen = chart is not null;

        var saved = chart?.Series.OrderBy(s => s.SortOrder).ToList() ?? [];
        // Una riga vuota c'è sempre: senza, non si capisce dove si sceglie l'abitudine.
        foreach (var s in saved.DefaultIfEmpty()) AddRow(s);
        try
        {
            _today = (await _resetTimes.GetAppDayBoundaryAsync(ct).ConfigureAwait(true)).Today(_clock);
            Habits = [.. (await _tree.GetHomeTreeAsync(ct).ConfigureAwait(true)).Where(r => r.HabitType is not null)];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Habits = null;
            ErrorMessage = Strings.Charts_Builder_HabitsLoadError;
            return;
        }
        foreach (var row in Series) row.AvailableHabits = Habits;
        for (var i = 0; i < saved.Count && i < Series.Count; i++) await Series[i].RestoreAsync(ChartComposer.MeasureKey(config, saved[i])).ConfigureAwait(true);
    }

    private static DateOnly? Day(string? iso) => DateOnly.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    // ---- le righe ----

    [RelayCommand]
    private void AddSeries() => AddRow(null);

    private void AddRow(ChartSeries? saved)
    {
        var row = new ChartSeriesRowViewModel(Habits ?? [], _composer.MeasuresAsync, saved)
        {
            Taken = me => Series.Where(r => r != me && r.SelectedHabit?.HabitNodeId == me.SelectedHabit?.HabitNodeId).Select(r => r.SelectedMeasure).OfType<ChartMeasure>(),
        };
        row.Changed += OnRowChanged;
        Series.Add(row);
        OnRowChanged(row, EventArgs.Empty);
    }

    [RelayCommand]
    private void RemoveSeries(ChartSeriesRowViewModel row)
    {
        if (row is null || !Series.Remove(row)) return;
        row.Changed -= OnRowChanged;
        OnRowChanged(row, EventArgs.Empty);
    }

    private void OnRowChanged(object? sender, EventArgs e)
    {
        // Un peso è un punto su una linea, i chilometri riempiono una barra: finché l'utente non sceglie, sceglie ciò che mostra.
        if (!_kindChosen && Series.Select(r => r.SelectedMeasure).FirstOrDefault(m => m is not null) is { } first) Propose(() => Kind = first.Kind);
        OnPropertyChanged(nameof(AutoName));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(CanRemoveSeries));
        OnPropertyChanged(nameof(CanSave));
        SaveCommand.NotifyCanExecuteChanged();
        AskPreview();
    }

    // ---- le scelte ----

    private void Propose(Action write)
    {
        _proposing = true;
        try { write(); }
        finally { _proposing = false; }
    }

    partial void OnKindChanged(ChartKind value) { _kindChosen |= !_proposing; AskPreview(); }
    partial void OnSpanChanged(SeriesSpan value) { _spanChosen |= !_proposing; AskPreview(); }
    partial void OnFromChanged(DateOnly? value) => AskPreview();
    partial void OnToChanged(DateOnly? value) => AskPreview();

    partial void OnPeriodChanged(ChartPeriod oldValue, ChartPeriod newValue)
    {
        if (!_proposing)
        {
            if (!_spanChosen && newValue != ChartPeriod.Custom)
                Propose(() => Span = newValue switch { ChartPeriod.Days30 => SeriesSpan.Day, ChartPeriod.All => SeriesSpan.Month, _ => SeriesSpan.Week });
            // «Da… a…» parte da ciò che si stava guardando, non da due caselle vuote.
            if (newValue == ChartPeriod.Custom && (From is null || To is null))
                Propose(() => (From, To) = (_today.AddDays(oldValue switch { ChartPeriod.Days30 => -29, ChartPeriod.Year or ChartPeriod.All => -364, _ => -89 }), _today));
        }
        AskPreview();
    }

    private Chart ToChart() => new()
    {
        Name = Title, ChartType = ChartKindParser.ToToken(Kind),
        ConfigJson = new ChartConfig(
            ChartTokens.Of(Period), IsCustom ? Iso(From) : null, IsCustom ? Iso(To) : null, ChartTokens.Of(Span),
            Measures: [.. Series.Where(r => r.ToChartSeries(0) is not null).Select(r => r.SelectedMeasure?.Key)]).ToJson(),
    };

    private static string? Iso(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private List<ChartSeries> ToSeries() => [.. Series.Select(r => r.ToChartSeries(0)).OfType<ChartSeries>().Select((s, i) => { s.SortOrder = i; return s; })];

    // ---- l'anteprima ----

    private void AskPreview()
    {
        _tick?.Stop();
        _tick?.Start();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _tick?.Stop();
        Pending = RefreshPreviewAsync();
    }

    public async Task RefreshPreviewAsync(CancellationToken ct = default)
    {
        var generation = ++_generation;
        ChartPicture? picture = null;
        if (CanSave)
        {
            try { picture = await _composer.ComposeAsync(ToChart(), ToSeries(), ct).ConfigureAwait(true); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Chart preview failed: {ex}"); }   // l'anteprima non butta mai giù il modulo
        }
        if (generation == _generation) Preview = picture;
    }

    // ---- chiudere ----

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync(CancellationToken ct)
    {
        if (!CanSave) return;
        ErrorMessage = null;
        try
        {
            var chart = ToChart();
            if (_editingId is { } id)
            {
                await _charts.UpdateAsync(id, c => (c.Name, c.ChartType, c.ConfigJson) = (chart.Name, chart.ChartType, chart.ConfigJson), ct).ConfigureAwait(true);
                await _charts.ReplaceSeriesAsync(id, ToSeries(), ct).ConfigureAwait(true);
            }
            else
            {
                _editingId = id = await _charts.CreateAsync(chart, ToSeries(), ct).ConfigureAwait(true);
            }
            Saved?.Invoke(this, id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"Chart save failed: {ex}");
            ErrorMessage = Strings.Charts_Builder_SaveError;
        }
    }

    [RelayCommand]
    private void Cancel() => Cancelled?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        if (_tick is null) return;
        _tick.Tick -= OnTick;
        _tick.Dispose();
    }
}

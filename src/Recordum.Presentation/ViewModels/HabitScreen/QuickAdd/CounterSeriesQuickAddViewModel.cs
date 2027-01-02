using Recordum.Plugins.Contracts.Hosting;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;

public sealed partial class CounterSeriesQuickAddViewModel : SeriesQuickAddViewModelBase
{
    private readonly IMetricDefinitionService _metrics;
    private readonly IReferenceDataQueryService _refData;
    private readonly IHabitConfigService _configs;
    private List<MetricDefinition> _orderedMetrics = [];
    private MetricCellFactory _factory = new(Array.Empty<UnitOfMeasure>(), Array.Empty<ScaleTemplate>());
    private string[] _seriesLabels = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveLabel))]
    private bool _isRepeatable;
    [ObservableProperty] private int _selectedSeriesIndex;
    public ObservableCollection<SeriesChipViewModel> Chips { get; } = [];

    public CounterSeriesQuickAddViewModel(
        ICompletionService completions,
        IMetricDefinitionService metrics,
        IReferenceDataQueryService refData,
        IClock clock,
        IActiveTimerService timers,
        IHabitConfigService configs,
        ITickSourceFactory? ticks = null,
        IEventBus? events = null) : base(completions, clock, timers, ticks, events)
    {
        _metrics = metrics;
        _refData = refData;
        _configs = configs;
        // Keep the per-row delete button's enabled state in sync with the "at least one series" rule.
        // Also notify ValidSeriesCount whenever the collection changes (add/remove rows).
        Series.CollectionChanged += (_, _) =>
        {
            RemoveSeriesCommand.NotifyCanExecuteChanged();
            OnValidSeriesChanged();
        };
    }

    /// <summary>Call BEFORE LoadMetricsAsync: fixes the registration mode + the persisted series names
    /// (U8 repeatable counter).</summary>
    public void SetRegistrationConfig(bool repeatable, string? seriesLabelsJson)
    {
        IsRepeatable = repeatable;
        _seriesLabels = ParseSeriesLabels(seriesLabelsJson);
    }

    private static string[] ParseSeriesLabels(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return System.Text.Json.JsonSerializer.Deserialize<string[]>(json) ?? []; }
        catch (System.Text.Json.JsonException) { return []; }
    }

    private string LabelFor(int i)
    {
        if (i < _seriesLabels.Length && !string.IsNullOrWhiteSpace(_seriesLabels[i])) return _seriesLabels[i];
        return Fill(Strings.HabitScreen_QuickAdd_SeriesFallback, i + 1);
    }

    private static string Fill(string format, int n) => string.Format(CultureInfo.CurrentCulture, format, n);

    /// <summary>Rebuilds the chip list from the current rows, clamps the selection, and re-applies
    /// row visibility. Chips carry no persist handlers, so clearing here is safe (4d01f9c rule).</summary>
    private void RebuildChips()
    {
        Chips.Clear();
        if (IsRepeatable)
            for (var i = 0; i < Series.Count; i++)
                Chips.Add(new SeriesChipViewModel(i, LabelFor(i)));
        if (SelectedSeriesIndex >= Series.Count) SelectedSeriesIndex = Math.Max(0, Series.Count - 1);
        ApplySelection();
    }

    private void ApplySelection()
    {
        foreach (var chip in Chips) chip.IsSelected = chip.Index == SelectedSeriesIndex;
        for (var i = 0; i < Series.Count; i++)
            Series[i].IsVisibleRow = !IsRepeatable || i == SelectedSeriesIndex;
    }

    partial void OnSelectedSeriesIndexChanged(int value) => ApplySelection();

    [RelayCommand]
    private void SelectSeries(SeriesChipViewModel chip) => SelectedSeriesIndex = chip.Index;

    [RelayCommand]
    private static void BeginRenameChip(SeriesChipViewModel chip)
    {
        chip.PendingName = chip.Name;
        chip.IsEditing = true;
    }

    [RelayCommand]
    private static void CancelRenameChip(SeriesChipViewModel chip) => chip.IsEditing = false;

    [RelayCommand]
    private async Task CommitRenameChipAsync(SeriesChipViewModel chip)
    {
        var name = chip.PendingName?.Trim();
        chip.IsEditing = false;
        if (string.IsNullOrEmpty(name) || name == chip.Name || Node is null) return;
        chip.Name = name;
        var labels = new string[Math.Max(_seriesLabels.Length, chip.Index + 1)];
        for (var i = 0; i < labels.Length; i++) labels[i] = i < _seriesLabels.Length ? _seriesLabels[i] : string.Empty;
        labels[chip.Index] = name;
        _seriesLabels = labels;
        var json = System.Text.Json.JsonSerializer.Serialize(_seriesLabels);
        await _configs.UpsertAsync(Node.Id, c => c.SeriesLabelsJson = json).ConfigureAwait(true);
    }

    public ObservableCollection<SeriesRowViewModel> Series { get; } = [];

    [ObservableProperty] private string? _notes;

    /// <summary>Number of rows with at least one value (spec D6 implicit-check rule).</summary>
    public int ValidSeriesCount => Series.Count(r => r.IsValid);

    /// <summary>Il pulsante dice quante serie si registrano; finché non ce n'è una, soltanto che cosa fa.</summary>
    public string SaveLabel => !IsRepeatable ? Strings.HabitScreen_QuickAdd_Save : ValidSeriesCount switch
    {
        0 => Strings.HabitScreen_QuickAdd_SaveSeries_None,
        1 => Strings.HabitScreen_QuickAdd_SaveSeries_One,
        var n => Fill(Strings.HabitScreen_QuickAdd_SaveSeries, n),
    };

    public async Task LoadMetricsAsync(CancellationToken ct = default)
    {
        if (Node is null) return;
        var list = await _metrics.ListByHabitAsync(Node.Id, ct: ct).ConfigureAwait(true);
        _orderedMetrics = list.OrderBy(m => m.SortOrder).ToList();
        var units = await _refData.ListUnitsAsync(ct).ConfigureAwait(true);
        var scales = await _refData.ListScalesAsync(ct).ConfigureAwait(true);
        _factory = new MetricCellFactory(units, scales);
        Series.Clear();
        if (_orderedMetrics.Count > 0)
            Series.Add(NewRow());
        SelectedSeriesIndex = 0;
        RebuildChips();
    }

    private SeriesRowViewModel NewRow()
    {
        var row = new SeriesRowViewModel(_orderedMetrics.Select(_factory.Create));
        // Re-notify ValidSeriesCount whenever any cell changes in this row.
        row.PropertyChanged += OnRowPropertyChanged;
        return row;
    }

    private void OnRowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnCellsChanged(e);
        OnValidSeriesChanged();
    }

    protected override bool HasValues => ValidSeriesCount > 0;

    private void OnValidSeriesChanged()
    {
        OnPropertyChanged(nameof(ValidSeriesCount));
        OnPropertyChanged(nameof(SaveLabel));
    }

    [RelayCommand]
    private void AddSeries()
    {
        if (_orderedMetrics.Count == 0) return;
        Series.Add(NewRow());
        RebuildChips();
        SelectedSeriesIndex = Series.Count - 1;
    }

    [RelayCommand(CanExecute = nameof(CanRemoveSeries))]
    private void RemoveSeries(SeriesRowViewModel row)
    {
        if (Series.Count <= 1) return;
        var idx = Series.IndexOf(row);
        if (idx < 0) return; // guard: row already gone
        // Unhook the PropertyChanged handler before removing to avoid stale notifications.
        row.PropertyChanged -= OnRowPropertyChanged;
        Series.RemoveAt(idx);
        // Splice the removed row's label out too, so _seriesLabels (positional) stays aligned
        // with Series after removing a non-last row (review finding: a shifted-but-unspliced
        // array mislabels the surviving rows and CommitRenameChipAsync then persists the wrong
        // mapping to series_labels_json).
        if (idx < _seriesLabels.Length)
            _seriesLabels = [.. _seriesLabels[..idx], .. _seriesLabels[(idx + 1)..]];
        RebuildChips();
    }

    private bool CanRemoveSeries(SeriesRowViewModel row) => Series.Count > 1;

    // ChronoRunning and ToggleChrono live in SeriesQuickAddViewModelBase (CR21).

    [RelayCommand]
    private Task Save(CancellationToken ct) => SaveAsync(ct);

    public override async Task SaveAsync(CancellationToken ct = default)
    {
        // AsyncRelayCommand.ExecuteAsync non consulta CanExecute: la guardia del doppio clic sta qui.
        if (Node is null || _orderedMetrics.Count == 0 || Series.Count == 0 || IsSaving) return;
        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var sets = Series.Index().Where(r => r.Item.IsValid)
                .Select(r => new CompletionSet(GivenName(r.Index), ValuesOf(r.Item)))
                .Where(s => s.Values.Count > 0).ToList();

            if (sets.Count == 0)
            {
                ErrorMessage = Strings.QuickAdd_Error_ValueRequired;
                return;
            }

            var (ts, ms, retro) = ResolveCompletionTimestamp();
            var draft = new Completion
            {
                HabitNodeId = Node.Id,
                CompletedAt = ts,
                CompletedAtMs = ms,
                IsRetroactive = retro,
                Notes = Notes,
            };
            RecordedTogether = await Completions.RecordSetsAsync(draft, sets, ct).ConfigureAwait(true);
            MarkRecorded();
        }
        catch (Exception ex)
        {
            SetUnexpectedError(ex);
        }
        finally
        {
            IsSaving = false;
        }
    }

    private static List<CompletionValue> ValuesOf(SeriesRowViewModel row) => [.. row.Cells.Select(c => c.BuildValue()).OfType<CompletionValue>()];

    /// <summary>Il nome che l'utente ha dato alla serie; «Serie 2» è solo il suo posto.</summary>
    private string? GivenName(int i) => IsRepeatable && i < _seriesLabels.Length && !string.IsNullOrWhiteSpace(_seriesLabels[i]) ? _seriesLabels[i] : null;

    // ── Onda 5, Task 4: il foglio "A serie" del telefono, una serie alla volta ─────────────────────────────────────────
    // Solo il telefono chiama questi metodi: LoadDayAsync e SaveAsync del computer restano come sono.

    /// <summary>Le serie già registrate nel giorno di <see cref="QuickAddViewModelBase.CompletionDate"/>, in ordine: una
    /// per ogni serie di ogni registrazione (anche quelle fatte a gruppi dal computer).</summary>
    public ObservableCollection<LoggedSeriesSummary> TodayLoggedSets { get; } = [];

    /// <summary>Il numero della prossima serie ("Aggiungi la serie N").</summary>
    public int NextSetNumber => TodayLoggedSets.Count + 1;

    /// <summary>Rilegge le serie del giorno e precompila la riga con i valori dell'ultima (fogli.html schermo 3).</summary>
    public async Task LoadPhoneSeriesAsync(CancellationToken ct = default)
    {
        if (Node is null) return;
        var day = CompletionDay;
        var list = await Services.CompletionDay.ListAsync(Completions, Node.Id, DayBoundary, day, ct).ConfigureAwait(true);
        // Durante l'attesa il giorno può essere cambiato: vale la lettura partita per ultima.
        if (day != CompletionDay) return;
        var sets = list
            // Le retroattive di uno stesso giorno stanno tutte a mezzogiorno: a pari istante vale l'ordine di scrittura.
            .OrderBy(c => c.CompletedAtMs).ThenBy(c => c.UpdatedAtMs)
            .SelectMany(c => c.Values.GroupBy(v => v.SeriesIndex).OrderBy(g => g.Key).Select(g => g.ToList()))
            .Where(g => g.Count > 0)
            .ToList();
        TodayLoggedSets.Clear();   // ItemsSource a senso unico: svuotarla non scrive niente (regola 4d01f9c)
        for (var i = 0; i < sets.Count; i++)
            TodayLoggedSets.Add(new LoggedSeriesSummary(i + 1, Describe(sets[i])));
        OnPropertyChanged(nameof(NextSetNumber));
        if (sets.Count > 0 && Series.Count > 0) Prefill(Series[0], sets[^1]);
    }

    /// <summary>Registra la riga come una serie (una registrazione per serie: niente perso se il telefono si spegne fra
    /// una serie e l'altra), rilegge le serie del giorno e lascia la riga precompilata per la prossima. False se non c'è
    /// niente da registrare, se un'altra registrazione è in corso o se il servizio ha dato errore.</summary>
    public async Task<bool> RecordNextSetAndContinueAsync(CancellationToken ct = default)
    {
        // AsyncRelayCommand.ExecuteAsync non consulta CanExecute: la guardia del doppio tocco sta qui.
        if (Node is null || Series.Count == 0 || IsSaving) return false;
        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var values = ValuesOf(Series[0]);
            if (values.Count == 0)
            {
                ErrorMessage = Strings.QuickAdd_Error_ValueRequired;
                return false;
            }
            var (ts, ms, retro) = ResolveCompletionTimestamp();
            await Completions.RecordAsync(new Completion
            {
                HabitNodeId = Node.Id,
                CompletedAt = ts,
                CompletedAtMs = ms,
                IsRetroactive = retro,
                Notes = Notes,
            }, values, ct: ct).ConfigureAwait(true);
            Notes = null;   // la nota era di questa serie
        }
        catch (Exception ex)
        {
            SetUnexpectedError(ex);
            IsSaving = false;
            return false;
        }
        // La guardia resta accesa anche durante la rilettura: un secondo tocco in questa finestra registrerebbe un'altra
        // serie col numero vecchio (review agy del Task 4). Un guasto della sola rilettura non smentisce il salvataggio.
        try
        {
            await LoadPhoneSeriesAsync(ct).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SetUnexpectedError(ex);
        }
        finally
        {
            IsSaving = false;
        }
        return true;
    }

    private string Describe(IReadOnlyList<CompletionValue> set)
    {
        var parts = new List<string>();
        foreach (var metric in _orderedMetrics)
        {
            if (set.FirstOrDefault(v => v.MetricDefinitionId == metric.Id) is not { } v) continue;
            var label = Series.Count > 0
                ? Series[0].Cells.FirstOrDefault(c => c.Metric.Id == metric.Id)?.UnitLabel ?? metric.Name
                : metric.Name;
            var text = v switch
            {
                { ValueText: { } t } => t,
                { ValueSeconds: { } sec } => TimeSpan.FromSeconds(sec).ToString(sec >= 3600 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture),
                { ValueInteger: { } n } => n.ToString(CultureInfo.CurrentCulture),
                { ValueDecimal: { } d } => d.ToString("0.##", CultureInfo.CurrentCulture),
                _ => null,
            };
            if (text is null) continue;
            parts.Add(v.ValueText is null && v.ValueSeconds is null ? $"{text} {label}" : text);
        }
        return string.Join(" · ", parts);
    }

    private static void Prefill(SeriesRowViewModel row, IReadOnlyList<CompletionValue> set)
    {
        foreach (var cell in row.Cells)
        {
            if (set.FirstOrDefault(v => v.MetricDefinitionId == cell.Metric.Id) is not { } v) continue;
            switch (cell.Kind)
            {
                case MetricInputKind.Scale when v.ValueDecimal is { } scale:
                    cell.SliderValue = (double)scale;
                    break;
                case MetricInputKind.Text:
                    cell.TextValue = v.ValueText;
                    break;
                default:
                    switch (cell.Metric.Type)
                    {
                        case MetricType.Integer: cell.IntegerValue = v.ValueInteger; break;
                        case MetricType.Decimal: cell.DecimalValue = v.ValueDecimal; break;
                        case MetricType.Seconds when v.ValueSeconds is { } sec: cell.SetDurationSeconds(sec); break;
                    }
                    break;
            }
        }
    }
}

/// <summary>Una serie già registrata nel giorno: il suo numero e i valori in breve ("10 ripetizioni · 40 kg").</summary>
public sealed record LoggedSeriesSummary(int Number, string SummaryText);

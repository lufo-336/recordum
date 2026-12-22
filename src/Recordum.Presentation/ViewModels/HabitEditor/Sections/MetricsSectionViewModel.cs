#pragma warning disable CA1863 // CompositeFormat caching not worth it for a question asked once
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Formatting;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Templates;

namespace Recordum.Presentation.ViewModels.HabitEditor.Sections;

public sealed partial class MetricsSectionViewModel(
    IMetricDefinitionService metrics, IReferenceDataQueryService refData, IConfirmationDialog? confirm = null) : SectionViewModelBase
{
    /// <summary>Un campo aggiunto, cambiato o tolto, già scritto nel database: chi elenca i campi (l'obiettivo) si rilegge.</summary>
    public event EventHandler? FieldsChanged;

    private void OnFieldSaved(object? sender, EventArgs e) => FieldsChanged?.Invoke(this, EventArgs.Empty);

    public override string Title => Strings.Editor_Section_Metrics;

    public override string Summary => Metrics.Count == 0
        ? Strings.Editor_Summary_NoFields
        : string.Join(", ", Metrics.Select(m => m.Name));

    private readonly IMetricDefinitionService _metrics = metrics;
    private readonly IReferenceDataQueryService _refData = refData;
    internal Guid NodeId { get; private set; }

    public ObservableCollection<MetricRowViewModel> Metrics { get; } = new();

    private void Track(MetricRowViewModel row)
    {
        row.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MetricRowViewModel.Name)) NotifySummary(); };
        row.Saved += OnFieldSaved;
        Metrics.Add(row);
        NotifySummary();
    }
    public ObservableCollection<UnitOfMeasure> AvailableUnits { get; } = new();

    public async Task LoadAsync(HabitNode node)
    {
        // Detach the previous load's rows before clearing Metrics/AvailableUnits: each row still owns
        // its own Units list (the actual ComboBox ItemsSource, see MetricRowViewModel), so nothing here
        // coerces a live SelectedValue anymore. Kept as a defense anyway — a detached row ignores any
        // property change it might still receive from a stale binding during teardown.
        foreach (var row in Metrics) row.Detach();
        Metrics.Clear();
        NotifySummary();
        AvailableUnits.Clear();
        foreach (var u in await _refData.ListUnitsAsync()) AvailableUnits.Add(u);

        NodeId = node.Id;
        // A snapshot, not AvailableUnits itself: each row owns its list, so emptying the section's
        // collection on the next load can never coerce a live row's SelectedValue to null (4d01f9c).
        var units = AvailableUnits.ToList();
        foreach (var m in (await _metrics.ListByHabitAsync(node.Id)).OrderBy(m => m.SortOrder))
            Track(new MetricRowViewModel(m, _metrics, units));
    }

    public override bool IsApplicable(NodeType node, HabitType? habit) =>
        node == NodeType.Habit && habit is HabitType.Counter or HabitType.Resistance;

    [RelayCommand]
    private async Task AddMetricAsync()
    {
        if (NodeId == Guid.Empty) return;
        var draft = new MetricDefinition
        {
            Id = Guid.NewGuid(),
            HabitNodeId = NodeId,
            Name = Strings.Editor_Default_NewMetric,
            Type = MetricType.Integer,
            SortOrder = Metrics.Count,
        };
        await ApplyAsync(() => _metrics.CreateAsync(draft).AsTask());
        if (Status == EditorStatus.Error) return;
        Track(new MetricRowViewModel(draft, _metrics, AvailableUnits.ToList()));
        OnFieldSaved(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task RemoveMetricAsync(MetricRowViewModel row)
    {
        if (row is null || !Metrics.Contains(row) || !await MayRemoveAsync(row)) return;
        await ApplyAsync(() => _metrics.DeleteAsync(row.Id).AsTask());
        if (Status == EditorStatus.Error) return;   // il campo c'è ancora: la riga resta, con l'errore accanto
        row.Detach();
        Metrics.Remove(row);
        NotifySummary();
        OnFieldSaved(this, EventArgs.Empty);
    }

    // Un campo mai usato va via e basta; uno con dei valori registrati, contato da un obiettivo o disegnato in un grafico, chiede prima.
    private async Task<bool> MayRemoveAsync(MetricRowViewModel row)
    {
        var usage = await _metrics.GetUsageAsync(row.Id);
        if (usage is { Values: 0, HasGoal: false, ChartLines: 0 }) return true;
        if (confirm is null) return false;
        List<string> gone = [];
        if (usage.Values == 1) gone.Add(Strings.Editor_Metrics_Delete_Values_One);
        else if (usage.Values > 1) gone.Add(Fill(Strings.Editor_Metrics_Delete_Values_Many, usage.Values));
        if (usage.HasGoal) gone.Add(Strings.Editor_Metrics_Delete_Goal);
        if (usage.ChartLines > 0) gone.Add(Strings.Editor_Metrics_Delete_Charts);
        return await confirm.ConfirmAsync(Fill(Strings.Editor_Metrics_Delete_Title, row.Name), string.Join(' ', gone), Strings.Confirm_Delete);
    }

    private static string Fill(string format, object value) => string.Format(CultureInfo.CurrentCulture, format, value);
}

public sealed partial class MetricRowViewModel : ObservableObject
{
    private readonly IMetricDefinitionService _metrics;
    private readonly IReadOnlyList<UnitOfMeasure> _allUnits;
    private bool _detached;
    private bool _suppressUnitPersist;

    public Guid Id { get; }

    /// <summary>The units this row's picker offers. Per-row, not shared with the section: a shared
    /// ItemsSource that gets emptied coerces every live ComboBox's SelectedValue to null, and an
    /// attached row persists that null — the 4d01f9c data-wipe. Filtered to the three time units on a
    /// duration, plus whatever foreign unit a legacy duration already carries (dropping it would
    /// trigger the very same coercion).</summary>
    public ObservableCollection<UnitOfMeasure> Units { get; } = new();

    [ObservableProperty] private string _name;
    [ObservableProperty] private MetricType _type;
    [ObservableProperty] private Guid? _unitOfMeasureId;
    [ObservableProperty] private int _sortOrder;

    public MetricRowViewModel(MetricDefinition metric, IMetricDefinitionService metrics, IReadOnlyList<UnitOfMeasure> allUnits)
    {
        ArgumentNullException.ThrowIfNull(metric);
        _metrics = metrics;
        _allUnits = allUnits;
        Id = metric.Id;
        _name = metric.Name;
        _type = metric.Type;
        _unitOfMeasureId = metric.UnitOfMeasureId;
        _sortOrder = metric.SortOrder;
        // Construction never coerces: an existing unit-less duration stays unit-less until the user
        // acts on it. There is no backfill, by design.
        RebuildUnits();
    }

    /// <summary>Stops persisting changes. Called on the old rows before a reload, so view-side
    /// side effects (ComboBox SelectedValue coercion when ItemsSource empties) can't write back.</summary>
    internal void Detach() => _detached = true;

    /// <summary>A change of this field has reached the database.</summary>
    internal event EventHandler? Saved;

    private async Task PersistAsync(Action<MetricDefinition> change)
    {
        await _metrics.UpdateAsync(Id, change).ConfigureAwait(true);
        Saved?.Invoke(this, EventArgs.Empty);
    }

    partial void OnNameChanged(string value) { if (!_detached) _ = PersistAsync(m => m.Name = value); }
    partial void OnSortOrderChanged(int value) { if (!_detached) _ = PersistAsync(m => m.SortOrder = value); }

    partial void OnUnitOfMeasureIdChanged(Guid? value)
    {
        // «Nessuna unità», la prima voce dell'elenco: non è un'unità, e nel database non arriva.
        if (value == Guid.Empty) { UnitOfMeasureId = null; return; }
        if (_detached || _suppressUnitPersist) return;
        _ = PersistAsync(m => m.UnitOfMeasureId = value);
    }

    partial void OnTypeChanged(MetricType value)
    {
        // A duration must carry a time unit: keep one already chosen, otherwise assign minutes and
        // drop a unit that made sense for the old type (litres on what is now a duration).
        var unit = value == MetricType.Seconds ? CoerceToTimeUnit(UnitOfMeasureId) : UnitOfMeasureId;
        if (unit != UnitOfMeasureId)
        {
            // Suppress the unit's own write: type and unit go out as ONE update below, so two
            // concurrent read-modify-write calls can't race and lose one of the two changes.
            _suppressUnitPersist = true;
            UnitOfMeasureId = unit;
            _suppressUnitPersist = false;
        }
        RebuildUnits();
        if (_detached) return;
        _ = PersistAsync(m => { m.Type = value; m.UnitOfMeasureId = unit; });
    }

    private Guid? CoerceToTimeUnit(Guid? current)
    {
        var chosen = _allUnits.FirstOrDefault(u => u.Id == current);
        if (chosen is not null && SecondsDisplay.IsTimeUnit(chosen.Code)) return current;
        return _allUnits.FirstOrDefault(u => string.Equals(u.Code, "minutes", StringComparison.OrdinalIgnoreCase))?.Id;
    }

    private void RebuildUnits()
    {
        // Units is the ComboBox's live ItemsSource: Clear() coerces a bound SelectedValue
        // (UnitOfMeasureId) to null through the two-way binding — the 4d01f9c data-wipe, reopened on
        // this row. Suppress the property's own persistence for the whole rebuild and re-assert the
        // value we captured before the Clear() so the coerced null never reaches the store.
        var keep = UnitOfMeasureId;
        var previous = _suppressUnitPersist;
        _suppressUnitPersist = true;
        try
        {
            Units.Clear();
            if (Type != MetricType.Seconds)
            {
                Units.Add(UnitChoices.None());
                foreach (var u in _allUnits) Units.Add(u);
            }
            else
            {
                foreach (var u in _allUnits.Where(u => SecondsDisplay.IsTimeUnit(u.Code))) Units.Add(u);
                // Keep a legacy duration's foreign unit selectable so the binding still finds its item.
                if (_allUnits.FirstOrDefault(u => u.Id == keep) is { } current && !Units.Contains(current))
                    Units.Add(current);
            }
            if (UnitOfMeasureId != keep) UnitOfMeasureId = keep;
        }
        finally { _suppressUnitPersist = previous; }
    }
}

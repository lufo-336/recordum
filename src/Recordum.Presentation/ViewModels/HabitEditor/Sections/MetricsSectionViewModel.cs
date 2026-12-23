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
using Recordum.Presentation.ViewModels.HabitBuilder;

namespace Recordum.Presentation.ViewModels.HabitEditor.Sections;

public sealed partial class MetricsSectionViewModel(
    IMetricDefinitionService metrics, IReferenceDataQueryService refData, IConfirmationDialog? confirm = null,
    IUnitOfMeasureService? units = null) : SectionViewModelBase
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
        foreach (var u in OfficialTexts.Sorted(await _refData.ListUnitsAsync())) AvailableUnits.Add(u);

        NodeId = node.Id;
        var fields = await _metrics.ListByHabitAsync(node.Id);
        var scales = fields.Any(m => m.ScaleTemplateId is not null) ? await _refData.ListScalesAsync() : [];
        foreach (var m in fields.OrderBy(m => m.SortOrder)) Track(RowOf(m, scales.FirstOrDefault(s => s.Id == m.ScaleTemplateId)));
    }

    // A snapshot, not AvailableUnits itself: each row owns its list, so emptying the section's
    // collection on the next load can never coerce a live row's SelectedValue to null (4d01f9c).
    private MetricRowViewModel RowOf(MetricDefinition m, ScaleTemplate? scale = null) =>
        new(m, _metrics, AvailableUnits.ToList(), units is null ? null : SaveUnitAsync, scale);

    /// <summary>Scrive la scheda di un'unità e la porta negli elenchi di tutti i campi. Null se non ci riesce: lo stato dice
    /// perché, e la scheda resta aperta con quello che c'è scritto.</summary>
    private async Task<UnitOfMeasure?> SaveUnitAsync(Guid? editing, NewUnitFormViewModel form)
    {
        UnitOfMeasure? saved = null;
        await ApplyAsync(async () =>
        {
            if (editing is { } id) await units!.UpdateAsync(id, form.Name, form.Symbol).ConfigureAwait(true);
            else id = (await units!.CreateAsync(form.Name, form.Symbol).ConfigureAwait(true)).Id;
            saved = (await _refData.ListUnitsAsync().ConfigureAwait(true)).First(u => u.Id == id);
        }).ConfigureAwait(true);
        if (saved is null) return null;
        var sorted = OfficialTexts.Sorted(AvailableUnits.Where(u => u.Id != saved.Id).Append(saved));
        AvailableUnits.Clear();
        foreach (var u in sorted) AvailableUnits.Add(u);
        foreach (var row in Metrics) row.Show(saved);
        OnFieldSaved(this, EventArgs.Empty);
        return saved;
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
        Track(RowOf(draft));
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
    private readonly Func<Guid?, NewUnitFormViewModel, Task<UnitOfMeasure?>>? _saveUnit;
    private List<UnitOfMeasure> _allUnits;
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

    /// <summary>La scheda aperta sotto il campo, per un'unità nuova o da correggere; null se non ce n'è.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditUnit))]
    private NewUnitFormViewModel? _unitForm;

    private Guid? _editing;

    /// <summary>Il nome della scala, per un campo che ne ha una: non è un intero né un decimale, e non ha unità.</summary>
    public string? ScaleLabel { get; }

    public bool HasType => ScaleLabel is null;
    public bool HasUnit => HasType && Type != MetricType.Text;

    private UnitOfMeasure? Own => _saveUnit is null || !HasUnit || Type == MetricType.Seconds ? null
        : _allUnits.FirstOrDefault(u => u.Id == UnitOfMeasureId && !u.IsOfficial);

    public bool CanEditUnit => UnitForm is null && Own is not null;
    public string? EditUnitLabel => Own is { } own ? string.Format(CultureInfo.CurrentCulture, Strings.Unit_Edit, own.Name) : null;

    internal MetricRowViewModel(MetricDefinition metric, IMetricDefinitionService metrics, List<UnitOfMeasure> allUnits,
        Func<Guid?, NewUnitFormViewModel, Task<UnitOfMeasure?>>? saveUnit, ScaleTemplate? scale)
    {
        ArgumentNullException.ThrowIfNull(metric);
        _metrics = metrics;
        _allUnits = allUnits;
        _saveUnit = saveUnit;
        ScaleLabel = scale is null ? null : $"{Strings.Editor_Field_Scale} · {OfficialTexts.ScaleName(scale)}";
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

    partial void OnUnitOfMeasureIdChanged(Guid? oldValue, Guid? newValue)
    {
        // «Nessuna unità», la prima voce dell'elenco: non è un'unità, e nel database non arriva.
        if (newValue == Guid.Empty) { UnitOfMeasureId = null; return; }
        // «Nuova unità…», l'ultima, nemmeno: il campo resta com'era e si apre la scheda.
        if (newValue == UnitChoices.NewId)
        {
            var was = _suppressUnitPersist;
            _suppressUnitPersist = true;
            UnitOfMeasureId = oldValue;
            _suppressUnitPersist = was;
            OpenUnitForm(null);
            return;
        }
        SayUnit();
        if (_detached || _suppressUnitPersist) return;
        _ = PersistAsync(m => m.UnitOfMeasureId = newValue);
    }

    private void SayUnit()
    {
        OnPropertyChanged(nameof(CanEditUnit));
        OnPropertyChanged(nameof(EditUnitLabel));
    }

    // ---- unità dell'utente (W2V-11) ----

    private void OpenUnitForm(UnitOfMeasure? editing)
    {
        _editing = editing?.Id;
        UnitForm = new NewUnitFormViewModel(_allUnits.Where(u => u.Id != _editing).Select(OfficialTexts.UnitName), editing);
    }

    [RelayCommand]
    private void EditUnit() { if (Own is { } own) OpenUnitForm(own); }

    [RelayCommand]
    private void CancelUnit() => UnitForm = null;

    [RelayCommand]
    private async Task ConfirmUnitAsync()
    {
        if (UnitForm is not { CanConfirm: true } form || _saveUnit is null) return;
        var editing = _editing;
        if (await _saveUnit(editing, form).ConfigureAwait(true) is not { } saved || UnitForm != form) return;
        UnitForm = null;
        if (editing is null) UnitOfMeasureId = saved.Id;
    }

    /// <summary>Un'unità nuova o corretta, qui o su un altro campo: entra nell'elenco al suo posto. Una voce alla volta:
    /// svuotarlo farebbe perdere la scelta alla casella (4d01f9c).</summary>
    internal void Show(UnitOfMeasure unit)
    {
        _allUnits = OfficialTexts.Sorted(_allUnits.Where(u => u.Id != unit.Id).Append(unit));
        var was = _suppressUnitPersist;
        _suppressUnitPersist = true;
        try
        {
            var at = Units.ToList().FindIndex(u => u.Id == unit.Id);
            if (at >= 0) Units.RemoveAt(at);
            if (Type != MetricType.Seconds) Units.Insert(1 + _allUnits.IndexOf(unit), unit);   // dopo «Nessuna unità»
            else if (at >= 0) Units.Insert(at, unit);
        }
        finally { _suppressUnitPersist = was; }
        SayUnit();
    }

    partial void OnTypeChanged(MetricType value)
    {
        UnitForm = null;
        // A duration must carry a time unit: keep one already chosen, otherwise assign minutes and
        // drop a unit that made sense for the old type (litres on what is now a duration, or a text).
        var unit = value switch
        {
            MetricType.Seconds => CoerceToTimeUnit(UnitOfMeasureId),
            MetricType.Text => null,
            _ => UnitOfMeasureId,
        };
        if (unit != UnitOfMeasureId)
        {
            // Suppress the unit's own write: type and unit go out as ONE update below, so two
            // concurrent read-modify-write calls can't race and lose one of the two changes.
            _suppressUnitPersist = true;
            UnitOfMeasureId = unit;
            _suppressUnitPersist = false;
        }
        RebuildUnits();
        OnPropertyChanged(nameof(HasUnit));
        SayUnit();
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
                if (_saveUnit is not null) Units.Add(UnitChoices.New());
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

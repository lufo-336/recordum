using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Models;
using Recordum.Presentation.Charts;

namespace Recordum.Presentation.ViewModels.Charts;

/// <summary>Una riga del modulo di un grafico: un'abitudine, che cosa di lei, e (se l'utente vuole) un nome e un colore suoi.
/// Finché non li cambia sono quelli dell'abitudine, e la seguono anche dopo una rinomina.</summary>
public sealed partial class ChartSeriesRowViewModel : ObservableObject
{
    private readonly Func<Guid, Guid?, CancellationToken, Task<IReadOnlyList<ChartMeasure>>> _loadMeasures;
    private readonly ChartSeries? _saved;
    private string? _color;
    private int _generation;

    [ObservableProperty] private IReadOnlyList<HomeTreeRow> _availableHabits;
    [ObservableProperty] private HomeTreeRow? _selectedHabit;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSeveralMeasures))]
    private IReadOnlyList<ChartMeasure> _measures = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutoName))]
    private ChartMeasure? _selectedMeasure;

    /// <summary>Il nome dato dall'utente; vuoto = <see cref="AutoName"/>.</summary>
    [ObservableProperty] private string? _label;

    public ChartSeriesRowViewModel(
        IReadOnlyList<HomeTreeRow> availableHabits, Func<Guid, Guid?, CancellationToken, Task<IReadOnlyList<ChartMeasure>>> loadMeasures, ChartSeries? saved = null)
    {
        ArgumentNullException.ThrowIfNull(availableHabits);
        ArgumentNullException.ThrowIfNull(loadMeasures);
        (_availableHabits, _loadMeasures, _saved, _label, _color) = (availableHabits, loadMeasures, saved, saved?.Label, saved?.Color);
        _showsLabel = !string.IsNullOrWhiteSpace(_label);
    }

    /// <summary>Le altre righe del modulo: due righe sulla stessa abitudine partono da due cose diverse.</summary>
    internal Func<ChartSeriesRowViewModel, IEnumerable<ChartMeasure>> Taken { get; set; } = _ => [];

    public bool HasSeveralMeasures => Measures.Count > 1;

    /// <summary>Il campo col nome della linea: chiuso finché l'utente non lo chiede, aperto se un nome suo c'è già.</summary>
    [ObservableProperty] private bool _showsLabel;

    /// <summary>Apre il campo del nome; richiuderlo rimette quello automatico, così non ne resta uno scritto che non si vede.</summary>
    [RelayCommand]
    private void Rename()
    {
        ShowsLabel = !ShowsLabel;
        if (!ShowsLabel) Label = null;
    }

    /// <summary>La sua abitudine non c'è più (è nel cestino): la riga resta com'era finché l'utente non ne sceglie un'altra o la toglie.</summary>
    public bool IsGone => _saved is not null && SelectedHabit is null;

    public bool HasHabit => SelectedHabit is not null;

    /// <summary>«Corsa · Distanza»: come si chiama se l'utente non scrive niente.</summary>
    public string AutoName => SelectedHabit is { } h ? SelectedMeasure is { } m ? ChartComposer.NameOf(h.Name, m, Measures.Count) : h.Name : _saved?.Label ?? "";

    /// <summary>Il colore scelto, o quello dell'abitudine.</summary>
    public string? ColorHex
    {
        get => _color ?? SelectedHabit?.ColorHex;
        set
        {
            var own = string.Equals(value, SelectedHabit?.ColorHex, StringComparison.OrdinalIgnoreCase) ? null : value;
            if (own == _color) return;
            _color = own;
            OnPropertyChanged();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public Task WhenMeasuresLoaded { get; private set; } = Task.CompletedTask;

    /// <summary>È cambiato qualcosa che si salva e si vede nell'anteprima.</summary>
    public event EventHandler? Changed;

    partial void OnSelectedHabitChanged(HomeTreeRow? value)
    {
        OnPropertyChanged(nameof(ColorHex));
        OnPropertyChanged(nameof(HasHabit));
        OnPropertyChanged(nameof(IsGone));
        WhenMeasuresLoaded = LoadAsync(value, null, null);
    }

    partial void OnSelectedMeasureChanged(ChartMeasure? value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnLabelChanged(string? value) => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>Rimette la riga com'era salvata.</summary>
    internal Task RestoreAsync(string? key)
    {
        // I giri di un blocco qui non si scelgono ancora: la riga resta com'è salvata.
        if (_saved is null or { BlockId: not null } || AvailableHabits.FirstOrDefault(h => h.HabitNodeId == _saved.HabitNodeId) is not { } habit) return Task.CompletedTask;
#pragma warning disable MVVMTK0034 // il campo: la scelta di una misura la fa la riga salvata, non il cambio d'abitudine
        _selectedHabit = habit;
#pragma warning restore MVVMTK0034
        foreach (var name in new[] { nameof(SelectedHabit), nameof(ColorHex), nameof(HasHabit), nameof(IsGone) }) OnPropertyChanged(name);
        return WhenMeasuresLoaded = LoadAsync(habit, _saved.ElementId, key ?? "");
    }

    private async Task LoadAsync(HomeTreeRow? habit, Guid? field, string? key)
    {
        var generation = ++_generation;
        IReadOnlyList<ChartMeasure> measures;
        try { measures = habit is null ? [] : await _loadMeasures(habit.HabitNodeId, field, default).ConfigureAwait(true); }
        catch (Exception ex) { FailureLog.Write("Measures failed", ex); measures = []; }
        if (generation != _generation) return;
        Measures = measures;
        SelectedMeasure = measures.Count == 0 ? null
            : key is not null ? ChartComposer.Pick(measures, field, key)
            : measures.FirstOrDefault(m => !Taken(this).Any(m.Is)) ?? measures[0];
        OnPropertyChanged(nameof(AutoName));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>La riga da salvare; null se non dice niente.</summary>
    public ChartSeries? ToChartSeries(int sortOrder) => SelectedHabit is { } habit
        ? new ChartSeries
        {
            Id = Guid.NewGuid(), HabitNodeId = habit.HabitNodeId, ElementId = SelectedMeasure?.FieldId,
            Label = string.IsNullOrWhiteSpace(Label) ? null : Label.Trim(), Color = _color, SortOrder = sortOrder,
        }
        : _saved is null ? null : new ChartSeries
        {
            Id = Guid.NewGuid(), HabitNodeId = _saved.HabitNodeId, ElementId = _saved.ElementId, BlockId = _saved.BlockId,
            Label = string.IsNullOrWhiteSpace(Label) ? null : Label.Trim(), Color = _color, SortOrder = sortOrder,
        };
}

#pragma warning disable CA1863 // CompositeFormat caching not worth it for a question asked once
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Services;
using Recordum.Presentation.Charts;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Charts;

/// <summary>Le Statistiche: i grafici dell'utente, quello scelto, e il modulo per farne o cambiarne uno.</summary>
public sealed partial class ChartsWorkspaceViewModel : ObservableObject
{
    private readonly IChartService _charts;
    private readonly ChartComposer _composer;
    private readonly IConfirmationDialog _confirm;
    private bool _refilling;
    private int _generation;

    public ObservableCollection<ChartListItemViewModel> Charts { get; } = [];
    public ChartBuilderViewModel Builder { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsChart))]
    [NotifyCanExecuteChangedFor(nameof(EditCommand), nameof(DeleteCommand))]
    private ChartListItemViewModel? _selected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(IsBrowsing), nameof(ShowsChart))]
    private bool _isBuilderOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _isLoaded;

    [ObservableProperty] private ChartPicture? _picture;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(IsBrowsing))]
    private string? _errorMessage;

    /// <summary>Nessun grafico: si dice solo dopo aver guardato.</summary>
    public bool IsEmpty => IsLoaded && Charts.Count == 0 && ErrorMessage is null && !IsBuilderOpen;

    /// <summary>L'elenco col grafico scelto, o l'errore che lo sostituisce.</summary>
    public bool IsBrowsing => !IsBuilderOpen && (Charts.Count > 0 || ErrorMessage is not null);

    public bool ShowsChart => Selected is not null && !IsBuilderOpen;

    /// <summary>L'ultima lettura di un grafico partita.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    public ChartsWorkspaceViewModel(IChartService charts, ChartComposer composer, ChartBuilderViewModel builder, IConfirmationDialog confirm)
    {
        ArgumentNullException.ThrowIfNull(builder);
        (_charts, _composer, _confirm, Builder) = (charts, composer, confirm, builder);
        Builder.Saved += OnSaved;
        Builder.Cancelled += (_, _) => IsBuilderOpen = false;
    }

    /// <summary>Rilegge i grafici e quello scelto: ogni volta che si torna qui, coi dati di adesso. Un modulo aperto resta com'è.</summary>
    public Task LoadAsync(CancellationToken ct = default) => LoadAsync(Selected?.ChartId, ct);

    private async Task LoadAsync(Guid? wanted, CancellationToken ct = default)
    {
        List<ChartListItemViewModel> all;
        try
        {
            all = (await _charts.ListAsync(ct).ConfigureAwait(true)).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).Select(c => new ChartListItemViewModel(c)).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Ciò che si vedeva resta: un elenco vuoto farebbe credere di aver perso i grafici.
            System.Diagnostics.Debug.WriteLine($"Charts failed: {ex}");
            ErrorMessage = Strings.Charts_ListError;
            return;
        }
        // Svuotata la collezione, la ListBox scrive null nella scelta: si ignora e la si rimette. Un elenco uguale non si rifà:
        // chi lo scorreva coi tasti perderebbe il punto.
        _refilling = true;
        try
        {
            if (!all.Select(c => (c.ChartId, c.Name, c.Kind)).SequenceEqual(Charts.Select(c => (c.ChartId, c.Name, c.Kind))))
            {
                Charts.Clear();
                foreach (var c in all) Charts.Add(c);
            }
            Selected = Charts.FirstOrDefault(c => c.ChartId == wanted) ?? Charts.FirstOrDefault();
        }
        finally { _refilling = false; }
        IsLoaded = true;
        ErrorMessage = null;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsBrowsing));
        await (Pending = ShowAsync(ct)).ConfigureAwait(true);
    }

    partial void OnSelectedChanged(ChartListItemViewModel? value)
    {
        if (!_refilling) Pending = ShowAsync();
    }

    private async Task ShowAsync(CancellationToken ct = default)
    {
        var generation = ++_generation;
        ChartPicture? picture = null;
        string? error = null;
        if (Selected is { } item)
        {
            try
            {
                if (await _charts.GetAsync(item.ChartId, ct).ConfigureAwait(true) is { } chart)
                    picture = await _composer.ComposeAsync(chart, [.. chart.Series.OrderBy(s => s.SortOrder)], ct).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine($"Chart failed: {ex}");
                error = Strings.Charts_ReadError;
            }
        }
        if (generation != _generation) return;
        (Picture, ErrorMessage) = (picture, error);
    }

    [RelayCommand]
    private Task NewAsync(CancellationToken ct)
    {
        IsBuilderOpen = true;
        return Builder.LoadNewAsync(ct);
    }

    private bool HasSelection => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task EditAsync(CancellationToken ct)
    {
        if (Selected is not { } item) return;
        await Builder.LoadAsync(item.ChartId, ct).ConfigureAwait(true);
        IsBuilderOpen = true;
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync(CancellationToken ct)
    {
        if (Selected is not { } item) return;
        if (!await _confirm.ConfirmAsync(Strings.Charts_Delete_Title, string.Format(CultureInfo.CurrentCulture, Strings.Charts_Delete_Message, item.Name), Strings.Charts_Delete).ConfigureAwait(true)) return;
        var next = Charts.ElementAtOrDefault(Charts.IndexOf(item) + 1) ?? Charts.ElementAtOrDefault(Charts.IndexOf(item) - 1);
        await _charts.DeleteAsync(item.ChartId, ct).ConfigureAwait(true);
        await LoadAsync(next?.ChartId, ct).ConfigureAwait(true);
    }

    private void OnSaved(object? sender, Guid id)
    {
        IsBuilderOpen = false;
        Pending = LoadAsync(id);
    }
}

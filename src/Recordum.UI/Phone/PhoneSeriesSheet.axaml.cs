using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.UI.Diagnostics;

namespace Recordum.UI.Phone;

/// <summary>Il foglio "A serie" (onda 5, Task 4): ogni "Aggiungi la serie N" scrive subito una registrazione, rilegge le
/// serie del giorno e lascia i campi pieni per la prossima; il foglio resta aperto finché si tocca "Fine", la velatura o
/// Indietro. Se il cronometro dell'abitudine corre, ■ lo ferma e la barra "Annulla" compare nel foglio.</summary>
public partial class PhoneSeriesSheet : UserControl, IPhoneClosableSheet
{
    private readonly HabitScreenViewModel? _screen;
    private readonly CounterSeriesQuickAddViewModel? _vm;
    private readonly UndoToastViewModel? _undo;
    private bool _recordedAny;

    public event EventHandler<bool>? CloseRequested;

    /// <summary>"serie 1" nell'elenco delle serie già registrate.</summary>
    public static readonly IValueConverter LoggedLabel = new FuncValueConverter<int, string>(n =>
#pragma warning disable CA1863 // stringa localizzata per riga, poche righe
        string.Format(CultureInfo.CurrentCulture, Strings.Sheet_Series_Logged, n));
#pragma warning restore CA1863

    /// <summary>Solo per il designer e il caricatore XAML.</summary>
    public PhoneSeriesSheet() => InitializeComponent();

    /// <param name="undo">La barra "Annulla" della cornice; null = ■ ferma senza offrire l'annullamento.</param>
    public PhoneSeriesSheet(HabitScreenViewModel screen, CounterSeriesQuickAddViewModel quickAdd, UndoToastViewModel? undo)
        : this()
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(quickAdd);
        _screen = screen;
        _vm = quickAdd;
        _undo = undo;
        DataContext = quickAdd;
        DayLine.DataContext = screen;
        TimerPanel.DataContext = screen.TimerControl;
        UndoToast.DataContext = undo;
        Cells.ItemsSource = quickAdd.Series.Count > 0 ? quickAdd.Series[0].Cells : null;
        AddButton.Click += OnAddClick;
        DoneButton.Click += (_, _) => CloseRequested?.Invoke(this, _recordedAny);
        RefreshNumbers();
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_vm is null || _screen is null) return;
        _vm.PropertyChanged += OnQuickAddChanged;
        _screen.PropertyChanged += OnScreenChanged;
        _screen.TimerControl.SessionStopped += OnSessionStopped;
        _ = ReloadAsync();
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_vm is null || _screen is null) return;
        _vm.PropertyChanged -= OnQuickAddChanged;
        _screen.PropertyChanged -= OnScreenChanged;
        _screen.TimerControl.SessionStopped -= OnSessionStopped;
    }

    private void OnQuickAddChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CounterSeriesQuickAddViewModel.NextSetNumber)) RefreshNumbers();
    }

    // Il giorno si cambia dentro il foglio (PhoneSheetDayLine): le serie elencate sono quelle del giorno nuovo.
    private void OnScreenChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HabitScreenViewModel.SelectedDay)) _ = ReloadAsync();
    }

    private void OnSessionStopped(object? sender, SessionStoppedEventArgs e)
    {
        if (_undo is null) return;
        _undo.ShowStopped(e);
    }

    private async Task ReloadAsync()
    {
        try
        {
            if (_vm is not null) await _vm.LoadPhoneSeriesAsync().ConfigureAwait(true);
            RefreshNumbers();
        }
#pragma warning disable CA1031 // lanciato senza attesa da un evento: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneSeriesSheet.Reload", ex);
        }
    }

    private void RefreshNumbers()
    {
        if (_vm is null) return;
#pragma warning disable CA1863 // stringhe localizzate, una volta per serie
        NextLabel.Text = string.Format(CultureInfo.CurrentCulture, Strings.Sheet_Series_Next, _vm.NextSetNumber);
        AddButton.Content = string.Format(CultureInfo.CurrentCulture, Strings.Sheet_Series_Add, _vm.NextSetNumber);
#pragma warning restore CA1863
    }

    private async void OnAddClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_vm is null || _vm.IsSaving) return;
            if (await _vm.RecordNextSetAndContinueAsync().ConfigureAwait(true)) _recordedAny = true;
            RefreshNumbers();
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneSeriesSheet.Add", ex);
        }
    }
}

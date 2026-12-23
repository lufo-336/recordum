using Avalonia.Controls;
using Avalonia.Interactivity;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.UI.Diagnostics;

namespace Recordum.UI.Phone;

/// <summary>Il foglio dello Stato (onda 5, Task 3): un tocco su uno scaglione lo registra (con la nota scritta) sul giorno
/// dello schermo e chiude il foglio.</summary>
public partial class PhoneStateSheet : UserControl, IPhoneRecordingSheet
{
    private readonly MeasuredQuickAddViewModel? _vm;
    private bool _recording;

    public event EventHandler? Recorded;

    /// <summary>Solo per il designer e il caricatore XAML.</summary>
    public PhoneStateSheet() => InitializeComponent();

    public PhoneStateSheet(HabitScreenViewModel screen, MeasuredQuickAddViewModel quickAdd) : this()
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(quickAdd);
        _vm = quickAdd;
        DataContext = quickAdd;
        DayLine.DataContext = screen;
        Steps.AddHandler(Button.ClickEvent, OnStepClick);
    }

    private async void OnStepClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_vm is null || _recording || e.Source is not Control { DataContext: ScalePoint step }) return;
            _recording = true;
            try
            {
                await _vm.RecordStepCommand.ExecuteAsync(step).ConfigureAwait(true);
                if (_vm.ErrorMessage is null) Recorded?.Invoke(this, EventArgs.Empty);
            }
            finally { _recording = false; }
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneStateSheet.Step", ex);
        }
    }
}

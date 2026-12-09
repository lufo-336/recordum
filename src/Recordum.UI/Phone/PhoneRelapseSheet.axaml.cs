using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.UI.Diagnostics;

namespace Recordum.UI.Phone;

/// <summary>Il foglio della ricaduta (onda 5, Task 4): sostituisce sul telefono il flyout del computer. "Adesso" chiude il
/// periodo ora; "Prima…" con giorno e ora, accettati solo fra l'inizio del periodo e adesso (lo dice il ViewModel). La
/// nota, se c'è, diventa una nota veloce sul giorno della ricaduta.</summary>
public partial class PhoneRelapseSheet : UserControl, IPhoneRecordingSheet, IPhoneClosableSheet
{
    private readonly HabitScreenViewModel? _screen;
    private readonly AbstinenceQuickAddViewModel? _vm;
    private bool _recording;

    public event EventHandler? Recorded;
    public event EventHandler<bool>? CloseRequested;

    /// <summary>Solo per il designer e il caricatore XAML.</summary>
    public PhoneRelapseSheet() => InitializeComponent();

    public PhoneRelapseSheet(HabitScreenViewModel screen, AbstinenceQuickAddViewModel quickAdd) : this()
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(quickAdd);
        _screen = screen;
        _vm = quickAdd;
        quickAdd.ErrorMessage = null;
        DataContext = quickAdd;

        var now = quickAdd.LocalNow;
#pragma warning disable CA1863 // stringa localizzata, una volta per foglio
        NowHint.Text = string.Format(CultureInfo.CurrentCulture, Strings.Sheet_Relapse_NowAt,
            now.ToString("t", CultureInfo.CurrentCulture));
#pragma warning restore CA1863

        // Il calendario va dal giorno d'inizio del periodo a oggi; aperto su un giorno passato (la Home su un altro
        // giorno), "Prima…" parte già scelto su quel giorno a mezzogiorno, come una registrazione retroattiva.
        EarlierDay.DisplayDateEnd = now.Date;
        if (quickAdd.LocalStartedAt is { } started) EarlierDay.DisplayDateStart = started.Date;
        // Il giorno dell'abitudine (col suo reset) dice se la Home è su un altro giorno, non la data dell'orologio.
        var pastDay = !screen.IsSelectedDayToday;
        var day = pastDay ? screen.SelectedDay.ToDateTime(TimeOnly.MinValue) : now.Date;
        // Un giorno della Home prima dell'inizio del periodo non può avere la ricaduta (e il Calendar non accetta una
        // data fuori dai suoi limiti): si parte dal giorno d'inizio (review agy del Task 4).
        if (quickAdd.LocalStartedAt is { } first && day < first.Date) day = first.Date;
        if (day > now.Date) day = now.Date;
        EarlierDay.SelectedDate = day;
        EarlierDay.DisplayDate = day;
        EarlierTime.SelectedTime = pastDay ? new TimeSpan(12, 0, 0) : new TimeSpan(now.Hour, now.Minute, 0);
        EarlierOption.IsChecked = pastDay;
        NowOption.IsChecked = !pastDay;

        RecordButton.Click += OnRecordClick;
        CancelButton.Click += (_, _) => CloseRequested?.Invoke(this, false);
    }

    /// <summary>L'istante scelto: adesso, oppure giorno e ora di "Prima…" sull'orologio del dispositivo.</summary>
    internal DateTimeOffset? ChosenInstant()
    {
        if (_vm is null) return null;
        if (NowOption.IsChecked == true) return _vm.LocalNow;
        if (EarlierDay.SelectedDate is not { } d || EarlierTime.SelectedTime is not { } t) return null;
        return _vm.LocalInstant(DateOnly.FromDateTime(d), TimeOnly.FromTimeSpan(t));
    }

    private async void OnRecordClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_vm is null || _recording) return;
            if (ChosenInstant() is not { } at)
            {
                // "Prima…" senza giorno (un secondo tocco sul giorno lo deseleziona) o senza ora: lo si dice.
                _vm.ErrorMessage = Strings.Sheet_Relapse_PickDayTime;
                return;
            }
            _recording = true;
            try
            {
                if (await _vm.LapseAtAsync(at, NoteBox.Text).ConfigureAwait(true))
                    Recorded?.Invoke(this, EventArgs.Empty);
            }
            finally { _recording = false; }
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneRelapseSheet.Record", ex);
        }
    }
}

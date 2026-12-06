using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitScreen;

namespace Recordum.UI.Phone;

/// <summary>La riga del giorno in testa a un foglio di registrazione: dice su che giorno si scrive e lo lascia cambiare
/// dentro il foglio (<see cref="HabitScreenViewModel.SelectDayAsync"/>, mai oltre oggi).</summary>
public partial class PhoneSheetDayLine : UserControl
{
    private HabitScreenViewModel? _vm;

    public PhoneSheetDayLine()
    {
        InitializeComponent();
        OtherDayButton.Click += OnOtherDayClick;
        DayCalendar.SelectedDatesChanged += OnDayPicked;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.PropertyChanged -= OnScreenChanged;
        _vm = DataContext as HabitScreenViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnScreenChanged;
        RefreshText();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_vm is not null) _vm.PropertyChanged -= OnScreenChanged;
        _vm = null;
    }

    private void OnScreenChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HabitScreenViewModel.SelectedDay) or nameof(HabitScreenViewModel.IsSelectedDayToday)
            or nameof(HabitScreenViewModel.SelectedDayLabel))
            RefreshText();
    }

    private void RefreshText()
    {
        if (_vm is null) { DayText.Text = null; return; }
#pragma warning disable CA1863 // stringa localizzata, solo quando cambia il giorno
        DayText.Text = _vm.IsSelectedDayToday
            ? Strings.Sheet_Today
            : string.Format(CultureInfo.CurrentCulture, Strings.Head_RecordingFor, _vm.SelectedDayLabel);
#pragma warning restore CA1863
    }

    private void OnOtherDayClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        if (DayCalendar.IsVisible) { DayCalendar.IsVisible = false; return; }
        DayCalendar.DisplayDateEnd = _vm.CurrentDay.ToDateTime(TimeOnly.MinValue);
        DayCalendar.DisplayDate = _vm.SelectedDay.ToDateTime(TimeOnly.MinValue);
        DayCalendar.SelectedDate = null;
        DayCalendar.IsVisible = true;
    }

    private async void OnDayPicked(object? sender, SelectionChangedEventArgs e)
    {
        try
        {
            if (_vm is null || DayCalendar.SelectedDate is not { } picked) return;
            var day = DateOnly.FromDateTime(picked);
            if (day > _vm.CurrentDay) return;
            DayCalendar.IsVisible = false;
            await _vm.SelectDayAsync(day).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Diagnostics.CrashLogger.Log("PhoneSheetDayLine.PickDay", ex);
        }
    }
}

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.Presentation.ViewModels.HabitScreen.Today;
using Recordum.Presentation;

namespace Recordum.UI.Views.HabitScreen.Head;

/// <summary>La testa della schermata. Ricostruisce il comando quando cambiano il caso, il quick-add o il contenuto del
/// diario; sotto i 640 px (740 se c'è una scala) il comando va sotto il nome, sotto i 420 i numeri vanno su due colonne.</summary>
public partial class HabitHeadView : HabitCommandScope
{
    private const double StackBelow = 640;
    /// <summary>Una scala non va a capo: il comando che ne ha una passa sotto il nome prima degli altri.</summary>
    private const double StackScaleBelow = 740;
    private const double TwoFiguresBelow = 420;
    /// <summary>Accanto a un comando largo al nome restano 200 px, più il suo margine e quelli della testa: le caselle vanno a capo.</summary>
    private const double NameRoom = 200 + 16 + 32;
    private HabitScreenViewModel? _vm;
    private TodayStripViewModel? _strip;

    private Flyout OtherDayFlyout => (Flyout)OtherDayButton.Flyout!;

    public HabitHeadView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Rebind();
        OtherDayFlyout.Opening += (_, _) => PrepareCalendar();
        OtherDayCalendar.SelectedDatesChanged += OnOtherDayPicked;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty) ApplyWidth(Bounds.Width);
    }

    private void ApplyWidth(double width)
    {
        if (width <= 0) return;
        var stacked = width < (HasScale ? StackScaleBelow : StackBelow);
        Grid.SetRow(CommandBlock, stacked ? 1 : 0);
        Grid.SetColumn(CommandBlock, stacked ? 0 : 1);
        CommandBlock.HorizontalAlignment = stacked ? Avalonia.Layout.HorizontalAlignment.Left : Avalonia.Layout.HorizontalAlignment.Right;
        CommandHost.HorizontalAlignment = CommandBlock.HorizontalAlignment;
        CommandBlock.MaxWidth = stacked ? double.PositiveInfinity : width - NameRoom;
        CommandBlock.Margin = stacked ? new Thickness(0, 10, 0, 0) : default;
        NameBlock.Margin = stacked ? default : new Thickness(0, 0, 16, 0);
        FiguresHost.Columns = width < TwoFiguresBelow ? 2 : 4;
    }

    private void Rebind()
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        if (_strip is not null) _strip.PropertyChanged -= OnStripPropertyChanged;
        _vm = DataContext as HabitScreenViewModel;
        _strip = _vm?.TodayStrip;
        if (_vm is not null) _vm.PropertyChanged += OnVmPropertyChanged;
        if (_strip is not null) _strip.PropertyChanged += OnStripPropertyChanged;
        RebuildCommand();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HabitScreenViewModel.Case) or nameof(HabitScreenViewModel.QuickAdd)) RebuildCommand();
    }

    private void OnStripPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TodayStripViewModel.Content) && _vm?.Case == HabitCase.Journal) RebuildCommand();
    }

    private void RebuildCommand()
    {
        CommandHost.Child = _vm is null ? null : HeadCommandTemplate.Build(_vm);
        ApplyWidth(Bounds.Width);
    }

    private bool HasScale => _vm?.QuickAdd switch
    {
        MeasuredQuickAddViewModel measured => measured.Row?.Cells.Any(IsScale) == true,
        CounterSeriesQuickAddViewModel series => series.Series.Any(row => row.Cells.Any(IsScale)),
        _ => false,
    };

    private static bool IsScale(SeriesCellViewModel cell) => cell.Kind == MetricInputKind.Scale;

    private void PrepareCalendar()
    {
        if (_vm is null) return;
        OtherDayCalendar.DisplayDateEnd = _vm.CurrentDay.ToDateTime(TimeOnly.MinValue);
        OtherDayCalendar.DisplayDate = _vm.SelectedDay.ToDateTime(TimeOnly.MinValue);
        OtherDayCalendar.SelectedDate = null;
    }

    private async void OnOtherDayPicked(object? sender, SelectionChangedEventArgs e)
    {
        try
        {
            if (_vm is null || OtherDayCalendar.SelectedDate is not { } picked) return;
            var day = DateOnly.FromDateTime(picked);
            if (day > _vm.CurrentDay) return;
            OtherDayFlyout.Hide();
            await _vm.SelectDayAsync(day);
        }
        catch (Exception ex) { FailureLog.Write("OnOtherDayPicked failed", ex); }
    }
}

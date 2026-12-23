using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Recordum.Core.Enums;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.UI.Behaviors;
using Recordum.UI.Converters;
using Recordum.UI.Diagnostics;

namespace Recordum.UI.Phone;

/// <summary>Il foglio del valore per un contatore misurato (onda 5, Task 3): il primo valore numerico nella casella grande
/// (tastiera numerica, fuoco all'apertura), le altre celle sotto; "Registra" scrive sul giorno dello schermo e chiude.</summary>
public partial class PhoneMeasuredSheet : UserControl, IPhoneRecordingSheet
{
    private readonly CounterSeriesQuickAddViewModel? _vm;

    public event EventHandler? Recorded;

    /// <summary>Solo per il designer e il caricatore XAML.</summary>
    public PhoneMeasuredSheet() => InitializeComponent();

    public PhoneMeasuredSheet(HabitScreenViewModel screen, CounterSeriesQuickAddViewModel quickAdd) : this()
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(quickAdd);
        _vm = quickAdd;
        DataContext = quickAdd;
        DayLine.DataContext = screen;
#pragma warning disable CA1863 // stringa localizzata, una volta per foglio
        SaveButton.Content = string.Format(CultureInfo.CurrentCulture, Strings.Sheet_RecordHabit, screen.Node?.Name ?? string.Empty);
#pragma warning restore CA1863
        SaveButton.Click += OnSaveClick;

        var cells = quickAdd.Series.Count > 0 ? quickAdd.Series[0].Cells : [];
        var primary = cells.FirstOrDefault(IsPrimaryNumber);
        if (primary is not null)
        {
            // La casella grande prende il valore con la cultura dell'interfaccia (35,5 in italiano), come la cella.
            var path = primary.Type == MetricType.Integer
                ? nameof(SeriesCellViewModel.IntegerValue)
                : nameof(SeriesCellViewModel.DecimalValue);
            // La casella ha la cella come DataContext: la guardia (R10) svuota il valore quando il testo è rifiutato,
            // invece di lasciare quello di prima e registrarlo in silenzio (review del Task 3).
            ValueBox.DataContext = primary;
            ValueBox.Bind(TextBox.TextProperty, new Binding(path)
            {
                Mode = BindingMode.TwoWay,
                Converter = primary.Type == MetricType.Integer ? SheetNumberConverter.Whole : SheetNumberConverter.Fractional,
            });
            if (primary.Type == MetricType.Integer)
                RejectedTextGuard.Watch<SeriesCellViewModel>(ValueBox, ValueBox, vm => vm.IntegerValue = null);
            else
                RejectedTextGuard.Watch<SeriesCellViewModel>(ValueBox, ValueBox, vm => vm.DecimalValue = null);
            UnitText.Text = primary.UnitLabel;
            ValueCaption.Text = primary.Name;
            ValueBox.IsVisible = true;
        }
        OtherCells.ItemsSource = cells.Where(c => !ReferenceEquals(c, primary)).ToList();
    }

    private static bool IsPrimaryNumber(SeriesCellViewModel c) =>
        c.Kind == MetricInputKind.Measured && c.Type is MetricType.Integer or MetricType.Decimal;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // Il valore si scrive subito: il fuoco apre la tastiera numerica senza un tocco in più.
        if (ValueBox.IsVisible) Dispatcher.UIThread.Post(() => ValueBox.Focus(), DispatcherPriority.Loaded);
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_vm is null || _vm.IsSaving) return;
            await _vm.SaveAsync().ConfigureAwait(true);
            if (_vm.ErrorMessage is null) Recorded?.Invoke(this, EventArgs.Empty);
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneMeasuredSheet.Save", ex);
        }
    }
}

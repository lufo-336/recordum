using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Reactive;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Recordum.UI.Behaviors;
using Avalonia.Data.Converters;
using Recordum.Core.Enums;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Goals;
using Recordum.Presentation.ViewModels.HabitBuilder;

namespace Recordum.UI.Views.HabitBuilder;

public partial class HabitBuilderView : UserControl
{
    // Le programmazioni nello scope del mattone (Monthly/Custom restano in Configura) e le etichette
    // localizzate: mai il nome grezzo dell'enum (F0-11).
    public static readonly ScheduleType[] ScheduleTypes =
        [ScheduleType.Daily, ScheduleType.SpecificDays, ScheduleType.WeeklyX, ScheduleType.EveryXDays, ScheduleType.Free];
    public static readonly StreakMode[] StreakModes = Enum.GetValues<StreakMode>();
    public static readonly StreakRecovery[] StreakRecoveries = Enum.GetValues<StreakRecovery>();

    // "Si comporta come **{0}** · ...": le due meta' della stessa stringa attorno alla parola in grassetto. Proprieta', non
    // campi: si leggono al caricamento della vista, nella lingua di quel momento.
    private const string WordMarker = "**{0}**";
    public static string DerivedLineBefore => Strings.HabitBuilder_DerivedType_Line.Split(WordMarker)[0];
    public static string DerivedLineAfter => Strings.HabitBuilder_DerivedType_Line.Split(WordMarker)[^1];

    /// <summary>L'etichetta sopra il selettore di un campo (UX-12): l'unita' per Quantita' e Tempo, la scala per Scala.</summary>
    public static readonly IValueConverter PickerCaption = new FuncValueConverter<FieldNature, string>(n => n switch
    {
        FieldNature.Quantity or FieldNature.Time => Strings.HabitBuilder_Field_Unit,
        FieldNature.Scale => Strings.Editor_Field_Scale,
        _ => string.Empty,
    });

    /// <summary>Quantita' e Tempo hanno un'unita'; quali, lo dice il campo.</summary>
    public static readonly IValueConverter HasUnit = new FuncValueConverter<FieldNature, bool>(n => n is FieldNature.Quantity or FieldNature.Time);

    /// <summary>Solo i campi con un'unita' o una scala mostrano il selettore e la sua etichetta (Testo libero no).</summary>
    public static readonly IValueConverter HasPicker = new FuncValueConverter<FieldNature, bool>(n => n != FieldNature.Text);

    /// <summary>Sotto questa larghezza l'anteprima ("Come appare in Home") scende sotto i blocchi.</summary>
    public const double NarrowWidth = 720;
    private bool _narrow;

    public static readonly IValueConverter ScheduleLabel = new FuncValueConverter<ScheduleType, string>(t => t switch
    {
        ScheduleType.Daily => Strings.HabitBuilder_Schedule_Daily,
        ScheduleType.SpecificDays => Strings.HabitBuilder_Schedule_SpecificDays,
        ScheduleType.WeeklyX => Strings.HabitBuilder_Schedule_WeeklyX,
        ScheduleType.EveryXDays => Strings.HabitBuilder_Schedule_EveryXDays,
        ScheduleType.Free => Strings.Schedule_Free,
        _ => string.Empty,
    });
    public static readonly IValueConverter StreakModeLabel = new FuncValueConverter<StreakMode, string>(m => StreakLabels.For(m));
    public static readonly IValueConverter StreakRecoveryLabel = new FuncValueConverter<StreakRecovery, string>(r => StreakLabels.For(r));
    // La riga sotto ciascuna scelta: che cosa succede davvero.
    public static readonly IValueConverter StreakModeHelpText = new FuncValueConverter<StreakMode, string>(m => StreakLabels.Help(m));
    public static readonly IValueConverter StreakRecoveryHelpText = new FuncValueConverter<StreakRecovery, string>(r => StreakLabels.Help(r));
    public static readonly IValueConverter GoalPeriodLabel = new FuncValueConverter<GoalPeriodChoice, string>(GoalPeriods.Label);
    public static readonly IValueConverter NatureLabel = new FuncValueConverter<FieldNature, string>(n => n switch
    {
        FieldNature.Quantity => Strings.HabitBuilder_DefaultField_Quantity,
        FieldNature.Time => Strings.HabitBuilder_DefaultField_Time,
        FieldNature.Scale => Strings.HabitBuilder_DefaultField_Scale,
        FieldNature.Text => Strings.HabitBuilder_DefaultField_Text,
        _ => string.Empty,
    });

    public HabitBuilderView()
    {
        InitializeComponent();
        var countHowGroup = $"builder-counthow-{Guid.NewGuid():N}";
        CountHowTimes.GroupName = countHowGroup;
        CountHowSessions.GroupName = countHowGroup;
        CountHowValues.GroupName = countHowGroup;
        // Finché il tipo resta Azione, toccare «Valori» mostra il suggerimento ma non lascia acceso il segmento.
        CountHowValues.IsCheckedChanged += (_, _) =>
        {
            if (CountHowValues.IsChecked == true && DataContext is HabitBuilderViewModel { IsCountValues: false })
                Dispatcher.UIThread.Post(() =>
                {
                    if (CountHowValues.IsChecked == true && DataContext is HabitBuilderViewModel { IsCountValues: false })
                        CountHowValues.IsChecked = false;
                });
        };
        // Ciò che si salva è ciò che si vede: un testo rifiutato dal binding (altro separatore, raggruppamento)
        // svuota il valore, cosi' Lancia non salva quello vecchio mentre la casella mostra altro (come MetricCellView).
        RejectedTextGuard.Watch<HabitBuilderViewModel>(WeeklyTargetBox, this, vm => vm.Schedule.WeeklyTarget = null);
        RejectedTextGuard.Watch<HabitBuilderViewModel>(EveryXDaysBox, this, vm => vm.Schedule.EveryXDays = null);
        RejectedTextGuard.Watch<HabitBuilderViewModel>(GoalTargetBox, this, vm => vm.GoalBrick.Target = null);
        RejectedTextGuard.Watch<HabitBuilderViewModel>(ToleranceBox, this, vm => vm.Schedule.StreakToleranceMinutes = null);
        RejectedTextGuard.Watch<HabitBuilderViewModel>(RollingDaysBox, this, vm => vm.GoalBrick.Days = null);
        RejectedTextGuard.Watch<HabitBuilderViewModel>(RestBox, this, vm => vm.SessionBrick.RestTimerSeconds = null);
        // Per queste tre il valore vuoto e' un "nessuno" valido: svuotarlo non basta, il testo rifiutato deve fermare la
        // creazione finche' la casella e' rossa (il ViewModel lo sa da qui).
        ReportRejected(ToleranceBox, BuilderNumberInput.Tolerance);
        ReportRejected(RollingDaysBox, BuilderNumberInput.RollingDays);
        ReportRejected(RestBox, BuilderNumberInput.Rest);
    }

    private void ReportRejected(TextBox box, BuilderNumberInput input) =>
        box.GetObservable(DataValidationErrors.HasErrorsProperty).Subscribe(new AnonymousObserver<bool>(hasErrors =>
            (DataContext as HabitBuilderViewModel)?.SetInputRejected(input, hasErrors)));

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Arrange(e.NewSize.Width < NarrowWidth);
    }

    // Stretto: l'anteprima va in cima alla colonna che scorre (un solo scorrimento), la colonna di destra sparisce,
    // tessere e barra in basso si adattano ai 360 px. Largo: torna colonna fissa a destra.
    private void Arrange(bool narrow)
    {
        if (narrow == _narrow) return;
        _narrow = narrow;
        ((Panel)PreviewHost.Parent!).Children.Remove(PreviewHost);
        if (narrow)
        {
            LayoutGrid.ColumnDefinitions[1].Width = new GridLength(0);
            PreviewHost.BorderThickness = new Thickness(0, 0, 0, 1);
            PreviewHost.Margin = new Thickness(0, 0, 0, 20);
            BlocksStack.Margin = new Thickness(16, 12);
            BlocksStack.Children.Insert(0, PreviewHost);
        }
        else
        {
            LayoutGrid.ColumnDefinitions[1].Width = new GridLength(360);
            PreviewHost.BorderThickness = new Thickness(1, 0, 0, 0);
            PreviewHost.Margin = default;
            BlocksStack.Margin = new Thickness(24, 20);
            LayoutGrid.Children.Add(PreviewHost);
        }

        TilesGrid.Columns = narrow ? 2 : 4;
        PreviewPane.RowOnly = narrow;
        ArrangeActionBar(narrow);
        foreach (var grid in FieldList.GetVisualDescendants().OfType<Grid>().Where(g => g.Name == "FieldGrid"))
            ApplyFieldGridLayout(grid, narrow);
    }

    private void ArrangeActionBar(bool narrow)
    {
        foreach (Control c in new Control[] { CancelButton, LaunchBlockedText, TemplateSavedText, SaveAsTemplateButton, LaunchButton })
            ((Panel)c.Parent!).Children.Remove(c);

        if (narrow)
        {
            ActionBar.Padding = new Thickness(12, 10);
            ActionGrid.IsVisible = false;
            NarrowActionStack.IsVisible = true;
            LaunchBlockedText.TextAlignment = TextAlignment.Left;
            LaunchBlockedText.Margin = default;
            TemplateSavedText.Margin = default;
            LaunchButton.Margin = default;
            CancelButton.HorizontalAlignment = HorizontalAlignment.Left;

            NarrowStatusHost.Children.Add(LaunchBlockedText);
            NarrowTemplateRow.Children.Add(SaveAsTemplateButton);
            NarrowTemplateRow.Children.Add(TemplateSavedText);
            Grid.SetColumn(CancelButton, 0);
            NarrowPrimaryRow.Children.Add(CancelButton);
            Grid.SetColumn(LaunchButton, 1);
            NarrowPrimaryRow.Children.Add(LaunchButton);
        }
        else
        {
            ActionBar.Padding = new Thickness(16, 12);
            NarrowActionStack.IsVisible = false;
            ActionGrid.IsVisible = true;
            LaunchBlockedText.TextAlignment = TextAlignment.Right;
            LaunchBlockedText.Margin = new Thickness(12, 0);
            TemplateSavedText.Margin = new Thickness(0, 0, 8, 0);
            LaunchButton.Margin = new Thickness(8, 0, 0, 0);
            CancelButton.HorizontalAlignment = HorizontalAlignment.Stretch;

            Grid.SetColumn(CancelButton, 0);
            ActionGrid.Children.Add(CancelButton);
            Grid.SetColumn(LaunchBlockedText, 1);
            ActionGrid.Children.Add(LaunchBlockedText);
            Grid.SetColumn(TemplateSavedText, 2);
            ActionGrid.Children.Add(TemplateSavedText);
            Grid.SetColumn(SaveAsTemplateButton, 3);
            ActionGrid.Children.Add(SaveAsTemplateButton);
            Grid.SetColumn(LaunchButton, 4);
            ActionGrid.Children.Add(LaunchButton);
        }
    }

    private void OnFieldGridLoaded(object? sender, RoutedEventArgs e)
    {
        if (sender is Grid grid)
            ApplyFieldGridLayout(grid, _narrow);
    }

    private static void ApplyFieldGridLayout(Grid grid, bool narrow)
    {
        var byName = grid.Children.OfType<Control>().Where(c => c.Name is not null).ToDictionary(c => c.Name!);
        if (!byName.TryGetValue("FieldNatureBadge", out var badge)
            || !byName.TryGetValue("FieldNameCaption", out var nameCaption)
            || !byName.TryGetValue("FieldNameBox", out var nameBox)
            || !byName.TryGetValue("FieldPickerCaption", out var pickerCaption)
            || !byName.TryGetValue("FieldPickerPanel", out var pickerPanel)
            || !byName.TryGetValue("FieldQuantityExtras", out var quantityExtras)
            || !byName.TryGetValue("NewScaleButton", out var newScale)
            || !byName.TryGetValue("RemoveFieldButton", out var remove))
        {
            return;
        }

        if (narrow)
        {
            grid.ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto");
            grid.RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto");

            Grid.SetRow(nameCaption, 0); Grid.SetColumn(nameCaption, 1); Grid.SetColumnSpan(nameCaption, 2);
            Grid.SetRow(badge, 1); Grid.SetColumn(badge, 0); Grid.SetColumnSpan(badge, 1);
            Grid.SetRow(nameBox, 1); Grid.SetColumn(nameBox, 1); Grid.SetColumnSpan(nameBox, 2);
            Grid.SetRow(remove, 1); Grid.SetColumn(remove, 3); Grid.SetColumnSpan(remove, 1);

            Grid.SetRow(pickerCaption, 2); Grid.SetColumn(pickerCaption, 0); Grid.SetColumnSpan(pickerCaption, 4);
            pickerCaption.Margin = new Thickness(0, 8, 0, 2);

            Grid.SetRow(pickerPanel, 3); Grid.SetColumn(pickerPanel, 0); Grid.SetColumnSpan(pickerPanel, 2);
            pickerPanel.Margin = default;

            Grid.SetRow(quantityExtras, 3); Grid.SetColumn(quantityExtras, 2); Grid.SetColumnSpan(quantityExtras, 2);
            Grid.SetRow(newScale, 3); Grid.SetColumn(newScale, 2); Grid.SetColumnSpan(newScale, 2);
        }
        else
        {
            grid.ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto");
            grid.RowDefinitions = new RowDefinitions("Auto,Auto");

            Grid.SetRow(nameCaption, 0); Grid.SetColumn(nameCaption, 1); Grid.SetColumnSpan(nameCaption, 1);
            Grid.SetRow(badge, 1); Grid.SetColumn(badge, 0); Grid.SetColumnSpan(badge, 1);
            Grid.SetRow(nameBox, 1); Grid.SetColumn(nameBox, 1); Grid.SetColumnSpan(nameBox, 1);

            Grid.SetRow(pickerCaption, 0); Grid.SetColumn(pickerCaption, 2); Grid.SetColumnSpan(pickerCaption, 1);
            pickerCaption.Margin = new Thickness(8, 0, 0, 2);

            Grid.SetRow(pickerPanel, 1); Grid.SetColumn(pickerPanel, 2); Grid.SetColumnSpan(pickerPanel, 1);
            pickerPanel.Margin = new Thickness(8, 0, 0, 0);

            Grid.SetRow(quantityExtras, 1); Grid.SetColumn(quantityExtras, 3); Grid.SetColumnSpan(quantityExtras, 1);
            Grid.SetRow(newScale, 1); Grid.SetColumn(newScale, 3); Grid.SetColumnSpan(newScale, 1);
            Grid.SetRow(remove, 1); Grid.SetColumn(remove, 4); Grid.SetColumnSpan(remove, 1);
        }
    }
}

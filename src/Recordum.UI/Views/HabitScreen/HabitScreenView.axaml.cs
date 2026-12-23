using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.UI.Converters;
using Recordum.UI.Views.HabitScreen.Journal;

namespace Recordum.UI.Views.HabitScreen;

public partial class HabitScreenView : UserControl
{
    private HabitScreenViewModel? _vm;

    public HabitScreenView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Rebind();
        ColumnResizeThumb.DragDelta += OnColumnResizeDelta;
        ColumnResizeThumb.DragCompleted += (_, _) => { if (_vm is { } vm) _ = vm.PersistColumnWidthsAsync(); };
        ColumnResizeThumb.DoubleTapped += OnColumnResizeReset;
        ActualThemeVariantChanged += (_, _) => ApplyAccent();   // la variante "testo" dipende dal tema
    }

    // ---- colonne: larghezza (pixel della Cronologia, resto alla Configura), MinWidth e maniglia dal ViewModel ----

    // Con due colonne aperte la Cronologia ha larghezza in pixel (quella del ViewModel) e la Configura prende il
    // resto: la maniglia sul confine sposta il confine esattamente del trascinamento.
    private void OnColumnResizeDelta(object? sender, VectorEventArgs e)
    {
        if (_vm is not { } vm) return;
        vm.SetColumnWidth(HabitColumn.Cronologia, vm.GetColumnWidth(HabitColumn.Cronologia) + e.Vector.X);
    }

    private void OnColumnResizeReset(object? sender, TappedEventArgs e)
    {
        if (_vm is not { } vm) return;
        vm.ResetColumnWidth(HabitColumn.Cronologia);
        _ = vm.PersistColumnWidthsAsync();
        e.Handled = true;
    }

    // Una colonna aperta non scende sotto 320; la griglia ha MinWidth = somma dei minimi (con due colonne la
    // Cronologia conta la sua larghezza in pixel): oltre, scorre lo ScrollViewer. Una chiusa non costruisce il
    // contenuto (decisione 3): il corpo della Cronologia si crea all'apertura e si butta alla chiusura.
    private void UpdateColumns()
    {
        if (_vm is not { } vm) return;
        // La Cronologia ha larghezza in pixel (e la maniglia) solo quando la Configura le sta accanto.
        var both = vm.ShowCronologia && vm.ShowConfigura && !vm.ShowNote && !vm.ShowDettaglio;
        var defs = ColumnsGrid.ColumnDefinitions;
        // Colonne: 0 Panoramica (solo gruppi), 1 Diario (solo diari), 2 Cronologia, 3 Dettaglio, 4 Note, 5 Configura. Si dividono il resto a stella.
        static GridLength Star(bool open) => open ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        defs[0].Width = Star(vm.ShowPanoramica);
        defs[0].MinWidth = vm.ShowPanoramica ? 320 : 0;
        defs[1].Width = Star(vm.ShowDiario);
        defs[1].MinWidth = vm.ShowDiario ? 320 : 0;
        defs[2].Width = both ? new GridLength(vm.CronologiaWidth) : Star(vm.ShowCronologia);
        defs[2].MinWidth = vm.ShowCronologia ? 320 : 0;
        defs[3].Width = Star(vm.ShowDettaglio);
        defs[3].MinWidth = vm.ShowDettaglio ? 320 : 0;
        defs[4].Width = Star(vm.ShowNote);
        defs[4].MinWidth = vm.ShowNote ? 320 : 0;
        defs[5].Width = Star(vm.ShowConfigura);
        defs[5].MinWidth = vm.ShowConfigura ? 320 : 0;
        ColumnsGrid.MinWidth = both ? vm.CronologiaWidth + 320 * (vm.ShowDiario ? 2 : 1) : vm.OpenColumnsMinWidth;
        ColumnResizeThumb.IsVisible = both;
        if (vm.ShowPanoramica && PanoramicaHost.Child is null)
            PanoramicaHost.Child = new Group.PanoramicaColumnView { DataContext = vm };
        else if (!vm.ShowPanoramica) PanoramicaHost.Child = null;
        if (vm.ShowCronologia && CronologiaHost.Child is null)
            CronologiaHost.Child = new CronologiaColumnView { DataContext = vm };
        else if (!vm.ShowCronologia) CronologiaHost.Child = null;
        if (vm.ShowDettaglio && DettaglioHost.Child is null)
            DettaglioHost.Child = new Detail.DetailColumnView { DataContext = vm.Detail };
        else if (!vm.ShowDettaglio) DettaglioHost.Child = null;
        // Note: stessa regola; chiudendola, il testo non salvato si salva (mai perso).
        if (vm.ShowNote && NoteHost.Child is null)
            NoteHost.Child = new Notes.NotesColumnView { DataContext = vm.Notes };
        else if (!vm.ShowNote && NoteHost.Child is not null)
        {
            vm.Notes.SavePending();
            NoteHost.Child = null;
        }
        // Configura: stessa regola (decisione 3). Il suo DataContext e' l'editor, che vive piu' della colonna.
        if (vm.ShowConfigura && ConfiguraHost.Child is null)
            ConfiguraHost.Child = new HabitEditor.EditorPane { DataContext = vm.Editor, Group = vm.Panoramica };   // il Contenuto di un gruppo
        else if (!vm.ShowConfigura) ConfiguraHost.Child = null;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        HonourWriteRequest();
    }

    // La finestra che si chiude toglie la vista senza passare dalla colonna: il testo della nota si salva anche così.
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (NoteHost.Child is not null) _vm?.Notes.SavePending();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnWriteRequested(object? sender, EventArgs e) => HonourWriteRequest();

    // «Scrivi la voce di oggi», «Diario» dalla barra a sinistra: il cursore va dove si scrive. Dopo il layout, perché la
    // colonna o la scheda possono nascere adesso.
    private void HonourWriteRequest()
    {
        if (!this.IsAttachedToVisualTree() || _vm?.TakeWriteRequest() != true) return;
        Dispatcher.UIThread.Post(() => DiarioHost.GetVisualDescendants().OfType<IWritingSurface>().FirstOrDefault()?.TakeFocus(), DispatcherPriority.Loaded);
    }

    // Le colonne che non entrano scorrono: quella appena aperta si vede tutta. Dopo il layout, perché la sua larghezza nasce adesso.
    private void OnColumnOpened(object? sender, HabitColumn column)
    {
        Border opened = column switch
        {
            HabitColumn.Panoramica => PanoramicaColumn,
            HabitColumn.Diario => DiarioColumn,
            HabitColumn.Cronologia => CronologiaColumn,
            HabitColumn.Dettaglio => DettaglioColumn,
            HabitColumn.Note => NoteColumn,
            _ => ConfiguraColumn,
        };
        Dispatcher.UIThread.Post(() => opened.BringIntoView(), DispatcherPriority.Loaded);
    }

    private void Rebind()
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.WriteRequested -= OnWriteRequested;
            _vm.ColumnOpened -= OnColumnOpened;
        }
        if (NoteHost.Child is not null) _vm?.Notes.SavePending();
        _vm = DataContext as HabitScreenViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.WriteRequested += OnWriteRequested;
            _vm.ColumnOpened += OnColumnOpened;
        }
        ApplyAccent();
        ApplyDiarySize();
        ConfiguraHost.Child = null;
        NoteHost.Child = null;
        DettaglioHost.Child = null;
        PanoramicaHost.Child = null;
        CronologiaHost.Child = null;   // un altro ViewModel: il corpo si ricostruisce col nuovo contesto
        UpdateColumns();
        HonourWriteRequest();
    }

    private void ApplyDiarySize() => Classes.Set("diarypage", _vm is { DiarySize: not DiarySize.Column });

    // Il tab riusato per un'altra abitudine (anteprima) cambia Node senza ricostruire la view.
    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HabitScreenViewModel.Node)) ApplyAccent();
        if (e.PropertyName == nameof(HabitScreenViewModel.DiarySize)) ApplyDiarySize();
        if (e.PropertyName is nameof(HabitScreenViewModel.ShowPanoramica) or nameof(HabitScreenViewModel.ShowCronologia) or nameof(HabitScreenViewModel.ShowConfigura)
            or nameof(HabitScreenViewModel.ShowDiario) or nameof(HabitScreenViewModel.ShowNote) or nameof(HabitScreenViewModel.ShowDettaglio)
            or nameof(HabitScreenViewModel.CronologiaWidth) or nameof(HabitScreenViewModel.ConfiguraWidth)
            or nameof(HabitScreenViewModel.OpenColumnsMinWidth)) UpdateColumns();
    }

    // Le chiavi Fluent che dipingono l'accento dei controlli (check, slider, selezione di lista, fuoco dei
    // campi di testo). Misurato: la famiglia SystemAccentColor/Light1-3/Dark1-3 NON e' letta da nessuno di
    // questi controlli (i pennelli sono costruiti a livello tema e non rileggono una risorsa locale), quindi
    // non la si scrive; sono queste chiavi a contare. Ognuna ha il suo pixel in
    // HabitScreenViewTests.The_screen_accent_is_the_habit_colour.
    private static readonly string[] FluentAccentKeys =
    [
        "SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed",
        "SystemControlHighlightListAccentLowBrush", "SystemControlHighlightListAccentMediumBrush",
        "SystemControlHighlightListAccentHighBrush", "TextControlBorderBrushFocused",
        "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillCheckedPointerOver",
        "CheckBoxCheckBackgroundFillCheckedPressed",
        "CheckBoxCheckBackgroundStrokeCheckedPointerOver",
    ];

    private static readonly string[] HabitKeys = ["Brush.Habit", "Brush.HabitText", "Brush.HabitTint"];

    /// <summary>Le risorse non hanno DataContext: a ogni cambio di colore si riscrivono qui le chiavi Fluent. Senza
    /// colore valido si tolgono e torna l'accento dell'app. Ogni pennello eredita l'opacita' di quello del tema (la
    /// selezione di lista e' una tinta, non un blocco pieno). Brush.Accent non si tocca: resta l'inchiostro.</summary>
    private void ApplyAccent()
    {
        if (_vm?.Node?.Color is not { } hex || !Color.TryParse(hex, out var c))
        {
            foreach (var k in FluentAccentKeys.Concat(HabitKeys)) Resources.Remove(k);
            return;
        }
        var theme = ActualThemeVariant;
        // Il comando che registra (Button.record): il colore pieno, la sua variante "testo" e la tinta di riga.
        var tint = Application.Current!.TryGetResource("Opacity.RowTint", theme, out var t) && t is double d ? d : 0.09;
        Resources["Brush.Habit"] = new SolidColorBrush(c);
        Resources["Brush.HabitText"] = HabitTextBrushConverter.BrushFor(hex, theme);
        Resources["Brush.HabitTint"] = new SolidColorBrush(c, tint);
        foreach (var k in FluentAccentKeys)
        {
            var opacity = Application.Current!.TryGetResource(k, theme, out var v) && v is ISolidColorBrush b
                ? b.Opacity * b.Color.A / 255.0 : 1.0;
            Resources[k] = new SolidColorBrush(c, opacity);
        }
    }
}

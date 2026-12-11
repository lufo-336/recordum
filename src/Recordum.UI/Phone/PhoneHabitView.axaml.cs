using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.Presentation.ViewModels.HabitScreen.Today;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.UI.Converters;
using Recordum.UI.Diagnostics;
using Recordum.UI.Views.HabitEditor;
using Recordum.UI.Views.HabitScreen;
using Recordum.UI.Views.HabitScreen.Group;
using Recordum.UI.Views.HabitScreen.Head;
using Recordum.UI.Views.HabitScreen.Journal;
using Recordum.UI.Views.HabitScreen.Notes;

namespace Recordum.UI.Phone;

/// <summary>Vista della pagina dell'abitudine sul telefono: testa compatta, numeri su due righe,
/// selettore a segmenti per una sezione alla volta e comando di registrazione in basso.</summary>
public sealed partial class PhoneHabitView : HabitCommandScope
{
    private static readonly HabitColumn[] SectionOrder =
    [
        HabitColumn.Panoramica,
        HabitColumn.Diario,
        HabitColumn.Cronologia,
        HabitColumn.Note,
        HabitColumn.Configura,
    ];

    private static readonly string[] FluentAccentKeys =
    [
        "SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed",
        "SystemControlHighlightListAccentLowBrush", "SystemControlHighlightListAccentMediumBrush",
        "SystemControlHighlightListAccentHighBrush", "TextControlBorderBrushFocused",
        "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillCheckedPointerOver",
        "CheckBoxCheckBackgroundFillCheckedPressed",
        "CheckBoxCheckBackgroundStrokeCheckedPointerOver",
    ];

    private static readonly string[] HabitKeys = ["Brush.Habit", "Brush.HabitText", "Brush.HabitTint", "Brush.OnHabit"];

    private HabitScreenViewModel? _vm;
    private TodayStripViewModel? _strip;
    private HabitColumn? _currentSection;
    private Guid? _initializedNodeId;
    private SheetHost? _openSheet;
    private Control? _openSheetScope;
    private bool _updatingSection;
    private bool _syncingSegments;

    /// <summary>Chiede alla cornice di aprire <see cref="PhoneDiaryPage"/> (nuova voce se argomento null, altrimenti modifica).</summary>
    public event EventHandler<JournalEntryRowViewModel?>? DiaryRequested;

    private Flyout OtherDayFlyout => (Flyout)OtherDayButton.Flyout!;

    public PhoneHabitView()
    {
        InitializeComponent();

        var groupName = $"phone-habit-section-{Guid.NewGuid():N}";
        foreach (var rb in new[] { SegmentPanoramica, SegmentDiario, SegmentCronologia, SegmentNote, SegmentConfigura })
        {
            rb.GroupName = groupName;
            rb.IsCheckedChanged += OnSegmentCheckedChanged;
        }

        FiguresHost.LayoutUpdated += (_, _) => FiguresHost.Columns = 2;
        DataContextChanged += (_, _) => Rebind();
        ActualThemeVariantChanged += (_, _) => ApplyAccent();
        OtherDayFlyout.Opening += (_, _) => PrepareCalendar();
        OtherDayCalendar.SelectedDatesChanged += OnOtherDayPicked;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_vm is null && DataContext is HabitScreenViewModel)
            Rebind();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Detach();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Stacca gli ascoltatori, salva eventuali note in sospeso e libera la sezione costruita.</summary>
    public void Detach()
    {
        if (_openSheet is { IsOpen: true } sheet && _openSheetScope is { } scope && sheet.IsVisualAncestorOf(scope))
            sheet.Close(null);
        _openSheet = null;
        _openSheetScope = null;
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        if (_vm is not null) _vm.TimerControl.SessionStopped -= OnSessionStopped;
        if (_strip is not null) _strip.PropertyChanged -= OnStripPropertyChanged;
        if (SectionHost.Child is NotesColumnView) _vm?.Notes.SavePending();
        SectionHost.Child = null;
        CommandHost.Child = null;
        _currentSection = null;
        _initializedNodeId = null;
        _vm = null;
        _strip = null;
    }

    private void Rebind()
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        if (_vm is not null) _vm.TimerControl.SessionStopped -= OnSessionStopped;
        if (_strip is not null) _strip.PropertyChanged -= OnStripPropertyChanged;
        if (SectionHost.Child is NotesColumnView) _vm?.Notes.SavePending();
        _vm = DataContext as HabitScreenViewModel;
        _strip = _vm?.TodayStrip;
        if (_vm is not null) _vm.PropertyChanged += OnVmPropertyChanged;
        if (_vm is not null) _vm.TimerControl.SessionStopped += OnSessionStopped;
        if (_strip is not null) _strip.PropertyChanged += OnStripPropertyChanged;
        _currentSection = null;
        _initializedNodeId = null;
        SectionHost.Child = null;
        ApplyAccent();
        RebuildCommand();
        if (_vm?.HasNode == true)
            EnsureInitialSection();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null) return;
        if (e.PropertyName == nameof(HabitScreenViewModel.Node))
        {
            ApplyAccent();
            if (_vm.Node is null || _vm.Node.Id != _initializedNodeId)
            {
                if (SectionHost.Child is NotesColumnView) _vm.Notes.SavePending();
                _initializedNodeId = null;
                _currentSection = null;
                SectionHost.Child = null;
            }
            return;
        }
        // GroupSubtitle si notifica in LoadAsync subito dopo RestoreColumnsForSubjectAsync (prima di Editor.LoadAsync
        // e prima che LoadAsync restituisca il controllo a OpenConfiguraForSubjectAsync): niente gara col Dispatcher.
        if (e.PropertyName == nameof(HabitScreenViewModel.GroupSubtitle))
        {
            EnsureInitialSection();
            return;
        }
        if (e.PropertyName is nameof(HabitScreenViewModel.Case) or nameof(HabitScreenViewModel.QuickAdd)
            or nameof(HabitScreenViewModel.JournalQuickEntry))
            RebuildCommand();
        if (e.PropertyName == nameof(HabitScreenViewModel.QuickEntryShownInDiario)
            && _currentSection == HabitColumn.Diario
            && SectionHost.Child is ContentControl diarioHost)
            diarioHost.Content = _vm.QuickEntryShownInDiario;

        if (_updatingSection) return;

        if (e.PropertyName is nameof(HabitScreenViewModel.IsPanoramicaOpen)
            or nameof(HabitScreenViewModel.IsDiarioOpen)
            or nameof(HabitScreenViewModel.IsCronologiaOpen)
            or nameof(HabitScreenViewModel.IsNoteOpen)
            or nameof(HabitScreenViewModel.IsConfiguraOpen))
        {
            if (_vm.Node is not { } node || node.Id != _initializedNodeId) return;
            if (ColumnForFlag(e.PropertyName) is not { } col) return;
            if (IsFlagOpen(_vm, col))
            {
                if (col != _currentSection && IsApplicable(_vm, col))
                    SelectSection(col);
            }
            else if (col == _currentSection && IsApplicable(_vm, col) && !AnyOtherApplicableOpen(_vm, col))
            {
                SelectSection(col);
            }
        }
    }

    private static bool AnyOtherApplicableOpen(HabitScreenViewModel vm, HabitColumn except)
    {
        foreach (var col in SectionOrder)
        {
            if (col != except && IsApplicable(vm, col) && IsFlagOpen(vm, col))
                return true;
        }
        return false;
    }

    private void OnStripPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TodayStripViewModel.Content) && _vm?.Case == HabitCase.Journal)
            RebuildCommand();
    }

    private void EnsureInitialSection()
    {
        if (_vm?.Node is not { } node || node.Id == _initializedNodeId) return;
        _initializedNodeId = node.Id;
        SelectSection(InitialSection(_vm));
    }

    private static HabitColumn InitialSection(HabitScreenViewModel vm)
    {
        foreach (var col in SectionOrder)
        {
            if (IsApplicable(vm, col) && IsFlagOpen(vm, col))
                return col;
        }
        if (vm.IsGroupNode) return HabitColumn.Panoramica;
        if (vm.IsJournal) return HabitColumn.Diario;
        return HabitColumn.Cronologia;
    }

    private void OnSegmentCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingSegments || _vm is null || sender is not RadioButton { IsChecked: true } rb) return;
        if (SectionOf(rb) is { } section)
            SelectSection(section);
    }

    private void SelectSection(HabitColumn section)
    {
        if (_vm is not { } vm || !IsApplicable(vm, section)) return;

        _updatingSection = true;
        _syncingSegments = true;
        try
        {
            if (SectionHost.Child is NotesColumnView && section != HabitColumn.Note)
                vm.Notes.SavePending();

            // Prima accendiamo la sezione scelta, poi spegniamo le altre: AllColumnsClosed non scatta mai.
            SetFlag(vm, section, true);
            foreach (var other in SectionOrder)
            {
                if (other != section)
                    SetFlag(vm, other, false);
            }
            vm.IsDettaglioOpen = false;

            SegmentFor(section).IsChecked = true;

            if (_currentSection != section || SectionHost.Child is null)
            {
                SectionHost.Child = BuildSectionView(vm, section);
                _currentSection = section;
            }
        }
        finally
        {
            _syncingSegments = false;
            _updatingSection = false;
        }
    }

    private ContentControl BuildSectionView(HabitScreenViewModel vm, HabitColumn section) => section switch
    {
        HabitColumn.Panoramica => new PanoramicaColumnView { DataContext = vm },
        HabitColumn.Diario => BuildDiarioHost(vm),
        HabitColumn.Cronologia => new CronologiaColumnView { DataContext = vm },
        HabitColumn.Note => new NotesColumnView { DataContext = vm.Notes },
        HabitColumn.Configura => new EditorPane { DataContext = vm.Editor, Group = vm.Panoramica },
        _ => new CronologiaColumnView { DataContext = vm },
    };

    private ContentControl BuildDiarioHost(HabitScreenViewModel vm)
    {
        var host = new ContentControl { Name = "DiarioHost", Content = vm.QuickEntryShownInDiario };
        host.DataTemplates.Add(new PhoneDiarioTemplate(row => DiaryRequested?.Invoke(this, row)));
        return host;
    }

    private sealed class PhoneDiarioTemplate(Action<JournalEntryRowViewModel> onEdit) : IDataTemplate
    {
        public bool Match(object? data) => data is JournalQuickEntryViewModel;

        public Control? Build(object? param)
        {
            if (param is not JournalQuickEntryViewModel vm) return null;
            if (!vm.IsDiaryMode) return new JournalQuickEntryView();
            var view = new PhoneDiarySectionView();
            view.EditRequested += (_, row) => onEdit(row);
            return view;
        }
    }

    private void RebuildCommand()
    {
        var isSheetCase = _vm?.Case is HabitCase.Measured or HabitCase.Series or HabitCase.State
            || (_vm?.Case == HabitCase.Journal && _vm.JournalQuickEntry is { IsDiaryMode: false });
        RecordButton.IsVisible = _vm is not null && isSheetCase;
        CommandHost.IsVisible = _vm is not null && !isSheetCase && !_vm.IsGroupNode;
        CommandHost.Child = _vm is null || isSheetCase ? null : HeadCommandTemplate.Build(_vm);
        if (CommandHost.Child is AbstinenceCommandView abstinence) abstinence.UseSheetForLapse(OnRecordClick);
        if (CommandHost.Child is JournalCommandView journal && _vm?.JournalQuickEntry is { IsDiaryMode: true })
            journal.UseDiaryPage(OnWriteDiaryClick);
    }

    private void OnWriteDiaryClick(object? sender, RoutedEventArgs e) =>
        DiaryRequested?.Invoke(this, null);

    // ■ del cronometro nella testa: "Annulla" per 5 s nella barra della cornice (onda 5, Task 4). Con un foglio aperto
    // la mostra il foglio stesso, sopra la velatura.
    private void OnSessionStopped(object? sender, SessionStoppedEventArgs e)
    {
        if (_openSheet is { IsOpen: true }) return;
        this.FindAncestorOfType<PhoneShell>()?.Undo?.ShowStopped(e);
    }

    private async void OnRecordClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_vm is null) return;
            var sheet = this.FindAncestorOfType<PhoneShell>()?.Sheet;
            if (sheet is null || sheet.IsOpen) return;
            // Onda 5, Task 3: lo stesso foglio della Home (valore, Stato), sullo schermo già carico.
            Control? opened = null;
            try
            {
                await new PhoneSheetCoordinator().OpenForHabitScreenAsync(sheet, _vm, this, content =>
                {
                    opened = content;
                    _openSheet = sheet;
                    _openSheetScope = content;
                }).ConfigureAwait(true);
            }
            finally
            {
                if (opened is not null && ReferenceEquals(_openSheetScope, opened))
                {
                    _openSheet = null;
                    _openSheetScope = null;
                }
            }
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneHabitView.Record", ex);
        }
    }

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
            await _vm.SelectDayAsync(day).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneHabitView.OtherDay", ex);
        }
    }

    private void ApplyAccent() => ApplyAccent(Resources, _vm?.Node?.Color, ActualThemeVariant);

    internal static void ApplyAccent(IResourceDictionary resources, string? hex, ThemeVariant theme)
    {
        if (hex is null || !Color.TryParse(hex, out var c))
        {
            foreach (var k in FluentAccentKeys.Concat(HabitKeys)) resources.Remove(k);
            return;
        }
        var app = Application.Current;
        var tint = app is not null && app.TryGetResource("Opacity.RowTint", theme, out var t) && t is double d ? d : 0.09;
        resources["Brush.Habit"] = new SolidColorBrush(c);
        resources["Brush.HabitText"] = HabitTextBrushConverter.BrushFor(hex, theme);
        resources["Brush.HabitTint"] = new SolidColorBrush(c, tint);
        resources["Brush.OnHabit"] = new SolidColorBrush(OnHabitColor(c));
        foreach (var k in FluentAccentKeys)
        {
            var opacity = app is not null && app.TryGetResource(k, theme, out var v) && v is ISolidColorBrush b
                ? b.Opacity * b.Color.A / 255.0 : 1.0;
            resources[k] = new SolidColorBrush(c, opacity);
        }
    }

    /// <summary>Il testo sul colore pieno dell'abitudine: bianco o quasi nero, quello che contrasta di più (WCAG).
    /// Brush.OnAccent non va: in scuro è quasi nero per l'accento chiaro, illeggibile su un blu (review Task 3).</summary>
    internal static Color OnHabitColor(Color c)
    {
        static double Ch(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        var l = 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        // Contrasto col bianco (1,05/(l+0,05)) contro quello col quasi nero #1B1B1A (l+0,05)/(0,0115+0,05).
        return 1.05 / (l + 0.05) >= (l + 0.05) / 0.0615 ? Colors.White : Color.FromRgb(0x1B, 0x1B, 0x1A);
    }

    private static bool IsApplicable(HabitScreenViewModel vm, HabitColumn column)
    {
        if (!vm.HasNode) return false;
        return column switch
        {
            HabitColumn.Panoramica => vm.IsGroupNode,
            HabitColumn.Diario => vm.IsJournal,
            HabitColumn.Cronologia => !vm.IsGroupNode,
            HabitColumn.Note => vm.IsNoteColumnAvailable,
            HabitColumn.Configura => true,
            _ => false,
        };
    }

    private static bool IsFlagOpen(HabitScreenViewModel vm, HabitColumn column) => column switch
    {
        HabitColumn.Panoramica => vm.IsPanoramicaOpen,
        HabitColumn.Diario => vm.IsDiarioOpen,
        HabitColumn.Cronologia => vm.IsCronologiaOpen,
        HabitColumn.Note => vm.IsNoteOpen,
        HabitColumn.Configura => vm.IsConfiguraOpen,
        _ => false,
    };

    private static void SetFlag(HabitScreenViewModel vm, HabitColumn column, bool open)
    {
        switch (column)
        {
            case HabitColumn.Panoramica: vm.IsPanoramicaOpen = open; break;
            case HabitColumn.Diario: vm.IsDiarioOpen = open; break;
            case HabitColumn.Cronologia: vm.IsCronologiaOpen = open; break;
            case HabitColumn.Note: vm.IsNoteOpen = open; break;
            case HabitColumn.Configura: vm.IsConfiguraOpen = open; break;
        }
    }

    private static HabitColumn? ColumnForFlag(string? propertyName) => propertyName switch
    {
        nameof(HabitScreenViewModel.IsPanoramicaOpen) => HabitColumn.Panoramica,
        nameof(HabitScreenViewModel.IsDiarioOpen) => HabitColumn.Diario,
        nameof(HabitScreenViewModel.IsCronologiaOpen) => HabitColumn.Cronologia,
        nameof(HabitScreenViewModel.IsNoteOpen) => HabitColumn.Note,
        nameof(HabitScreenViewModel.IsConfiguraOpen) => HabitColumn.Configura,
        _ => null,
    };

    private HabitColumn? SectionOf(RadioButton rb)
    {
        if (ReferenceEquals(rb, SegmentPanoramica)) return HabitColumn.Panoramica;
        if (ReferenceEquals(rb, SegmentDiario)) return HabitColumn.Diario;
        if (ReferenceEquals(rb, SegmentCronologia)) return HabitColumn.Cronologia;
        if (ReferenceEquals(rb, SegmentNote)) return HabitColumn.Note;
        if (ReferenceEquals(rb, SegmentConfigura)) return HabitColumn.Configura;
        return null;
    }

    private RadioButton SegmentFor(HabitColumn column) => column switch
    {
        HabitColumn.Panoramica => SegmentPanoramica,
        HabitColumn.Diario => SegmentDiario,
        HabitColumn.Cronologia => SegmentCronologia,
        HabitColumn.Note => SegmentNote,
        HabitColumn.Configura => SegmentConfigura,
        _ => SegmentCronologia,
    };
}

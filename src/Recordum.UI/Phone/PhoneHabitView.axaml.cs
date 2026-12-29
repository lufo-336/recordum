using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.Presentation.ViewModels.HabitScreen.Sessions;
using Recordum.Presentation.ViewModels.HabitScreen.Today;
using Recordum.Presentation.ViewModels.Quick;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.UI.Converters;
using Recordum.UI.Diagnostics;
using Recordum.UI.Theming;
using Recordum.UI.Views.HabitEditor;
using Recordum.UI.Views.HabitScreen;
using Recordum.UI.Views.HabitScreen.Group;
using Recordum.UI.Views.HabitScreen.Head;
using Recordum.UI.Views.HabitScreen.Journal;

namespace Recordum.UI.Phone;

/// <summary>Vista della pagina dell'abitudine sul telefono: testa compatta, numeri su due righe,
/// selettore a segmenti per una sezione alla volta e comando di registrazione in basso.</summary>
public sealed partial class PhoneHabitView : HabitCommandScope
{
    private enum PhoneSection { Panoramica, Oggi, Diario, Cronologia, Note, Configura }

    private static readonly PhoneSection[] SectionOrder =
    [
        PhoneSection.Panoramica,
        PhoneSection.Oggi,
        PhoneSection.Diario,
        PhoneSection.Cronologia,
        PhoneSection.Note,
        PhoneSection.Configura,
    ];

    private static readonly HabitColumn[] ColumnOrder =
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
    private SessionListViewModel? _sessions;
    private TimerControlViewModel? _timer;
    private PhoneSection? _currentSection;
    private Guid? _initializedNodeId;
    private SheetHost? _openSheet;
    private Control? _openSheetScope;
    private bool _updatingSection;
    private bool _syncingSegments;

    /// <summary>Chiede alla cornice di aprire <see cref="PhoneDiaryPage"/> (nuova voce se argomento null, altrimenti modifica).</summary>
    public event EventHandler<JournalEntryRowViewModel?>? DiaryRequested;

    /// <summary>Chiede alla cornice di aprire <see cref="PhoneNotePage"/> per la nota scelta (o la nuova) nella sezione Note.</summary>
    public event EventHandler? NoteRequested;

    private Flyout OtherDayFlyout => (Flyout)OtherDayButton.Flyout!;

    public PhoneHabitView()
    {
        InitializeComponent();

        var groupName = $"phone-habit-section-{Guid.NewGuid():N}";
        foreach (var rb in new[] { SegmentPanoramica, SegmentOggi, SegmentDiario, SegmentCronologia, SegmentNote, SegmentConfigura })
        {
            rb.GroupName = groupName;
            rb.IsCheckedChanged += OnSegmentCheckedChanged;
        }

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

    /// <summary>Stacca gli ascoltatori e libera la sezione costruita. Sul telefono la sezione Note non ha editor: la nota si salva alla chiusura di <c>PhoneNotePage</c>, non qui (una bozza vuota non va scartata mentre la pagina della nota copre questa).</summary>
    public void Detach()
    {
        if (_openSheet is { IsOpen: true } sheet && _openSheetScope is { } scope && sheet.IsVisualAncestorOf(scope))
            sheet.CloseAll(null);
        _openSheet = null;
        _openSheetScope = null;
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        if (_timer is not null) _timer.SessionStopped -= OnSessionStopped;
        if (_strip is not null) _strip.PropertyChanged -= OnStripPropertyChanged;
        UnhookSessions();
        SectionHost.Child = null;
        CommandHost.Child = null;
        _currentSection = null;
        _initializedNodeId = null;
        _vm = null;
        _strip = null;
        _timer = null;
    }

    private void Rebind()
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        if (_timer is not null) _timer.SessionStopped -= OnSessionStopped;
        if (_strip is not null) _strip.PropertyChanged -= OnStripPropertyChanged;
        UnhookSessions();
        _vm = DataContext as HabitScreenViewModel;
        _strip = _vm?.TodayStrip;
        _timer = _vm?.TimerControl;
        if (_vm is not null) _vm.PropertyChanged += OnVmPropertyChanged;
        if (_timer is not null) _timer.SessionStopped += OnSessionStopped;
        if (_strip is not null) _strip.PropertyChanged += OnStripPropertyChanged;
        HookSessions();
        _currentSection = null;
        _initializedNodeId = null;
        SectionHost.Child = null;
        ApplyAccent();
        RebuildCommand();
        if (_vm?.HasNode == true)
            EnsureInitialSection();
    }

    private void HookSessions()
    {
        UnhookSessions();
        _sessions = _vm?.Sessions;
        if (_sessions is null) return;
        _sessions.PropertyChanged += OnSessionsPropertyChanged;
        _sessions.QuickRecorded += OnSessionQuickRecorded;
        if (_sessions.ActiveEdit is { } active)
            Dispatcher.UIThread.Post(() => _ = OpenSessionSheetAsync(active), DispatcherPriority.Loaded);
    }

    private void UnhookSessions()
    {
        if (_sessions is null) return;
        _sessions.PropertyChanged -= OnSessionsPropertyChanged;
        _sessions.QuickRecorded -= OnSessionQuickRecorded;
        _sessions = null;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null) return;
        if (e.PropertyName == nameof(HabitScreenViewModel.Node))
        {
            ApplyAccent();
            if (_vm.Node is null || _vm.Node.Id != _initializedNodeId)
            {
                _initializedNodeId = null;
                _currentSection = null;
                SectionHost.Child = null;
            }
            return;
        }
        // GroupSubtitle si notifica in LoadAsync subito dopo RestoreColumnsForSubjectAsync (prima di Editor.LoadAsync
        // e prima che LoadAsync restituisca il controllo a OpenConfiguraForSubjectAsync): per i gruppi non c'e' HasSessions.
        if (e.PropertyName == nameof(HabitScreenViewModel.GroupSubtitle) && _vm.IsGroupNode)
        {
            EnsureInitialSection();
            return;
        }
        // Per un'abitudine singola, ScheduleLabel arriva DOPO Case, HasSessions e Sessions in LoadAsync: il momento
        // giusto per aprire la scheda iniziale (inclusa «Oggi» per i contatori a sessioni).
        if (e.PropertyName == nameof(HabitScreenViewModel.ScheduleLabel) && !_vm.IsGroupNode)
        {
            EnsureInitialSection();
            return;
        }
        if (e.PropertyName == nameof(HabitScreenViewModel.Sessions))
        {
            HookSessions();
            return;
        }
        if (e.PropertyName == nameof(HabitScreenViewModel.HasSessions))
        {
            RebuildCommand();
            if (_vm.Node is { } n && n.Id == _initializedNodeId)
            {
                if (!_vm.HasSessions && _currentSection == PhoneSection.Oggi)
                    SelectSection(_vm.IsConfiguraOpen ? PhoneSection.Configura : PhoneSection.Cronologia);
                else if (_vm.HasSessions && _currentSection == PhoneSection.Cronologia && !_vm.IsConfiguraOpen)
                    SelectSection(PhoneSection.Oggi);
            }
            return;
        }
        if (e.PropertyName is nameof(HabitScreenViewModel.Case) or nameof(HabitScreenViewModel.QuickAdd)
            or nameof(HabitScreenViewModel.JournalQuickEntry))
            RebuildCommand();
        if (e.PropertyName == nameof(HabitScreenViewModel.QuickEntryShownInDiario)
            && _currentSection == PhoneSection.Diario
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
            var section = MapColumnToSection(_vm, col, _currentSection);
            if (IsFlagOpen(_vm, col))
            {
                // Se siamo già su Oggi (che usa IsCronologiaOpen come flag di colonna sottostante), non saltiamo via.
                if (_currentSection == PhoneSection.Oggi && col == HabitColumn.Cronologia)
                    return;
                if (section != _currentSection && IsApplicable(_vm, section))
                    SelectSection(section);
            }
            else if (section == _currentSection && IsApplicable(_vm, section) && !AnyOtherApplicableOpen(_vm, col))
            {
                SelectSection(section);
            }
        }
    }

    private static PhoneSection MapColumnToSection(HabitScreenViewModel vm, HabitColumn col, PhoneSection? currentSection) => col switch
    {
        HabitColumn.Cronologia when vm.HasSessions && currentSection != PhoneSection.Cronologia => PhoneSection.Oggi,
        HabitColumn.Panoramica => PhoneSection.Panoramica,
        HabitColumn.Diario => PhoneSection.Diario,
        HabitColumn.Cronologia => PhoneSection.Cronologia,
        HabitColumn.Note => PhoneSection.Note,
        HabitColumn.Configura => PhoneSection.Configura,
        _ => PhoneSection.Cronologia,
    };

    private static bool AnyOtherApplicableOpen(HabitScreenViewModel vm, HabitColumn except)
    {
        foreach (var col in ColumnOrder)
        {
            if (col != except && IsColumnApplicable(vm, col) && IsFlagOpen(vm, col))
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

    private static PhoneSection InitialSection(HabitScreenViewModel vm)
    {
        // Un contatore a sessioni apre su «Oggi» (P1, Task 5), tranne quando tra le colonne salvate c'è Note senza Cronologia;
        // Configura è un'azione e non si apre mai da sola all'ingresso (TEL5-10).
        if (vm.HasSessions)
        {
            if (!vm.IsCronologiaOpen && vm.IsNoteOpen && IsApplicable(vm, PhoneSection.Note))
                return PhoneSection.Note;
            return PhoneSection.Oggi;
        }
        foreach (var section in SectionOrder)
        {
            if (section is PhoneSection.Oggi or PhoneSection.Configura) continue;
            if (IsApplicable(vm, section) && IsFlagOpen(vm, UnderlyingColumn(section)))
                return section;
        }
        if (vm.IsGroupNode) return PhoneSection.Panoramica;
        if (vm.IsJournal) return PhoneSection.Diario;
        return PhoneSection.Cronologia;
    }

    private void OnSegmentCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingSegments || _vm is null || sender is not RadioButton { IsChecked: true } rb) return;
        if (SectionOf(rb) is { } section)
            SelectSection(section);
    }

    private void SelectSection(PhoneSection section)
    {
        if (_vm is not { } vm || !IsApplicable(vm, section)) return;

        _updatingSection = true;
        _syncingSegments = true;
        try
        {
            // Prima accendiamo la colonna sottostante scelta, poi spegniamo le altre: AllColumnsClosed non scatta mai.
            var targetCol = UnderlyingColumn(section);
            SetFlag(vm, targetCol, true);
            foreach (var other in ColumnOrder)
            {
                if (other != targetCol)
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

    private ContentControl BuildSectionView(HabitScreenViewModel vm, PhoneSection section) => section switch
    {
        PhoneSection.Panoramica => new PanoramicaColumnView { DataContext = vm },
        PhoneSection.Oggi => new PhoneSessionTodayView { DataContext = vm },
        PhoneSection.Diario => BuildDiarioHost(vm),
        PhoneSection.Cronologia => new CronologiaColumnView { DataContext = vm },
        PhoneSection.Note => BuildNotesHost(vm),
        PhoneSection.Configura => new EditorPane { DataContext = vm.Editor, Group = vm.Panoramica },
        _ => new CronologiaColumnView { DataContext = vm },
    };

    private ContentControl BuildDiarioHost(HabitScreenViewModel vm)
    {
        var host = new ContentControl { Name = "DiarioHost", Content = vm.QuickEntryShownInDiario };
        host.DataTemplates.Add(new PhoneDiarioTemplate(row => DiaryRequested?.Invoke(this, row)));
        return host;
    }

    private PhoneNotesSectionView BuildNotesHost(HabitScreenViewModel vm)
    {
        var view = new PhoneNotesSectionView { DataContext = vm.Notes };
        view.NoteRequested += OnNoteSectionRequested;
        return view;
    }

    private void OnNoteSectionRequested(object? sender, EventArgs e) => NoteRequested?.Invoke(this, EventArgs.Empty);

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
        var hasSessions = _vm?.HasSessions == true;
        var isSheetCase = _vm?.Case is HabitCase.Measured or HabitCase.Series or HabitCase.State
            || (_vm?.Case == HabitCase.Journal && _vm.JournalQuickEntry is { IsDiaryMode: false });
        RecordButton.IsVisible = _vm is not null && !hasSessions && isSheetCase;
        CommandHost.IsVisible = _vm is not null && !hasSessions && !isSheetCase && !_vm.IsGroupNode;
        CommandHost.Child = _vm is null || hasSessions || isSheetCase ? null : HeadCommandTemplate.Build(_vm);
        if (CommandHost.Child is AbstinenceCommandView abstinence) abstinence.UseSheetForLapse(OnRecordClick);
        if (CommandHost.Child is JournalCommandView journal && _vm?.JournalQuickEntry is { IsDiaryMode: true })
            journal.UseDiaryPage(OnWriteDiaryClick);
    }

    private void OnSessionQuickRecorded(object? sender, Guid completionId)
    {
        if (_openSheet is { IsOpen: true } || _vm?.Node is null || _sessions is null) return;
        var result = new QuickActionResult(
            QuickActionOutcomeKind.CounterIncremented,
            new CompletionUndoToken(_vm.Node.Id, completionId),
            TodayCount: _sessions.Rows.Count,
            IsRetroactive: !_vm.IsSelectedDayToday);
        this.FindAncestorOfType<PhoneShell>()?.Undo?.Show(_vm.Name, result);
    }

    private void OnSessionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SessionListViewModel.ActiveEdit) || _sessions is null) return;
        if (_sessions.ActiveEdit is { } edit)
        {
            _ = OpenSessionSheetAsync(edit);
        }
        else if (_openSheet is { IsOpen: true } sheet && _openSheetScope is PhoneSessionSheet)
        {
            sheet.Close(null);
        }
    }

    private async Task OpenSessionSheetAsync(SessionEditViewModel edit)
    {
        try
        {
            if (_vm is null) return;
            var sheet = this.FindAncestorOfType<PhoneShell>()?.Sheet;
            if (sheet is null || sheet.IsOpen) return;
            if (ReferenceEquals((_openSheetScope as PhoneSessionSheet)?.DataContext, edit)) return;

            var view = new PhoneSessionSheet { DataContext = edit };
            ApplyAccent(view.Resources, _vm.Node?.Color, ActualThemeVariant);
            void OnCancel(object? s, EventArgs a) => sheet.Close(false);
            view.CancelRequested += OnCancel;
            _openSheet = sheet;
            _openSheetScope = view;
            try
            {
                await sheet.ShowAsync(view).ConfigureAwait(true);
            }
            finally
            {
                view.CancelRequested -= OnCancel;
                if (ReferenceEquals(_openSheetScope, view))
                {
                    _openSheet = null;
                    _openSheetScope = null;
                }
                if (_sessions is not null && ReferenceEquals(_sessions.ActiveEdit, edit))
                    _sessions.CloseEditCommand.Execute(null);
            }
        }
#pragma warning disable CA1031 // apertura foglio sessione: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneHabitView.SessionSheet", ex);
        }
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

    private void ApplyAccent()
    {
        ApplyAccent(Resources, _vm?.Node?.Color, ActualThemeVariant);
        if (_openSheetScope is not null)
            ApplyAccent(_openSheetScope.Resources, _vm?.Node?.Color, ActualThemeVariant);
    }

    internal static void ApplyAccent(IResourceDictionary resources, string? hex, ThemeVariant theme)
    {
        if (hex is null || !Color.TryParse(hex, out var c))
        {
            foreach (var k in FluentAccentKeys.Concat(HabitKeys)) resources.Remove(k);
            return;
        }
        var app = Application.Current;
        var tint = app is not null && app.TryGetResource("Opacity.RowTint", theme, out var t) && t is double d ? d : 0.09;
        var fill = HabitColors.IsGray(c) ? InkColor(app, theme) : c;
        resources["Brush.Habit"] = new SolidColorBrush(fill);
        resources["Brush.HabitText"] = HabitTextBrushConverter.BrushFor(hex, theme);
        resources["Brush.HabitTint"] = new SolidColorBrush(c, tint);
        resources["Brush.OnHabit"] = new SolidColorBrush(OnHabitColor(fill));
        foreach (var k in FluentAccentKeys)
        {
            var opacity = app is not null && app.TryGetResource(k, theme, out var v) && v is ISolidColorBrush b
                ? b.Opacity * b.Color.A / 255.0 : 1.0;
            resources[k] = new SolidColorBrush(fill, opacity);
        }
    }

    private static Color InkColor(Application? app, ThemeVariant theme) =>
        app is not null && app.TryGetResource("Brush.Ink", theme, out var v) && v is ISolidColorBrush b
            ? b.Color
            : theme == ThemeVariant.Dark ? Color.FromRgb(0xE6, 0xE5, 0xE1) : Color.FromRgb(0x1F, 0x1F, 0x1D);

    /// <summary>Il testo sul colore pieno dell'abitudine: bianco o quasi nero, quello che contrasta di più (WCAG).
    /// Brush.OnAccent non va: in scuro è quasi nero per l'accento chiaro, illeggibile su un blu (review Task 3).</summary>
    internal static Color OnHabitColor(Color c)
    {
        static double Ch(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        var l = 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        // Contrasto col bianco (1,05/(l+0,05)) contro quello col quasi nero #1B1B1A (l+0,05)/(0,0115+0,05).
        return 1.05 / (l + 0.05) >= (l + 0.05) / 0.0615 ? Colors.White : Color.FromRgb(0x1B, 0x1B, 0x1A);
    }

    private static bool IsApplicable(HabitScreenViewModel vm, PhoneSection section)
    {
        if (!vm.HasNode) return false;
        return section switch
        {
            PhoneSection.Panoramica => vm.IsGroupNode,
            PhoneSection.Oggi => vm.HasSessions,
            PhoneSection.Diario => vm.IsJournal,
            PhoneSection.Cronologia => !vm.IsGroupNode,
            PhoneSection.Note => vm.IsNoteColumnAvailable,
            PhoneSection.Configura => true,
            _ => false,
        };
    }

    private static bool IsColumnApplicable(HabitScreenViewModel vm, HabitColumn column)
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

    private static HabitColumn UnderlyingColumn(PhoneSection section) => section switch
    {
        PhoneSection.Panoramica => HabitColumn.Panoramica,
        PhoneSection.Oggi => HabitColumn.Cronologia,
        PhoneSection.Diario => HabitColumn.Diario,
        PhoneSection.Cronologia => HabitColumn.Cronologia,
        PhoneSection.Note => HabitColumn.Note,
        PhoneSection.Configura => HabitColumn.Configura,
        _ => HabitColumn.Cronologia,
    };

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

    private PhoneSection? SectionOf(RadioButton rb)
    {
        if (ReferenceEquals(rb, SegmentPanoramica)) return PhoneSection.Panoramica;
        if (ReferenceEquals(rb, SegmentOggi)) return PhoneSection.Oggi;
        if (ReferenceEquals(rb, SegmentDiario)) return PhoneSection.Diario;
        if (ReferenceEquals(rb, SegmentCronologia)) return PhoneSection.Cronologia;
        if (ReferenceEquals(rb, SegmentNote)) return PhoneSection.Note;
        if (ReferenceEquals(rb, SegmentConfigura)) return PhoneSection.Configura;
        return null;
    }

    private RadioButton SegmentFor(PhoneSection section) => section switch
    {
        PhoneSection.Panoramica => SegmentPanoramica,
        PhoneSection.Oggi => SegmentOggi,
        PhoneSection.Diario => SegmentDiario,
        PhoneSection.Cronologia => SegmentCronologia,
        PhoneSection.Note => SegmentNote,
        PhoneSection.Configura => SegmentConfigura,
        _ => SegmentCronologia,
    };
}

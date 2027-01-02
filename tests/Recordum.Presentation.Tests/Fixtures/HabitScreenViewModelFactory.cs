using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Presentation.ViewModels.Quick;
using Recordum.Core.Services;
using Recordum.Core.Time;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.HabitScreen;

namespace Recordum.Presentation.Tests.Fixtures;

public static class HabitScreenViewModelFactory
{

    public static (HabitScreenViewModel Vm, FakeHabitNodeService Nodes) Create()
        => Build(out _, out _, new FakeAppSettingService(), new FakeHabitUiPrefsService());

    public static (HabitScreenViewModel Vm, FakeHabitNodeService Nodes) Create(out FakeNoteService notes)
        => Build(out notes, out _, new FakeAppSettingService(), new FakeHabitUiPrefsService());

    public static (HabitScreenViewModel Vm, FakeHabitNodeService Nodes) Create(out FakeNoteService notes, out FakeHabitConfigService configs)
        => Build(out notes, out configs, new FakeAppSettingService(), new FakeHabitUiPrefsService());

    public static (HabitScreenViewModel Vm, FakeHabitNodeService Nodes) CreateWithSettings(out FakeAppSettingService settings)
    {
        settings = new FakeAppSettingService();
        return Build(out _, out _, settings, new FakeHabitUiPrefsService());
    }

    /// <summary>Exposes both persistence stores so per-habit and legacy-global paths can be exercised.</summary>
    public static (HabitScreenViewModel Vm, FakeHabitNodeService Nodes) CreateWithStores(
        out FakeAppSettingService settings, out FakeHabitUiPrefsService uiPrefs)
    {
        settings = new FakeAppSettingService();
        uiPrefs = new FakeHabitUiPrefsService();
        return Build(out _, out _, settings, uiPrefs);
    }

    /// <summary>Builds over a caller-supplied settings store (open-columns persistence round-trips).</summary>
    public static (HabitScreenViewModel Vm, FakeHabitNodeService Nodes) CreateOver(FakeAppSettingService settings)
        => Build(out _, out _, settings, new FakeHabitUiPrefsService());

    /// <summary>Builds over caller-supplied stores (per-habit prefs round-trip across VM instances).</summary>
    public static (HabitScreenViewModel Vm, FakeHabitNodeService Nodes) CreateOver(
        FakeAppSettingService settings, FakeHabitUiPrefsService uiPrefs)
        => Build(out _, out _, settings, uiPrefs);

    /// <summary>Lo schermo com'è nell'app: senza l'editor WebView di un tempo, quindi ogni diario ha il suo composer.</summary>
    public static (HabitScreenViewModel Vm, FakeHabitNodeService Nodes) CreateDiary(
        FakeAppSettingService? settings = null, FakeHabitUiPrefsService? uiPrefs = null)
    {
        var rig = BuildRig(settings ?? new FakeAppSettingService(), uiPrefs ?? new FakeHabitUiPrefsService(),
            new DateTimeOffset(2026, 5, 21, 12, 0, 0, TimeSpan.Zero), null, webEditor: false);
        return (rig.Vm, rig.Nodes);
    }

    private static (HabitScreenViewModel Vm, FakeHabitNodeService Nodes) Build(
        out FakeNoteService notes, out FakeHabitConfigService configs,
        FakeAppSettingService settings, FakeHabitUiPrefsService uiPrefs)
    {
        var rig = BuildRig(settings, uiPrefs, new DateTimeOffset(2026, 5, 21, 12, 0, 0, TimeSpan.Zero), null);
        notes = rig.Notes;
        configs = rig.Configs;
        return (rig.Vm, rig.Nodes);
    }

    /// <summary>Lo schermo con tutti i suoi finti a portata di mano: orologio e confine scelti dal test.</summary>
    public static HabitScreenRig CreateRig(DateTimeOffset now, DayBoundary? boundary = null, IGroupHistoryQueryService? groupHistory = null,
        QuickActionHandlerSelector? quickActions = null, ITickSourceFactory? ticks = null, IHabitStartQueryService? starts = null,
        FakeResetTimeResolver? resetTimes = null, bool webEditor = true)
        => BuildRig(new FakeAppSettingService(), new FakeHabitUiPrefsService(), now, boundary, groupHistory, quickActions, ticks, starts, resetTimes, webEditor);

    private static HabitScreenRig BuildRig(
        FakeAppSettingService settings, FakeHabitUiPrefsService uiPrefs, DateTimeOffset now, DayBoundary? boundary, IGroupHistoryQueryService? groupHistory = null,
        QuickActionHandlerSelector? quickActions = null, ITickSourceFactory? ticks = null, IHabitStartQueryService? starts = null,
        FakeResetTimeResolver? resetTimes = null, bool webEditor = true)
    {
        var nodes = new FakeHabitNodeService();
        var completions = new FakeCompletionService();
        var timers = new FakeActiveTimerService();
        var metrics = new FakeMetricDefinitionService();
        var configService = new FakeHabitConfigService();
        var noteService = new FakeNoteService();
        var goals = new FakeGoalService { Records = completions, Day = boundary ?? DayBoundary.Utc };
        var abstinence = new FakeAbstinenceService();
        var clock = new FakeClock(now, boundary?.TimeZone);
        var bus = new FakeEventBus();
        var tree = new FakeHabitTreeQueryService();
        var refData = new FakeReferenceData();
        var series = new FakeHabitSeriesQueryService();
        var editor = new HabitEditorViewModel(
            nodes, configService, goals, metrics, new FakeNotificationService(), new FakeTagService(),
            settings, refData, new RecentColorStore(settings), new FavoriteColorStore(settings),
            new FakeScreenColorPicker(), uiPrefs, new FakeScaleTemplateService(refData, metrics), groups: groupHistory);

        var vm = new HabitScreenViewModel(
            nodes, completions, timers, metrics, refData, configService,
            noteService, goals, new FakeStreakAggregator(), series, new FakeHourlyDistributionQueryService(),
            abstinence, clock, bus, new FakeEditorAvailability(webEditor), settings, editor,
            tree, new FakeDiaryService(), new FakeConfirmationDialog(),
            new FakeAttachmentService(), new FakePhotoImporter(), new FakeTagService(), new FakeOpenFileDialog(), uiPrefs,
            resetTimes ?? new FakeResetTimeResolver(boundary), ticks, groupHistory, new FakePurgeService(), quickActions, starts);

        return new HabitScreenRig(vm, nodes, completions, noteService, configService, metrics, clock, abstinence, bus, tree, goals, refData, series);
    }
}

public sealed record HabitScreenRig(
    HabitScreenViewModel Vm, FakeHabitNodeService Nodes, FakeCompletionService Completions, FakeNoteService Notes,
    FakeHabitConfigService Configs, FakeMetricDefinitionService Metrics, FakeClock Clock, FakeAbstinenceService Abstinence,
    FakeEventBus Bus, FakeHabitTreeQueryService Tree, FakeGoalService Goals, FakeReferenceData RefData,
    FakeHabitSeriesQueryService Series);

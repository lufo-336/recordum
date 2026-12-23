using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.Workspace;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Workspace;

public class WorkspaceViewModelTests
{
    [Fact]
    public void Starts_with_panoramica_active_and_no_tabs()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();

        sut.Tabs.Should().BeEmpty();
        sut.ActiveSubjectTab.Should().BeNull();
        sut.IsPanoramicaActive.Should().BeTrue();
    }

    [Fact]
    public void Sidebar_defaults_expanded_with_a_sensible_width()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();

        sut.SidebarCollapsed.Should().BeFalse();
        sut.SidebarWidth.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Single_open_creates_one_preview_tab_and_activates_it()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        var id = Guid.NewGuid();

        await sut.OpenSubjectAsync(id, Recordum.Presentation.ViewModels.Workspace.WorkspaceTabKind.Habit, "Corsa");

        sut.Tabs.Should().ContainSingle();
        sut.Tabs[0].IsPreview.Should().BeTrue();
        sut.Tabs[0].SubjectId.Should().Be(id);
        sut.ActiveSubjectTab.Should().Be(sut.Tabs[0]);
        sut.IsPanoramicaActive.Should().BeFalse();
    }

    [Fact]
    public async Task Second_single_open_replaces_the_preview_tab()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), Recordum.Presentation.ViewModels.Workspace.WorkspaceTabKind.Habit, "Corsa");
        var second = Guid.NewGuid();

        await sut.OpenSubjectAsync(second, Recordum.Presentation.ViewModels.Workspace.WorkspaceTabKind.Habit, "Peso");

        sut.Tabs.Should().ContainSingle();
        sut.Tabs[0].SubjectId.Should().Be(second);
        sut.Tabs[0].IsPreview.Should().BeTrue();
    }

    [Fact]
    public async Task Opening_an_already_open_subject_activates_it_without_duplicating()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        var id = Guid.NewGuid();
        await sut.OpenSubjectAsync(id, Recordum.Presentation.ViewModels.Workspace.WorkspaceTabKind.Habit, "Corsa", pin: true);
        await sut.OpenSubjectAsync(Guid.NewGuid(), Recordum.Presentation.ViewModels.Workspace.WorkspaceTabKind.Habit, "Peso", pin: true);

        await sut.OpenSubjectAsync(id, Recordum.Presentation.ViewModels.Workspace.WorkspaceTabKind.Habit, "Corsa");

        sut.Tabs.Where(t => t.SubjectId == id).Should().ContainSingle();
        sut.ActiveSubjectTab!.SubjectId.Should().Be(id);
    }

    [Fact]
    public async Task Reopening_a_subject_that_is_still_loading_waits_for_its_load()
    {
        // Chi apre e poi agisce sulla schermata (la Home le dà il giorno scelto) non la trova a metà caricamento.
        var gate = new TaskCompletionSource();
        var sut = new WorkspaceViewModel(new GatedScreenFactory(gate.Task), new FakeAppSettingService());
        var id = Guid.NewGuid();
        var first = sut.OpenSubjectAsync(id, WorkspaceTabKind.Habit, "Corsa");
        first.IsCompleted.Should().BeFalse();

        var second = sut.OpenSubjectAsync(id, WorkspaceTabKind.Habit, "Corsa");

        second.IsCompleted.Should().BeFalse("la scheda c'è ma la sua schermata sta ancora caricando");
        gate.SetResult();
        await second;
        await first;
        sut.Tabs.Should().ContainSingle();
    }

    private sealed class GatedScreenFactory(Task gate) : ISubjectScreenFactory
    {
        public SubjectScreen Create()
        {
            var (vm, nodes) = HabitScreenViewModelFactory.Create();
            nodes.GetGate = gate;
            return new SubjectScreen(vm, new TrackingDisposable());
        }
    }

    [Fact]
    public async Task Open_with_pin_true_creates_a_pinned_tab()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();

        await sut.OpenSubjectAsync(Guid.NewGuid(), Recordum.Presentation.ViewModels.Workspace.WorkspaceTabKind.Habit, "Corsa", pin: true);

        sut.Tabs[0].IsPreview.Should().BeFalse();
    }

    [Fact]
    public async Task PinActiveTab_promotes_the_preview_and_clears_preview_slot()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa");

        sut.PinActiveTab();

        sut.ActiveSubjectTab!.IsPreview.Should().BeFalse();
        // A later single open now ADDS rather than replaces (preview slot is empty).
        var n = sut.Tabs.Count;
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Peso");
        sut.Tabs.Should().HaveCount(n + 1);
    }

    [Fact]
    public async Task CloseTab_removes_it_and_closing_last_returns_to_panoramica()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa", pin: true);
        var tab = sut.Tabs[0];

        sut.CloseTab(tab);

        sut.Tabs.Should().BeEmpty();
        sut.IsPanoramicaActive.Should().BeTrue();
    }

    [Fact]
    public async Task CloseTab_activates_a_neighbour_when_others_remain()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "A", pin: true);
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "B", pin: true);
        var first = sut.Tabs[0];
        sut.ActivateTab(first);

        sut.CloseTab(first);

        sut.Tabs.Should().ContainSingle();
        sut.ActiveSubjectTab.Should().Be(sut.Tabs[0]);
    }

    [Fact]
    public async Task MoveTab_reorders()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "A", pin: true);
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "B", pin: true);
        var a = sut.Tabs[0];

        sut.MoveTab(a, 1);

        sut.Tabs[1].Should().Be(a);
    }

    [Fact]
    public async Task NotifySubjectEdited_promotes_the_matching_preview_tab()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        var id = Guid.NewGuid();
        await sut.OpenSubjectAsync(id, WorkspaceTabKind.Habit, "Diario");
        sut.Tabs[0].IsPreview.Should().BeTrue();

        sut.NotifySubjectEdited(id);

        sut.Tabs[0].IsPreview.Should().BeFalse();
    }

    [Fact]
    public async Task NotifySubjectEdited_ignores_unknown_subjects()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Diario");

        sut.NotifySubjectEdited(Guid.NewGuid());

        sut.Tabs[0].IsPreview.Should().BeTrue();
    }

    [Fact]
    public async Task SaveState_persists_only_pinned_tabs_plus_active_and_sidebar()
    {
        var (sut, settings) = WorkspaceViewModelFactory.Create();
        var pinned = Guid.NewGuid();
        await sut.OpenSubjectAsync(pinned, WorkspaceTabKind.Habit, "Corsa", pin: true);
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "preview"); // preview, must NOT persist
        sut.ActivateTab(sut.Tabs.First(t => t.SubjectId == pinned));
        sut.SidebarCollapsed = true;
        sut.SidebarWidth = 240;

        await sut.SaveStateAsync();

        var json = await settings.GetAsync(WorkspaceViewModel.StateSettingKey);
        var state = WorkspaceState.FromJson(json);
        state!.Tabs.Should().ContainSingle();
        state.Tabs[0].SubjectId.Should().Be(pinned);
        state.ActiveTabId.Should().Be(pinned.ToString());
        state.SidebarCollapsed.Should().BeTrue();
        state.SidebarWidth.Should().Be(240);
    }

    [Fact]
    public async Task SaveState_records_panoramica_when_no_subject_active()
    {
        var (sut, settings) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa", pin: true);
        sut.ActivatePanoramica();

        await sut.SaveStateAsync();

        var state = WorkspaceState.FromJson(await settings.GetAsync(WorkspaceViewModel.StateSettingKey));
        state!.ActiveTabId.Should().Be(WorkspaceState.PanoramicaId);
    }

    [Fact]
    public async Task RestoreState_reopens_pinned_tabs_and_active()
    {
        var (writer, settings) = WorkspaceViewModelFactory.Create();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await writer.OpenSubjectAsync(a, WorkspaceTabKind.Habit, "A", pin: true);
        await writer.OpenSubjectAsync(b, WorkspaceTabKind.Group, "B", pin: true);
        writer.ActivateTab(writer.Tabs.First(t => t.SubjectId == b));
        await writer.SaveStateAsync();

        // New VM over the SAME settings store. Le due abitudini esistono ancora: una scheda senza la sua non torna.
        var screens = new FakeSubjectScreenFactory
        {
            Known =
            {
                new HabitNode { Id = a, Name = "A", NodeType = NodeType.Habit, HabitType = HabitType.Action },
                new HabitNode { Id = b, Name = "B", NodeType = NodeType.Group },
            },
        };
        var sut = new WorkspaceViewModel(screens, settings);

        await sut.RestoreStateAsync((id, kind) => kind == WorkspaceTabKind.Group ? "B" : "A");

        sut.Tabs.Select(t => t.SubjectId).Should().Equal(a, b);
        sut.Tabs.Should().OnlyContain(t => !t.IsPreview);
        sut.ActiveSubjectTab!.SubjectId.Should().Be(b);
    }

    [Fact]
    public async Task RestoreState_clamps_an_oversized_persisted_sidebar_width()
    {
        var settings = new FakeAppSettingService();
        var state = new WorkspaceState { SidebarWidth = 900, ActiveTabId = WorkspaceState.PanoramicaId };
        await settings.SetAsync(WorkspaceViewModel.StateSettingKey, state.ToJson());
        var sut = new WorkspaceViewModel(new FakeSubjectScreenFactory(), settings);

        await sut.RestoreStateAsync((id, kind) => "x");

        sut.SidebarWidth.Should().Be(WorkspaceViewModel.MaxSidebarWidth);
    }

    [Fact]
    public async Task RestoreState_emits_no_saves_while_restoring()
    {
        // Persist a pinned tab + sidebar state into a store.
        var (writer, settings) = WorkspaceViewModelFactory.Create();
        await writer.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "A", pin: true);
        writer.SidebarCollapsed = true;
        await writer.SaveStateAsync();

        // New VM over the SAME store, wired like MainWindowViewModel (save on every change).
        var sut = new WorkspaceViewModel(new FakeSubjectScreenFactory(), settings);
        sut.Tabs.CollectionChanged += async (_, _) => await sut.SaveStateAsync();
        sut.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName is nameof(WorkspaceViewModel.ActiveSubjectTab)
                or nameof(WorkspaceViewModel.SidebarCollapsed) or nameof(WorkspaceViewModel.SidebarWidth))
                await sut.SaveStateAsync();
        };
        var before = settings.SetCount;

        await sut.RestoreStateAsync((id, kind) => "A");

        // Restore mutates tabs/active/sidebar; none of those may trigger a persist.
        settings.SetCount.Should().Be(before);
    }

    [Fact]
    public async Task RestoreState_ignores_a_stale_open_columns_value_and_defaults_clean()
    {
        var (sut, settings) = WorkspaceViewModelFactory.Create();
        await settings.SetAsync("ui.open_columns", "Cronologia,Note"); // legacy key, must be ignored

        await sut.RestoreStateAsync((id, kind) => "x");

        sut.Tabs.Should().BeEmpty();
        sut.IsPanoramicaActive.Should().BeTrue();
    }

    [Fact]
    public async Task SaveState_after_Dispose_is_suppressed()
    {
        // At shutdown Dispose() clears Tabs, firing the host's CollectionChanged → SaveStateAsync.
        // By then the DI scope (and its DbContext) is disposed, so the save must be a no-op.
        var (sut, settings, _) = WorkspaceViewModelFactory.CreateWithScreens();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa", pin: true);
        var writesBeforeDispose = settings.SetCount;

        sut.Dispose();
        await sut.SaveStateAsync();

        settings.SetCount.Should().Be(writesBeforeDispose);
    }

    [Fact]
    public async Task CloseTab_disposes_the_tabs_scope()
    {
        var (sut, _, screens) = WorkspaceViewModelFactory.CreateWithScreens();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa", pin: true);
        var scope = screens.Scopes[0];

        sut.CloseTab(sut.Tabs[0]);

        scope.Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task Replacing_a_preview_tab_disposes_the_replaced_tabs_scope()
    {
        var (sut, _, screens) = WorkspaceViewModelFactory.CreateWithScreens();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa"); // preview
        var firstScope = screens.Scopes[0];

        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Peso"); // replaces preview

        firstScope.Disposed.Should().BeTrue();
        sut.Tabs.Should().ContainSingle();
    }

    [Fact]
    public async Task A_tabs_AllColumnsClosed_closes_that_tab()
    {
        var (sut, _, _) = WorkspaceViewModelFactory.CreateWithScreens();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa", pin: true);
        var tab = sut.Tabs[0];

        tab.Screen.RaiseAllColumnsClosedForTest();

        sut.Tabs.Should().BeEmpty();
        sut.IsPanoramicaActive.Should().BeTrue();
    }

    [Fact]
    public async Task A_tab_that_asks_to_export_says_which_one_it_is()
    {
        var (sut, _, _) = WorkspaceViewModelFactory.CreateWithScreens();
        var id = Guid.NewGuid();
        await sut.OpenSubjectAsync(id, WorkspaceTabKind.Habit, "Corsa", pin: true);
        SubjectTabViewModel? exported = null;
        sut.ExportRequested += (_, tab) => exported = tab;

        sut.Tabs[0].Screen.RaiseExportRequestedForTest();

        exported.Should().BeSameAs(sut.Tabs[0]).And.Match<SubjectTabViewModel>(t => t.SubjectId == id);
    }

    [Fact]
    public async Task CloseTabCmd_command_removes_the_tab()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa", pin: true);
        var tab = sut.Tabs[0];

        sut.CloseTabCmdCommand.Execute(tab);

        sut.Tabs.Should().BeEmpty();
    }

    [Fact]
    public async Task CloseActiveTab_closes_the_active_tab()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "A", pin: true);
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "B", pin: true);
        var active = sut.ActiveSubjectTab!;

        sut.CloseActiveTabCommand.Execute(null);

        sut.Tabs.Should().NotContain(active);
        sut.Tabs.Should().ContainSingle();
    }

    [Fact]
    public async Task TogglePin_pins_a_preview_then_demotes_back_to_preview()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa"); // preview
        var tab = sut.Tabs[0];
        tab.IsPreview.Should().BeTrue();

        sut.TogglePinCommand.Execute(tab);
        tab.IsPreview.Should().BeFalse();

        sut.TogglePinCommand.Execute(tab);
        tab.IsPreview.Should().BeTrue();
    }

    [Fact]
    public async Task TogglePin_demote_keeps_at_most_one_preview_tab()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Pinned", pin: true);
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Preview"); // the preview slot
        var pinned = sut.Tabs[0];
        var preview = sut.Tabs[1];

        sut.TogglePinCommand.Execute(pinned); // demote the pinned one to preview

        // The old preview was promoted; only the just-demoted tab is now a preview.
        sut.Tabs.Count(t => t.IsPreview).Should().Be(1);
        pinned.IsPreview.Should().BeTrue();
        preview.IsPreview.Should().BeFalse();
    }

    [Fact]
    public void ToggleSidebar_flips_collapsed()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        sut.SidebarCollapsed.Should().BeFalse();

        sut.ToggleSidebarCommand.Execute(null);

        sut.SidebarCollapsed.Should().BeTrue();
    }

    [Fact]
    public async Task Dispose_disposes_all_open_tabs_scopes()
    {
        var (sut, _, screens) = WorkspaceViewModelFactory.CreateWithScreens();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "A", pin: true);
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "B", pin: true);

        sut.Dispose();

        screens.Scopes.Should().OnlyContain(s => s.Disposed);
    }

    // Focus "zen" mode (workspace level): when the active tab's screen has a focused column,
    // the shell hides the sidebar + tab strip so the panel fills the window (spec §3.6, escalated
    // from column-focus to a workspace-wide focus per the author's intent).

    [Fact]
    public void IsFocusZen_is_false_when_no_tab_is_active()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();

        sut.IsFocusZen.Should().BeFalse();
    }

    [Fact]
    public async Task Focusing_the_active_screen_turns_zen_on_and_raises_change()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa");
        using var monitor = sut.Monitor();

        sut.ActiveSubjectTab!.Screen.FocusedColumn = HabitColumn.Note;

        sut.IsFocusZen.Should().BeTrue();
        monitor.Should().RaisePropertyChangeFor(x => x.IsFocusZen);
    }

    [Fact]
    public async Task Exiting_focus_on_the_active_screen_turns_zen_off()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa");
        sut.ActiveSubjectTab!.Screen.FocusedColumn = HabitColumn.Note;

        sut.ActiveSubjectTab!.Screen.FocusedColumn = null;

        sut.IsFocusZen.Should().BeFalse();
    }

    [Fact]
    public async Task Switching_tabs_retargets_zen_to_the_new_active_screen()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "A", pin: true);
        var a = sut.ActiveSubjectTab!;
        a.Screen.FocusedColumn = HabitColumn.Note;            // tab A is focused
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "B", pin: true);  // active = B, not focused

        sut.IsFocusZen.Should().BeFalse();                    // B is not focused

        sut.ActivateTab(a);
        sut.IsFocusZen.Should().BeTrue();                     // back on focused A
    }

    [Fact]
    public async Task A_background_tabs_focus_does_not_drive_zen()
    {
        var (sut, _) = WorkspaceViewModelFactory.Create();
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "A", pin: true);
        var a = sut.ActiveSubjectTab!;
        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "B", pin: true);  // active = B

        a.Screen.FocusedColumn = HabitColumn.Note;            // focus the *inactive* tab A

        sut.IsFocusZen.Should().BeFalse();                    // only the active tab drives zen
    }

    // ---- Il diario a schermo intero (spec §7.5) ----

    private static async Task<(WorkspaceViewModel Sut, SubjectTabViewModel Diary)> OpenDiaryAsync()
    {
        var (sut, _, screens) = WorkspaceViewModelFactory.CreateWithScreens();
        var diary = new HabitNode { Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Journal, Name = "Sera", Color = "#A352A8" };
        screens.Known.Add(diary);
        await sut.OpenSubjectAsync(diary.Id, WorkspaceTabKind.Habit, diary.Name, pin: true);
        return (sut, sut.ActiveSubjectTab!);
    }

    [Fact]
    public async Task The_size_of_the_active_diary_reaches_the_shell()
    {
        var (sut, diary) = await OpenDiaryAsync();
        sut.IsDiaryPageShown.Should().BeFalse();
        using var monitor = sut.Monitor();

        diary.Screen.OpenDiaryPage();
        sut.IsDiaryPageShown.Should().BeTrue();
        sut.IsFullScreen.Should().BeFalse();
        monitor.Should().RaisePropertyChangeFor(x => x.IsDiaryPageShown);

        diary.Screen.ToggleFullScreenCommand.Execute(null);
        sut.IsFullScreen.Should().BeTrue();
        monitor.Should().RaisePropertyChangeFor(x => x.IsFullScreen);
    }

    [Fact]
    public async Task Another_tab_ends_the_full_screen_and_coming_back_does_not_bring_it_back()
    {
        var (sut, diary) = await OpenDiaryAsync();
        diary.Screen.ToggleFullScreenCommand.Execute(null);
        using var monitor = sut.Monitor();

        await sut.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Corsa", pin: true);
        sut.IsFullScreen.Should().BeFalse();
        monitor.Should().RaisePropertyChangeFor(x => x.IsFullScreen);

        sut.ActivateTab(diary);
        sut.IsFullScreen.Should().BeFalse("nessuno l'ha chiesto adesso");
        sut.IsDiaryPageShown.Should().BeTrue("la pagina resta grande com'era");
    }

    [Fact]
    public async Task Closing_the_tab_ends_the_full_screen()
    {
        var (sut, diary) = await OpenDiaryAsync();
        diary.Screen.ToggleFullScreenCommand.Execute(null);

        sut.CloseTab(diary);

        sut.IsFullScreen.Should().BeFalse();
        sut.IsDiaryPageShown.Should().BeFalse();
    }
}

using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Tests.Abstractions;
using System.Collections.Immutable;
using FluentAssertions;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Time;
using Recordum.Plugins.ExtensionPoints;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Charts;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.Presentation.ViewModels.Quick;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels;

public class MainWindowViewModelTests
{
    [Fact]
    public async Task Initialize_calls_HomeViewModel_LoadCommand()
    {
        var (sut, parts) = CreateSut();

        await sut.InitializeAsync();

        sut.Home.State.Should().NotBe(HomeState.Loading);
        parts.Query.HomeCallCount.Should().Be(1);
    }

    [Fact]
    public void Home_and_Workspace_are_exposed_to_the_view()
    {
        var (sut, parts) = CreateSut();

        sut.Home.Should().BeSameAs(parts.Home);
        sut.Workspace.Should().BeSameAs(parts.Workspace);
    }

    [Fact]
    public async Task BackupSettings_opens_settings_window_at_backup_category()
    {
        var (sut, parts) = CreateSut();
        await sut.BackupSettingsCommand.ExecuteAsync(null);
        parts.SettingsLauncher.ShowCalls.Should().Equal(SettingsCategoryId.Backup);
    }

    [Fact]
    public async Task ShowSettings_opens_settings_window_at_default_category()
    {
        var (sut, parts) = CreateSut();
        await sut.ShowSettingsCommand.ExecuteAsync(null);
        parts.SettingsLauncher.ShowCalls.Should().Equal((SettingsCategoryId?)null);
    }

    [Fact]
    public async Task Selecting_a_habit_row_opens_it_as_a_preview_tab()
    {
        var (sut, parts) = CreateSut();
        var habitId = Guid.NewGuid();
        parts.Nodes.Store[habitId] = new HabitNode { Id = habitId, NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "Corsa", Color = "#000000" };
        parts.Query.HomeRows.Add(SampleRow(habitId, "Corsa"));
        await sut.InitializeAsync();

        sut.Home.SelectedRow = sut.Home.Rows.First(r => r.HabitNodeId == habitId);
        await Task.Delay(30);

        sut.Workspace.Tabs.Should().ContainSingle();
        sut.Workspace.Tabs[0].SubjectId.Should().Be(habitId);
        sut.Workspace.Tabs[0].IsPreview.Should().BeTrue();
        sut.Workspace.Tabs[0].Title.Should().Be("Corsa");
    }

    /// <summary>Di ciò che è nel cestino non c'è una schermata: si apriva una scheda vuota, col giorno «1 gennaio 0001».</summary>
    [Fact]
    public async Task What_is_in_the_trash_opens_no_tab()
    {
        var (sut, parts) = CreateSut();
        var habitId = Guid.NewGuid();
        parts.Query.TrashRows.Add(SampleRow(habitId, "Corsa"));
        await sut.InitializeAsync();
        await sut.Home.SwitchTabCommand.ExecuteAsync(HomeTab.Trash);

        sut.Home.SelectRowCommand.Execute(sut.Home.Rows.Single());
        sut.Home.SelectRowCommand.Execute(sut.Home.Rows.Single());   // un clic sulla riga già scelta
        sut.Home.ActivateSelected();                                  // Invio
        await Task.Delay(30);

        sut.Workspace.Tabs.Should().BeEmpty();
        sut.Home.SelectedRow!.HabitNodeId.Should().Be(habitId, "scegliere la riga serve per ripristinarla");
    }

    [Fact]
    public async Task ShowHome_on_the_home_workspace_toggles_the_sidebar()
    {
        // Model A: ⌂ on Home collapses/expands the tree sidebar so an open habit's columns + focus can
        // fill the window. (Making the tree fill the window instead is via empty-click / closing tabs.)
        var d = await CreateDaySutAsync(HabitType.Action);
        var sut = d.Sut;
        await sut.Workspace.OpenSubjectAsync(d.Id, WorkspaceTabKind.Habit, "x", pin: true);
        sut.IsHomeWorkspace.Should().BeTrue();
        sut.Workspace.SidebarCollapsed.Should().BeFalse();

        sut.ShowHomeCommand.Execute(null);
        sut.Workspace.SidebarCollapsed.Should().BeTrue();

        sut.ShowHomeCommand.Execute(null);
        sut.Workspace.SidebarCollapsed.Should().BeFalse();
    }

    /// <summary>Senza un'abitudine aperta l'elenco è già a tutta finestra: premere «Oggi» non cambia niente a schermo, e non
    /// deve nemmeno nasconderlo appena se ne apre una.</summary>
    [Fact]
    public void Today_on_the_full_list_does_not_hide_it_from_the_next_habit()
    {
        var (sut, _) = CreateSut();
        sut.Workspace.ActiveSubjectTab.Should().BeNull();

        sut.ShowHomeCommand.Execute(null);

        sut.Workspace.SidebarCollapsed.Should().BeFalse();
    }

    // ---- «Oggi», «Diario» e i tasti dell'elenco ----

    [Fact]
    public async Task Today_leaves_the_diary_page_and_does_not_hide_the_list()
    {
        var d = await CreateDaySutAsync(HabitType.Journal);
        await d.Sut.Diary.OpenCommand.ExecuteAsync(null);
        await Task.Delay(30);
        (d.Sut.IsDiaryShown, d.Sut.IsTodayShown).Should().Be((true, false));

        d.Sut.ShowHomeCommand.Execute(null);

        d.Screen.DiarySize.Should().Be(DiarySize.Column);
        d.Sut.Workspace.SidebarCollapsed.Should().BeFalse("la barra laterale era già nascosta dalla pagina: toglierla davvero sarebbe una sorpresa dopo");
        (d.Sut.IsDiaryShown, d.Sut.IsTodayShown).Should().Be((false, true));
    }

    [Fact]
    public async Task Today_from_the_statistics_shows_the_list_not_the_page_left_behind()
    {
        var d = await CreateDaySutAsync(HabitType.Journal);
        await d.Sut.Diary.OpenCommand.ExecuteAsync(null);
        await Task.Delay(30);
        await d.Sut.ShowChartsCommand.ExecuteAsync(null);
        (d.Sut.IsDiaryShown, d.Sut.IsTodayShown).Should().Be((false, false));

        d.Sut.ShowHomeCommand.Execute(null);

        d.Sut.IsTodayShown.Should().BeTrue();
        d.Sut.Workspace.IsFocusZen.Should().BeFalse();
    }

    /// <summary>Ctrl+1/2/3 scelgono quale elenco vedere: con la barra laterale chiusa, una colonna a tutta finestra o le
    /// Statistiche davanti, l'elenco deve comparire. E premuti due volte non lo nascondono.</summary>
    [Theory]
    [InlineData("collapsed")]
    [InlineData("focus")]
    [InlineData("charts")]
    [InlineData("nothing")]
    public async Task The_keys_of_the_list_show_it_whatever_covers_it(string cover)
    {
        var d = await CreateDaySutAsync(HabitType.Action);
        await d.Sut.Workspace.OpenSubjectAsync(d.Id, WorkspaceTabKind.Habit, "x", pin: true);
        if (cover == "collapsed") d.Sut.Workspace.SidebarCollapsed = true;
        if (cover == "focus") { d.Screen.IsCronologiaOpen = true; d.Screen.ToggleFocusCommand.Execute(HabitColumn.Cronologia); }
        if (cover == "charts") await d.Sut.ShowChartsCommand.ExecuteAsync(null);

        for (var press = 0; press < 2; press++)
        {
            d.Sut.ShowListCommand.Execute(null);
            d.Sut.IsHomeWorkspace.Should().BeTrue();
            d.Sut.Workspace.SidebarCollapsed.Should().BeFalse();
            d.Sut.Workspace.IsFocusZen.Should().BeFalse();
        }
    }

    [Fact]
    public async Task Diary_opens_the_page_on_today()
    {
        var d = await CreateDaySutAsync(HabitType.Journal);
        await d.Sut.Workspace.OpenSubjectAsync(d.Id, WorkspaceTabKind.Habit, "x", pin: true);
        await d.Screen.SelectDayAsync(Saturday);   // l'aveva lasciata su un altro giorno
        await d.Sut.ShowChartsCommand.ExecuteAsync(null);
        var asked = 0;
        d.Screen.WriteRequested += (_, _) => asked++;

        await d.Sut.Diary.OpenCommand.ExecuteAsync(null);
        await Task.Delay(30);

        d.Sut.IsHomeWorkspace.Should().BeTrue();
        d.Screen.DiarySize.Should().Be(DiarySize.Window);
        d.Screen.SelectedDay.Should().Be(Tuesday);
        d.Screen.JournalQuickEntry!.Day.Should().Be(Tuesday);
        asked.Should().Be(1, "il cursore va nell'editor");
    }

    [Fact]
    public async Task Diary_does_not_move_a_writing_left_on_another_day()
    {
        var d = await CreateDaySutAsync(HabitType.Journal);
        await d.Sut.Workspace.OpenSubjectAsync(d.Id, WorkspaceTabKind.Habit, "x", pin: true);
        await d.Screen.SelectDayAsync(Saturday);
        d.Screen.JournalQuickEntry!.ActiveText = "sabato, a metà";

        await d.Sut.Diary.OpenCommand.ExecuteAsync(null);
        await Task.Delay(30);

        d.Screen.DiarySize.Should().Be(DiarySize.Window);
        d.Screen.JournalQuickEntry!.Day.Should().Be(Saturday);
        d.Screen.JournalQuickEntry.ActiveText.Should().Be("sabato, a metà");
    }

    [Fact]
    public async Task A_diary_just_created_from_the_bar_is_in_the_list_and_open()
    {
        var d = await CreateDaySutAsync(HabitType.Journal);
        var row = d.Query.HomeRows.Single();
        d.Query.HomeRows.Clear();
        await d.Home.LoadCommand.ExecuteAsync(null);
        d.Builder.Answer = () => { d.Query.HomeRows.Add(row); return row.HabitNodeId; };

        await d.Sut.Diary.OpenCommand.ExecuteAsync(null);
        d.Sut.Diary.IsMenuOpen.Should().BeTrue();
        await d.Sut.Diary.CreateCommand.ExecuteAsync(null);
        await Task.Delay(30);

        d.Home.Rows.Should().ContainSingle(r => r.HabitNodeId == row.HabitNodeId);
        d.Screen.DiarySize.Should().Be(DiarySize.Window);
    }

    [Fact]
    public async Task The_full_screen_ends_when_the_diary_is_no_longer_what_is_shown()
    {
        var d = await CreateDaySutAsync(HabitType.Journal);
        await d.Sut.Workspace.OpenSubjectAsync(d.Id, WorkspaceTabKind.Habit, "x", pin: true);
        using var monitor = d.Sut.Monitor();
        d.Sut.ToggleFullScreenCommand.Execute(null);
        d.Sut.IsFullScreen.Should().BeTrue();
        monitor.Should().RaisePropertyChangeFor(x => x.IsFullScreen);

        await d.Sut.ShowChartsCommand.ExecuteAsync(null);
        d.Sut.IsFullScreen.Should().BeFalse();

        d.Sut.ToggleFullScreenCommand.Execute(null);
        d.Sut.IsFullScreen.Should().BeFalse("F11 dalle Statistiche non prende lo schermo per un diario che non si vede");
        d.Sut.ToggleDiaryBarCommand.Execute(null);
        d.Sut.ShowHomeCommand.Execute(null);
        d.Sut.IsFullScreen.Should().BeFalse();
        d.Screen.OpenDiaryPage();
        d.Screen.IsDiaryBarShown.Should().BeTrue("nemmeno la barra si tocca da lontano");
    }

    [Fact]
    public async Task Diary_from_the_statistics_does_not_take_the_whole_screen_back()
    {
        var d = await CreateDaySutAsync(HabitType.Journal);
        await d.Sut.Workspace.OpenSubjectAsync(d.Id, WorkspaceTabKind.Habit, "x", pin: true);
        d.Sut.ToggleFullScreenCommand.Execute(null);
        await d.Sut.ShowChartsCommand.ExecuteAsync(null);

        await d.Sut.Diary.OpenCommand.ExecuteAsync(null);
        await Task.Delay(30);

        d.Screen.DiarySize.Should().Be(DiarySize.Window, "lo schermo intero si chiede ogni volta");
        d.Sut.IsFullScreen.Should().BeFalse();
    }

    /// <summary>La riga è ancora quella scelta, ma davanti c'è un'altra scheda (il diario aperto dalla barra, una scheda
    /// cliccata): cliccandola si torna alla sua.</summary>
    [Fact]
    public async Task A_click_on_the_row_already_chosen_brings_its_screen_back()
    {
        var d = await CreateDaySutAsync(HabitType.Action);
        d.Home.SelectRowCommand.Execute(d.Row);
        await Task.Delay(30);
        await d.Sut.Workspace.OpenSubjectAsync(Guid.NewGuid(), WorkspaceTabKind.Habit, "Diario");   // prende il posto dell'anteprima
        d.Sut.Workspace.ActiveSubjectTab!.SubjectId.Should().NotBe(d.Id);

        d.Home.SelectRowCommand.Execute(d.Row);
        await Task.Delay(30);

        d.Sut.Workspace.ActiveSubjectTab!.SubjectId.Should().Be(d.Id);
    }

    [Fact]
    public async Task Tree_background_click_returns_to_full_home_even_with_no_row_selected()
    {
        // The row of the active tab is hidden by the search: SelectedRow is already null, so setting it null again
        // wouldn't notify. ClickBackground must still return to the full-width Home.
        var (sut, parts) = CreateSut();
        var id = Guid.NewGuid();
        parts.Nodes.Store[id] = new HabitNode { Id = id, NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "yoga", Color = "#000000" };
        parts.Query.HomeRows.Add(SampleRow(id, "yoga"));
        await sut.InitializeAsync();
        sut.Home.SelectRowCommand.Execute(sut.Home.Rows.First());
        await Task.Delay(30);
        sut.Workspace.PinActiveTab();
        sut.Home.SelectRowCommand.Execute(null);   // deselect → Panoramica, tab stays pinned
        await Task.Delay(30);
        sut.Workspace.ActivateTab(sut.Workspace.Tabs[0]);   // dalla striscia: l'elenco la segue
        sut.Home.SelectedRow!.HabitNodeId.Should().Be(id);
        sut.Home.SearchText = "corsa";
        sut.Workspace.IsPanoramicaActive.Should().BeFalse("cercare altro non chiude ciò che si guarda");
        sut.Home.SelectedRow.Should().BeNull();

        sut.Home.ClickBackground();

        sut.Workspace.IsPanoramicaActive.Should().BeTrue();
    }

    [Fact]
    public async Task Clearing_selection_activates_panoramica()
    {
        var (sut, parts) = CreateSut();
        var id = Guid.NewGuid();
        parts.Nodes.Store[id] = new HabitNode { Id = id, NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "yoga", Color = "#000000" };
        parts.Query.HomeRows.Add(new HomeTreeRow(
            id, null, "yoga", "#000000", HabitType.Action, null, 0, false,
            PinScope.None, 0, false,
            ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0), ImmutableArray<Guid>.Empty));
        await sut.InitializeAsync();
        sut.Home.SelectRowCommand.Execute(sut.Home.Rows.First());
        await Task.Delay(30);
        sut.Workspace.Tabs.Should().ContainSingle();

        sut.Home.SelectRowCommand.Execute(null);
        await Task.Delay(30);

        sut.Workspace.IsPanoramicaActive.Should().BeTrue();
    }

    [Fact]
    public async Task Default_workspace_is_Home_and_can_switch_to_Charts()
    {
        var (sut, _) = CreateSut();
        Assert.Equal(AppWorkspace.Home, sut.CurrentWorkspace);

        await sut.ShowChartsCommand.ExecuteAsync(null);

        Assert.Equal(AppWorkspace.Charts, sut.CurrentWorkspace);
        Assert.True(sut.IsChartsWorkspace);
        Assert.False(sut.IsHomeWorkspace);
    }

    /// <summary>Ctrl+W chiude la scheda che si vede: dalle Statistiche non ne chiude una nascosta.</summary>
    [Fact]
    public async Task Closing_a_tab_does_nothing_while_the_tabs_are_not_on_screen()
    {
        var d = await CreateDaySutAsync(HabitType.Action);
        await d.Sut.Workspace.OpenSubjectAsync(d.Id, WorkspaceTabKind.Habit, "x", pin: true);
        await d.Sut.ShowChartsCommand.ExecuteAsync(null);
        d.Sut.CloseTabCommand.Execute(null);
        d.Sut.Workspace.Tabs.Should().ContainSingle();
        d.Sut.ShowHomeCommand.Execute(null);
        d.Sut.CloseTabCommand.Execute(null);
        d.Sut.Workspace.Tabs.Should().BeEmpty();
    }

    /// <summary>Ctrl+N vale anche dalle Statistiche: l'abitudine appena creata si vede, non resta dietro.</summary>
    [Fact]
    public async Task Opening_a_habit_while_in_the_statistics_goes_to_it_and_a_reload_of_the_home_does_not()
    {
        var d = await CreateDaySutAsync(HabitType.Action);
        await d.Sut.ShowChartsCommand.ExecuteAsync(null);
        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);
        d.Sut.CurrentWorkspace.Should().Be(AppWorkspace.Home);

        await d.Sut.ShowChartsCommand.ExecuteAsync(null);
        await d.Home.LoadCommand.ExecuteAsync(null);
        await Task.Delay(30);
        d.Sut.CurrentWorkspace.Should().Be(AppWorkspace.Charts, "la Home che si rifà non è un gesto dell'utente");
    }

    [Theory]
    [InlineData(WorkspaceTabKind.Habit, false)]
    [InlineData(WorkspaceTabKind.Group, true)]
    public async Task A_tab_is_exported_by_its_own_name_even_without_a_row_in_the_home(WorkspaceTabKind kind, bool isGroup)
    {
        var (sut, parts) = CreateSut();
        var id = Guid.NewGuid();
        parts.Screens.Known.Add(new HabitNode { Id = id, Name = "Corsa lenta", NodeType = isGroup ? NodeType.Group : NodeType.Habit });
        await sut.Workspace.OpenSubjectAsync(id, kind, "Corsa", pin: true);

        sut.Workspace.Tabs[0].Screen.RaiseExportRequestedForTest();

        Assert.Empty(sut.Home.Rows);
        Assert.Equal((id, "Corsa lenta", isGroup), parts.ExportLauncher.Nodes.Single());
    }

    [Fact]
    public async Task The_page_of_an_empty_group_creates_the_habit_inside_it()
    {
        var picker = new FakeHabitTemplatePickerLauncher();
        var (sut, parts) = CreateSut(picker);
        var id = Guid.NewGuid();
        parts.Screens.Known.Add(new HabitNode { Id = id, Name = "Mattina", NodeType = NodeType.Group });
        await sut.Workspace.OpenSubjectAsync(id, WorkspaceTabKind.Group, "Mattina", pin: true);

        sut.Workspace.Tabs[0].Screen.Panoramica.NewHabitCommand.Execute(null);

        Assert.Equal((1, id), (picker.PickCallCount, picker.LastParentId));

        // Chiusa la scheda, la sua schermata non parla più a nessuno.
        var panoramica = sut.Workspace.Tabs[0].Screen.Panoramica;
        sut.Workspace.CloseTab(sut.Workspace.Tabs[0]);
        panoramica.NewHabitCommand.Execute(null);
        Assert.Equal(1, picker.PickCallCount);
    }

    [Fact]
    public void ShowHome_switches_back()
    {
        var (sut, _) = CreateSut();
        sut.ShowChartsCommand.Execute(null);
        sut.ShowHomeCommand.Execute(null);
        Assert.Equal(AppWorkspace.Home, sut.CurrentWorkspace);
    }

    [Fact]
    public async Task Selecting_same_subject_twice_reuses_the_preview_tab()
    {
        var (sut, parts) = CreateSut();
        var id = Guid.NewGuid();
        parts.Nodes.Store[id] = new HabitNode { Id = id, NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "a", Color = "#808080" };
        parts.Query.HomeRows.Add(SampleRow(id, "a"));
        await sut.InitializeAsync();

        sut.Home.SelectedRow = sut.Home.Rows.Single(r => r.HabitNodeId == id);
        await Task.Delay(30);
        sut.Home.SelectedRow = null;
        await Task.Delay(30);
        sut.Home.SelectedRow = sut.Home.Rows.Single(r => r.HabitNodeId == id);
        await Task.Delay(30);

        // Re-opening an already-open preview just reactivates it; only one tab exists.
        sut.Workspace.Tabs.Should().ContainSingle();
        sut.Workspace.Tabs[0].SubjectId.Should().Be(id);
    }

    [Fact]
    public async Task Switching_subjects_replaces_the_preview_tab()
    {
        var (sut, parts) = CreateSut();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        parts.Nodes.Store[a] = new HabitNode { Id = a, NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "a", Color = "#808080" };
        parts.Nodes.Store[b] = new HabitNode { Id = b, NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "b", Color = "#808080" };
        parts.Query.HomeRows.Add(SampleRow(a, "a"));
        parts.Query.HomeRows.Add(SampleRow(b, "b"));
        await sut.InitializeAsync();

        sut.Home.SelectedRow = sut.Home.Rows.Single(r => r.HabitNodeId == a);
        await Task.Delay(30);
        sut.Home.SelectedRow = sut.Home.Rows.Single(r => r.HabitNodeId == b);
        await Task.Delay(30);

        // Second preview replaces the first: only one tab total.
        sut.Workspace.Tabs.Should().ContainSingle();
        sut.Workspace.Tabs[0].SubjectId.Should().Be(b);
        sut.Workspace.Tabs[0].IsPreview.Should().BeTrue();
    }

    [Fact]
    public async Task Closing_all_tabs_persists_workspace_state()
    {
        var (sut, parts) = CreateSut();
        var id = Guid.NewGuid();
        parts.Nodes.Store[id] = new HabitNode { Id = id, NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "Corsa", Color = "#000000" };
        parts.Query.HomeRows.Add(SampleRow(id, "Corsa"));
        await sut.InitializeAsync();
        sut.Home.SelectedRow = sut.Home.Rows.First(r => r.HabitNodeId == id);
        await Task.Delay(30);
        sut.Workspace.PinActiveTab();

        sut.Workspace.CloseTab(sut.Workspace.Tabs[0]);
        await Task.Delay(30);

        var raw = await parts.AppSettings.GetAsync(WorkspaceViewModel.StateSettingKey);
        raw.Should().NotBeNull(); // save was triggered on the change
    }

    // ---- Onda "Giornata", Task 8: dalla Home la schermata si apre sul giorno scelto ----
    // Martedì 10 novembre 2026 alle 10:00, app e abitudine a mezzanotte UTC: ieri è lunedì 9.

    private static readonly DateTimeOffset TuesdayMorning = new(2026, 11, 10, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Tuesday = new(2026, 11, 10), Monday = new(2026, 11, 9), Saturday = new(2026, 11, 7);

    [Fact]
    public async Task Opening_a_habit_from_a_past_day_selects_that_day()
    {
        var d = await CreateDaySutAsync(HabitType.Action);
        d.Home.PreviousDayCommand.Execute(null);

        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);

        d.Home.SelectedDay.Should().Be(Monday);
        d.Screen.SelectedDay.Should().Be(Monday);
        DateOnly.FromDateTime(d.Screen.QuickAdd!.CompletionDate).Should().Be(Monday, "ciò che si registra dalla schermata va su quel giorno");
    }

    [Fact]
    public async Task A_quick_action_that_opens_the_screen_from_a_past_day_selects_that_day()
    {
        var d = await CreateDaySutAsync(HabitType.Action);
        d.Home.PreviousDayCommand.Execute(null);

        // La riga non è selezionata: il log rapido risponde "non da qui" e la Home la seleziona.
        await d.Row.QuickActionCommand.ExecuteAsync(null);
        await Task.Delay(30);
        d.Handler.Days.Should().Equal(Monday);
        d.Screen.SelectedDay.Should().Be(Monday);

        // La riga è già selezionata (HabitActivationRequested): la schermata, rimessa su oggi, torna sul giorno della Home.
        await d.Screen.SelectDayAsync(Tuesday);
        await d.Row.QuickActionCommand.ExecuteAsync(null);
        await Task.Delay(30);
        d.Screen.SelectedDay.Should().Be(Monday);
    }

    [Fact]
    public async Task Opening_from_today_brings_the_screen_to_today()
    {
        // GIO-6: vince il giorno della Home, oggi compreso. Aprire e registrare dalla Home riportano la schermata a oggi.
        var d = await CreateDaySutAsync(HabitType.Action);
        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);
        d.Screen.SelectedDay.Should().Be(Tuesday);
        await d.Screen.SelectDayAsync(Saturday);

        // Un clic sulla riga già scelta: SelectedRow non cambia, ma è un gesto dell'utente.
        d.Home.SelectRowCommand.Execute(d.Row);
        await Task.Delay(30);
        d.Screen.SelectedDay.Should().Be(Tuesday);

        // Chiusa la selezione e riaperta la riga.
        await d.Screen.SelectDayAsync(Saturday);
        d.Home.SelectedRow = null;
        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);
        d.Screen.SelectedDay.Should().Be(Tuesday);

        await d.Screen.SelectDayAsync(Saturday);
        await d.Row.QuickActionCommand.ExecuteAsync(null);
        await Task.Delay(30);
        d.Screen.SelectedDay.Should().Be(Tuesday);
    }

    [Fact]
    public async Task A_filter_that_shrinks_a_multi_selection_to_one_row_does_not_move_its_screen()
    {
        // GIO-11: con due righe scelte, un filtro che ne nasconde una lascia scelta l'altra. Non è l'utente che la apre:
        // la sua schermata resta sul giorno che aveva.
        var d = await CreateDaySutAsync(HabitType.Action, alsoRow: "Altra");
        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);
        await d.Screen.SelectDayAsync(Saturday);
        d.Home.SelectInteractive(d.Home.Rows.Single(r => r.Name == "Altra"), ctrl: true, shift: false);
        d.Home.HasMultiSelection.Should().BeTrue();

        d.Home.SearchText = "Soggetto";
        await Task.Delay(30);

        d.Home.SelectedRow.Should().BeSameAs(d.Row);
        d.Screen.SelectedDay.Should().Be(Saturday);
    }

    [Fact]
    public async Task A_screen_with_writing_in_progress_stays_on_its_day()
    {
        // GIO-6, l'unica eccezione: una nota del giorno non salvata (o una bozza del diario) tiene la schermata sul suo
        // giorno, da oggi come da un giorno passato, e il testo resta lì.
        var d = await CreateDaySutAsync(HabitType.Action);
        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);
        await d.Screen.SelectDayAsync(Saturday);
        d.Screen.DayNote.Text = "a metà";
        d.Screen.HasWritingInProgress.Should().BeTrue();

        d.Home.SelectRowCommand.Execute(d.Row);
        await Task.Delay(30);
        d.Screen.SelectedDay.Should().Be(Saturday);

        d.Home.SelectedRow = null;
        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);
        d.Screen.SelectedDay.Should().Be(Saturday);

        d.Home.PreviousDayCommand.Execute(null);
        await d.Row.QuickActionCommand.ExecuteAsync(null);
        await Task.Delay(30);
        d.Screen.SelectedDay.Should().Be(Saturday);
        d.Screen.DayNote.Text.Should().Be("a metà");
    }

    [Fact]
    public async Task Rebuilding_the_Home_does_not_move_an_open_screen()
    {
        // La Home rifà le righe a ogni registrazione e a ogni cambio di giorno, e ri-seleziona la stessa abitudine:
        // non è un'apertura. Il giorno che l'utente ha scelto nella schermata resta.
        var d = await CreateDaySutAsync(HabitType.Action);
        d.Home.PreviousDayCommand.Execute(null);
        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);
        d.Screen.SelectedDay.Should().Be(Monday);
        await d.Screen.SelectDayAsync(Saturday);

        d.Home.PreviousDayCommand.Execute(null);   // domenica 8: righe rifatte, selezione ripristinata
        await Task.Delay(30);
        d.Home.SelectedRow.Should().NotBeNull();
        d.Screen.SelectedDay.Should().Be(Saturday);

        await d.Home.LoadCommand.ExecuteAsync(null);
        d.Home.SelectInteractive(d.Row, ctrl: false, shift: false);   // stessa abitudine, riga nuova
        await Task.Delay(30);
        d.Screen.SelectedDay.Should().Be(Saturday);
    }

    /// <summary>La matita di un diario nella Home vuol dire «scrivo»: la colonna si apre anche se era chiusa, e il cursore va nel
    /// testo. Scegliere la riga no, si guarda e basta.</summary>
    [Fact]
    public async Task The_pencil_of_a_diary_is_ready_to_write()
    {
        var d = await CreateDaySutAsync(HabitType.Journal);
        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);
        d.Screen.IsDettaglioOpen = true;   // una colonna resta: senza nessuna si riaprono quelle di partenza
        d.Screen.IsDiarioOpen = false;
        d.Screen.TakeWriteRequest().Should().BeFalse();

        await d.Row.QuickActionCommand.ExecuteAsync(null);
        await Task.Delay(30);

        d.Screen.ShowDiario.Should().BeTrue();
        d.Screen.TakeWriteRequest().Should().BeTrue();
    }

    /// <summary>Il «+» di un'abitudine che vuole un valore porta alla schermata: il modulo sta nella Cronologia, e deve vedersi. Uno
    /// stato si registra nella testa, che c'è sempre.</summary>
    [Theory]
    [InlineData(HabitType.Counter, true)]
    [InlineData(HabitType.Action, true)]
    [InlineData(HabitType.State, false)]
    public async Task The_plus_that_needs_the_screen_shows_where_to_record(HabitType type, bool opens)
    {
        var d = await CreateDaySutAsync(type);
        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);
        d.Screen.IsDettaglioOpen = true;
        d.Screen.IsCronologiaOpen = false;

        await d.Row.QuickActionCommand.ExecuteAsync(null);
        await Task.Delay(30);

        d.Screen.ShowCronologia.Should().Be(opens);
    }

    [Fact]
    public async Task Quick_action_on_an_abstinence_asks_for_the_relapse_prompt()
    {
        var d = await CreateDaySutAsync(HabitType.Resistance, abstaining: true);
        d.Home.PreviousDayCommand.Execute(null);

        await d.Row.QuickActionCommand.ExecuteAsync(null);
        await Task.Delay(30);

        d.Screen.SelectedDay.Should().Be(Monday);
        var ab = (AbstinenceQuickAddViewModel)d.Screen.QuickAdd!;
        DateOnly.FromDateTime(ab.CompletionDate).Should().Be(Monday, "la ricaduta proposta porta quella data");
        // La vista non c'era ancora quando la domanda è partita: la trova ad aspettarla, una volta sola.
        ab.TakeLapsePrompt().Should().BeTrue();
        ab.TakeLapsePrompt().Should().BeFalse();

        // Con la schermata già aperta (riga già selezionata) l'evento si alza, una volta.
        var raised = 0;
        ab.LapsePromptRequested += (_, _) => raised++;
        await d.Row.QuickActionCommand.ExecuteAsync(null);
        await Task.Delay(30);
        raised.Should().Be(1);
    }

    [Fact]
    public async Task Quick_action_on_an_abstinence_today_asks_for_the_relapse_prompt_on_today()
    {
        var d = await CreateDaySutAsync(HabitType.Resistance, abstaining: true);

        await d.Row.QuickActionCommand.ExecuteAsync(null);
        await Task.Delay(30);

        d.Screen.SelectedDay.Should().Be(Tuesday);
        ((AbstinenceQuickAddViewModel)d.Screen.QuickAdd!).TakeLapsePrompt().Should().BeTrue();
    }

    [Fact]
    public async Task Selecting_an_abstinence_row_does_not_ask_for_the_relapse_prompt()
    {
        var d = await CreateDaySutAsync(HabitType.Resistance, abstaining: true);
        d.Home.PreviousDayCommand.Execute(null);

        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);

        d.Screen.SelectedDay.Should().Be(Monday);
        ((AbstinenceQuickAddViewModel)d.Screen.QuickAdd!).TakeLapsePrompt().Should().BeFalse("selezionare non è chiedere di registrare");
    }

    [Fact]
    public async Task Enter_on_an_abstinence_pins_it_on_the_day_without_the_relapse_prompt()
    {
        // Task 11: Invio apre e fissa la scheda (lo stesso evento del log rapido su una riga già scelta), ma non è una
        // richiesta di registrare.
        var d = await CreateDaySutAsync(HabitType.Resistance, abstaining: true);
        d.Home.PreviousDayCommand.Execute(null);
        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);
        var ab = (AbstinenceQuickAddViewModel)d.Screen.QuickAdd!;
        var raised = 0;
        ab.LapsePromptRequested += (_, _) => raised++;

        d.Home.ActivateSelected();
        await Task.Delay(30);

        d.Sut.Workspace.Tabs.Single(t => t.SubjectId == d.Id).IsPreview.Should().BeFalse("Invio fissa la scheda");
        d.Screen.SelectedDay.Should().Be(Monday);
        raised.Should().Be(0, "aprire non è chiedere di registrare");
        ab.TakeLapsePrompt().Should().BeFalse();
    }

    [Fact]
    public async Task Opening_a_group_from_a_past_day_leaves_it_on_today()
    {
        // La Panoramica di un gruppo resta su oggi (Task 6): la sua schermata non prende il giorno della Home.
        var d = await CreateDaySutAsync(type: null);
        d.Home.PreviousDayCommand.Execute(null);

        d.Home.SelectedRow = d.Row;
        await Task.Delay(30);

        d.Screen.SelectedDay.Should().Be(Tuesday);
    }

    [Fact]
    public async Task OpenHabitAtDayAsync_opens_the_tab_and_selects_the_day()
    {
        var d = await CreateDaySutAsync(HabitType.Action);
        var targetDay = Saturday;
        await d.Sut.ShowChartsCommand.ExecuteAsync(null);
        d.Sut.IsChartsWorkspace.Should().BeTrue();

        await d.Sut.OpenHabitAtDayAsync(d.Id, "Soggetto", targetDay);

        d.Sut.IsHomeWorkspace.Should().BeTrue();
        d.Sut.Workspace.ActiveSubjectTab.Should().NotBeNull();
        d.Sut.Workspace.ActiveSubjectTab!.SubjectId.Should().Be(d.Id);
        d.Screen.SelectedDay.Should().Be(targetDay);

        // Con una scrittura in corso su quel giorno, non sposta la schermata su un altro giorno.
        d.Screen.DayNote.Text = "bozza non salvata";
        d.Screen.HasWritingInProgress.Should().BeTrue();
        await d.Sut.OpenHabitAtDayAsync(d.Id, "Soggetto", Monday);
        d.Screen.SelectedDay.Should().Be(targetDay);
    }

    private sealed record DaySut(MainWindowViewModel Sut, Guid Id, DecliningHandler Handler, FakeHabitBuilderLauncher Builder, FakeHabitTreeQueryService Query)
    {
        public HomeViewModel Home => Sut.Home;
        public HomeRowViewModel Row => Sut.Home.Rows.Single(r => r.HabitNodeId == Id);
        public HabitScreenViewModel Screen => Sut.Workspace.Tabs.Single(t => t.SubjectId == Id).Screen;
    }

    /// <summary>Una Home col suo orologio e un'abitudine sola, il cui log rapido risponde sempre "non da qui"; le
    /// schermate hanno lo stesso orologio e conoscono l'abitudine (in astinenza, se chiesto).</summary>
    private static async Task<DaySut> CreateDaySutAsync(HabitType? type, bool abstaining = false, string? alsoRow = null)
    {
        var id = Guid.NewGuid();
        var node = new HabitNode
        {
            Id = id, NodeType = type is null ? NodeType.Group : NodeType.Habit, HabitType = type, Name = "Soggetto", Color = "#2F7FC1",
        };
        var query = new FakeHabitTreeQueryService();
        query.HomeRows.Add(new HomeTreeRow(id, null, node.Name, node.Color, type, null, 0, false, PinScope.None, 0, false,
            ImmutableArray.Create(new int[7]), ImmutableArray<Guid>.Empty, CompletionsLast14Days: ImmutableArray.Create(new int[14])));
        if (alsoRow is not null)
            query.HomeRows.Add(new HomeTreeRow(Guid.NewGuid(), null, alsoRow, node.Color, type, null, 1, false, PinScope.None, 0, false,
                ImmutableArray.Create(new int[7]), ImmutableArray<Guid>.Empty, CompletionsLast14Days: ImmutableArray.Create(new int[14])));
        var handler = new DecliningHandler(type ?? HabitType.Action);
        var builder = new FakeHabitBuilderLauncher();
        var clock = new FakeClock(TuesdayMorning);
        var nodes = new FakeHabitNodeService();
        nodes.Store[id] = node;
        var home = new HomeViewModel(query, nodes, new FakePurgeService(),
            quickActions: new QuickActionHandlerSelector([handler]), clock: clock,
            resetTimes: new FakeResetTimeResolver(new DayBoundary(TimeZoneInfo.Utc, TimeOnly.MinValue)), ticks: new FakeTickSourceFactory());
        var settings = new FakeAppSettingService();
        var workspace = new WorkspaceViewModel(new RigScreenFactory(node, abstaining), settings);
        var charts = new ViewModels.Charts.ChartRig().Workspace;
        var sut = new MainWindowViewModel(home, settings,
            new TimerStatusBarViewModel(new FakeActiveTimerService(), clock, nodes, new FakeEventBus(), NullTickSourceFactory.Instance),
            workspace, charts, new DiaryEntranceViewModel(query, new FakeHabitUiPrefsService(), new FakeHabitTemplateService(), builder),
            new FakeExportDialogLauncher(), new FakeBackupDialogLauncher(),
            new BackupHistoryViewModel(new FakeBackupLogService(), new FakeFolderOpener(), new FakeClock(), new FakeConfirmationDialog()), new FakeSettingsWindowLauncher(),
            new FakeApplicationLifetime());
        await sut.InitializeAsync();
        return new DaySut(sut, id, handler, builder, query);
    }

    private sealed class RigScreenFactory(HabitNode node, bool abstaining) : ISubjectScreenFactory
    {
        public SubjectScreen Create()
        {
            var rig = HabitScreenViewModelFactory.CreateRig(TuesdayMorning, webEditor: false);
            rig.Nodes.Store[node.Id] = node;
            if (abstaining)
                rig.Abstinence.States[node.Id] = new AbstinenceState(
                    AbstinenceStatus.Abstaining, TuesdayMorning.AddDays(-5).ToUnixTimeMilliseconds(), null);
            return new SubjectScreen(rig.Vm, new TrackingDisposable());
        }
    }

    private sealed class DecliningHandler(HabitType type) : IQuickActionHandler
    {
        public List<DateOnly?> Days { get; } = [];
        public HabitType HabitType => type;

        public ValueTask<QuickActionResult> ExecuteAsync(Guid habitNodeId, DateOnly? day, CancellationToken ct = default)
        {
            Days.Add(day);
            return new(QuickActionResult.OpenSheetOrScreen);
        }
    }

    private static HomeTreeRow SampleRow(Guid id, string name, HabitType? type = HabitType.Action, Guid? parent = null) =>
        new(id, parent, name, "#000000", type, null, 0, false, PinScope.None, 0, false,
            ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0), ImmutableArray<Guid>.Empty);

    private static (MainWindowViewModel sut, Parts parts) CreateSut(FakeHabitTemplatePickerLauncher? picker = null)
    {
        var query = new FakeHabitTreeQueryService();
        var nodes = new FakeHabitNodeService();
        var purge = new FakePurgeService();
        var settings = new FakeAppSettingService();
        var home = new HomeViewModel(query, nodes, purge, picker);
        var clock = new FakeClock();
        var ats = new FakeActiveTimerService();
        var timerStatusBar = new TimerStatusBarViewModel(ats, clock, nodes, new FakeEventBus(), NullTickSourceFactory.Instance);
        var screens = new FakeSubjectScreenFactory();
        var workspace = new WorkspaceViewModel(screens, settings);
        var charts = new ViewModels.Charts.ChartRig().Workspace;
        var exportLauncher = new FakeExportDialogLauncher();
        var backupLauncher = new FakeBackupDialogLauncher();
        var backupLog = new FakeBackupLogService();
        var backupHistory = new BackupHistoryViewModel(backupLog, new FakeFolderOpener(), new FakeClock(), new FakeConfirmationDialog());
        var settingsLauncher = new FakeSettingsWindowLauncher();
        var diary = new DiaryEntranceViewModel(query, new FakeHabitUiPrefsService(), new FakeHabitTemplateService(), new FakeHabitBuilderLauncher());
        var sut = new MainWindowViewModel(home, settings, timerStatusBar, workspace, charts, diary, exportLauncher, backupLauncher, backupHistory, settingsLauncher, new FakeApplicationLifetime());
        return (sut, new Parts(query, nodes, home, workspace, settings, exportLauncher, settingsLauncher, screens));
    }

    private sealed record Parts(
        FakeHabitTreeQueryService Query,
        FakeHabitNodeService Nodes,
        HomeViewModel Home,
        WorkspaceViewModel Workspace,
        FakeAppSettingService AppSettings,
        FakeExportDialogLauncher ExportLauncher,
        FakeSettingsWindowLauncher SettingsLauncher,
        FakeSubjectScreenFactory Screens);
}

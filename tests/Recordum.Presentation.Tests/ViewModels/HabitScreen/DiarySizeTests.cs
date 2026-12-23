using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Today;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen;

/// <summary>Le tre misure del diario (spec §7.5): nella colonna, a tutta finestra, a schermo intero. Esc ne scende una alla
/// volta, F11 torna a quella di prima, e il testo è sempre lo stesso ViewModel.</summary>
public class DiarySizeTests
{
    private static Guid Add(FakeHabitNodeService nodes, HabitType type)
    {
        var id = Guid.NewGuid();
        nodes.Store[id] = new HabitNode { Id = id, NodeType = NodeType.Habit, HabitType = type, Name = "Sera", Color = "#A352A8" };
        return id;
    }

    private static async Task<HabitScreenViewModel> DiaryAsync()
    {
        var (sut, nodes) = HabitScreenViewModelFactory.CreateDiary();
        await sut.LoadAsync(Add(nodes, HabitType.Journal));
        sut.ShowDiario.Should().BeTrue("un diario si apre sulla sua colonna");
        return sut;
    }

    [Fact]
    public async Task A_diary_starts_in_its_column_and_grows()
    {
        var sut = await DiaryAsync();
        sut.DiarySize.Should().Be(DiarySize.Column);
        sut.IsFullScreen.Should().BeFalse();

        sut.ToggleFocusCommand.Execute(HabitColumn.Diario);
        sut.DiarySize.Should().Be(DiarySize.Window);
        sut.IsFullScreen.Should().BeFalse();

        sut.ToggleFullScreenCommand.Execute(null);
        sut.DiarySize.Should().Be(DiarySize.FullScreen);
        sut.IsFullScreen.Should().BeTrue();
    }

    [Fact]
    public async Task One_step_back_at_a_time_and_only_then_the_column_closes()
    {
        var sut = await DiaryAsync();
        sut.ToggleFullScreenCommand.Execute(null);

        sut.StepBack();
        sut.DiarySize.Should().Be(DiarySize.Window);
        sut.StepBack();
        sut.DiarySize.Should().Be(DiarySize.Column);
        sut.ShowDiario.Should().BeTrue();
        sut.StepBack();
        sut.ShowDiario.Should().BeFalse();
    }

    [Fact]
    public async Task F11_goes_back_to_the_size_it_came_from()
    {
        var sut = await DiaryAsync();

        sut.ToggleFullScreenCommand.Execute(null);
        sut.ToggleFullScreenCommand.Execute(null);
        sut.DiarySize.Should().Be(DiarySize.Column);

        sut.ToggleFocusCommand.Execute(HabitColumn.Diario);
        sut.ToggleFullScreenCommand.Execute(null);
        sut.ToggleFullScreenCommand.Execute(null);
        sut.DiarySize.Should().Be(DiarySize.Window);
    }

    [Fact]
    public async Task The_size_before_is_the_last_one_not_the_first()
    {
        var sut = await DiaryAsync();
        sut.ToggleFullScreenCommand.Execute(null);   // dalla colonna
        sut.StepBack();                              // a tutta finestra
        sut.ToggleFullScreenCommand.Execute(null);   // e di nuovo a schermo intero, da qui

        sut.ToggleFullScreenCommand.Execute(null);

        sut.DiarySize.Should().Be(DiarySize.Window);
    }

    [Fact]
    public async Task The_writing_is_the_same_at_every_size()
    {
        var sut = await DiaryAsync();
        var composer = sut.QuickEntryShownInDiario!;
        composer.ActiveText = "Siamo partiti presto";

        foreach (var step in new Action[]
                 {
                     () => sut.ToggleFocusCommand.Execute(HabitColumn.Diario), () => sut.ToggleFullScreenCommand.Execute(null),
                     sut.StepBack, sut.StepBack,
                 })
        {
            step();
            sut.QuickEntryShownInDiario.Should().BeSameAs(composer);
            composer.ActiveText.Should().Be("Siamo partiti presto");
        }
    }

    [Fact]
    public async Task Only_a_diary_that_is_shown_goes_full_screen()
    {
        var (action, nodes) = HabitScreenViewModelFactory.CreateDiary();
        await action.LoadAsync(Add(nodes, HabitType.Action));
        action.ToggleFullScreenCommand.Execute(null);
        action.IsFullScreen.Should().BeFalse("non è un diario");

        var prefs = new FakeHabitUiPrefsService();
        var (quick, quickNodes) = HabitScreenViewModelFactory.CreateDiary(uiPrefs: prefs);
        var id = Add(quickNodes, HabitType.Journal);
        prefs.Store[id] = new HabitUiPrefs { JournalGesture = JournalPrimaryGesture.QuickNote };
        await quick.LoadAsync(id);
        quick.ShowDiario.Should().BeTrue();
        quick.ToggleFullScreenCommand.Execute(null);
        quick.IsFullScreen.Should().BeFalse("una nota veloce non è una pagina da scrivere");

        var closed = await DiaryAsync();
        closed.IsDiarioOpen = false;
        closed.ToggleFullScreenCommand.Execute(null);
        closed.IsFullScreen.Should().BeFalse("la colonna è chiusa");
        closed.DiarySize.Should().Be(DiarySize.Column);
    }

    [Fact]
    public async Task A_quick_note_in_focus_is_a_column_in_focus_not_a_diary_page()
    {
        var prefs = new FakeHabitUiPrefsService();
        var (sut, nodes) = HabitScreenViewModelFactory.CreateDiary(uiPrefs: prefs);
        var id = Add(nodes, HabitType.Journal);
        prefs.Store[id] = new HabitUiPrefs { JournalGesture = JournalPrimaryGesture.QuickNote };
        await sut.LoadAsync(id);

        sut.ToggleFocusCommand.Execute(HabitColumn.Diario);

        sut.IsFocusActive.Should().BeTrue();
        sut.DiarySize.Should().Be(DiarySize.Column);
    }

    [Fact]
    public async Task Closing_the_column_or_changing_subject_leaves_the_full_screen()
    {
        var (sut, nodes) = HabitScreenViewModelFactory.CreateDiary();
        var diary = Add(nodes, HabitType.Journal);
        await sut.LoadAsync(diary);

        sut.ToggleFullScreenCommand.Execute(null);
        sut.IsDiarioOpen = false;
        sut.IsFullScreen.Should().BeFalse();
        sut.DiarySize.Should().Be(DiarySize.Column);

        sut.IsDiarioOpen = true;
        sut.ToggleFullScreenCommand.Execute(null);
        await sut.LoadAsync(Add(nodes, HabitType.Journal));   // un altro diario, nella stessa scheda
        sut.IsFullScreen.Should().BeFalse();
    }

    [Fact]
    public async Task Leaving_the_full_screen_from_outside_keeps_the_window_size()
    {
        var sut = await DiaryAsync();
        sut.ToggleFullScreenCommand.Execute(null);

        sut.LeaveFullScreen();   // la scheda non è più quella attiva, o la finestra è uscita da sola
        sut.DiarySize.Should().Be(DiarySize.Window);

        sut.LeaveFullScreen();   // e qui non fa niente
        sut.DiarySize.Should().Be(DiarySize.Window);
    }

    [Fact]
    public async Task Opening_the_diary_page_opens_the_column_if_it_was_closed()
    {
        var sut = await DiaryAsync();
        sut.IsDiarioOpen = false;

        sut.OpenDiaryPage();

        sut.ShowDiario.Should().BeTrue();
        sut.DiarySize.Should().Be(DiarySize.Window);
    }

    [Fact]
    public async Task The_changes_reach_who_listens()
    {
        var sut = await DiaryAsync();
        using var monitor = sut.Monitor();

        sut.ToggleFullScreenCommand.Execute(null);

        monitor.Should().RaisePropertyChangeFor(x => x.IsFullScreen);
        monitor.Should().RaisePropertyChangeFor(x => x.DiarySize);
        monitor.Should().RaisePropertyChangeFor(x => x.IsDiaryBarShown);
    }

    // ---- La barra dell'editor ----

    [Fact]
    public async Task The_bar_is_there_in_the_window_and_out_of_the_way_full_screen()
    {
        var sut = await DiaryAsync();
        sut.IsDiaryBarShown.Should().BeFalse("nella colonna non c'è posto né bisogno");

        sut.ToggleFocusCommand.Execute(HabitColumn.Diario);
        sut.IsDiaryBarShown.Should().BeTrue();
        sut.ToggleFullScreenCommand.Execute(null);
        sut.IsDiaryBarShown.Should().BeFalse();

        sut.ToggleDiaryBarCommand.Execute(null);
        sut.IsDiaryBarShown.Should().BeTrue("Ctrl+Maiusc+B la richiama");
        sut.StepBack();
        sut.ToggleFullScreenCommand.Execute(null);
        sut.IsDiaryBarShown.Should().BeFalse("ogni volta che si va a schermo intero si parte senza");
    }

    [Fact]
    public async Task The_choice_made_in_the_window_is_remembered_the_one_full_screen_is_not()
    {
        var settings = new FakeAppSettingService();
        var (first, nodes) = HabitScreenViewModelFactory.CreateDiary(settings);
        await first.LoadAsync(Add(nodes, HabitType.Journal));
        first.ToggleFullScreenCommand.Execute(null);
        first.ToggleDiaryBarCommand.Execute(null);   // a schermo intero: solo per adesso
        first.StepBack();
        first.IsDiaryBarShown.Should().BeTrue();
        first.ToggleDiaryBarCommand.Execute(null);   // a tutta finestra: una preferenza
        first.IsDiaryBarShown.Should().BeFalse();

        var (second, secondNodes) = HabitScreenViewModelFactory.CreateDiary(settings);
        await second.LoadAsync(Add(secondNodes, HabitType.Journal));
        second.ToggleFocusCommand.Execute(HabitColumn.Diario);
        second.IsDiaryBarShown.Should().BeFalse();
        second.ToggleDiaryBarCommand.Execute(null);

        var (third, thirdNodes) = HabitScreenViewModelFactory.CreateDiary(settings);
        await third.LoadAsync(Add(thirdNodes, HabitType.Journal));
        third.ToggleFocusCommand.Execute(HabitColumn.Diario);
        third.IsDiaryBarShown.Should().BeTrue();
    }

    [Fact]
    public async Task In_the_column_the_shortcut_of_the_bar_does_nothing()
    {
        var settings = new FakeAppSettingService();
        var (sut, nodes) = HabitScreenViewModelFactory.CreateDiary(settings);
        await sut.LoadAsync(Add(nodes, HabitType.Journal));

        sut.ToggleDiaryBarCommand.Execute(null);

        sut.ToggleFocusCommand.Execute(HabitColumn.Diario);
        sut.IsDiaryBarShown.Should().BeTrue("là dove la barra non si vede non la si può togliere senza accorgersene");
    }

    /// <summary>Chi mette il cursore può non esserci ancora: la scheda si apre adesso, la colonna era chiusa. La richiesta
    /// aspetta e vale una volta.</summary>
    [Fact]
    public async Task Asking_to_write_waits_for_the_editor_and_is_answered_once()
    {
        var sut = await DiaryAsync();
        sut.TakeWriteRequest().Should().BeFalse("aprire un diario per rileggerlo non sposta il cursore");

        sut.OpenDiaryPage();

        sut.TakeWriteRequest().Should().BeTrue();
        sut.TakeWriteRequest().Should().BeFalse();

        sut.RaiseTodayStripActionForTest(TodayContentAction.OpenDiario);
        sut.TakeWriteRequest().Should().BeTrue("«Scrivi la voce di oggi» è la stessa richiesta");
        sut.RaiseTodayStripActionForTest(TodayContentAction.OpenRecordModule);
        sut.TakeWriteRequest().Should().BeFalse();
    }

    /// <summary>La pagina ha la sua testa e il suo ritorno: quelli della schermata sarebbero il nome due volte e due modi di
    /// tornare. Il focus delle altre colonne resta com'era.</summary>
    [Fact]
    public async Task The_page_takes_the_place_of_the_head_of_the_habit()
    {
        var sut = await DiaryAsync();
        sut.IsCronologiaOpen = true;
        (sut.ShowHabitHead, sut.ShowExitFocus).Should().Be((true, false));
        var changed = new List<string?>();
        sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        sut.ToggleFocusCommand.Execute(HabitColumn.Diario);
        (sut.ShowHabitHead, sut.ShowExitFocus).Should().Be((false, false));
        changed.Should().Contain(nameof(sut.ShowHabitHead)).And.Contain(nameof(sut.ShowExitFocus));

        sut.ToggleFocusCommand.Execute(HabitColumn.Cronologia);
        (sut.ShowHabitHead, sut.ShowExitFocus).Should().Be((true, true));
    }
}

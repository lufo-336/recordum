using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen;

/// <summary>Ciò che la pagina del diario dice intorno al testo (spec §7.5): il giorno in testa, le parole in fondo, e che
/// cosa succede dopo Salva.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public class DiaryPageComposerTests
{
    private static readonly HabitNode Diary = new() { Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Journal, Name = "Sera" };

    private static async Task<JournalQuickEntryViewModel> ComposerAsync()
    {
        var notes = new FakeNoteService();
        var sut = new JournalQuickEntryViewModel(new FakeDiaryService(notes), notes, new FakeAttachmentService(), new FakePhotoImporter(), new FakeTagService(),
            new FakeOpenFileDialog(), new FakeConfirmationDialog(), new FakeClock(new DateTimeOffset(2026, 3, 15, 20, 0, 0, TimeSpan.Zero)), new FakeAppSettingService());
        await sut.LoadAsync(Diary, DayBoundary.Utc, isDiaryMode: true);
        return sut;
    }

    [Fact]
    public async Task The_words_follow_the_text_being_written()
    {
        using var it = new CultureScope("it-IT");
        var sut = await ComposerAsync();
        var changed = new List<string?>();
        sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        sut.WordsText.Should().BeNull("una pagina vuota non si conta");
        sut.ActiveText = "Buio";
        sut.WordsText.Should().Be("1 parola");
        sut.ActiveText = "# Una giornata al **lago**";
        sut.WordsText.Should().Be("4 parole");
        sut.ActiveText = string.Join(' ', Enumerable.Repeat("onda", 1234));
        sut.WordsText.Should().Be("1.234 parole");
        changed.Count(p => p == nameof(sut.WordsText)).Should().BeGreaterThanOrEqualTo(3);
    }

    [Fact]
    public async Task Opening_an_entry_to_edit_counts_its_words()
    {
        using var en = new CultureScope("en-US");
        var sut = await ComposerAsync();
        sut.ActiveText = "one two three";
        await sut.SaveCommand.ExecuteAsync(null);
        sut.WordsText.Should().BeNull();

        await sut.BeginEditCommand.ExecuteAsync(sut.Entries.Single());

        sut.WordsText.Should().Be("3 words");
    }

    [Fact]
    public async Task The_day_is_written_the_way_the_reader_writes_it()
    {
        using var it = new CultureScope("it-IT");
        var sut = await ComposerAsync();
        sut.DayLabel.Should().Be("domenica 15 marzo");
        var changed = new List<string?>();
        sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        sut.SetDay(new DateOnly(2025, 12, 31));

        sut.DayLabel.Should().Be("mercoledì 31 dicembre 2025", "di un altro anno si dice quale");
        changed.Should().Contain(nameof(sut.DayLabel));
    }

    /// <summary>A schermo intero la voce salvata sparirebbe e basta: si torna alla finestra, dove si legge sotto l'editor.</summary>
    [Fact]
    public async Task Saving_from_the_full_screen_goes_back_to_where_the_entry_can_be_read()
    {
        var (screen, nodes) = HabitScreenViewModelFactory.CreateDiary();
        nodes.Store[Diary.Id] = Diary;
        await screen.LoadAsync(Diary.Id);
        screen.ToggleFullScreenCommand.Execute(null);
        var composer = screen.JournalQuickEntry!;

        await composer.SaveCommand.ExecuteAsync(null);
        screen.DiarySize.Should().Be(DiarySize.FullScreen, "vuota non si salva: resta dov'era");

        composer.ActiveText = "Una giornata al lago";
        await composer.SaveCommand.ExecuteAsync(null);
        screen.DiarySize.Should().Be(DiarySize.Window);
    }
}

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Content;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Recordings;

/// <summary>Un testo sta in un posto solo, le note: la pagina di un diario, il testo di un campo, la nota di una registrazione.</summary>
public sealed class TextsTests : IAsyncLifetime
{
    private readonly RecordingDb _db = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _db.DisposeAsync();

    private static ImportedPhoto Photo(string name) => new(Guid.NewGuid(), name, "image/jpeg", [1, 2, 3], [1]);

    private Task<Guid> TextOfAsync(SeededHabit habit) => _db.ReadAsync(db => db.Elements.Where(e => e.HabitNodeId == habit.Id && e.Kind == ElementKind.Text).Select(e => e.Id).SingleAsync());

    private Task<Note> NoteAsync(Guid id) => _db.ReadAsync(db => db.Notes.AsNoTracking().SingleAsync(n => n.Id == id));

    private Task<int[]> LeftAsync() => _db.ReadAsync(async db => new[]
    {
        await db.Completions.CountAsync(), await db.Notes.CountAsync(), await db.NoteHistories.CountAsync(), await db.NoteTags.CountAsync(), await db.Attachments.CountAsync(),
    });

    private async Task<(SeededHabit Habit, Guid Note, Guid Record)> PageAsync(string text = "Al #lago")
    {
        var diary = await _db.AddAsync(HabitRecipe.Written());
        var note = await _db.Diary.SaveEntryAsync(diary.Id, RecordingDb.Today, new DiaryEntryDraft(text, [], [Photo("a.jpg")]));
        return (diary, note, (await NoteAsync(note)).CompletionId!.Value);
    }

    [Fact]
    public async Task A_page_is_a_recording_whose_text_is_the_value_of_the_text_element()
    {
        var (diary, id, record) = await PageAsync();
        var element = await TextOfAsync(diary);

        var saved = (await _db.Recordings.ListAsync(diary.Id, RecordingDb.Today, RecordingDb.Today)).Should().ContainSingle().Subject;
        saved.Id.Should().Be(record);
        saved.What.Values.Should().Equal(new RecordingValue(element) { Text = "Al #lago" });
        saved.What.Note.Should().BeNull();

        var note = await NoteAsync(id);
        note.Should().BeEquivalentTo(new { Id = RecordIds.ForText(record, null, element), HabitNodeId = diary.Id, ElementId = element, BodyMd = "Al #lago", TargetDate = RecordingDb.Today, IsRecordedText = true });
        (await LeftAsync()).Should().Equal(1, 1, 1, 1, 1);
    }

    [Theory]
    [InlineData("pagina")]
    [InlineData("registrazione")]
    [InlineData("riga")]
    public async Task Deleting_it_takes_everything_away(string by)
    {
        var (_, note, record) = await PageAsync();

        await (by switch
        {
            "pagina" => _db.Diary.DeleteEntryAsync(note),
            "registrazione" => _db.Recordings.DeleteAsync(record),
            _ => _db.Completions.DeleteAsync(record),
        });

        (await LeftAsync()).Should().Equal(0, 0, 0, 0, 0);
    }

    [Fact]
    public async Task Deleting_one_page_leaves_the_others_and_the_free_notes()
    {
        var (diary, _, record) = await PageAsync();
        await _db.Diary.SaveEntryAsync(diary.Id, RecordingDb.Today, new DiaryEntryDraft("sera", [], [Photo("b.jpg")]));
        await _db.Notes.CreateAsync(new Note { HabitNodeId = diary.Id, BodyMd = "libera" });

        await _db.Recordings.DeleteAsync(record);

        (await LeftAsync()).Should().Equal(1, 2, 2, 0, 1);
    }

    [Fact]
    public async Task A_corrected_text_is_the_same_note_with_one_more_version()
    {
        var (diary, id, record) = await PageAsync("prima");
        var element = await TextOfAsync(diary);
        var saved = (await _db.Recordings.GetAsync(record))!.What;

        await _db.Recordings.CorrectAsync(record, saved with { Values = [new RecordingValue(element) { Text = "dopo" }] });
        await _db.Recordings.CorrectAsync(record, saved with { Values = [new RecordingValue(element) { Text = "dopo" }] });

        (await NoteAsync(id)).BodyMd.Should().Be("dopo");
        (await _db.Notes.ListVersionsAsync(id)).Select(v => v.BodyMd).Should().BeEquivalentTo("prima", "dopo");
        (await LeftAsync()).Should().Equal(1, 1, 2, 0, 1);
    }

    [Fact]
    public async Task A_text_taken_out_of_a_recording_goes_with_its_photos()
    {
        var (_, _, record) = await PageAsync();

        await _db.Recordings.CorrectAsync(record, (await _db.Recordings.GetAsync(record))!.What with { Values = [] });

        (await LeftAsync()).Should().Equal(1, 0, 0, 0, 0);
    }

    /// <summary>La nota di una registrazione si legge sulla sua riga: nella colonna delle note, nel pannello del giorno e sul calendario sarebbe un doppione.</summary>
    [Fact]
    public async Task The_note_of_a_recording_is_seen_once()
    {
        var run = await _db.AddAsync(HabitRecipe.Done("Corsa"));
        var draft = _db.Draft(run);
        draft.Notes = "gambe pesanti";
        var record = await _db.Completions.RecordAsync(draft);

        (await _db.Completions.ListByHabitAsync(run.Id)).Single().Notes.Should().Be("gambe pesanti");
        (await _db.Completions.GetAsync(record))!.Notes.Should().Be("gambe pesanti");
        (await _db.Recordings.GetAsync(record))!.What.Note.Should().Be("gambe pesanti");
        await SeenAsNotesAsync(run);
    }

    /// <summary>Anche il testo di un campo si legge fra i valori della sua registrazione.</summary>
    [Fact]
    public async Task The_text_of_a_field_is_seen_once()
    {
        var what = Field.Text("Cosa");
        var meal = await _db.AddAsync(HabitRecipe.Measures("Pasto", Field.Number("Porzioni"), what));
        await _db.Completions.RecordAsync(_db.Draft(meal), [RecordingDb.Number(meal.Fields[0], 2), new() { MetricDefinitionId = what.Id, ValueText = "pasta" }]);

        (await _db.Completions.ListByHabitAsync(meal.Id)).Single().Values.Select(v => (v.MetricDefinitionId, v.ValueInteger, v.ValueText)).Should().Equal((meal.Fields[0], 2, null), (what.Id, null, "pasta"));
        await SeenAsNotesAsync(meal);
        (await _db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Porzioni=2, Cosa=pasta");
    }

    /// <summary>Un diario diventato un contatore tiene le sue pagine, e si rileggono fra le note come prima.</summary>
    [Fact]
    public async Task Free_notes_and_the_pages_of_a_former_diary_are_seen_as_notes()
    {
        var (diary, page, _) = await PageAsync();
        var free = await _db.Notes.CreateAsync(new Note { HabitNodeId = diary.Id, BodyMd = "libera", TargetDate = RecordingDb.Today });
        await _db.TurnAsync(diary, intoDiary: false);

        await SeenAsNotesAsync(diary, page, free);
        (await TextOfAsync(diary)).Should().NotBeEmpty("un testo con delle pagine non si cancella davvero");
        (await _db.Completions.ListByHabitAsync(diary.Id)).Single().Values.Should().BeEmpty();
    }

    /// <summary>Un diario mostra le pagine, non le righe coi valori: il testo di un campo di prima si legge lì, e una volta sola.</summary>
    [Fact]
    public async Task The_texts_of_a_habit_that_became_a_diary_are_its_pages()
    {
        var how = Field.Text("Com'è andata");
        var walk = await _db.AddAsync(HabitRecipe.Measures("Passeggiata", how));
        var record = await _db.Recordings.RecordAsync(new Recording(walk.Id, RecordingDb.Ten, false, null, [new RecordingValue(how.Id) { Text = "bene" }], []));
        await _db.TurnAsync(walk, intoDiary: true);

        (await _db.Diary.GetEntryByCompletionAsync(record))!.BodyMd.Should().Be("bene");
        await SeenAsNotesAsync(walk, RecordIds.ForText(record, null, how.Id));
        (await _db.Completions.ListByHabitAsync(walk.Id)).Single().Values.Should().BeEmpty();
    }

    private async Task SeenAsNotesAsync(SeededHabit habit, params Guid[] notes)
    {
        (await _db.Notes.ListByHabitAsync(habit.Id)).Select(n => n.Id).Should().BeEquivalentTo(notes);
        (await _db.Notes.ListByHabitAndDateAsync(habit.Id, RecordingDb.Today)).Select(n => n.Id).Should().BeEquivalentTo(notes);
        (await _db.Notes.ListNoteDaysInMonthAsync(habit.Id, 2026, 8)).Should().HaveCount(notes.Length > 0 ? 1 : 0);
        (await _db.Notes.ListNoteCountsInMonthAsync(habit.Id, 2026, 8)).Sum(d => d.Count).Should().Be(notes.Length);
    }

    /// <summary>La scheda del diario era aperta mentre l'abitudine cambiava: la pagina che si stava scrivendo si tiene.</summary>
    [Fact]
    public async Task A_page_saved_after_the_habit_stopped_being_a_diary_is_not_lost()
    {
        var diary = await _db.AddAsync(HabitRecipe.Written());
        await _db.TurnAsync(diary, intoDiary: false);

        var page = await _db.Diary.SaveEntryAsync(diary.Id, RecordingDb.Today, new DiaryEntryDraft("ultima", [], []));

        await SeenAsNotesAsync(diary, page);
        (await _db.HomeAsync(diary)).Should().NotBeNull();
        (await _db.ReadAsync(db => db.Elements.CountAsync(e => e.HabitNodeId == diary.Id && e.RemovedAt == null))).Should().Be(1, "la pagina dell'abitudine non cambia");
    }

    [Fact]
    public async Task A_note_is_changed_and_taken_away_from_its_row()
    {
        var run = await _db.AddAsync(HabitRecipe.Done("Corsa"));
        var record = await _db.Completions.RecordAsync(_db.Draft(run));

        await _db.Completions.UpdateAsync(record, c => c.Notes = "prima");
        await _db.Completions.UpdateAsync(record, c => c.Notes = "dopo");
        var note = await NoteAsync(RecordIds.ForNote(record));
        (note.BodyMd, note.ElementId, note.CompletionId, note.IsRecordedText).Should().Be(("dopo", null, record, false));
        (await LeftAsync()).Should().Equal(1, 1, 2, 0, 0);

        await _db.Completions.UpdateAsync(record, c => c.Notes = " ");
        (await LeftAsync()).Should().Equal(1, 0, 0, 0, 0);
    }

    /// <summary>Se un giorno la nota resta sola, deve ritrovarsi nel giorno della registrazione, non in quello in cui è stata scritta.</summary>
    [Fact]
    public async Task Texts_are_of_the_day_of_their_recording()
    {
        var run = await _db.AddAsync(HabitRecipe.Done("Corsa"));
        var yesterday = RecordingDb.Ten.AddDays(-1);
        var record = await _db.Recordings.RecordAsync(new Recording(run.Id, yesterday, true, null, [], []) { Note = "ieri" });
        (await NoteAsync(RecordIds.ForNote(record))).TargetDate.Should().Be(new DateOnly(2026, 8, 17));

        await _db.Recordings.CorrectAsync(record, new Recording(run.Id, yesterday.AddDays(-2), true, null, [], []) { Note = "ieri" });

        (await NoteAsync(RecordIds.ForNote(record))).TargetDate.Should().Be(new DateOnly(2026, 8, 15));
    }

    [Fact]
    public async Task Every_round_has_its_own_text()
    {
        var how = Field.Text("Com'è andata");
        var bench = await _db.AddAsync(HabitRecipe.Tally("Panca").WithBlock("Serie", how));
        RecordingRound Round(string text) => new(null, bench.Blocks[0], [new RecordingValue(how.Id) { Text = text }]);

        var record = await _db.Recordings.RecordAsync(new Recording(bench.Id, RecordingDb.Ten, false, null, [], [Round("bene"), Round("male")]));
        (await _db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Serie 0: Com'è andata=bene | Serie 1: Com'è andata=male");

        var saved = (await _db.Recordings.GetAsync(record))!.What;
        await _db.Recordings.CorrectAsync(record, saved with { Rounds = [saved.Rounds[1]] });
        (await _db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Serie 0: Com'è andata=male");
    }

    [Fact]
    public async Task A_text_that_was_written_keeps_its_element()
    {
        var what = Field.Text("Cosa");
        var meal = await _db.AddAsync(HabitRecipe.Measures("Pasto", Field.Number("Porzioni"), what));
        await _db.Completions.RecordAsync(_db.Draft(meal), [new() { MetricDefinitionId = what.Id, ValueText = "pasta" }]);

        (await _db.Content.GetUsageAsync(what.Id)).Values.Should().Be(1);
        await _db.Content.RemoveElementAsync(what.Id);

        (await _db.ReadAsync(db => db.Elements.SingleAsync(e => e.Id == what.Id))).RemovedAt.Should().NotBeNull();
        (await _db.Completions.ListByHabitAsync(meal.Id)).Single().Values.Single().ValueText.Should().Be("pasta", "la cronologia la mostra ancora");
    }

    [Fact]
    public async Task The_diary_does_not_delete_a_recording_that_is_not_a_page()
    {
        var walk = await _db.AddAsync(HabitRecipe.Done("Passeggiata"));
        var record = await _db.Recordings.RecordAsync(new Recording(walk.Id, RecordingDb.Ten, false, null, [], []) { Note = "al lago" });

        await _db.Diary.DeleteEntryAsync(record);
        await _db.Diary.DeleteEntryAsync(RecordIds.ForNote(record));

        (await LeftAsync()).Should().Equal(1, 1, 1, 0, 0);
    }

    /// <summary>Chi cancella una riga senza passare dai servizi (l'unione) non deve portarsi via ciò che uno ha scritto.</summary>
    [Theory]
    [InlineData("completions")]
    [InlineData("completion_rounds")]
    [InlineData("elements")]
    public async Task The_database_lets_go_of_a_text_and_never_deletes_it(string table)
    {
        var how = Field.Text("Com'è andata");
        var bench = await _db.AddAsync(HabitRecipe.Tally("Panca").WithBlock("Serie", how));
        var record = await _db.Recordings.RecordAsync(new Recording(bench.Id, RecordingDb.Ten, false, null, [],
            [new RecordingRound(null, bench.Blocks[0], [new RecordingValue(how.Id) { Text = "scritto" }])]));
        var note = await _db.ReadAsync(db => db.Notes.Where(n => n.CompletionId == record).Select(n => n.Id).SingleAsync());

        await _db.ReadAsync(async db =>
        {
            await db.Database.ExecuteSqlRawAsync(table switch
            {
                "completions" => "DELETE FROM completions",
                "completion_rounds" => "DELETE FROM completion_rounds",
                _ => "DELETE FROM elements WHERE id = (SELECT element_id FROM notes)",
            });
            return 0;
        });

        var left = await NoteAsync(note);
        left.BodyMd.Should().Be("scritto");
        (left.CompletionId is null, left.CompletionRoundId is null, left.ElementId is null).Should()
            .Be((table == "completions", table != "elements", table == "elements"));
    }
}

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Recordum.Data.Tests.Fixtures.Sync;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Recordings;

/// <summary>I testi registrati su due dispositivi: uno cancella la registrazione mentre l'altro ci scrive.</summary>
public sealed class SharedTextsTests : IAsyncLifetime
{
    /// <summary>Scritta il 2 gennaio per il giorno prima.</summary>
    private const long Written = 90_000_000;

    private static readonly DateTimeOffset At = DateTimeOffset.FromUnixTimeMilliseconds(43_200_000);
    private static readonly DateOnly Day = new(1970, 1, 1);

    private readonly SyncDevice _a = new("a"), _b = new("b");
    private SeededHabit _run = null!, _diary = null!;
    private Guid _bare, _noted, _page;

    public async Task InitializeAsync()
    {
        await _a.EditAsync(Written, db =>
        {
            _run = HabitRecipe.Done("Corsa").AddTo(db);
            _diary = HabitRecipe.Written().AddTo(db);
        });
        _bare = await Recordings(_a).RecordAsync(new Recording(_run.Id, At, true, null, [], []));
        _noted = await Recordings(_a).RecordAsync(new Recording(_run.Id, At, true, null, [], []) { Note = "prima" });
        var page = await Diary(_a).SaveEntryAsync(_diary.Id, Day, new DiaryEntryDraft("prima", [], []));
        _page = await _a.QueryAsync(db => db.Notes.Where(n => n.Id == page).Select(n => n.CompletionId!.Value).SingleAsync());
        await ExchangeAsync();
    }

    public async Task DisposeAsync()
    {
        await _a.DisposeAsync();
        await _b.DisposeAsync();
    }

    private static RecordingService Recordings(SyncDevice d) => new(d.Fixture.Factory, new RecordingEventBus(), d.Fixture.ResetTimes);

    private static DiaryService Diary(SyncDevice d) => new(d.Fixture.Factory, d.Clock, NullLogger<DiaryService>.Instance, new RecordingEventBus(), d.Fixture.ResetTimes);

    /// <summary>Ognuno legge il file che l'altro ha scritto prima di unire, due volte: alla fine devono dire lo stesso.</summary>
    private async Task ExchangeAsync()
    {
        for (var i = 0; i < 2; i++)
        {
            var (fromA, fromB) = (await _a.WriteFileAsync(), await _b.WriteFileAsync());
            await _a.MergeAsync(fromB);
            await _b.MergeAsync(fromA);
        }
        (await _a.CanonicalDumpAsync()).Should().Be(await _b.CanonicalDumpAsync());
    }

    /// <summary>Scrive sulla registrazione come fa l'app: la pagina di un diario, o la nota di una registrazione.</summary>
    private async Task WriteAsync(SyncDevice d, long afterMs, Guid record, string text)
    {
        d.Clock.Set(DateTimeOffset.FromUnixTimeMilliseconds(Written + afterMs));
        if (record == _page) await Diary(d).EditEntryAsync(await d.QueryAsync(db => db.Notes.Where(n => n.CompletionId == record).Select(n => n.Id).SingleAsync()), new DiaryEntryEdit(text, null, [], []));
        else await Recordings(d).CorrectAsync(record, (await Recordings(d).GetAsync(record))!.What with { Note = text });
    }

    private static async Task DeleteAsync(SyncDevice d, long afterMs, Guid record)
    {
        d.Clock.Set(DateTimeOffset.FromUnixTimeMilliseconds(Written + afterMs));
        await Recordings(d).DeleteAsync(record);
    }

    private Guid Record(string which) => which switch { "pagina" => _page, "nota" => _noted, _ => _bare };

    private static Task<List<Note>> NotesAsync(SyncDevice d, string containing) =>
        d.QueryAsync(db => db.Notes.AsNoTracking().Where(n => n.BodyMd.Contains(containing)).ToListAsync());

    [Theory]
    [InlineData("pagina")]
    [InlineData("nota")]
    [InlineData("nota nuova")]
    public async Task A_text_written_there_before_the_recording_was_deleted_here_stays_as_a_free_note(string which)
    {
        var record = Record(which);
        await WriteAsync(_b, 5_000, record, "scritto là");
        await DeleteAsync(_a, 9_000, record);

        await ExchangeAsync();

        foreach (var d in new[] { _a, _b })
        {
            (await d.QueryAsync(db => db.Completions.AnyAsync(c => c.Id == record))).Should().BeFalse(d.Name);
            (await NotesAsync(d, "scritto là")).Should().ContainSingle(d.Name).Which.Should().BeEquivalentTo(
                new { CompletionId = (Guid?)null, ElementId = (Guid?)null, IsRecordedText = false, TargetDate = Day }, d.Name);
        }
    }

    [Theory]
    [InlineData("pagina")]
    [InlineData("nota")]
    public async Task A_text_nobody_changed_goes_with_its_recording(string which)
    {
        var record = Record(which);
        await DeleteAsync(_a, 9_000, record);

        await ExchangeAsync();

        (await _b.QueryAsync(db => db.Notes.CountAsync())).Should().Be(1, "l'altro testo resta");
        (await _b.QueryAsync(db => db.Completions.CountAsync())).Should().Be(2);
    }

    /// <summary>Chi riscrive dopo la cancellazione vince, e con lui torna la registrazione: un testo è parte di lei.</summary>
    [Theory]
    [InlineData("pagina")]
    [InlineData("nota")]
    public async Task A_text_written_there_after_the_recording_was_deleted_here_brings_it_back(string which)
    {
        var record = Record(which);
        await DeleteAsync(_a, 5_000, record);
        await WriteAsync(_b, 9_000, record, "scritto là");

        await ExchangeAsync();

        foreach (var d in new[] { _a, _b })
        {
            (await d.QueryAsync(db => db.Completions.AnyAsync(c => c.Id == record))).Should().BeTrue(d.Name);
            (await NotesAsync(d, "scritto là")).Should().ContainSingle(d.Name).Which.CompletionId.Should().Be(record);
        }
    }

    /// <summary>Una pagina si cambia anche dalle note: riprendendo una sua versione.</summary>
    [Fact]
    public async Task A_page_rewritten_there_from_the_notes_brings_its_recording_back_too()
    {
        await DeleteAsync(_a, 5_000, _page);
        _b.Clock.Set(DateTimeOffset.FromUnixTimeMilliseconds(Written + 9_000));
        await new NoteService(_b.Fixture.Factory, NullLogger<NoteService>.Instance, new RecordingEventBus(), _b.Fixture.ResetTimes)
            .UpdateAsync(await _b.QueryAsync(db => db.Notes.Where(n => n.CompletionId == _page).Select(n => n.Id).SingleAsync()), n => n.BodyMd = "scritto là");

        await ExchangeAsync();

        foreach (var d in new[] { _a, _b }) (await NotesAsync(d, "scritto là")).Should().ContainSingle(d.Name).Which.CompletionId.Should().Be(_page);
    }

    /// <summary>La nota di una registrazione è una: scritta in due posti insieme, l'altra va nel blocco da sistemare.</summary>
    [Fact]
    public async Task The_note_of_a_recording_written_on_both_is_one_note()
    {
        await WriteAsync(_a, 5_000, _bare, "di a");
        await WriteAsync(_b, 9_000, _bare, "di b");

        await ExchangeAsync();

        var note = (await NotesAsync(_a, "di a")).Should().ContainSingle().Subject;
        note.BodyMd.Should().StartWith("di b").And.Contain("di a");
        note.CompletionId.Should().Be(_bare);
    }
}

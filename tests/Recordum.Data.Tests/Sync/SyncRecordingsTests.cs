using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.Data.Models;
using Recordum.Data.Sync;
using Recordum.Data.Tests.Fixtures.Sync;
using Recordum.TestKit;
using static Recordum.Data.Tests.Fixtures.Sync.SyncDeviceSteps;

namespace Recordum.Data.Tests.Sync;

/// <summary>Una registrazione è una cosa sola anche fra due dispositivi: i suoi giri, i suoi valori e i suoi testi si sommano, si correggono e se ne vanno con lei.</summary>
public sealed class SyncRecordingsTests : IAsyncLifetime
{
    private static readonly Field Kilos = Field.Number("Peso");
    private static readonly Field Reps = Field.Number("Ripetizioni");
    private static readonly Field Mood = Field.Number("Energia");
    private static readonly Field Story = Field.Text("Com'è andata");

    private readonly SyncDevice _pc = new("pc");
    private readonly SyncDevice _phone = new("telefono");
    private SeededHabit _bench = null!;
    private Guid _record;

    private SyncDevice[] Both => [_pc, _phone];

    private Guid Set => _bench.Blocks[0];

    /// <summary>La panca, con una registrazione di due serie, l'energia, il racconto e una nota, uguale sui due.</summary>
    public async Task InitializeAsync()
    {
        await _pc.EditAsync(100, db => { _bench = HabitRecipe.Measures("Panca", Mood, Story).WithBlock("Serie", Kilos, Reps).AddTo(db); });
        _record = await _pc.At(110).Recordings().RecordAsync(new Recording(_bench.Id, Noon, false, null,
            [new(Mood.Id, 7), new(Story.Id) { Text = "bene" }], [Round(60, 10), Round(70, 8)]) { Note = "palestra vuota" });
        await _pc.SendAsync(_phone);
        await _phone.SendAsync(_pc);
    }

    public async Task DisposeAsync()
    {
        foreach (var d in Both) await d.DisposeAsync();
    }

    private RecordingRound Round(decimal kilos, decimal reps) => new(null, Set, [new(Kilos.Id, kilos), new(Reps.Id, reps)]);

    private static RecordingRound WithKilos(RecordingRound round, decimal kilos) => round with { Values = [.. round.Values.Select(v => v.ElementId == Kilos.Id ? v with { Number = kilos } : v)] };

    /// <summary>Le serie come si leggono: «60x10, 70x8».</summary>
    private static string Sets(Recording what) => string.Join(", ", what.Rounds.Select(r => string.Join("x", r.Values.OrderBy(v => v.ElementId == Reps.Id).Select(v => $"{v.Number:0.##}"))));

    private async Task<Recording?> ReadAsync(SyncDevice d) => (await d.Recordings().GetAsync(_record))?.What;

    private static Task<List<string>> FreeNotesAsync(SyncDevice d) => d.QueryAsync(db => db.Notes.Where(n => n.CompletionId == null).Select(n => n.BodyMd).ToListAsync());

    /// <summary>Tutto quello che c'era all'inizio, com'era.</summary>
    private async Task AssertWholeAsync(string sets = "60x10, 70x8", string note = "palestra vuota", string story = "bene")
    {
        foreach (var d in Both)
        {
            var what = (await ReadAsync(d))!;
            (Sets(what), what.Note, what.Values.Single(v => v.ElementId == Mood.Id).Number, what.Values.Single(v => v.ElementId == Story.Id).Text).Should().Be((sets, note, 7m, story), d.Name);
            (await FreeNotesAsync(d)).Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Sets_added_on_two_devices_are_all_there_in_the_same_order()
    {
        await _pc.At(200).CorrectAsync(_record, r => r with { Rounds = [.. r.Rounds, Round(80, 5)] });
        await _phone.At(210).CorrectAsync(_record, r => r with { Rounds = [.. r.Rounds, Round(85, 3)] });

        await SettleAsync(Both);

        var (here, there) = (Sets((await ReadAsync(_pc))!), Sets((await ReadAsync(_phone))!));
        here.Should().StartWith("60x10, 70x8, ").And.Contain("80x5").And.Contain("85x3").And.HaveLength("60x10, 70x8, 80x5, 85x3".Length);
        there.Should().Be(here);
    }

    [Fact]
    public async Task The_same_value_corrected_twice_is_one_row_with_the_last_one()
    {
        await _pc.At(200).CorrectAsync(_record, r => r with { Values = [new(Mood.Id, 5), r.Values.Single(v => v.Text is not null)] });
        await _phone.At(210).CorrectAsync(_record, r => r with { Values = [new(Mood.Id, 9), r.Values.Single(v => v.Text is not null)] });

        await SettleAsync(Both);

        foreach (var d in Both) (await d.QueryAsync(db => db.CompletionValues.Where(v => v.ElementId == Mood.Id).Select(v => v.ValueDecimal).ToListAsync())).Should().Equal(9m);
    }

    /// <summary>Un campo lasciato vuoto, riempito poi da tutti e due: lo stesso posto, quindi la stessa riga.</summary>
    [Fact]
    public async Task An_empty_place_filled_twice_is_one_row()
    {
        await _pc.At(200).CorrectAsync(_record, r => r with { Values = [] });
        await _pc.SendAsync(_phone);
        await _pc.At(300).CorrectAsync(_record, r => r with { Values = [new(Mood.Id, 4)] });
        await _phone.At(310).CorrectAsync(_record, r => r with { Values = [new(Mood.Id, 6)] });

        await SettleAsync(Both);

        foreach (var d in Both) (await ReadAsync(d))!.Values.Should().ContainSingle().Which.Number.Should().Be(6, d.Name);
    }

    [Fact]
    public async Task A_value_taken_out_and_put_back_is_there()
    {
        await _pc.At(200).CorrectAsync(_record, r => r with { Values = [.. r.Values.Where(v => v.ElementId != Mood.Id)] });
        await _pc.SendAsync(_phone);
        await _pc.At(300).CorrectAsync(_record, r => r with { Values = [.. r.Values, new(Mood.Id, 7)] });

        await SettleAsync(Both);

        await AssertWholeAsync();
    }

    /// <summary>Tolto di proposito, resta tolto: anche se l'altro, dopo, corregge altro nella stessa registrazione.</summary>
    [Fact]
    public async Task A_value_taken_out_on_purpose_does_not_come_back()
    {
        await _pc.At(200).CorrectAsync(_record, r => r with { Values = [.. r.Values.Where(v => v.ElementId != Mood.Id)] });
        await _phone.At(300).CorrectAsync(_record, r => r with { Note = "palestra piena" });

        await SettleAsync(Both);

        foreach (var d in Both)
        {
            var what = (await ReadAsync(d))!;
            (what.Values.Any(v => v.ElementId == Mood.Id), what.Note).Should().Be((false, "palestra piena"), d.Name);
        }
    }

    // ---- cancellata qui, corretta là ----

    [Theory]
    [InlineData("nota")]
    [InlineData("valore")]
    [InlineData("racconto")]
    public async Task Deleted_here_and_corrected_there_afterwards_it_comes_back_whole(string what)
    {
        await _pc.At(200).Recordings().DeleteAsync(_record);
        await _phone.At(300).CorrectAsync(_record, r => what switch
        {
            "nota" => r with { Note = "ripensandoci" },
            "valore" => r with { Rounds = [WithKilos(r.Rounds[0], 65), r.Rounds[1]] },
            _ => r with { Values = [r.Values.Single(v => v.Text is null), new(Story.Id) { Text = "benissimo" }] },
        });

        await SettleAsync(Both);

        await AssertWholeAsync(what == "valore" ? "65x10, 70x8" : "60x10, 70x8", what == "nota" ? "ripensandoci" : "palestra vuota", what == "racconto" ? "benissimo" : "bene");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Deleted_here_after_a_change_it_goes_and_the_text_nobody_had_seen_stays_as_a_note(bool story)
    {
        await _phone.At(200).CorrectAsync(_record, r => story
            ? r with { Values = [r.Values.Single(v => v.Text is null), new(Story.Id) { Text = "bene, ma stanca" }] }
            : r with { Note = "palestra vuota, finalmente" });
        await _pc.At(300).Recordings().DeleteAsync(_record);

        await SettleAsync(Both);

        foreach (var d in Both)
        {
            (await ReadAsync(d)).Should().BeNull(d.Name);
            (await FreeNotesAsync(d)).Should().ContainSingle(d.Name).Which.Should().Contain(story ? "bene, ma stanca" : "palestra vuota, finalmente");
            (await d.QueryAsync(db => db.CompletionValues.CountAsync())).Should().Be(0);
            (await d.QueryAsync(db => db.CompletionRounds.CountAsync())).Should().Be(0);
        }
    }

    /// <summary>Il testo che qui nessuno aveva visto si salva appena arriva, senza aspettare che l'altro sappia della cancellazione.</summary>
    [Fact]
    public async Task A_text_nobody_had_seen_is_saved_as_soon_as_it_arrives()
    {
        await _phone.At(200).CorrectAsync(_record, r => r with { Note = "palestra vuota, finalmente" });
        await _pc.At(300).Recordings().DeleteAsync(_record);

        (await _pc.MergeAsync(await _phone.WriteFileAsync())).Rescued.Should().Be(1);

        (await FreeNotesAsync(_pc)).Should().ContainSingle().Which.Should().Contain("palestra vuota, finalmente");
    }

    /// <summary>L'altro non l'ha ancora saputo: il suo file non rimette dei pezzi per poi toglierli, e non c'è niente da raccontare a chi unisce.</summary>
    [Fact]
    public async Task The_file_of_who_does_not_know_yet_changes_nothing_here()
    {
        await _phone.At(200).CorrectAsync(_record, r => r with { Rounds = [WithKilos(r.Rounds[0], 65), r.Rounds[1]] });
        await _pc.At(300).Recordings().DeleteAsync(_record);

        (await _pc.MergeAsync(await _phone.WriteFileAsync())).Should().Be(new SyncMergeReport(0, 0, 0, 0, 0));
    }

    [Fact]
    public async Task Deleted_here_and_untouched_there_nothing_is_left()
    {
        await _pc.At(200).Recordings().DeleteAsync(_record);

        await SettleAsync(Both);

        foreach (var d in Both) (await d.QueryAsync(async db => await db.Completions.CountAsync() + await db.Notes.CountAsync() + await db.CompletionValues.CountAsync())).Should().Be(0, d.Name);
        string[] pieces = ["completion", "completion_round", "completion_value", "note"];
        (await _phone.QueryAsync(db => db.Set<SyncBase>().CountAsync(b => pieces.Contains(b.Entity))))
            .Should().Be(0, "di ciò che l'altro ha cancellato non si tiene memoria");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_set_taken_out_here_and_corrected_there_follows_the_last_one(bool correctedLast)
    {
        await _pc.At(200).CorrectAsync(_record, r => r with { Rounds = [r.Rounds[0]] });
        await _phone.At(correctedLast ? 300 : 150).CorrectAsync(_record, r => r with { Rounds = [r.Rounds[0], WithKilos(r.Rounds[1], 75)] });

        await SettleAsync(Both);

        foreach (var d in Both) Sets((await ReadAsync(d))!).Should().Be(correctedLast ? "60x10, 75x8" : "60x10", d.Name);
    }

    /// <summary>Correggere una serie non riporta indietro l'altra, tolta prima.</summary>
    [Fact]
    public async Task A_set_taken_out_here_stays_out_when_another_one_is_corrected_there()
    {
        await _pc.At(200).CorrectAsync(_record, r => r with { Rounds = [r.Rounds[0]] });
        await _phone.At(300).CorrectAsync(_record, r => r with { Rounds = [WithKilos(r.Rounds[0], 65), r.Rounds[1]] });

        await SettleAsync(Both);

        foreach (var d in Both) Sets((await ReadAsync(d))!).Should().Be("65x10", d.Name);
    }

    /// <summary>Una serie in più, segnata senza numeri, è una correzione come le altre.</summary>
    [Fact]
    public async Task Deleted_here_and_given_an_empty_set_there_afterwards_it_comes_back()
    {
        await _pc.At(200).Recordings().DeleteAsync(_record);
        await _phone.At(300).CorrectAsync(_record, r => r with { Rounds = [.. r.Rounds, new(null, Set, [])] });

        await SettleAsync(Both);

        foreach (var d in Both) (await ReadAsync(d))!.Rounds.Should().HaveCount(3, d.Name);
    }

    /// <summary>Il testo di una serie si corregge anche dal diario e dalle note, senza passare dalla registrazione.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_set_taken_out_here_whose_text_was_corrected_there_afterwards_comes_back(bool fromTheDiary)
    {
        var (feeling, weight) = (Field.Text("Sensazione"), Field.Number("Peso"));
        SeededHabit squat = null!;
        await _pc.EditAsync(120, db => { squat = HabitRecipe.Done("Squat").WithBlock("Serie di squat", weight, feeling).AddTo(db); });
        RecordingRound Squat(decimal kilos, string how) => new(null, squat.Blocks[0], [new(weight.Id, kilos), new(feeling.Id) { Text = how }]);
        var id = await _pc.At(130).Recordings().RecordAsync(new Recording(squat.Id, Noon, false, null, [], [Squat(60, "facile"), Squat(70, "dura")]));
        await _pc.SendAsync(_phone);
        await _pc.At(200).CorrectAsync(id, r => r with { Rounds = [r.Rounds[0]] });

        var note = await _phone.QueryAsync(db => db.Notes.SingleAsync(n => n.BodyMd == "dura"));
        _phone.At(300);
        if (fromTheDiary) await _phone.Diary().EditEntryAsync(note.Id, new DiaryEntryEdit("durissima", null, [], []));
        else await _phone.Notes().UpdateAsync(note.Id, n => n.BodyMd = "durissima");
        await SettleAsync(Both);

        foreach (var d in Both)
        {
            (await d.Recordings().GetAsync(id))!.What.Rounds.Select(r => (r.Values.Single(v => v.ElementId == weight.Id).Number, r.Values.Single(v => v.ElementId == feeling.Id).Text))
                .Should().Equal([(60m, "facile"), (70m, "durissima")], d.Name);
            (await FreeNotesAsync(d)).Should().BeEmpty();
        }
    }

    // ---- l'abitudine intera ----

    /// <summary>Svuotata dal cestino sul PC, ripresa sul telefono dopo: torna con tutta la sua storia, non vuota.</summary>
    [Fact]
    public async Task Purged_here_and_taken_back_there_it_returns_with_its_history()
    {
        await _pc.EditAsync(200, async db => (await db.HabitNodes.SingleAsync(n => n.Id == _bench.Id)).DeletedAt = DateTime.UnixEpoch);
        await _pc.SendAsync(_phone);
        await _pc.At(300).Trash().PurgeSubtreeAsync(_bench.Id);
        await _phone.EditAsync(400, async db => (await db.HabitNodes.IgnoreQueryFilters().SingleAsync(n => n.Id == _bench.Id)).DeletedAt = null);

        await SettleAsync(Both);

        await AssertWholeAsync();
        foreach (var d in Both) (await d.Content().GetAsync(_bench.Id)).InOrder().Select(e => e.Name).Should().Equal("Energia", "Com'è andata", "Peso", "Ripetizioni");
    }

    [Fact]
    public async Task Purged_here_everything_goes_there_too()
    {
        await _pc.At(200).Trash().PurgeSubtreeAsync(_bench.Id);
        await _phone.At(300).CorrectAsync(_record, r => r with { Note = "ancora una" });

        (await _pc.MergeAsync(await _phone.WriteFileAsync())).Should().Be(new SyncMergeReport(0, 0, 0, 0, 0), "non c'è più un'abitudine dove mettere il testo");
        (await _phone.MergeAsync(await _pc.WriteFileAsync())).Rescued.Should().Be(0, "un testo salvato e subito tolto non si annuncia");
        await SettleAsync(Both);

        foreach (var d in Both)
        {
            (await d.QueryAsync(async db => await db.HabitNodes.IgnoreQueryFilters().CountAsync() + await db.Completions.CountAsync() + await db.Notes.CountAsync()
                + await db.Blocks.CountAsync() + await db.Elements.CountAsync() + await db.HabitBlocks.IgnoreQueryFilters().CountAsync())).Should().Be(0, d.Name);
        }
    }

    // ---- tre dispositivi ----

    [Fact]
    public async Task Three_devices_end_up_the_same_whatever_arrives_first()
    {
        string? first = null;
        foreach (var order in new[] { "uno due tre", "tre due uno", "due uno tre", "uno tre due" })
        {
            await using var pc = new SyncDevice("uno");
            await using var phone = new SyncDevice("due");
            await using var tablet = new SyncDevice("tre");
            await pc.MergeAsync(await _pc.WriteFileAsync());
            await pc.SendAsync(phone, tablet);

            await pc.At(1_000).CorrectAsync(_record, r => r with { Rounds = [.. r.Rounds, new RecordingRound(new Guid("77777777-0000-0000-0000-000000000001"), Set, [new(Kilos.Id, 80), new(Reps.Id, 5)])] });
            await phone.At(1_100).CorrectAsync(_record, r => r with { Values = [new(Mood.Id, 3), r.Values.Single(v => v.Text is not null)] });
            await tablet.At(1_200).CorrectAsync(_record, r => r with { Rounds = [WithKilos(r.Rounds[0], 62.5m), r.Rounds[1]] });

            SyncDevice[] all = [pc, phone, tablet];
            SyncDevice[] inOrder = [.. order.Split(' ').Select(name => all.Single(d => d.Name == name))];
            foreach (var d in inOrder) await d.SendAsync([.. inOrder.Where(o => o != d)]);
            await SettleAsync(inOrder);

            var what = (await phone.Recordings().GetAsync(_record))!.What;
            (Sets(what), what.Values.Single(v => v.ElementId == Mood.Id).Number).Should().Be(("62.5x10, 70x8, 80x5", 3m), order);
            (first ??= await pc.CanonicalDumpAsync()).Should().Be(await pc.CanonicalDumpAsync(), order);
        }
    }
}

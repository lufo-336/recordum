using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Errors;
using Recordum.Core.Recordings;
using Recordum.Plugins.Contracts.Events;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Recordings;

public sealed class RecordingServiceTests
{
    private static readonly Field Warmth = Field.Number("Fatica"), Kg = Field.Number("Carico", decimals: true), Reps = Field.Number("Ripetizioni"), Rest = Field.Duration("Riposo");

    private static HabitRecipe Training() => HabitRecipe.Measures("Panca", Warmth).WithBlock("Serie", Kg, Reps, Rest);

    private static RecordingValue Is(Field field, decimal number) => new(field.Id, number);

    private static Recording Of(SeededHabit habit, IReadOnlyList<RecordingValue> values, params RecordingRound[] rounds) => new(habit.Id, RecordingDb.Ten, false, null, values, rounds);

    [Fact]
    public async Task What_is_recorded_is_what_is_read_back()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(Training());
        var rest = new RecordingValue(Rest.Id, Seconds: 90, StartedAt: RecordingDb.Ten.ToUniversalTime(), EndedAt: RecordingDb.Ten.AddSeconds(95).ToUniversalTime(), PausedSeconds: 5);
        var what = new Recording(habit.Id, RecordingDb.Ten, true, " Mattina ", [Is(Warmth, 7)],
            [new RecordingRound(null, habit.Blocks[0], [Is(Kg, 62.5m), Is(Reps, 8), rest]), new RecordingRound(null, habit.Blocks[0], [])]);

        var id = await db.Recordings.RecordAsync(what);

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 dopo Mattina | Fatica=7 | Serie 0: Carico=62.5, Ripetizioni=8, Riposo=90s 10:00:00-10:01:35 pausa 5 | Serie 1:");
        var saved = (await db.Recordings.GetAsync(id))!;
        saved.Id.Should().Be(id);
        saved.What.Should().BeEquivalentTo(what with { Label = "Mattina" }, o => o.WithStrictOrdering().For(r => r.Rounds).Exclude(r => r.Id));
        db.Bus.Published.Should().ContainSingle().Which.Should().BeOfType<CompletionRecordedPayload>().Which.CompletionId.Should().Be(id);
    }

    /// <summary>La stessa casella è la stessa riga, qui e su un altro dispositivo.</summary>
    [Fact]
    public async Task Correcting_twice_keeps_the_same_rows()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(Training());
        var id = await db.Recordings.RecordAsync(Of(habit, [Is(Warmth, 7)], new RecordingRound(null, habit.Blocks[0], [Is(Kg, 60), Is(Reps, 8)])));
        var before = await Ids(db);

        for (var i = 1; i <= 2; i++)
        {
            db.Clock.Advance(TimeSpan.FromMinutes(1));
            var now = (await db.Recordings.GetAsync(id))!.What;
            await db.Recordings.CorrectAsync(id, now with { Values = [Is(Warmth, 7 + i)], Rounds = [now.Rounds[0] with { Values = [Is(Kg, 60 + i), Is(Reps, 8)] }] });
        }

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Fatica=9 | Serie 0: Carico=62, Ripetizioni=8");
        (await Ids(db)).Should().BeEquivalentTo(before);
        (await db.ReadAsync(x => x.Completions.SingleAsync())).UpdatedAtMs.Should().Be(db.Clock.UtcNowMs, "chi unisce deve vedere che la registrazione è cambiata");
    }

    [Fact]
    public async Task Correcting_takes_away_what_is_no_longer_there_and_reorders_the_rounds()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(Training());
        RecordingRound Round(decimal kg) => new(null, habit.Blocks[0], [Is(Kg, kg), Is(Reps, 8)]);
        var id = await db.Recordings.RecordAsync(Of(habit, [Is(Warmth, 7)], Round(40), Round(60), Round(50)));
        var rounds = (await db.Recordings.GetAsync(id))!.What.Rounds;

        await db.Recordings.CorrectAsync(id, Of(habit, [], rounds[2], rounds[0] with { Values = [Is(Kg, 40)] }));

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Serie 0: Carico=50, Ripetizioni=8 | Serie 1: Carico=40");
        (await db.Recordings.GetAsync(id))!.What.Rounds.Select(r => r.Id).Should().Equal(rounds[2].Id, rounds[0].Id);
        (await db.ReadAsync(x => x.CompletionValues.CountAsync())).Should().Be(3);
    }

    /// <summary>Un'abitudine fatta di un blocco solo, segnata a vuoto, è una volta di quel blocco (spec §12.1).</summary>
    [Fact]
    public async Task An_empty_recording_of_a_lone_block_is_one_round_of_it()
    {
        await using var db = new RecordingDb();
        var (alone, withField) = (await db.AddAsync(HabitRecipe.Sets("Piegamenti").WithBlock("Serie", Field.Number("Ripetizioni"))), await db.AddAsync(Training()));

        var id = await db.Recordings.RecordAsync(Of(alone, []));
        await db.Recordings.CorrectAsync(id, Of(alone, []));
        await db.Recordings.RecordAsync(Of(withField, []) with { At = RecordingDb.Ten.AddMinutes(1) });
        await db.Completions.RecordAsync(db.Draft(alone, RecordingDb.Ten.AddMinutes(2)));

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Serie 0:", "08-18 10:01:00.000", "08-18 10:02:00.000 | Serie 0:");
        (await db.TimesTodayAsync(alone)).Should().Be((2, 2));
    }

    [Fact]
    public async Task Rounds_without_values_count()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Sets("Piegamenti").WithBlock("Serie", Reps));

        await db.Recordings.RecordAsync(Of(habit, [], new(null, habit.Blocks[0], []), new(null, habit.Blocks[0], [Is(Reps, 8)]), new(null, habit.Blocks[0], [])));

        (await db.TimesTodayAsync(habit)).Should().Be((3, 3));
    }

    [Fact]
    public async Task What_does_not_belong_is_refused_and_nothing_is_written()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(Training());
        var other = Field.Number("Di un'altra");
        var stranger = await db.AddAsync(HabitRecipe.Measures("Altra", other).WithBlock("Suo", Field.Number("x")));
        var block = habit.Blocks[0];

        Recording[] wrong =
        [
            Of(habit, [Is(other, 1)]),                                                              // di un'altra abitudine
            Of(habit, [Is(Kg, 1)]),                                                                 // del blocco, ma sciolto
            Of(habit, [], new RecordingRound(null, block, [Is(Warmth, 1)])),                        // sciolto, ma nel blocco
            Of(habit, [], new RecordingRound(null, stranger.Blocks[0], [])),                        // il blocco di un'altra
            Of(habit, [new RecordingValue(Warmth.Id, Seconds: 60)]),                                // un tempo in una quantità
            Of(habit, [new RecordingValue(Warmth.Id)]),                                             // niente
            Of(habit, [], new RecordingRound(null, block, [Is(Rest, 60)])),                         // un numero in un tempo
            Of(habit, [], new RecordingRound(null, block, [new(Rest.Id, Seconds: -1)])),            // un tempo sotto zero
            Of(habit, [Is(Warmth, 1), Is(Warmth, 2)]),                                              // due volte
        ];

        foreach (var what in wrong)
            await db.Invoking(x => x.Recordings.RecordAsync(what).AsTask()).Should().ThrowAsync<ArgumentException>();
        await db.Invoking(x => x.Recordings.RecordAsync(Of(new SeededHabit(Guid.NewGuid(), [], []), [])).AsTask()).Should().ThrowAsync<HabitNodeNotFoundException>();
        (await db.SavedAsync()).Should().BeEmpty();
        db.Bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task The_days_asked_for_are_those_of_the_habit()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Done().With(n => n.ResetTime = new TimeOnly(4, 0)));
        foreach (var hours in (int[])[17, -7, 18, 0])   // le 3 e le 4 del 19, le 3 del 18, le 10 del 18
            await db.Recordings.RecordAsync(Of(habit, []) with { At = RecordingDb.Ten.AddHours(hours) });

        (await db.Recordings.ListAsync(habit.Id, RecordingDb.Today, RecordingDb.Today)).Select(r => r.What.At.ToOffset(TimeSpan.FromHours(2)).Hour).Should().Equal(10, 3);
        (await db.Recordings.ListAsync(habit.Id, RecordingDb.Today, RecordingDb.Today.AddDays(-1))).Should().BeEmpty();
    }

    [Fact]
    public async Task Deleting_takes_everything_and_says_so()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(Training());
        var id = await db.Recordings.RecordAsync(Of(habit, [Is(Warmth, 7)], new RecordingRound(null, habit.Blocks[0], [Is(Kg, 60)])));
        db.Bus.Published.Clear();

        await db.Recordings.DeleteAsync(id);
        await db.Recordings.DeleteAsync(id);

        (await db.ReadAsync(async x => await x.Completions.CountAsync() + await x.CompletionRounds.CountAsync() + await x.CompletionValues.CountAsync())).Should().Be(0);
        db.Bus.Published.Should().ContainSingle().Which.Should().BeOfType<CompletionDeletedPayload>();
        (await db.Recordings.GetAsync(id)).Should().BeNull();
    }

    private static async Task<List<Guid>> Ids(RecordingDb db) =>
        await db.ReadAsync(async x => (List<Guid>)[.. await x.CompletionValues.Select(v => v.Id).ToListAsync(), .. await x.CompletionRounds.Select(r => r.Id).ToListAsync()]);
}

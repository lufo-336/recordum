using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Enums;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Recordings;

/// <summary>Un valore sta in un posto solo: per ogni gesto che oggi si fa nell'app, la riga che resta nel database.</summary>
public sealed class OnePlaceTests
{
    [Fact]
    public async Task Done()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Done());

        await db.Completions.RecordAsync(db.Draft(habit));

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000");
    }

    /// <summary>I totali contano le registrazioni, il database scrive 1: i due numeri devono dire lo stesso.</summary>
    [Fact]
    public async Task Plus_one()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Tally());

        for (var i = 0; i < 3; i++)
        {
            await db.Completions.RecordAsync(db.Draft(habit));
            db.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Quantity=1", "08-18 10:01:00.000 | Quantity=1", "08-18 10:02:00.000 | Quantity=1");
        (await db.HomeAsync(habit)).TodayCounterTotal.Should().Be(3);
        (await db.TimesTodayAsync(habit)).Should().Be((3, 3));
        (await db.Completions.ListByHabitAsync(habit.Id)).SelectMany(c => c.Values).Should().BeEmpty("le schermate di oggi non hanno un campo da mostrare");
    }

    [Fact]
    public async Task A_value_with_its_note()
    {
        await using var db = new RecordingDb();
        var (weight, rest) = (Field.Number("Peso", decimals: true), Field.Duration("Riposo"));
        var habit = await db.AddAsync(HabitRecipe.Measures("Peso", weight, rest));
        var draft = db.Draft(habit);
        draft.Notes = "a digiuno";

        await db.Completions.RecordAsync(draft, [RecordingDb.Number(weight.Id, 71.5m), new Old.CompletionValue { MetricDefinitionId = rest.Id, ValueSeconds = 90 }]);

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 «a digiuno» | Peso=71.5, Riposo=90s");
    }

    [Fact]
    public async Task A_rating()
    {
        await using var db = new RecordingDb();
        var mood = Field.Rating("Umore", (await db.ReadAsync(x => x.ScaleTemplates.SingleAsync(t => t.Code == "mood-5"))).Id);
        var habit = await db.AddAsync(HabitRecipe.Rated("Umore", mood));

        await db.Completions.RecordAsync(db.Draft(habit), [RecordingDb.Number(mood.Id, 4)]);

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Umore=4");
    }

    [Fact]
    public async Task A_session_written_by_hand_has_no_start()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Sessions("Lettura"));
        var draft = db.Draft(habit);
        draft.DurationSeconds = 1800;

        var id = await db.Completions.RecordAsync(draft);

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Time=1800s");
        (await db.Completions.GetAsync(id)).Should().Match<Old.Completion>(c => c.DurationSeconds == 1800 && c.StartedAt == null && c.EndedAtMs == null && c.Values.Count == 0);
    }

    [Fact]
    public async Task A_timed_session_keeps_its_start_its_end_and_its_pause()
    {
        await using var db = new RecordingDb();
        var pages = Field.Number("Pagine");
        var habit = await db.AddAsync(HabitRecipe.Sessions("Lettura", pages));
        await db.Timers.StartAsync(habit.Id, TimerMode.Stopwatch);
        db.Clock.Advance(TimeSpan.FromMinutes(20));
        await db.Timers.PauseAsync(habit.Id);
        db.Clock.Advance(TimeSpan.FromMinutes(5));
        await db.Timers.ResumeAsync(habit.Id);
        db.Clock.Advance(TimeSpan.FromMinutes(10));

        var session = await db.Timers.StopAsync(habit.Id);

        (await db.SavedAsync()).Should().Equal("08-18 10:35:00.000 | Time=1800s 10:00:00-10:35:00 pausa 300");
        (await db.Completions.GetAsync(session.Id)).Should().Match<Old.Completion>(c =>
            c.DurationSeconds == 1800 && c.StartedAt == RecordingDb.Ten.UtcDateTime && c.EndedAt == RecordingDb.Ten.AddMinutes(35).UtcDateTime);
        (await db.HomeAsync(habit)).TodaySessionSeconds.Should().Be(1800);
    }

    /// <summary>Scritta a mano, non si sa come era divisa: va sul primo. Cronometrata, ogni intervallo ha il suo (<c>RunningTimerTests</c>).</summary>
    [Fact]
    public async Task A_session_of_intervals_written_by_hand_is_a_round_of_their_block()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Intervals("Corsa", "Lavoro", "Riposo"));
        var draft = db.Draft(habit);
        draft.DurationSeconds = 600;

        var id = await db.Completions.RecordAsync(draft);

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Giro 0: Lavoro=600s");
        (await db.Completions.GetAsync(id))!.DurationSeconds.Should().Be(600);
        (await db.TimesTodayAsync(habit)).Should().Be((1, 1));
    }

    [Fact]
    public async Task Another_day()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Tally());
        var draft = db.Draft(habit, RecordingDb.Ten.AddDays(-2));
        draft.IsRetroactive = true;

        await db.Completions.RecordAsync(draft);

        (await db.SavedAsync()).Should().Equal("08-16 10:00:00.000 dopo | Quantity=1");
    }

    [Fact]
    public async Task Nothing_written_in_the_fields()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Measures("Peso", Field.Number("Peso")));

        await db.Completions.RecordAsync(db.Draft(habit));

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000");
        (await db.TimesTodayAsync(habit)).Should().Be((1, 1));
    }

    [Fact]
    public async Task Corrected()
    {
        await using var db = new RecordingDb();
        var weight = Field.Number("Peso");
        var habit = await db.AddAsync(HabitRecipe.Measures("Peso", weight));
        var id = await db.Completions.RecordAsync(db.Draft(habit), [RecordingDb.Number(weight.Id, 71)]);

        await db.Completions.UpdateAsync(id, c => (c.Notes, c.CompletedAt, c.CompletedAtMs) = ("dopo pranzo", c.CompletedAt.AddHours(1), c.CompletedAtMs + 3_600_000));

        (await db.SavedAsync()).Should().Equal("08-18 11:00:00.000 «dopo pranzo» | Peso=71");
    }

    [Fact]
    public async Task Undone()
    {
        await using var db = new RecordingDb();
        var reps = Field.Number("Ripetizioni");
        var habit = await db.AddAsync(HabitRecipe.Sets("Piegamenti").WithBlock("Serie", reps));
        var id = (await db.Completions.RecordSetsAsync(db.Draft(habit), [new Old.CompletionSet(null, [RecordingDb.Number(reps.Id, 8)])])).Single();

        await db.Completions.DeleteAsync(id);

        (await db.SavedAsync()).Should().BeEmpty();
        (await db.ReadAsync(async x => await x.CompletionRounds.CountAsync() + await x.CompletionValues.CountAsync())).Should().Be(0);
    }
}

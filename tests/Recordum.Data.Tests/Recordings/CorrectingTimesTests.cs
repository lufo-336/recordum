using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Recordings;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Recordings;

/// <summary>Le schermate di oggi correggono un totale solo: dove vanno a finire i secondi.</summary>
public sealed class CorrectingTimesTests
{
    /// <summary>Due giri di lavoro e riposo, cronometrati uno dopo l'altro dalle 10: 300, 60, 240 e 60 secondi.</summary>
    private static async Task<Guid> RunAsync(RecordingDb db)
    {
        var habit = await db.AddAsync(HabitRecipe.Intervals("Corsa", "Lavoro", "Riposo"));
        var (work, rest) = await db.ReadAsync(async x =>
            ((await x.Elements.SingleAsync(e => e.Name == "Lavoro")).Id, (await x.Elements.SingleAsync(e => e.Name == "Riposo")).Id));
        var at = RecordingDb.Ten;
        RecordingValue Time(Guid element, int seconds)
        {
            var start = at;
            at = at.AddSeconds(seconds);
            return new RecordingValue(element, Seconds: seconds, StartedAt: start, EndedAt: at);
        }

        RecordingRound[] rounds = [new(null, habit.Blocks[0], [Time(work, 300), Time(rest, 60)]), new(null, habit.Blocks[0], [Time(work, 240), Time(rest, 60)])];
        return await db.Recordings.RecordAsync(new Recording(habit.Id, at, false, null, [], rounds));
    }

    [Theory]
    [InlineData(700, "10:11:40.000", "Lavoro=300s 10:00:00-10:05:00", "Riposo=60s 10:05:00-10:06:00", "Lavoro=240s 10:06:00-10:10:00", "Riposo=100s 10:10:00-10:11:40")]
    [InlineData(540, "10:09:00.000", "Lavoro=300s 10:00:00-10:05:00", "Riposo=60s 10:05:00-10:06:00", "Lavoro=180s 10:06:00-10:09:00", "Riposo=0s 10:10:00-10:10:00")]
    [InlineData(0, "10:00:00.000", "Lavoro=0s 10:00:00-10:00:00", "Riposo=0s 10:05:00-10:05:00", "Lavoro=0s 10:06:00-10:06:00", "Riposo=0s 10:10:00-10:10:00")]
    public async Task The_difference_goes_back_from_the_last_time(int total, string at, params string[] times)
    {
        await using var db = new RecordingDb();
        var id = await RunAsync(db);

        await db.Completions.CorrectSessionAsync(id, total, null);

        (await db.SavedAsync()).Should().Equal($"08-18 {at} | Giro 0: {times[0]} pausa 0, {times[1]} pausa 0 | Giro 1: {times[2]} pausa 0, {times[3]} pausa 0");
        (await db.Completions.GetAsync(id))!.DurationSeconds.Should().Be(total);
    }

    [Fact]
    public async Task Moving_the_start_moves_every_time()
    {
        await using var db = new RecordingDb();
        var id = await RunAsync(db);

        await db.Completions.CorrectSessionAsync(id, null, new TimeOnly(9, 0));

        (await db.SavedAsync()).Should().Equal("08-18 09:11:00.000 | Giro 0: Lavoro=300s 09:00:00-09:05:00 pausa 0, Riposo=60s 09:05:00-09:06:00 pausa 0" +
            " | Giro 1: Lavoro=240s 09:06:00-09:10:00 pausa 0, Riposo=60s 09:10:00-09:11:00 pausa 0");
    }

    /// <summary>Il modulo manda sempre la durata, anche quando si è cambiata solo l'ora: la pausa non c'entra e resta.</summary>
    [Fact]
    public async Task The_same_duration_leaves_the_pause_alone()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Sessions());
        await db.Timers.StartAsync(habit.Id, TimerMode.Stopwatch);
        db.Clock.Advance(TimeSpan.FromMinutes(20));
        await db.Timers.PauseAsync(habit.Id);
        db.Clock.Advance(TimeSpan.FromMinutes(10));
        await db.Timers.ResumeAsync(habit.Id);
        var id = (await db.Timers.StopAsync(habit.Id)).Id;

        await db.Completions.CorrectSessionAsync(id, 1200, new TimeOnly(9, 0));
        (await db.SavedAsync()).Should().Equal("08-18 09:30:00.000 | Time=1200s 09:00:00-09:30:00 pausa 600");

        await db.Completions.CorrectSessionAsync(id, 1500, null);
        (await db.SavedAsync()).Should().Equal("08-18 09:25:00.000 | Time=1500s 09:00:00-09:25:00 pausa 0");
    }

    [Fact]
    public async Task A_time_added_to_a_recording_without_one_stays_beside_its_values()
    {
        await using var db = new RecordingDb();
        var pages = Field.Number("Pagine");
        var habit = await db.AddAsync(HabitRecipe.Sessions("Lettura", pages));
        var id = await db.Completions.RecordAsync(db.Draft(habit), [RecordingDb.Number(pages.Id, 12)]);

        await db.Completions.CorrectSessionAsync(id, 600, null);

        (await db.SavedAsync()).Should().Equal("08-18 10:00:00.000 | Time=600s, Pagine=12");
    }

    /// <summary>Le sessioni si possono togliere da Configura mentre una è in corso: il tempo si tiene lo stesso, e la pagina non cambia.</summary>
    [Fact]
    public async Task A_duration_that_arrives_after_the_sessions_were_removed_is_kept()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Sessions("Lettura", Field.Number("Pagine")));
        await db.Timers.StartAsync(habit.Id, TimerMode.Stopwatch);
        db.Clock.Advance(TimeSpan.FromMinutes(20));
        await db.ReadAsync(x => x.Elements.Where(e => e.Kind == ElementKind.Time).ExecuteUpdateAsync(s => s.SetProperty(e => e.RemovedAt, RecordingDb.Ten.UtcDateTime)));

        var id = (await db.Timers.StopAsync(habit.Id)).Id;

        (await db.SavedAsync()).Should().Equal("08-18 10:20:00.000 | Time=1200s 10:00:00-10:20:00 pausa 0");
        (await db.Completions.GetAsync(id))!.DurationSeconds.Should().Be(1200);
        (await db.ReadAsync(x => x.Elements.CountAsync(e => e.Kind == ElementKind.Time))).Should().Be(1);
    }

    /// <summary>E se un posto per il tempo non c'è mai stato, se ne fa uno che è già tolto.</summary>
    [Fact]
    public async Task A_duration_on_a_habit_that_never_had_sessions_is_kept()
    {
        await using var db = new RecordingDb();
        var habit = await db.AddAsync(HabitRecipe.Done());
        var draft = db.Draft(habit);
        draft.DurationSeconds = 300;

        for (var i = 0; i < 2; i++)
        {
            (draft.Id, draft.CompletedAt, draft.CompletedAtMs) = (Guid.Empty, draft.CompletedAt.AddMinutes(1), draft.CompletedAtMs + 60_000);
            await db.Completions.RecordAsync(draft);
        }

        (await db.SavedAsync()).Should().Equal("08-18 10:01:00.000 | Time=300s", "08-18 10:02:00.000 | Time=300s");
        (await db.ReadAsync(x => x.Elements.SingleAsync(e => e.Kind == ElementKind.Time))).RemovedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task The_times_are_not_changed_from_the_other_side()
    {
        await using var db = new RecordingDb();
        var id = await RunAsync(db);

        await db.Invoking(x => x.Completions.UpdateAsync(id, c => c.DurationSeconds = 1).AsTask()).Should().ThrowAsync<NotSupportedException>();
    }
}

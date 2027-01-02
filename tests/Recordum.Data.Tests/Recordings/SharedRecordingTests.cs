using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Recordings;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Recordum.Data.Tests.Fixtures.Sync;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Recordings;

/// <summary>La stessa registrazione su due dispositivi: gli id si ricavano dal posto del valore, quindi la stessa casella è la stessa riga.</summary>
public sealed class SharedRecordingTests : IAsyncLifetime
{
    private static readonly DateTimeOffset At = DateTimeOffset.FromUnixTimeMilliseconds(100);

    private readonly SyncDevice _a = new("a"), _b = new("b");
    private readonly Field _weight = Field.Number("Peso"), _reps = Field.Number("Ripetizioni");
    private SeededHabit _habit = null!;
    private Guid _id;

    public async Task InitializeAsync()
    {
        await _a.EditAsync(100, db => { _habit = HabitRecipe.Measures("Panca", _weight, _reps).AddTo(db); });
        _id = await Service(_a).RecordAsync(Of((_reps, 8)));
        await _b.MergeAsync(await _a.WriteFileAsync());
    }

    public async Task DisposeAsync()
    {
        await _a.DisposeAsync();
        await _b.DisposeAsync();
    }

    private static RecordingService Service(SyncDevice d) => new(d.Fixture.Factory, new RecordingEventBus(), d.Fixture.ResetTimes);

    private Recording Of(params (Field Field, decimal Value)[] values) => new(_habit.Id, At, false, null, [.. values.Select(v => new RecordingValue(v.Field.Id, v.Value))], []);

    private async Task CorrectAsync(SyncDevice d, long atMs, params (Field Field, decimal Value)[] values)
    {
        d.Clock.Set(DateTimeOffset.FromUnixTimeMilliseconds(atMs));
        await Service(d).CorrectAsync(_id, Of(values));
    }

    /// <summary>Ognuno legge il file che l'altro ha scritto prima di unire, due volte: alla fine devono dire lo stesso.</summary>
    private async Task ExpectAsync(params (Field Field, decimal Value)[] values)
    {
        for (var i = 0; i < 2; i++)
        {
            var (fromA, fromB) = (await _a.WriteFileAsync(), await _b.WriteFileAsync());
            await _a.MergeAsync(fromB);
            await _b.MergeAsync(fromA);
        }
        foreach (var d in new[] { _a, _b })
            (await Service(d).GetAsync(_id))!.What.Values.Select(v => (v.ElementId, v.Number)).Should().Equal(values.Select(v => (v.Field.Id, (decimal?)v.Value)), d.Name);
        (await _a.CanonicalDumpAsync()).Should().Be(await _b.CanonicalDumpAsync());
    }

    [Fact]
    public async Task The_same_slot_filled_on_both_is_one_value()
    {
        await CorrectAsync(_a, 200, (_weight, 60), (_reps, 8));
        await CorrectAsync(_b, 300, (_weight, 65), (_reps, 8));

        await ExpectAsync((_weight, 65), (_reps, 8));
    }

    /// <summary>La riga rinasce con lo stesso id della cancellata: la sua lapide non se la deve portare via.</summary>
    [Fact]
    public async Task A_slot_emptied_and_filled_again_is_there_everywhere()
    {
        await CorrectAsync(_a, 200);
        await _b.MergeAsync(await _a.WriteFileAsync());
        await CorrectAsync(_a, 300, (_reps, 10));

        await ExpectAsync((_reps, 10));
    }

    /// <summary>La durata ora sta nel valore: la registrazione cancellata prima altrove deve tornare lo stesso, come quando stava su di lei.</summary>
    [Fact]
    public async Task A_duration_corrected_after_the_recording_was_deleted_elsewhere_wins()
    {
        await _a.EditAsync(200, db => db.Completions.ExecuteDeleteAsync());
        _b.Clock.Set(DateTimeOffset.FromUnixTimeMilliseconds(300));
        var onB = new CompletionService(_b.Fixture.Factory, _b.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), _b.Fixture.ResetTimes);
        await onB.CorrectSessionAsync(_id, 600, null);
        await onB.CorrectSessionAsync(_id, 900, null);

        await _a.MergeAsync(await _b.WriteFileAsync());

        var onA = new CompletionService(_a.Fixture.Factory, _a.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), _a.Fixture.ResetTimes);
        (await onA.GetAsync(_id))!.DurationSeconds.Should().Be(900);
    }

    /// <summary>Il cronometro è di un dispositivo solo, l'abitudine no: può cambiare altrove mentre qui si cronometra.</summary>
    [Theory]
    [InlineData("l'intervallo")]
    [InlineData("l'abitudine")]
    public async Task What_is_being_timed_here_can_be_deleted_there(string what)
    {
        var timers = new RunningTimerService(_a.Fixture.Factory, _a.Clock, new RecordingEventBus(), _a.Fixture.ResetTimes);
        var run = default(SeededHabit)!;
        await _a.EditAsync(200, db => { run = HabitRecipe.Intervals("Corsa", "Lavoro", "Riposo").AddTo(db); });
        var (work, rest) = await _a.QueryAsync(async db => (await IdAsync(db, "Lavoro"), await IdAsync(db, "Riposo")));
        await _b.MergeAsync(await _a.WriteFileAsync());
        await timers.StartAsync(run.Id, work);
        _a.Clock.Advance(TimeSpan.FromMinutes(5));
        await timers.SwitchToAsync(run.Id, rest, 0);
        _a.Clock.Advance(TimeSpan.FromMinutes(1));

        await _b.EditAsync(900_000, async db =>
        {
            if (what == "l'intervallo") await db.Elements.Where(e => e.Id == work || e.Id == rest).ExecuteDeleteAsync();
            else
            {
                await db.HabitConfigs.Where(c => c.HabitNodeId == run.Id).ExecuteDeleteAsync();
                await db.HabitNodes.IgnoreQueryFilters().Where(n => n.Id == run.Id).ExecuteDeleteAsync();
            }
        });
        await _a.MergeAsync(await _b.WriteFileAsync());

        if (what == "l'intervallo")
        {
            (await timers.StopAndRecordAsync(run.Id)).Seconds.Should().Be(360);
            (await _a.QueryAsync(db => db.CompletionValues.Where(v => v.Completion.HabitNodeId == run.Id).SumAsync(v => v.ValueSeconds))).Should().Be(360);
        }
        (await _a.QueryAsync(async db => (await db.ActiveTimers.CountAsync(), await db.RecordDrafts.CountAsync()))).Should().Be((0, 0));

        static Task<Guid> IdAsync(RecordumDbContext db, string name) => db.Elements.Where(e => e.Name == name).Select(e => e.Id).SingleAsync();
    }
}

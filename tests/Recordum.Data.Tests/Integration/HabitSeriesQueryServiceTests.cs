using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Data.Services;
using Recordum.Data.Services.Queries;
using Recordum.Data.Tests.Fixtures;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Integration;

/// <summary>I giorni di un'abitudine messi in fila, dall'archivio: è l'unica fonte dei grafici.</summary>
public sealed class HabitSeriesQueryServiceTests
{
    private static readonly TimeZoneInfo Plus2 = TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");
    private static readonly DateOnly First = new(2026, 12, 1), Last = new(2026, 12, 31);

    private static DbFixture Fixture() => new(new FakeClock(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero), Plus2));

    private static async Task<Guid> HabitAsync(DbFixture fx, HabitRecipe recipe)
    {
        await using var db = await fx.Factory.CreateDbContextAsync();
        var habit = recipe.AddTo(db);
        await db.SaveChangesAsync();
        return habit.Id;
    }

    /// <summary>Una registrazione all'ora di parete del fuso di prova.</summary>
    private static async Task RecordAsync(DbFixture fx, Guid habit, int day, int hour, int? seconds = null, params Old.CompletionValue[] values)
    {
        var at = new DateTimeOffset(2026, 12, day, hour, 0, 0, TimeSpan.FromHours(2));
        await new CompletionService(fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes).RecordAsync(
            new Old.Completion { HabitNodeId = habit, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds(), DurationSeconds = seconds }, values);
    }

    /// <summary>Le serie di un campo, salvate insieme.</summary>
    private static async Task SetsAsync(DbFixture fx, Guid habit, Guid field, int day, int hour, params decimal[] values)
    {
        var at = new DateTimeOffset(2026, 12, day, hour, 0, 0, TimeSpan.FromHours(2));
        await new CompletionService(fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes).RecordSetsAsync(
            new Old.Completion { HabitNodeId = habit, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds() },
            [.. values.Select(v => new Old.CompletionSet(null, [new Old.CompletionValue { MetricDefinitionId = field, ValueDecimal = v }]))]);
    }

    private static ValueTask<IReadOnlyList<SeriesDay>> GetAsync(DbFixture fx, Guid habit, SeriesWhat what, Guid? field = null, DateOnly? from = null, DateOnly? to = null)
        => new HabitSeriesQueryService(fx.Factory, fx.ResetTimes, fx.Clock).GetAsync(habit, what, field, from ?? First, to ?? Last);

    [Fact]
    public async Task A_record_after_midnight_belongs_to_its_local_day()
    {
        await using var fx = Fixture();
        var habit = await HabitAsync(fx, HabitRecipe.Done());
        await RecordAsync(fx, habit, 19, 0);   // 19 dicembre, mezzanotte e qualcosa: le 22 del 18 in UTC
        (await GetAsync(fx, habit, SeriesWhat.Days)).Should().ContainSingle().Which.Day.Day.Should().Be(19);
        (await GetAsync(fx, habit, SeriesWhat.Days, to: new DateOnly(2026, 12, 18))).Should().BeEmpty();
    }

    [Fact]
    public async Task A_day_done_twice_is_one_day_and_two_times()
    {
        await using var fx = Fixture();
        var habit = await HabitAsync(fx, HabitRecipe.Tally());
        await RecordAsync(fx, habit, 5, 9);
        await RecordAsync(fx, habit, 5, 18);
        await RecordAsync(fx, habit, 7, 9);
        (await GetAsync(fx, habit, SeriesWhat.Days)).Select(d => (d.Day.Day, d.Sum)).Should().Equal((5, 1), (7, 1));
        (await GetAsync(fx, habit, SeriesWhat.Times)).Select(d => (d.Day.Day, d.Sum)).Should().Equal((5, 2), (7, 1));
    }

    [Fact]
    public async Task A_field_gives_its_sum_its_best_and_its_last_of_the_day()
    {
        await using var fx = Fixture();
        var (kg, reps) = (Field.Number("campo", decimals: true), Field.Number("campo"));
        var habit = await HabitAsync(fx, HabitRecipe.Measures("h", kg, reps));
        await RecordAsync(fx, habit, 5, 18, null, new Old.CompletionValue { MetricDefinitionId = kg.Id, ValueDecimal = 60.5m }, new Old.CompletionValue { MetricDefinitionId = reps.Id, ValueInteger = 12 });
        await RecordAsync(fx, habit, 5, 19, null, new Old.CompletionValue { MetricDefinitionId = kg.Id, ValueDecimal = 80m }, new Old.CompletionValue { MetricDefinitionId = reps.Id, ValueInteger = 8 });
        await RecordAsync(fx, habit, 5, 20, null, new Old.CompletionValue { MetricDefinitionId = kg.Id, ValueDecimal = 70m });
        (await GetAsync(fx, habit, SeriesWhat.Measure, kg.Id)).Should().Equal(new SeriesDay(new DateOnly(2026, 12, 5), 3, 210.5m, 80m, 70m));
        (await GetAsync(fx, habit, SeriesWhat.Measure, reps.Id)).Should().Equal(new SeriesDay(new DateOnly(2026, 12, 5), 2, 20m, 12m, 8m));
    }

    [Fact]
    public async Task The_sets_saved_together_stay_in_their_order()
    {
        await using var fx = Fixture();
        var kg = Field.Number("campo", decimals: true);
        var habit = await HabitAsync(fx, HabitRecipe.Measures("h", kg));
        await SetsAsync(fx, habit, kg.Id, 5, 18, 60m, 80m, 50m);
        (await GetAsync(fx, habit, SeriesWhat.Measure, kg.Id)).Should().Equal(new SeriesDay(new DateOnly(2026, 12, 5), 3, 190m, 80m, 50m));
    }

    [Fact]
    public async Task Three_sets_written_down_together_are_three_times()
    {
        await using var fx = Fixture();
        var kg = Field.Number("campo", decimals: true);
        var habit = await HabitAsync(fx, HabitRecipe.Measures("h", kg));
        await SetsAsync(fx, habit, kg.Id, 5, 18, 50m, 50m, 50m);
        await RecordAsync(fx, habit, 5, 19, null, new Old.CompletionValue { MetricDefinitionId = kg.Id, ValueDecimal = 60m });
        (await GetAsync(fx, habit, SeriesWhat.Times)).Single().Sum.Should().Be(4);
        (await GetAsync(fx, habit, SeriesWhat.Days)).Single().Sum.Should().Be(1);
    }

    [Fact]
    public async Task Sessions_give_their_time_and_one_without_time_is_not_a_zero()
    {
        await using var fx = Fixture();
        var habit = await HabitAsync(fx, HabitRecipe.Tally());
        await RecordAsync(fx, habit, 5, 9, 1800);
        await RecordAsync(fx, habit, 5, 11, 600);
        await RecordAsync(fx, habit, 6, 11);
        (await GetAsync(fx, habit, SeriesWhat.Duration)).Select(d => (d.Day.Day, d.Sum)).Should().Equal((5, 2400));
    }

    /// <summary>Le abitudini col timer nate prima scrivono il tempo nel loro campo: la testa lo conta, il grafico anche.</summary>
    [Fact]
    public async Task Sessions_of_a_habit_with_its_own_time_field_count_that_field()
    {
        await using var fx = Fixture();
        var (time, pause) = (Field.Duration("campo"), Field.Duration("campo"));
        var habit = await HabitAsync(fx, HabitRecipe.Measures("h", time, pause));
        await RecordAsync(fx, habit, 5, 9, null, new Old.CompletionValue { MetricDefinitionId = time.Id, ValueSeconds = 1200 }, new Old.CompletionValue { MetricDefinitionId = pause.Id, ValueSeconds = 60 });
        await RecordAsync(fx, habit, 5, 10, 600, new Old.CompletionValue { MetricDefinitionId = time.Id, ValueSeconds = 599 });   // la durata della sessione vince
        await RecordAsync(fx, habit, 6, 9);
        (await GetAsync(fx, habit, SeriesWhat.Duration)).Select(d => (d.Day.Day, d.Sum)).Should().Equal((5, 1800));
    }

    [Fact]
    public async Task A_time_field_gives_seconds()
    {
        await using var fx = Fixture();
        var time = Field.Duration("campo");
        var habit = await HabitAsync(fx, HabitRecipe.Measures("h", time));
        await RecordAsync(fx, habit, 5, 9, null, new Old.CompletionValue { MetricDefinitionId = time.Id, ValueSeconds = 5400 });
        (await GetAsync(fx, habit, SeriesWhat.Measure, time.Id)).Single().Sum.Should().Be(5400);
    }

    [Fact]
    public async Task An_abstinence_gives_its_free_days_up_to_today()
    {
        await using var fx = Fixture();
        var habit = await HabitAsync(fx, HabitRecipe.Abstaining());
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            static long At(int day, int hour) => new DateTimeOffset(2026, 12, day, hour, 0, 0, TimeSpan.FromHours(2)).ToUnixTimeMilliseconds();
            db.AbstinencePeriods.Add(new AbstinencePeriod { Id = Guid.NewGuid(), HabitNodeId = habit, StartedAtMs = At(1, 9), EndedAtMs = At(3, 22) });
            db.AbstinencePeriods.Add(new AbstinencePeriod { Id = Guid.NewGuid(), HabitNodeId = habit, StartedAtMs = At(20, 9) });
            await db.SaveChangesAsync();
        }
        // Il 22 è oggi: i giorni che devono ancora venire non sono liberi.
        (await GetAsync(fx, habit, SeriesWhat.Days)).Select(d => d.Day.Day).Should().Equal(1, 2, 20, 21, 22);
    }

    [Fact]
    public async Task A_field_that_is_not_there_and_a_window_the_wrong_way_give_nothing()
    {
        await using var fx = Fixture();
        var habit = await HabitAsync(fx, HabitRecipe.Tally());
        await RecordAsync(fx, habit, 5, 9);
        (await GetAsync(fx, habit, SeriesWhat.Measure, Guid.NewGuid())).Should().BeEmpty();
        (await GetAsync(fx, habit, SeriesWhat.Measure)).Should().BeEmpty();
        (await GetAsync(fx, habit, SeriesWhat.Days, from: Last, to: First)).Should().BeEmpty();
        (await GetAsync(fx, Guid.NewGuid(), SeriesWhat.Days)).Should().BeEmpty();
    }
}

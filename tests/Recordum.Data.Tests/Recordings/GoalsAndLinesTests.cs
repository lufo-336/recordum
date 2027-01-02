using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.Core.Services;
using Recordum.Data.Services;
using Recordum.Data.Services.Queries;
using Recordum.Data.Tests.Fixtures;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Recordings;

/// <summary>Un obiettivo e la linea di un grafico parlano di un elemento, di un blocco o di quante volte; una linea anche di tutte le abitudini insieme.</summary>
public sealed class GoalsAndLinesTests : IAsyncLifetime
{
    private static readonly Field Kg = Field.Number("Peso"), Reps = Field.Number("Ripetizioni"), Warmth = Field.Number("Riscaldamento"), Easy = Field.Number("Leggere");

    private readonly RecordingDb _db = new();
    private SeededHabit _bench = null!, _squat = null!;
    private Guid _sets;

    /// <summary>Panca e squat usano lo stesso blocco. Panca: ieri due giri, oggi uno (e uno di un altro blocco); squat: oggi due giri, uno vuoto.</summary>
    public async Task InitializeAsync()
    {
        await _db.WriteAsync(db =>
        {
            _bench = HabitRecipe.Measures("Panca", Warmth).WithBlock("Serie", Kg, Reps).WithBlock("Scarico", Easy).AddTo(db);
            _squat = HabitRecipe.Done("Squat").AddTo(db);
            db.UseBlock(_squat.Id, _sets = _bench.Blocks[0]);
        });
        await RecordAsync(_bench, RecordingDb.Ten.AddDays(-1), 5, (60, 8), (65, 6));
        await _db.Recordings.RecordAsync(new Recording(_bench.Id, RecordingDb.Ten, false, null, [new RecordingValue(Warmth.Id, 7)],
            [new RecordingRound(null, _sets, [new RecordingValue(Kg.Id, 70), new RecordingValue(Reps.Id, 5)]), new RecordingRound(null, _bench.Blocks[1], [])]));
        await RecordAsync(_squat, RecordingDb.Ten.AddHours(1), null, (100, 3), null);
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    private async Task RecordAsync(SeededHabit habit, DateTimeOffset at, decimal? warmth, params (decimal Kg, decimal Reps)?[] sets) => await _db.Recordings.RecordAsync(new Recording(
        habit.Id, at, false, null, warmth is { } w ? [new RecordingValue(Warmth.Id, w)] : [],
        [.. sets.Select(s => new RecordingRound(null, _sets, s is { } v ? [new RecordingValue(Kg.Id, v.Kg), new RecordingValue(Reps.Id, v.Reps)] : []))]));

    private HabitSeriesQueryService Series => new(_db.Fx.Factory, _db.Fx.ResetTimes, _db.Clock);

    private async Task<(int Day, decimal Sum, decimal Last)[]> LineAsync(Guid? habit, SeriesWhat what, Guid? measure, int days = 1) =>
        [.. (await Series.GetAsync(habit, what, measure, RecordingDb.Today.AddDays(-days), RecordingDb.Today)).Select(d => (d.Day.Day, d.Sum, d.Last))];

    private async Task<decimal> DoneAsync(Guid? element, Guid? block, int days = 1) => await _db.Fx.Goals().ProgressAsync(
        new Goal { HabitNodeId = _bench.Id, ElementId = element, BlockId = block }, RecordingDb.Today.AddDays(-days), RecordingDb.Today);

    [Fact]
    public async Task A_goal_counts_an_element_the_rounds_of_a_block_or_how_many_times()
    {
        (await DoneAsync(Warmth.Id, null)).Should().Be(12);
        (await DoneAsync(Reps.Id, null)).Should().Be(19, "anche dentro un blocco, e solo in questa abitudine");
        (await DoneAsync(null, _sets)).Should().Be(3, "i giri, non le registrazioni");
        (await DoneAsync(null, null)).Should().Be(4, "ogni serie è una volta, di qualunque blocco");
        (await DoneAsync(null, null, days: 0)).Should().Be((await _db.TimesTodayAsync(_bench)).Calendar, "come nel calendario");
        (await DoneAsync(null, _sets, days: 0)).Should().Be(1, "solo nel periodo");

        await RecordAsync(_bench, RecordingDb.Ten.AddHours(2), 7);
        (await DoneAsync(null, null)).Should().Be(5, "una registrazione senza serie è una volta");
    }

    [Fact]
    public async Task The_export_says_the_same()
    {
        await _db.WriteAsync(db => db.AddGoal(_bench.Id, 10, change: g => g.BlockId = _sets));

        var summary = (await ExportServices.Create(_db.Fx).BuildAsync(new ExportRequest(ExportSubject.SingleHabit, _bench.Id, null, RecordingDb.Today, new Plugins.Contracts.Export.ExportLayout()))).Habits.Single().Summary;

        (summary!.GoalActual, summary.GoalTarget, summary.GoalUnit, summary.GoalMeasureId).Should().Be((3m, 10m, null, null));
    }

    [Fact]
    public async Task A_line_without_a_habit_adds_up_all_the_habits()
    {
        (await LineAsync(_bench.Id, SeriesWhat.Measure, Reps.Id)).Should().Equal((17, 14, 6), (18, 5, 5));
        (await LineAsync(null, SeriesWhat.Measure, Reps.Id)).Should().Equal((17, 14, 6), (18, 8, 3));
        (await LineAsync(_bench.Id, SeriesWhat.Rounds, _sets)).Should().Equal((17, 2, 1), (18, 1, 1));
        (await LineAsync(null, SeriesWhat.Rounds, _sets)).Should().Equal((17, 2, 1), (18, 3, 1));
        (await LineAsync(null, SeriesWhat.Measure, Reps.Id, days: 0)).Should().Equal((18, 8, 3));
        (await LineAsync(null, SeriesWhat.Rounds, Guid.NewGuid())).Should().BeEmpty();
        await Series.Invoking(s => s.GetAsync(null, SeriesWhat.Times, null, RecordingDb.Today, RecordingDb.Today).AsTask()).Should().ThrowAsync<ArgumentException>();
    }

    /// <summary>Nel cestino non conta; tolto il blocco da un'abitudine, quello che ci si era fatto sì.</summary>
    [Fact]
    public async Task What_was_done_before_still_counts_unless_the_habit_is_in_the_trash()
    {
        await _db.WriteAsync(db => db.HabitBlocks.Single(l => l.HabitNodeId == _squat.Id).RemovedAt = DateTime.UnixEpoch);
        (await LineAsync(null, SeriesWhat.Rounds, _sets)).Should().Equal((17, 2, 1), (18, 3, 1));

        await _db.WriteAsync(db => db.HabitNodes.Single(n => n.Id == _squat.Id).DeletedAt = DateTime.UnixEpoch);
        (await LineAsync(null, SeriesWhat.Rounds, _sets)).Should().Equal((17, 2, 1), (18, 1, 1));
        (await LineAsync(null, SeriesWhat.Measure, Reps.Id)).Should().Equal((17, 14, 6), (18, 5, 5));
    }

    /// <summary>Lo squat comincia la giornata alle 12: ciò che si fa alle 11 del 18 è ancora il 17, mentre per la panca è già il 18; e le 10 del 19 sono ancora il 18.</summary>
    [Fact]
    public async Task Every_recording_falls_in_the_day_of_its_own_habit()
    {
        await _db.WriteAsync(db => db.HabitNodes.Single(n => n.Id == _squat.Id).ResetTime = new TimeOnly(12, 0));
        await RecordAsync(_squat, RecordingDb.Ten.AddDays(1), null, (100, 20));

        (await LineAsync(null, SeriesWhat.Measure, Reps.Id)).Should().Equal((17, 17, 3), (18, 25, 20));
        (await LineAsync(null, SeriesWhat.Measure, Reps.Id, days: 0)).Should().Equal((18, 25, 20));
    }

    [Theory]
    [InlineData(true, true, true, "ck_chart_series_target")]
    [InlineData(false, false, false, "ck_chart_series_everywhere")]
    [InlineData(false, true, false, null)]
    [InlineData(false, false, true, null)]
    [InlineData(true, false, false, null)]
    public async Task A_line_is_about_one_thing(bool habit, bool element, bool block, string? refused)
    {
        var write = () => _db.WriteAsync(db =>
        {
            var chart = new Chart { Id = Guid.NewGuid(), Name = "g" };
            db.Charts.Add(chart);
            db.AddChartLine(chart.Id, habit ? _bench.Id : null, element ? Reps.Id : null, block ? _sets : null);
        });

        if (refused is null) await write.Should().NotThrowAsync();
        else (await write.Should().ThrowAsync<DbUpdateException>()).WithInnerException<SqliteException>().WithMessage($"*{refused}*");
    }

    [Fact]
    public async Task A_goal_is_about_one_thing()
    {
        var write = () => _db.WriteAsync(db => db.AddGoal(_bench.Id, 10, Reps.Id, g => g.BlockId = _sets));

        (await write.Should().ThrowAsync<DbUpdateException>()).WithInnerException<SqliteException>().WithMessage("*ck_goal_target*");
    }

    /// <summary>Come per un elemento tolto: l'obiettivo che nessuno può più far salire si chiude. Di un'altra abitudine che ha ancora il blocco, no.</summary>
    [Fact]
    public async Task Goals_on_a_block_close_when_the_block_leaves_the_habit()
    {
        SeededHabit run = null!, bike = null!;
        Guid rounds = default, work = default, others = default, sessions = default;
        await _db.WriteAsync(db =>
        {
            run = HabitRecipe.Intervals("Corsa", "Lavoro").AddTo(db);
            bike = HabitRecipe.Done("Bici").AddTo(db);
            db.UseBlock(bike.Id, run.Blocks[0]);
            rounds = db.AddGoal(run.Id, 10, change: g => g.BlockId = run.Blocks[0]);
            work = db.AddGoal(run.Id, 10, db.Elements.Local.Single(e => e.Name == "Lavoro").Id);
            others = db.AddGoal(bike.Id, 10, change: g => g.BlockId = run.Blocks[0]);
            sessions = db.AddGoal(run.Id, 10);
        });

        await _db.Configs.UpsertAsync(run.Id, c => c.HasIntegratedTimer = false);

        (await _db.ReadAsync(db => db.Goals.Where(g => g.IsClosed && g.ClosedAt != null).Select(g => g.Id).ToListAsync())).Should().BeEquivalentTo([rounds, work]);
        (await _db.ReadAsync(db => db.Goals.Where(g => !g.IsClosed).Select(g => g.Id).ToListAsync())).Should().BeEquivalentTo([others, sessions]);
    }

    /// <summary>Un blocco rimasto vuoto e mai registrato sparisce con l'ultimo suo campo; se un obiettivo o una linea parlano di lui, resta.</summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public async Task A_block_someone_talks_about_is_not_thrown_away(bool goal, bool line, bool stays)
    {
        var (reps, block) = (Field.Number("Ripetizioni"), Guid.Empty);
        await _db.WriteAsync(db =>
        {
            var habit = HabitRecipe.Sets("Piegamenti").WithBlock("Serie", reps).AddTo(db);
            block = habit.Blocks[0];
            var chart = new Chart { Id = Guid.NewGuid(), Name = "g" };
            db.Charts.Add(chart);
            if (goal) db.AddGoal(habit.Id, 10, change: g => g.BlockId = block);
            if (line) db.AddChartLine(chart.Id, null, blockId: block);
        });

        await new MetricDefinitionService(_db.Fx.Factory, _db.Clock, _db.Bus).DeleteAsync(reps.Id);

        (await _db.ReadAsync(db => db.Blocks.AnyAsync(b => b.Id == block))).Should().Be(stays);
    }

    /// <summary>Le linee «in tutte le abitudini» non hanno un'abitudine da cui cancellarle: se ne vanno con l'ultima che aveva quell'elemento o quel blocco.</summary>
    [Fact]
    public async Task Lines_of_all_habits_go_away_with_the_last_one()
    {
        Guid loose = default, block = default, within = default;
        await _db.WriteAsync(db =>
        {
            var chart = new Chart { Id = Guid.NewGuid(), Name = "g" };
            db.Charts.Add(chart);
            (loose, block, within) = (db.AddChartLine(chart.Id, null, Warmth.Id), db.AddChartLine(chart.Id, null, blockId: _sets), db.AddChartLine(chart.Id, null, Kg.Id));
            db.AddGoal(_bench.Id, 10, change: g => g.BlockId = _sets);
        });
        var purge = new PurgeService(_db.Fx.Factory, _db.Clock, NullLogger<PurgeService>.Instance);

        await purge.PurgeSubtreeAsync(_bench.Id);
        (await _db.ReadAsync(db => db.ChartSeries.Select(s => s.Id).ToListAsync())).Should().BeEquivalentTo([block, within]);

        await purge.PurgeSubtreeAsync(_squat.Id);
        (await _db.ReadAsync(async db => (await db.ChartSeries.CountAsync(), await db.Blocks.CountAsync(), await db.Elements.CountAsync()))).Should().Be((0, 0, 0));
        loose.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Of_the_official_units_only_kilos_are_read_and_an_own_one_adds_up()
    {
        var own = await new UnitOfMeasureService(_db.Fx.Factory, _db.Bus).CreateAsync("tazze", null);

        var units = await _db.ReadAsync(db => db.UnitsOfMeasure.AsNoTracking().ToListAsync());

        units.Where(u => MeasureRules.Of(MetricType.Decimal, hasScale: false, u) == MeasureNature.Reads).Select(u => u.Code).Should().Equal("kg");
        units.Should().ContainSingle(u => u.Id == own.Id).Which.Nature.Should().Be(MeasureNature.Adds);
    }
}

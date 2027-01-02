using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.Data.Services;
using Recordum.Data.Services.Queries;
using Recordum.Data.Tests.Fixtures;
using Recordum.Plugins.Contracts.Events;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Recordings;

/// <summary>Le regole 2, 3 e 4 dei blocchi (spec §4.2): uno solo per tutte le abitudini, si stacca senza spezzare la storia, si toglie senza perdere i valori.</summary>
public sealed class BlockServiceTests : IAsyncLifetime
{
    private static readonly Field Kg = Field.Number("Peso"), Reps = Field.Number("Ripetizioni");

    private readonly RecordingDb _db = new();
    private BlockService _sut = null!;
    private SeededHabit _bench = null!, _squat = null!;
    private Guid _sets;

    public async Task InitializeAsync()
    {
        _sut = new BlockService(_db.Fx.Factory, _db.Clock, _db.Bus);
        _bench = await _db.AddAsync(HabitRecipe.Sets("Panca").WithBlock("Serie", Kg, Reps));
        _squat = await _db.AddAsync(HabitRecipe.Measures("Squat", Field.Number("Fatica")));
        _sets = _bench.Blocks[0];
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    private async Task<BlockSpec> BlockAsync(SeededHabit habit) => (await _db.Content.GetAsync(habit.Id)).Blocks.Single();

    /// <summary>Un giro di oggi, coi valori nell'ordine degli elementi.</summary>
    private async Task RecordAsync(SeededHabit habit, decimal kg, decimal reps, int daysAgo = 0)
    {
        var block = await BlockAsync(habit);
        await _db.Recordings.RecordAsync(new Recording(habit.Id, RecordingDb.Ten.AddDays(-daysAgo), false, null, [],
            [new RecordingRound(null, block.Id, [new RecordingValue(block.Elements[0].Id, kg), new RecordingValue(block.Elements[1].Id, reps)])]));
    }

    private async Task<decimal> SumAsync(Guid? habit, SeriesWhat what, Guid measure) =>
        (await new HabitSeriesQueryService(_db.Fx.Factory, _db.Fx.ResetTimes, _db.Clock).GetAsync(habit, what, measure, RecordingDb.Today.AddDays(-5), RecordingDb.Today)).Sum(d => d.Sum);

    private async Task<decimal> DoneAsync(Guid goal) =>
        await _db.Fx.Goals().ProgressAsync(await _db.ReadAsync(db => db.Goals.AsNoTracking().SingleAsync(g => g.Id == goal)), RecordingDb.Today.AddDays(-5), RecordingDb.Today);

    // ---- uno solo per tutte ----

    [Fact]
    public async Task Changing_it_in_one_habit_changes_it_in_all()
    {
        await _sut.AddToHabitAsync(_squat.Id, _sets);

        (await BlockAsync(_squat)).SortOrder.Should().Be(1, "in fondo alla pagina");
        (await BlockAsync(_squat)).Elements.Should().Equal((await BlockAsync(_bench)).Elements);
        _db.Bus.Published.OfType<HabitUpdatedPayload>().Should().ContainSingle(p => p.HabitNodeId == _squat.Id);

        await _db.Content.UpdateElementAsync(Kg.Id, e => e.Name = "Carico");
        (await BlockAsync(_squat)).Elements[0].Name.Should().Be("Carico");
        (await BlockAsync(_bench)).Elements[0].Name.Should().Be("Carico");
    }

    [Fact]
    public async Task What_cannot_be_added_is_refused()
    {
        var smoke = await _db.AddAsync(HabitRecipe.Abstaining());

        (await _sut.Invoking(s => s.AddToHabitAsync(_bench.Id, _sets).AsTask()).Should().ThrowAsync<HabitContentException>()).Which.Problems.Should().Equal(ContentProblem.BlockTwice);
        (await _sut.Invoking(s => s.AddToHabitAsync(smoke.Id, _sets).AsTask()).Should().ThrowAsync<HabitContentException>()).Which.Problems.Should().Equal(ContentProblem.ElapsedNotAlone);
        await _sut.Invoking(s => s.AddToHabitAsync(_squat.Id, Guid.NewGuid()).AsTask()).Should().ThrowAsync<InvalidOperationException>().WithMessage("block-missing");
        await _sut.Invoking(s => s.AddToHabitAsync(Guid.NewGuid(), _sets).AsTask()).Should().ThrowAsync<HabitNodeNotFoundException>();
        await _sut.Invoking(s => s.DetachAsync(_squat.Id, _sets).AsTask()).Should().ThrowAsync<InvalidOperationException>().WithMessage("block-missing");
        (await _db.ReadAsync(db => db.HabitBlocks.CountAsync())).Should().Be(1);
    }

    // ---- staccare ----

    [Fact]
    public async Task Detaching_gives_this_habit_a_copy_of_its_own()
    {
        await _sut.AddToHabitAsync(_squat.Id, _sets);
        await _db.WriteAsync(db => db.Blocks.Where(b => b.Id == _sets).ExecuteUpdate(s => s.SetProperty(b => b.RepeatKind, BlockRepeat.Usual).SetProperty(b => b.RepeatCount, 4)));
        var before = await BlockAsync(_squat);

        var mine = await _sut.DetachAsync(_squat.Id, _sets);

        var after = await BlockAsync(_squat);
        after.Id.Should().Be(mine).And.NotBe(_sets);
        after.Should().BeEquivalentTo(before, o => o.Excluding(b => b.Id).For(b => b.Elements).Exclude(e => e.Id).For(b => b.Elements).Exclude(e => e.OriginId));
        after.Elements.Select(e => e.OriginId).Should().Equal(Kg.Id, Reps.Id);

        await _db.Content.UpdateElementAsync(after.Elements[0].Id, e => e.Name = "Bilanciere");
        (await BlockAsync(_bench)).Elements[0].Name.Should().Be("Peso");
        (await BlockAsync(_bench)).Id.Should().Be(_sets);
    }

    [Fact]
    public async Task What_had_been_taken_out_of_the_block_does_not_come_back_in_the_copy()
    {
        await RecordAsync(_bench, 60, 8);
        await _db.Content.RemoveElementAsync(Reps.Id);

        await _sut.DetachAsync(_bench.Id, _sets);

        (await BlockAsync(_bench)).Elements.Select(e => e.OriginId).Should().Equal(Kg.Id);
    }

    [Fact]
    public async Task The_history_of_the_habit_stays_one_and_the_old_block_keeps_its_totals()
    {
        Guid load = default, rounds = default, line = default, roundsLine = default, everywhere = default, others = default;
        await _sut.AddToHabitAsync(_squat.Id, _sets);
        await _db.WriteAsync(db =>
        {
            var chart = new Chart { Id = Guid.NewGuid(), Name = "g" };
            db.Charts.Add(chart);
            (load, rounds, others) = (db.AddGoal(_bench.Id, 100, Kg.Id), db.AddGoal(_bench.Id, 10, change: g => g.BlockId = _sets), db.AddGoal(_squat.Id, 100, Kg.Id));
            (line, roundsLine) = (db.AddChartLine(chart.Id, _bench.Id, Reps.Id), db.AddChartLine(chart.Id, _bench.Id, blockId: _sets));
            everywhere = db.AddChartLine(chart.Id, null, Kg.Id);
        });
        await RecordAsync(_bench, 60, 8, daysAgo: 2);
        await RecordAsync(_squat, 100, 5, daysAgo: 1);

        var mine = await _sut.DetachAsync(_bench.Id, _sets);
        await RecordAsync(_bench, 70, 6);

        var (kg, reps) = (await BlockAsync(_bench)).Elements is [var a, var b] ? (a.Id, b.Id) : default;
        (await SumAsync(_bench.Id, SeriesWhat.Measure, kg)).Should().Be(130);
        (await SumAsync(_bench.Id, SeriesWhat.Rounds, mine)).Should().Be(2);
        (await SumAsync(_squat.Id, SeriesWhat.Measure, Kg.Id)).Should().Be(100);
        (await SumAsync(null, SeriesWhat.Measure, Kg.Id)).Should().Be(160, "nei totali del blocco di prima resta quello che c'era");
        (await SumAsync(null, SeriesWhat.Rounds, _sets)).Should().Be(2);
        (await SumAsync(null, SeriesWhat.Measure, kg)).Should().Be(70);
        (await DoneAsync(load)).Should().Be(130);
        (await DoneAsync(rounds)).Should().Be(2);
        (await DoneAsync(others)).Should().Be(100);

        (await _db.ReadAsync(db => db.ChartSeries.ToDictionaryAsync(s => s.Id, s => s.ElementId ?? s.BlockId))).Should()
            .BeEquivalentTo(new Dictionary<Guid, Guid?> { [line] = reps, [roundsLine] = mine, [everywhere] = Kg.Id });
        (await _db.ReadAsync(db => db.Goals.ToDictionaryAsync(g => g.Id, g => g.ElementId ?? g.BlockId))).Should()
            .BeEquivalentTo(new Dictionary<Guid, Guid?> { [load] = kg, [rounds] = mine, [others] = Kg.Id }, "quelli delle altre abitudini restano dove sono");
        (await _db.ReadAsync(db => db.Goals.AnyAsync(g => g.IsClosed))).Should().BeFalse();
    }

    /// <summary>Anche dove si guarda ogni giorno: la riga di Home, la testa dell'abitudine e il file esportato.</summary>
    [Fact]
    public async Task Home_the_days_and_the_export_read_one_measure()
    {
        await RecordAsync(_bench, 60, 8, daysAgo: 1);
        await RecordAsync(_bench, 50, 8);
        await _sut.DetachAsync(_bench.Id, _sets);
        await RecordAsync(_bench, 70, 6);
        var kg = (await BlockAsync(_bench)).Elements[0].Id;

        var row = await _db.HomeAsync(_bench);
        (row.TodayCounterTotal, row.ValuesLast14Days[12]).Should().Be((120m, 60m));
        (await _db.Completions.GetDailySumAsync(_bench.Id, kg, RecordingDb.Today.AddDays(-1), RecordingDb.Today)).Select(d => d.Sum).Should().Equal(60, 120);
        (await _db.TimesTodayAsync(_bench)).Should().Be((2, 2));

        var export = (await ExportServices.Create(_db.Fx).BuildAsync(new ExportRequest(ExportSubject.SingleHabit, _bench.Id, null, RecordingDb.Today, new Plugins.Contracts.Export.ExportLayout()))).Habits.Single();
        export.Measures.Select(m => (m.Name, m.Total)).Should().Equal(("Peso", 180), ("Ripetizioni", 22));
        export.Completions.SelectMany(c => c.Values).Select(v => v.MeasureId).Distinct().Should().HaveCount(2);
    }

    [Fact]
    public async Task Detaching_twice_follows_the_chain()
    {
        await RecordAsync(_bench, 60, 8, daysAgo: 2);
        var first = await _sut.DetachAsync(_bench.Id, _sets);
        await RecordAsync(_bench, 70, 8, daysAgo: 1);
        var second = await _sut.DetachAsync(_bench.Id, first);
        await RecordAsync(_bench, 80, 8);

        (await SumAsync(_bench.Id, SeriesWhat.Measure, (await BlockAsync(_bench)).Elements[0].Id)).Should().Be(210);
        (await SumAsync(_bench.Id, SeriesWhat.Rounds, second)).Should().Be(3);
        (await SumAsync(null, SeriesWhat.Rounds, first)).Should().Be(1);
    }

    /// <summary>Due dispositivi uniti possono lasciare un anello di origini: si legge tutto una volta, senza girare per sempre.</summary>
    [Fact]
    public async Task A_ring_of_origins_ends()
    {
        await RecordAsync(_bench, 60, 8, daysAgo: 1);
        var mine = await _sut.DetachAsync(_bench.Id, _sets);
        await RecordAsync(_bench, 70, 6);
        var kg = (await BlockAsync(_bench)).Elements[0].Id;
        await _db.WriteAsync(db =>
        {
            db.Elements.Where(e => e.Id == Kg.Id).ExecuteUpdate(s => s.SetProperty(e => e.OriginElementId, kg));
            db.Blocks.Where(b => b.Id == _sets).ExecuteUpdate(s => s.SetProperty(b => b.OriginBlockId, mine));
        });

        (await SumAsync(_bench.Id, SeriesWhat.Measure, kg).WaitAsync(TimeSpan.FromSeconds(20))).Should().Be(130);
        (await SumAsync(_bench.Id, SeriesWhat.Rounds, mine).WaitAsync(TimeSpan.FromSeconds(20))).Should().Be(2);
    }

    /// <summary>Un blocco senza elementi si segna a vuoto: anche i suoi giri restano una storia sola.</summary>
    [Fact]
    public async Task The_rounds_of_a_block_without_elements_go_along_too()
    {
        var plank = await _db.AddAsync(HabitRecipe.Done("Plank").WithBlock("Tenuta"));
        Recording Round(Guid block) => new(plank.Id, RecordingDb.Ten, false, null, [], [new RecordingRound(null, block, [])]);
        await _db.Recordings.RecordAsync(Round(plank.Blocks[0]));

        var mine = await _sut.DetachAsync(plank.Id, plank.Blocks[0]);
        await _db.Recordings.RecordAsync(Round(mine));

        (await SumAsync(plank.Id, SeriesWhat.Rounds, mine)).Should().Be(2);
    }

    [Fact]
    public async Task A_running_timer_goes_along_with_the_block()
    {
        var run = await _db.AddAsync(HabitRecipe.Intervals("Corsa", "Lavoro", "Riposo"));
        var (work, rest) = ((await BlockAsync(run)).Elements[0].Id, (await BlockAsync(run)).Elements[1].Id);
        await _db.Running.StartAsync(run.Id, work);
        _db.Clock.Advance(TimeSpan.FromSeconds(40));
        await _db.Running.SwitchToAsync(run.Id, rest, 0);
        _db.Clock.Advance(TimeSpan.FromSeconds(20));

        await _sut.DetachAsync(run.Id, run.Blocks[0]);

        var now = (await BlockAsync(run)).Elements.Select(e => (Guid?)e.Id).ToList();
        var timer = (await _db.Running.GetAsync(run.Id))!;
        (timer.ElementId, timer.Taken.Single().Element).Should().Be((now[1], now[0]));
        await _db.Running.StopAndRecordAsync(run.Id);
        (await _db.SavedAsync()).Single().Should().Contain("Giro 0: Lavoro=40s").And.Contain("Riposo=20s");
    }

    /// <summary>Una scala nuova si accetta solo se contiene i valori già registrati, anche quelli di prima di staccare.</summary>
    [Fact]
    public async Task A_rating_given_before_detaching_still_counts()
    {
        // Le due ufficiali: il dolore va da 0 a 10, l'umore da 1 a 5.
        var (pain, mood) = (Guid.Parse("00000002-0000-0000-0000-000000000003"), Guid.Parse("00000002-0000-0000-0000-000000000007"));
        var effort = Field.Rating("Sforzo", pain);
        var row = await _db.AddAsync(HabitRecipe.Rated("Vogatore").WithBlock("Serie", effort));
        await _db.Recordings.RecordAsync(new Recording(row.Id, RecordingDb.Ten, false, null, [], [new RecordingRound(null, row.Blocks[0], [new RecordingValue(effort.Id, 9)])]));
        await _sut.DetachAsync(row.Id, row.Blocks[0]);
        var mine = (await BlockAsync(row)).Elements[0].Id;

        await _db.Content.Invoking(c => c.UpdateElementAsync(mine, e => e.ScaleTemplateId = mood).AsTask()).Should().ThrowAsync<InvalidOperationException>().WithMessage("narrow-max");

        (await _db.Completions.GetDailyMagnitudeAsync(row.Id, RecordingDb.Today.Year, RecordingDb.Today.Month)).Should().ContainSingle().Which.Magnitude.Should().Be(9, "il calendario legge ancora il voto di prima");

        // Il 9 di un'altra abitudine, sul blocco da cui si è staccata, non la riguarda.
        var other = await _db.AddAsync(HabitRecipe.Done("Panca inclinata"));
        await _sut.AddToHabitAsync(other.Id, row.Blocks[0]);
        await _sut.DetachAsync(other.Id, row.Blocks[0]);
        var itsOwn = (await BlockAsync(other)).Elements[0].Id;
        await _db.Content.UpdateElementAsync(itsOwn, e => e.ScaleTemplateId = mood);
        (await BlockAsync(other)).Elements[0].ScaleId.Should().Be(mood);
    }

    // ---- togliere ----

    [Fact]
    public async Task Out_of_a_habit_its_values_stay_and_it_can_come_back()
    {
        var goal = Guid.Empty;
        await _db.WriteAsync(db => goal = db.AddGoal(_bench.Id, 10, Kg.Id));
        await RecordAsync(_bench, 60, 8);

        await _sut.RemoveFromHabitAsync(_bench.Id, _sets);

        (await _db.Content.GetAsync(_bench.Id)).Blocks.Should().BeEmpty();
        (await SumAsync(_bench.Id, SeriesWhat.Measure, Kg.Id)).Should().Be(60);
        (await _db.ReadAsync(db => db.Goals.SingleAsync(g => g.Id == goal))).IsClosed.Should().BeTrue();
        (await _sut.ListLibraryAsync()).Should().ContainSingle(b => b.Block.Id == _sets && b.Habits == 0 && b.HasRecords);

        await _sut.AddToHabitAsync(_bench.Id, _sets);
        (await BlockAsync(_bench)).Id.Should().Be(_sets);
    }

    [Fact]
    public async Task The_library_says_who_uses_a_block()
    {
        await _sut.AddToHabitAsync(_squat.Id, _sets);
        var alone = await _db.AddAsync(HabitRecipe.Done("Plank").WithBlock("Addominali"));
        await RecordAsync(_bench, 60, 8);

        (await _sut.ListLibraryAsync()).Select(b => (b.Block.Name, b.Block.Elements.Count, b.Habits, b.HasRecords)).Should().Equal(("Addominali", 0, 1, false), ("Serie", 2, 2, true));

        await _db.WriteAsync(db => db.HabitNodes.Single(n => n.Id == alone.Id).DeletedAt = DateTime.UnixEpoch);
        (await _sut.ListLibraryAsync()).Select(b => b.Habits).Should().Equal(0, 2);
    }

    [Fact]
    public async Task Out_of_the_library_only_when_no_habit_has_it()
    {
        await RecordAsync(_bench, 60, 8);
        await _sut.Invoking(s => s.RemoveFromLibraryAsync(_sets).AsTask()).Should().ThrowAsync<InvalidOperationException>().WithMessage("block-in-use");

        await _sut.RemoveFromHabitAsync(_bench.Id, _sets);
        await _sut.RemoveFromLibraryAsync(_sets);

        (await _sut.ListLibraryAsync()).Should().BeEmpty();
        (await SumAsync(null, SeriesWhat.Measure, Kg.Id)).Should().Be(60, "resta nei totali");
        await _sut.Invoking(s => s.AddToHabitAsync(_squat.Id, _sets).AsTask()).Should().ThrowAsync<InvalidOperationException>().WithMessage("block-missing");
    }

    /// <summary>Mai usato, si cancella davvero; se qualcosa parla di lui (o un altro dispositivo potrebbe averlo usato), resta la riga.</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData("linea", true)]
    [InlineData("obiettivo", true)]
    [InlineData("unisci", true)]
    [InlineData("cestino", true)]
    public async Task A_block_never_used_is_deleted_for_real(string? who, bool stays)
    {
        await _db.WriteAsync(db =>
        {
            var chart = new Chart { Id = Guid.NewGuid(), Name = "g" };
            db.Charts.Add(chart);
            if (who == "linea") db.AddChartLine(chart.Id, null, Kg.Id);
            if (who == "obiettivo") db.AddGoal(_bench.Id, 10, Kg.Id);
            if (who == "unisci") db.AppSettings.Add(new AppSetting { Key = Data.Sync.SyncService.JoinedSettingKey, Value = "true" });
            if (who == "cestino") db.HabitNodes.Single(n => n.Id == _bench.Id).DeletedAt = DateTime.UnixEpoch;
        });
        if (who != "cestino") await _sut.RemoveFromHabitAsync(_bench.Id, _sets);

        await _sut.RemoveFromLibraryAsync(_sets);

        (await _sut.ListLibraryAsync()).Should().BeEmpty();
        (await _db.ReadAsync(async db => (await db.Blocks.AnyAsync(b => b.Id == _sets), await db.Elements.AnyAsync(e => e.BlockId == _sets)))).Should().Be((stays, stays));
    }

    // ---- un blocco in due abitudini ----

    /// <summary>Lo squat ha un campo suo davanti, e usa il blocco della panca: i chili di oggi non sono la sua «Fatica».</summary>
    [Fact]
    public async Task Home_does_not_mix_the_value_of_another_habit()
    {
        await _sut.AddToHabitAsync(_squat.Id, _sets);
        await RecordAsync(_squat, 100, 5);

        (await _db.HomeAsync(_squat)).TodayCounterTotal.GetValueOrDefault().Should().Be(0);
        (await _db.HomeAsync(_bench)).TodayCounterTotal.GetValueOrDefault().Should().Be(0);
    }
}

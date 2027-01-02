using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.SeedData;
using Recordum.Data.Sync;
using Recordum.Data.Tests.Fixtures;
using Recordum.Data.Tests.Fixtures.Sync;
using Recordum.TestKit;
using static Recordum.Data.Tests.Fixtures.Sync.SyncDeviceSteps;

namespace Recordum.Data.Tests.Sync;

/// <summary>Due righe buone unite campo per campo ne possono dare una che il database rifiuta, e l'unione si fermerebbe a ogni giro: l'ultima parola sul campo che
/// decide porta con sé anche gli altri.</summary>
public sealed class RowRulesTests : IAsyncLifetime
{
    private static readonly Guid Minutes = UnitOfMeasureSeed.All.Single(u => u.Code == "minutes").Id;
    private static readonly Guid Kg = UnitOfMeasureSeed.All.Single(u => u.Code == "kg").Id;
    private static readonly Guid Habit = new("88888888-0000-0000-0000-000000000001");
    private static readonly Guid Thing = new("88888888-0000-0000-0000-000000000002");
    private static readonly Guid Record = new("88888888-0000-0000-0000-000000000003");
    private static readonly DateOnly Day = new(2027, 1, 1);

    private readonly SyncDevice _pc = new("pc");
    private readonly SyncDevice _phone = new("telefono");
    private Guid _scale;
    private Guid _block;
    private Guid _weight;

    private SyncDevice[] Both => [_pc, _phone];

    public async Task InitializeAsync()
    {
        _scale = (await _pc.QueryAsync(db => db.ScaleTemplates.FirstAsync())).Id;
        await _pc.EditAsync(100, db =>
        {
            var weight = Field.Number("Peso");
            _weight = weight.Id;
            _block = HabitRecipe.Done("Panca").WithId(Habit).WithBlock("Serie", weight).AddTo(db).Blocks[0];
            db.Completions.Add(new Completion { Id = Record, HabitNodeId = Habit, CompletedAt = Noon.UtcDateTime, CompletedAtMs = Noon.ToUnixTimeMilliseconds() });
            db.Charts.Add(new Chart { Id = Record, Name = "Grafico", ChartType = "line", ConfigJson = "{}" });
        });
        await _pc.SendAsync(_phone);
        await _phone.SendAsync(_pc);
    }

    public async Task DisposeAsync()
    {
        foreach (var d in Both) await d.DisposeAsync();
    }

    /// <summary>Parte uguale sui due; il PC la cambia prima, il telefono dopo senza averlo visto.</summary>
    private async Task<T> MergedAsync<T>(T start, Action<T> pc, Action<T> phone) where T : class
    {
        await _pc.EditAsync(200, db => { db.Add(start); });
        await _pc.SendAsync(_phone);
        foreach (var (d, at, change) in new[] { (_pc, 300L, pc), (_phone, 400L, phone) })
            await d.EditAsync(at, async db => change(await db.Set<T>().SingleAsync(x => EF.Property<Guid>(x, "Id") == Thing)));

        var file = await _phone.WriteFileAsync();
        await _pc.MergeAsync(file);
        (await _pc.MergeAsync(file)).Should().Be(new SyncMergeReport(0, 0, 0, 0, 0), "lo stesso file due volte non cambia niente");
        await SettleAsync(Both);

        return await _pc.QueryAsync(db => db.Set<T>().AsNoTracking().SingleAsync(x => EF.Property<Guid>(x, "Id") == Thing));
    }

    private static Element New(ElementKind kind, Action<Element>? more = null)
    {
        var element = new Element { Id = Thing, HabitNodeId = Habit, Name = "Cosa", Kind = kind };
        more?.Invoke(element);
        return element;
    }

    [Fact]
    public async Task A_time_that_became_a_text_forgets_the_unit_chosen_elsewhere()
    {
        var merged = await MergedAsync(New(ElementKind.Time), e => e.Kind = ElementKind.Text, e => e.UnitOfMeasureId = Minutes);
        (merged.Kind, merged.UnitOfMeasureId).Should().Be((ElementKind.Text, null));
    }

    [Fact]
    public async Task A_rating_that_became_a_quantity_forgets_its_scale_and_look()
    {
        var merged = await MergedAsync(
            New(ElementKind.Rating, e => e.ScaleTemplateId = _scale),
            e => (e.Kind, e.ScaleTemplateId, e.UnitOfMeasureId) = (ElementKind.Quantity, null, Kg),
            e => e.Look = ElementLook.Slider);
        (merged.Kind, merged.ScaleTemplateId, merged.Look, merged.UnitOfMeasureId).Should().Be((ElementKind.Quantity, null, null, Kg));
    }

    [Fact]
    public async Task A_quantity_that_became_a_rating_is_not_counted_any_more()
    {
        var merged = await MergedAsync(
            New(ElementKind.Quantity),
            e => (e.Kind, e.ScaleTemplateId) = (ElementKind.Rating, _scale),
            e => (e.IsCounted, e.Step, e.HasDecimals, e.UnitOfMeasureId) = (true, 2, true, Kg));
        (merged.Kind, merged.ScaleTemplateId, merged.IsCounted, merged.Step, merged.HasDecimals, merged.UnitOfMeasureId).Should().Be((ElementKind.Rating, _scale, false, null, false, null));
    }

    [Fact]
    public async Task Changes_that_hold_together_are_both_kept()
    {
        var merged = await MergedAsync(New(ElementKind.Time), e => e.Name = "Riposo", e => e.UnitOfMeasureId = Minutes);
        (merged.Name, merged.UnitOfMeasureId).Should().Be(("Riposo", Minutes));
    }

    /// <summary>L'unità lasciata perché la cosa era diventata un testo non vale come una scelta: se un terzo l'ha rifatta una quantità in chili, sono chili.</summary>
    [Fact]
    public async Task A_field_given_up_does_not_win_over_a_choice_made_elsewhere()
    {
        await using var tablet = new SyncDevice("tablet");
        await _pc.EditAsync(200, db => { db.Elements.Add(New(ElementKind.Time)); });
        await _pc.SendAsync(_phone, tablet);
        await _pc.EditAsync(300, async db => (await db.Elements.SingleAsync(e => e.Id == Thing)).Kind = ElementKind.Text);
        await tablet.EditAsync(350, async db =>
        {
            var element = await db.Elements.SingleAsync(e => e.Id == Thing);
            (element.Kind, element.UnitOfMeasureId) = (ElementKind.Quantity, Kg);
        });
        await _phone.EditAsync(400, async db => (await db.Elements.SingleAsync(e => e.Id == Thing)).UnitOfMeasureId = Minutes);
        await CrossAsync(Both);

        await SettleAsync(_pc, _phone, tablet);

        var merged = await _pc.QueryAsync(db => db.Elements.SingleAsync(e => e.Id == Thing));
        (merged.Kind, merged.UnitOfMeasureId).Should().Be((ElementKind.Quantity, Kg));
    }

    [Fact]
    public async Task A_block_that_became_free_forgets_how_many_times()
    {
        var merged = await MergedAsync(
            new Block { Id = Thing, Name = "Giro", RepeatKind = BlockRepeat.Usual, RepeatCount = 3 },
            b => (b.RepeatKind, b.RepeatCount) = (BlockRepeat.Free, null),
            b => b.RepeatCount = 5);
        (merged.RepeatKind, merged.RepeatCount).Should().Be((BlockRepeat.Free, null));
    }

    [Fact]
    public async Task A_goal_counts_one_thing_the_last_one_chosen()
    {
        var merged = await MergedAsync(NewGoal(), g => g.ElementId = _weight, g => g.BlockId = _block);
        (merged.ElementId, merged.BlockId).Should().Be((null, _block));
    }

    /// <summary>Le date erano rimaste nella riga; l'altro dispositivo le aveva tolte prima.</summary>
    [Fact]
    public async Task A_goal_between_two_dates_keeps_its_dates()
    {
        var merged = await MergedAsync(
            NewGoal(g => (g.PeriodStart, g.PeriodEnd) = (Day, Day.AddDays(30))),
            g => (g.PeriodType, g.PeriodStart, g.PeriodEnd, g.RollingDays) = (GoalPeriodType.Rolling, null, null, 7),
            g => g.PeriodType = GoalPeriodType.Fixed);
        (merged.PeriodType, merged.PeriodStart, merged.PeriodEnd).Should().Be((GoalPeriodType.Fixed, Day, Day.AddDays(30)));
    }

    [Fact]
    public async Task A_goal_over_the_last_days_keeps_how_many()
    {
        var merged = await MergedAsync(
            NewGoal(g => g.RollingDays = 30),
            g => (g.PeriodType, g.PeriodStart, g.PeriodEnd, g.RollingDays) = (GoalPeriodType.Fixed, Day, Day, null),
            g => g.PeriodType = GoalPeriodType.Rolling);
        (merged.PeriodType, merged.RollingDays).Should().Be((GoalPeriodType.Rolling, 30));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_chart_line_is_about_what_the_last_one_chose(bool everywhereLast)
    {
        void Everywhere(ChartSeries s) => s.HabitNodeId = null;
        void HabitItself(ChartSeries s) => s.ElementId = null;
        var merged = await MergedAsync(NewLine(s => s.ElementId = _weight), everywhereLast ? HabitItself : Everywhere, everywhereLast ? Everywhere : HabitItself);
        (merged.HabitNodeId, merged.ElementId).Should().Be(everywhereLast ? (null, _weight) : (Habit, null));
    }

    /// <summary>Il blocco scelto e poi tolto è l'ultima cosa toccata, ma adesso è vuoto da tutte e due le parti: non può dire quale riga ha ragione.</summary>
    [Fact]
    public async Task What_is_the_same_on_both_does_not_decide()
    {
        await _pc.EditAsync(200, db => { db.ChartSeries.Add(NewLine(s => s.ElementId = _weight)); });
        await _pc.SendAsync(_phone);
        foreach (var (at, block) in new[] { (300L, (Guid?)null), (500L, _block), (510L, null) })
        {
            await _pc.EditAsync(at, async db =>
            {
                var line = await db.ChartSeries.SingleAsync(s => s.Id == Thing);
                (line.ElementId, line.BlockId) = (null, block);
            });
        }
        await _phone.EditAsync(400, async db => (await db.ChartSeries.SingleAsync(s => s.Id == Thing)).HabitNodeId = null);

        await SettleAsync(Both);

        var merged = await _pc.QueryAsync(db => db.ChartSeries.SingleAsync(s => s.Id == Thing));
        (merged.HabitNodeId, merged.ElementId, merged.BlockId).Should().Be((null, _weight, null));
    }

    [Fact]
    public async Task A_chart_line_shows_one_thing_the_last_one_chosen()
    {
        var merged = await MergedAsync(NewLine(), s => s.BlockId = _block, s => s.ElementId = _weight);
        (merged.ElementId, merged.BlockId).Should().Be((_weight, null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_recorded_value_is_a_number_or_a_time(bool numberLast)
    {
        static void Number(CompletionValue v) => (v.ValueDecimal, v.ValueSeconds) = (8, null);
        static void Seconds(CompletionValue v) => (v.ValueDecimal, v.ValueSeconds) = (null, 90);
        static void Longer(CompletionValue v) => v.ValueSeconds = 60;
        static void Bigger(CompletionValue v) => v.ValueDecimal = 9;
        var start = new CompletionValue { Id = Thing, CompletionId = Record, ElementId = _weight };
        if (numberLast) Number(start);
        else Seconds(start);

        var merged = await MergedAsync(start, numberLast ? Seconds : Number, numberLast ? Bigger : Longer);

        (merged.ValueDecimal, merged.ValueSeconds).Should().Be(numberLast ? (9m, null) : (null, 60));
    }

    [Fact]
    public async Task A_pause_never_ends_before_it_starts()
    {
        var merged = await MergedAsync(
            new StreakPause { Id = Thing, HabitNodeId = Habit, PauseFrom = Day, PauseTo = Day.AddDays(20) },
            p => p.PauseFrom = Day.AddDays(15),
            p => p.PauseTo = Day.AddDays(5));
        (merged.PauseFrom, merged.PauseTo).Should().Be((Day, Day.AddDays(5)));
    }

    private static Goal NewGoal(Action<Goal>? more = null)
    {
        var goal = new Goal { Id = Thing, HabitNodeId = Habit, Name = "Obiettivo", TargetValue = 10, PeriodType = GoalPeriodType.Open };
        more?.Invoke(goal);
        return goal;
    }

    private static ChartSeries NewLine(Action<ChartSeries>? more = null)
    {
        var line = new ChartSeries { Id = Thing, ChartId = Record, HabitNodeId = Habit };
        more?.Invoke(line);
        return line;
    }

    /// <summary>Molte righe cambiate a caso, sempre in modo buono, su tre dispositivi che ogni tanto si parlano: nessuna unione si ferma, e alla fine sono uguali.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Whatever_changes_meet_the_result_is_always_a_row_the_database_takes(int seed)
    {
        const int rows = 40;
        var random = new Random(seed);
        await using var tablet = new SyncDevice("tablet");
        SyncDevice[] all = [_pc, _phone, tablet];
        Guid Id(int kind, int i) => new($"9999999{kind}-0000-0000-0000-{i:D12}");
        await _pc.EditAsync(200, db =>
        {
            for (var i = 0; i < rows; i++)
            {
                db.Elements.Add(new Element { Id = Id(1, i), HabitNodeId = Habit, Kind = ElementKind.Quantity });
                db.Blocks.Add(new Block { Id = Id(2, i), Name = "B" });
                db.Goals.Add(new Goal { Id = Id(3, i), HabitNodeId = Habit, Name = "G", TargetValue = 1, PeriodType = GoalPeriodType.Open });
                db.ChartSeries.Add(new ChartSeries { Id = Id(4, i), ChartId = Record, HabitNodeId = Habit });
                db.CompletionValues.Add(new CompletionValue { Id = Id(5, i), CompletionId = Record, ElementId = _weight, ValueDecimal = 1 });
                db.StreakPauses.Add(new StreakPause { Id = Id(6, i), HabitNodeId = Habit, PauseFrom = Day, PauseTo = Day });
            }
        });
        await _pc.SendAsync(_phone, tablet);

        for (var (step, at) = (0, 1_000L); step < 25; step++, at += random.Next(2))
        {
            await all[random.Next(3)].EditAsync(at, async db =>
            {
                foreach (var e in await db.Elements.Where(e => e.HabitNodeId == Habit).ToListAsync()) if (random.Next(4) == 0) Change(e);
                foreach (var b in await db.Blocks.Where(b => b.Id != _block).ToListAsync()) if (random.Next(4) == 0) (b.RepeatKind, b.RepeatCount) = Pick<(BlockRepeat, int?)>((BlockRepeat.Once, null), (BlockRepeat.Free, null), (BlockRepeat.Usual, random.Next(1, 4)));
                foreach (var g in await db.Goals.ToListAsync()) if (random.Next(4) == 0) ChangeGoal(g);
                foreach (var s in await db.ChartSeries.ToListAsync())
                    if (random.Next(4) == 0) (s.HabitNodeId, s.ElementId, s.BlockId) = Pick<(Guid?, Guid?, Guid?)>((Habit, null, null), (Habit, _weight, null), (Habit, null, _block), (null, _weight, null), (null, null, _block));
                foreach (var v in await db.CompletionValues.ToListAsync())
                    if (random.Next(4) == 0) (v.ValueDecimal, v.ValueSeconds) = Pick<(decimal?, int?)>((random.Next(3), null), (null, random.Next(3)));
                foreach (var p in await db.StreakPauses.ToListAsync())
                    if (random.Next(4) == 0) { var first = random.Next(10); (p.PauseFrom, p.PauseTo) = (Day.AddDays(first), Day.AddDays(first + random.Next(5))); }
            });
            if (random.Next(5) > 0) continue;
            var from = random.Next(3);
            await all[from].SendAsync(all[(from + random.Next(1, 3)) % 3]);
        }

        await SettleAsync(all);
        return;

        T Pick<T>(params T[] some) => some[random.Next(some.Length)];

        void Change(Element e)
        {
            if (random.Next(3) == 0) e.Kind = Pick(ElementKind.Time, ElementKind.Quantity, ElementKind.Rating, ElementKind.Text);
            e.UnitOfMeasureId = e.Kind is ElementKind.Time or ElementKind.Quantity ? Pick<Guid?>(null, Minutes, Kg) : null;
            (e.ScaleTemplateId, e.Look) = e.Kind == ElementKind.Rating ? (e.ScaleTemplateId ?? _scale, Pick<ElementLook?>(null, ElementLook.Slider, ElementLook.List)) : ((Guid?)null, (ElementLook?)null);
            (e.IsCounted, e.HasDecimals) = e.Kind == ElementKind.Quantity ? (random.Next(2) == 0, random.Next(2) == 0) : (false, false);
            e.Step = e.IsCounted ? random.Next(1, 4) : null;
        }

        void ChangeGoal(Goal g)
        {
            (g.ElementId, g.BlockId) = Pick<(Guid?, Guid?)>((null, null), (_weight, null), (null, _block));
            g.PeriodType = Pick(GoalPeriodType.Open, GoalPeriodType.Fixed, GoalPeriodType.Rolling);
            if (g.PeriodType == GoalPeriodType.Fixed) (g.PeriodStart, g.PeriodEnd) = (g.PeriodStart ?? Day, g.PeriodEnd ?? Day);
            else if (random.Next(2) == 0) (g.PeriodStart, g.PeriodEnd) = (null, null);
            if (g.PeriodType == GoalPeriodType.Rolling) g.RollingDays ??= random.Next(1, 5);
            else if (random.Next(2) == 0) g.RollingDays = null;
        }
    }

    /// <summary>Un vincolo nuovo su più campi si unisce bene solo se qualcuno ci ha pensato.</summary>
    [Fact]
    public async Task Every_constraint_over_several_fields_has_its_rule()
    {
        // Campi che nascono con la riga e non cambiano mai più.
        string[] never = ["ck_element_owner", "ck_habit_node_group_has_no_habit_type"];
        await using var fx = new DbFixture();
        await using var db = await fx.Factory.CreateDbContextAsync();
        var model = db.GetService<IDesignTimeModel>().Model;

        var several = model.GetEntityTypes().Where(t => SyncCatalog.Entities.Any(e => e.Table == t.GetTableName())).SelectMany(t => t.GetCheckConstraints()
                .Where(c => t.GetProperties().Count(p => Regex.IsMatch(c.Sql, $@"\b{p.GetColumnName()}\b")) > 1))
            .Select(c => c.ModelName).ToList();

        several.Should().HaveCountGreaterThan(5).And.BeEquivalentTo(RowRules.All.Select(r => r.Constraint).Concat(never));
    }
}

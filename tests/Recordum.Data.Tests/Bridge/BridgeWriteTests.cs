using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Enums;
using Recordum.Data.Tests.Fixtures;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Bridge;

/// <summary>Le schermate modificano una copia: salvandola va scritto solo ciò che hanno cambiato. Qui un'altra scrittura arriva proprio in mezzo.</summary>
public sealed class BridgeWriteTests
{
    private static readonly DateTimeOffset At = new(2026, 5, 10, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_change_made_elsewhere_meanwhile_is_kept_on_the_habit()
    {
        await using var fx = new DbFixture();
        var habit = await SeedAsync(fx, HabitRecipe.Done("Yoga"));
        var service = new HabitNodeService(fx.Factory, fx.Clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, new RecordingEventBus());

        await service.UpdateAsync(habit.Id, n =>
        {
            Elsewhere(fx, db => db.HabitNodes.Where(x => x.Id == habit.Id).ExecuteUpdate(s => s.SetProperty(x => x.Color, "#123456")));
            n.Name = "Yoga lento";
        });

        (await service.GetAsync(habit.Id))!.Should().Match<Old.HabitNode>(n => n.Name == "Yoga lento" && n.Color == "#123456");
    }

    [Fact]
    public async Task A_change_made_elsewhere_meanwhile_is_kept_on_the_configuration()
    {
        await using var fx = new DbFixture();
        var habit = await SeedAsync(fx, HabitRecipe.Sessions().Configure(c => c.TimerTargetSeconds = 60));
        var service = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new RecordingEventBus());

        await service.UpsertAsync(habit.Id, c =>
        {
            Elsewhere(fx, db => db.HabitConfigs.Where(x => x.HabitNodeId == habit.Id).ExecuteUpdate(s => s.SetProperty(x => x.TimerTargetSeconds, 90)));
            c.Repeatable = true;
        });

        (await service.GetAsync(habit.Id))!.Should().Match<Old.HabitConfig>(c => c.Repeatable && c.TimerTargetSeconds == 90);
    }

    [Fact]
    public async Task A_change_made_elsewhere_meanwhile_is_kept_on_a_field_and_an_interval()
    {
        await using var fx = new DbFixture();
        var habit = await SeedAsync(fx, HabitRecipe.Measures("Corsa", Field.Number("Distanza")));
        var metrics = new MetricDefinitionService(fx.Factory, fx.Clock, NullLogger<MetricDefinitionService>.Instance, new RecordingEventBus());
        var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new RecordingEventBus());
        var interval = new Old.SegmentDefinition { Name = "Lavoro" };
        await configs.AddSegmentAsync(habit.Id, interval);

        await metrics.UpdateAsync(habit.Fields[0], m =>
        {
            Elsewhere(fx, db => db.MetricDefinitions.ExecuteUpdate(s => s.SetProperty(x => x.SortOrder, 4)));
            m.Name = "Strada";
        });
        await configs.UpdateSegmentAsync(interval.Id, i =>
        {
            Elsewhere(fx, db => db.SegmentDefinitions.ExecuteUpdate(s => s.SetProperty(x => x.SortOrder, 4)));
            i.Name = "Scatto";
        });

        (await metrics.ListByHabitAsync(habit.Id)).Single().Should().Match<Old.MetricDefinition>(m => m.Name == "Strada" && m.SortOrder == 4);
        (await configs.ListSegmentsAsync(habit.Id)).Single().Should().Match<Old.SegmentDefinition>(i => i.Name == "Scatto" && i.SortOrder == 4);
    }

    [Fact]
    public async Task A_change_made_elsewhere_meanwhile_is_kept_on_a_recording()
    {
        await using var fx = new DbFixture();
        var habit = await SeedAsync(fx, HabitRecipe.Done());
        var service = Completions(fx);
        var id = await service.RecordAsync(new Old.Completion { HabitNodeId = habit.Id, CompletedAt = At.UtcDateTime, CompletedAtMs = At.ToUnixTimeMilliseconds() });

        await service.UpdateAsync(id, c =>
        {
            Elsewhere(fx, db => db.Completions.ExecuteUpdate(s => s.SetProperty(x => x.DurationSeconds, 30)));
            c.Notes = "bene";
        });

        (await service.GetAsync(id))!.Should().Match<Old.Completion>(c => c.Notes == "bene" && c.DurationSeconds == 30);
    }

    [Fact]
    public async Task What_the_database_adds_comes_back_on_the_copy()
    {
        await using var fx = new DbFixture();
        var habit = await SeedAsync(fx, HabitRecipe.Measures("Peso", Field.Number("Peso")));
        var nodes = new HabitNodeService(fx.Factory, fx.Clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, new RecordingEventBus());
        var node = new Old.HabitNode { Name = "Nuova", NodeType = NodeType.Habit, HabitType = HabitType.Action };
        var recording = new Old.Completion { HabitNodeId = habit.Id, CompletedAt = At.UtcDateTime, CompletedAtMs = At.ToUnixTimeMilliseconds() };
        var value = new Old.CompletionValue { MetricDefinitionId = habit.Fields[0], ValueInteger = 70 };

        await nodes.CreateAsync(node);
        await Completions(fx).RecordAsync(recording, [value]);

        node.Id.Should().NotBeEmpty();
        node.CreatedAt.Should().Be(fx.Clock.UtcNow.UtcDateTime);
        node.UpdatedAtMs.Should().Be(fx.Clock.UtcNowMs);
        recording.UpdatedAtMs.Should().Be(fx.Clock.UtcNowMs);
        value.CompletionId.Should().Be(recording.Id);
    }

    private static CompletionService Completions(DbFixture fx) =>
        new(fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);

    private static void Elsewhere(DbFixture fx, Action<RecordumDbContext> write)
    {
        using var db = fx.Factory.CreateDbContext();
        write(db);
    }

    private static async Task<SeededHabit> SeedAsync(DbFixture fx, HabitRecipe recipe)
    {
        await using var db = await fx.Factory.CreateDbContextAsync();
        var habit = recipe.AddTo(db);
        await db.SaveChangesAsync();
        return habit;
    }
}

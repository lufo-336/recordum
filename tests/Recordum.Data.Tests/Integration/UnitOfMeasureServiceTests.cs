using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Services.Queries;
using Recordum.Data.Tests.Fixtures;
using Recordum.Plugins.Contracts.Events;
using Xunit;

namespace Recordum.Data.Tests.Integration;

/// <summary>Un'unità inventata si poteva solo aggiungere, e solo dal creatore: un errore di battitura restava per sempre (W2V-11).</summary>
public class UnitOfMeasureServiceTests
{
    private static async Task<Guid> HabitCountingAsync(DbFixture fx, params Guid?[] units)
    {
        await using var db = await fx.Factory.CreateDbContextAsync();
        var habit = new HabitNode { Id = Guid.NewGuid(), Name = "u" + Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Counter };
        db.HabitNodes.Add(habit);
        for (var i = 0; i < units.Length; i++)
            db.MetricDefinitions.Add(new MetricDefinition
            {
                Id = Guid.NewGuid(), HabitNodeId = habit.Id, Name = "M" + i, Type = MetricType.Integer, SortOrder = i, UnitOfMeasureId = units[i],
            });
        await db.SaveChangesAsync();
        return habit.Id;
    }

    [Fact]
    public async Task A_new_unit_is_the_users_and_never_takes_the_code_of_another()
    {
        await using var fx = new DbFixture();
        var svc = new UnitOfMeasureService(fx.Factory, new RecordingEventBus());

        var first = await svc.CreateAsync("  Vasche ", " ");
        var second = await svc.CreateAsync("vasche", " vs ");

        var units = (await new ReferenceDataQueryService(fx.Factory).ListUnitsAsync()).Where(u => !u.IsOfficial).OrderBy(u => u.Code).ToList();
        units.Select(u => (u.Id, u.Code, u.Name, u.Symbol)).Should().Equal(
            (first.Id, "vasche", "Vasche", null), (second.Id, "vasche-2", "vasche", "vs"));
        (first.Code, first.Name, first.Symbol, first.IsOfficial).Should().Be(("vasche", "Vasche", null, false));
    }

    [Fact]
    public async Task Correcting_a_unit_keeps_its_code_and_tells_only_the_habits_that_use_it()
    {
        var clock = new FakeClock();
        await using var fx = new DbFixture(clock);
        var bus = new RecordingEventBus();
        var svc = new UnitOfMeasureService(fx.Factory, bus);
        var unit = await svc.CreateAsync("Vashe", null);
        var twice = await HabitCountingAsync(fx, unit.Id, unit.Id);
        var once = await HabitCountingAsync(fx, null, unit.Id);
        await HabitCountingAsync(fx, null, null);
        long before;
        await using (var db = await fx.Factory.CreateDbContextAsync()) before = (await db.UnitsOfMeasure.SingleAsync(u => u.Id == unit.Id)).UpdatedAtMs;
        clock.Advance(TimeSpan.FromMinutes(1));

        await svc.UpdateAsync(unit.Id, " Vasche ", " v ");

        await using var after = await fx.Factory.CreateDbContextAsync();
        var now = await after.UnitsOfMeasure.SingleAsync(u => u.Id == unit.Id);
        (now.Code, now.Name, now.Symbol).Should().Be(("vashe", "Vasche", "v"));
        now.UpdatedAtMs.Should().BeGreaterThan(before, "l'unione tiene la versione più recente");
        bus.Published.OfType<HabitUpdatedPayload>().Select(p => p.HabitNodeId).Should().BeEquivalentTo([twice, once]);
    }

    [Fact]
    public async Task The_units_of_the_app_and_a_blank_name_are_refused()
    {
        await using var fx = new DbFixture();
        var svc = new UnitOfMeasureService(fx.Factory, new RecordingEventBus());
        var litre = (await new ReferenceDataQueryService(fx.Factory).ListUnitsAsync()).Single(u => u.Code == "l");
        var own = await svc.CreateAsync("vasche", null);

        (await FluentActions.Awaiting(() => svc.UpdateAsync(litre.Id, "Litri", null).AsTask()).Should().ThrowAsync<InvalidOperationException>()).WithMessage("official");
        (await FluentActions.Awaiting(() => svc.UpdateAsync(Guid.NewGuid(), "x", null).AsTask()).Should().ThrowAsync<InvalidOperationException>()).WithMessage("unit-missing");
        (await FluentActions.Awaiting(() => svc.UpdateAsync(own.Id, " ", null).AsTask()).Should().ThrowAsync<InvalidOperationException>()).WithMessage("name");
        (await FluentActions.Awaiting(() => svc.CreateAsync(" ", "v").AsTask()).Should().ThrowAsync<InvalidOperationException>()).WithMessage("name");
        (await new ReferenceDataQueryService(fx.Factory).ListUnitsAsync()).Single(u => u.Code == "l").Name.Should().Be(litre.Name);
    }
}

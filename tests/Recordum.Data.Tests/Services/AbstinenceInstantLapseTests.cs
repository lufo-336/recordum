using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Services;

/// <summary>Onda 5: l'Annulla di "Inizia" ha bisogno dell'id del periodo creato; "Prima…" della ricaduta chiude a un
/// istante preciso (giorno e ora, risposta dell'autore del 2026-12-04).</summary>
public class AbstinenceInstantLapseTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);

    private static async Task<(DbFixture Fx, FakeClock Clock, AbstinenceService Sut, Guid HabitId)> ArrangeAsync()
    {
        var clock = new FakeClock(T0);
        var fx = new DbFixture(clock);
        var habitId = Guid.NewGuid();
        await using (var seed = await fx.Factory.CreateDbContextAsync())
        {
            seed.HabitNodes.Add(new HabitNode { Id = habitId, NodeType = NodeType.Habit, HabitType = HabitType.Resistance, Name = "Senza fumo" });
            await seed.SaveChangesAsync();
        }
        return (fx, clock, new AbstinenceService(fx.Factory, fx.Clock, new RecordingEventBus(), fx.ResetTimes), habitId);
    }

    [Fact]
    public async Task Start_returns_the_id_of_the_period_it_created_and_null_when_one_is_open()
    {
        var (fx, _, sut, habitId) = await ArrangeAsync();
        await using var _ = fx;

        var id = await sut.StartAsync(habitId);
        var again = await sut.StartAsync(habitId);

        id.Should().NotBeNull();
        again.Should().BeNull();
        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.AbstinencePeriods.SingleAsync(p => p.HabitNodeId == habitId)).Id.Should().Be(id!.Value);
    }

    [Fact]
    public async Task LapseAt_closes_the_open_period_at_the_exact_instant()
    {
        var (fx, clock, sut, habitId) = await ArrangeAsync();
        await using var _ = fx;
        await sut.StartAsync(habitId);
        clock.Advance(TimeSpan.FromDays(2));
        var at = T0.AddHours(30).AddMinutes(17);

        await sut.LapseAtAsync(habitId, at);

        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.AbstinencePeriods.SingleAsync(p => p.HabitNodeId == habitId)).EndedAtMs.Should().Be(at.ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task LapseAt_refuses_the_future_and_instants_before_the_start()
    {
        var (fx, clock, sut, habitId) = await ArrangeAsync();
        await using var _ = fx;
        await sut.StartAsync(habitId);
        clock.Advance(TimeSpan.FromHours(5));

        var future = async () => await sut.LapseAtAsync(habitId, clock.UtcNow.AddMinutes(1));
        var beforeStart = async () => await sut.LapseAtAsync(habitId, T0.AddMinutes(-1));
        var atStart = async () => await sut.LapseAtAsync(habitId, T0);

        await future.Should().ThrowAsync<ArgumentOutOfRangeException>();
        await beforeStart.Should().ThrowAsync<AbstinenceLapseBeforeStartException>();
        await atStart.Should().ThrowAsync<AbstinenceLapseBeforeStartException>("durata zero è riservata all'unione");
    }

    [Fact]
    public async Task LapseAt_without_an_open_period_does_nothing()
    {
        var (fx, clock, sut, habitId) = await ArrangeAsync();
        await using var _ = fx;

        await sut.LapseAtAsync(habitId, clock.UtcNow.AddMinutes(-1));

        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.AbstinencePeriods.CountAsync(p => p.HabitNodeId == habitId)).Should().Be(0);
    }
}

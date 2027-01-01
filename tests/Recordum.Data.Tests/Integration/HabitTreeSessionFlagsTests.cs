using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services.Queries;
using Recordum.Data.Tests.Fixtures;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Integration;

/// <summary>Onda 5, Task 1: la riga sa se è una sessione da ▶/■ (contatore senza campi con un timer) e se il timer corre.
/// Un contatore con campi e timer (Allenamento) apre il foglio a serie: niente ▶/■.</summary>
public class HabitTreeSessionFlagsTests
{
    [Fact]
    public async Task Rows_say_whether_they_are_a_session_and_whether_its_timer_runs()
    {
        await using var fx = new DbFixture();
        var running = Guid.NewGuid();
        var idle = Guid.NewGuid();
        var withSeries = Guid.NewGuid();
        var plain = Guid.NewGuid();
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            HabitRecipe.Tally("Meditazione").WithId(running).Configure(c => (c.HasIntegratedTimer, c.TimerMode) = (true, TimerMode.Session)).AddTo(db);
            HabitRecipe.Sessions("Corsa").WithId(idle).AddTo(db);
            HabitRecipe.Measures("Allenamento", Field.Number("reps")).WithId(withSeries)
                .Configure(c => (c.HasIntegratedTimer, c.TimerMode) = (true, TimerMode.Session)).AddTo(db);
            HabitRecipe.Tally("Caffè").WithId(plain).AddTo(db);
            db.ActiveTimers.Add(new ActiveTimer { Id = Guid.NewGuid(), HabitNodeId = running, StartedAtMs = fx.Clock.UtcNowMs, TimerMode = TimerMode.Session });
            await db.SaveChangesAsync();
        }

        var rows = (await new HabitTreeQueryService(fx.Factory, fx.Clock, fx.ResetTimes).GetHomeTreeAsync())
            .ToDictionary(r => r.HabitNodeId);

        rows[running].HasSessionTimer.Should().BeTrue();
        rows[running].IsSessionTimerRunning.Should().BeTrue();
        rows[idle].HasSessionTimer.Should().BeTrue();
        rows[idle].IsSessionTimerRunning.Should().BeFalse();
        rows[withSeries].HasSessionTimer.Should().BeFalse();
        rows[plain].HasSessionTimer.Should().BeFalse();
    }
}

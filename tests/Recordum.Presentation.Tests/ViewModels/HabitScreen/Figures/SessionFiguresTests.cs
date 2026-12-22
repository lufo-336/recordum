using System.Globalization;
using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Figures;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Figures;

public class SessionFiguresTests
{
    [Fact]
    public async Task SessionAsync_for_session_counter_reads_only_DurationSeconds()
    {
        var prevCulture = CultureInfo.CurrentCulture;
        var prevUi = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("it-IT");
        try
        {
            var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 12, 0, 0, TimeSpan.Zero));
            var habitId = Guid.NewGuid();
            var node = new HabitNode
            {
                Id = habitId, NodeType = NodeType.Habit, HabitType = HabitType.Counter,
                Name = "Meditazione", CreatedAt = clock.UtcNow.AddDays(-2).UtcDateTime,
            };
            var cfg = new HabitConfig { HabitNodeId = habitId, HasIntegratedTimer = true, TimerMode = TimerMode.Stopwatch };
            var completions = new FakeCompletionService();
            var c1 = new Completion
            {
                Id = Guid.NewGuid(), HabitNodeId = habitId,
                CompletedAt = clock.UtcNow.UtcDateTime, CompletedAtMs = clock.UtcNowMs,
                DurationSeconds = 1800,
            };
            var c2 = new Completion
            {
                Id = Guid.NewGuid(), HabitNodeId = habitId,
                CompletedAt = clock.UtcNow.AddMinutes(-30).UtcDateTime, CompletedAtMs = clock.UtcNow.AddMinutes(-30).ToUnixTimeMilliseconds(),
                DurationSeconds = null,
            };
            completions.Store[c1.Id] = c1;
            completions.Store[c2.Id] = c2;

            using var sut = new HabitFiguresViewModel(
                completions, new FakeStreakAggregator(), new FakeAbstinenceService(),
                new FakeMetricDefinitionService(), new FakeReferenceData(), new FakeGoalService(),
                new FakeHourlyDistributionQueryService(), new FakeHabitSeriesQueryService(), clock);

            await sut.LoadAsync(node, cfg, HabitCase.Session, DayBoundary.Utc);

            sut.Items.Should().HaveCount(4);
            sut.Items[0].Value.Should().Be("30 min");
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
            CultureInfo.CurrentUICulture = prevUi;
        }
    }
}

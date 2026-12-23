using FluentAssertions;
using Recordum.Core.Composition;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Xunit;

namespace Recordum.Core.Tests.Composition;

public sealed class SessionCounterRulesTests
{
    [Theory]
    [InlineData(TimerMode.Stopwatch)]
    [InlineData(TimerMode.Countdown)]
    public void Bare_counter_with_stopwatch_or_countdown_is_a_session_counter(TimerMode mode)
    {
        var cfg = new HabitConfig { HasIntegratedTimer = true, TimerMode = mode };

        SessionCounterRules.IsSessionCounter(HabitType.Counter, cfg, []).Should().BeTrue();
    }

    [Fact]
    public void Session_counter_with_quantity_and_scale_extra_fields_is_still_a_session_counter()
    {
        var cfg = new HabitConfig { HasIntegratedTimer = true, TimerMode = TimerMode.Stopwatch };
        MetricDefinition[] metrics =
        [
            new MetricDefinition { Name = "Capitolo", Type = MetricType.Integer },
            new MetricDefinition { Name = "Voto", Type = MetricType.Decimal, ScaleTemplateId = Guid.NewGuid() },
        ];

        SessionCounterRules.IsSessionCounter(HabitType.Counter, cfg, metrics).Should().BeTrue();
    }

    [Fact]
    public void Workout_log_with_session_timer_mode_is_not_a_session_counter()
    {
        var cfg = new HabitConfig { HasIntegratedTimer = true, TimerMode = TimerMode.Session };
        var fields = new[] { new MetricDefinition { Type = MetricType.Decimal } };

        SessionCounterRules.IsSessionCounter(HabitType.Counter, cfg, fields).Should().BeFalse();
    }

    [Fact]
    public void Bare_counter_with_interval_timer_stays_a_session_counter()
    {
        // Onda 5: un contatore senza campi col timer a intervalli aveva già ▶/■ sulla riga (HabitTreeSessionFlagsTests).
        var cfg = new HabitConfig { HasIntegratedTimer = true, TimerMode = TimerMode.Session };

        SessionCounterRules.IsSessionCounter(HabitType.Counter, cfg, []).Should().BeTrue();
    }

    [Fact]
    public void Old_counter_with_seconds_metric_is_not_a_session_counter()
    {
        var cfg = new HabitConfig { HasIntegratedTimer = true, TimerMode = TimerMode.Stopwatch };
        MetricDefinition[] metrics =
        [
            new MetricDefinition { Name = "Capitolo", Type = MetricType.Integer, SortOrder = 0 },
            new MetricDefinition { Name = "Tempo", Type = MetricType.Seconds, SortOrder = 1 },
        ];

        SessionCounterRules.IsSessionCounter(HabitType.Counter, cfg, metrics).Should().BeFalse();
    }

    [Theory]
    [InlineData(HabitType.Action)]
    [InlineData(HabitType.State)]
    [InlineData(HabitType.Journal)]
    [InlineData(HabitType.Resistance)]
    [InlineData(null)]
    public void Non_counter_habit_types_are_not_session_counters(HabitType? habitType)
    {
        SessionCounterRules.IsSessionCounter(
            habitType, hasIntegratedTimer: true, TimerMode.Stopwatch, hasTimeMetric: false, hasAnyMetric: false)
            .Should().BeFalse();
    }

    [Fact]
    public void Counter_without_integrated_timer_or_with_primary_mode_is_not_a_session_counter()
    {
        SessionCounterRules.IsSessionCounter(
            HabitType.Counter, hasIntegratedTimer: false, TimerMode.Stopwatch, hasTimeMetric: false, hasAnyMetric: false)
            .Should().BeFalse();
        SessionCounterRules.IsSessionCounter(
            HabitType.Counter, hasIntegratedTimer: true, TimerMode.Primary, hasTimeMetric: false, hasAnyMetric: false)
            .Should().BeFalse();
        SessionCounterRules.IsSessionCounter(
            HabitType.Counter, hasIntegratedTimer: true, timerMode: null, hasTimeMetric: false, hasAnyMetric: false)
            .Should().BeFalse();
    }
}

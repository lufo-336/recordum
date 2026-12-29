using System.Globalization;
using FluentAssertions;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Events;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Sessions;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Sessions;

public class SessionListViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 5, 21, 16, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 5, 21);

    [Fact]
    public async Task LoadAsync_orders_sessions_chronologically_formats_times_and_totals()
    {
        var prevCulture = CultureInfo.CurrentCulture;
        var prevUi = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("it-IT");
        try
        {
            var habitId = Guid.NewGuid();
            var completions = new FakeCompletionService();
            var c2 = new Completion
            {
                Id = Guid.NewGuid(),
                HabitNodeId = habitId,
                StartedAtMs = new DateTimeOffset(2026, 5, 21, 14, 5, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
                EndedAtMs = new DateTimeOffset(2026, 5, 21, 16, 20, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
                CompletedAt = new DateTime(2026, 5, 21, 16, 20, 0, DateTimeKind.Utc),
                CompletedAtMs = new DateTimeOffset(2026, 5, 21, 16, 20, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
                DurationSeconds = 2 * 3600 + 15 * 60,
            };
            var c1 = new Completion
            {
                Id = Guid.NewGuid(),
                HabitNodeId = habitId,
                CompletedAt = new DateTime(2026, 5, 21, 9, 0, 0, DateTimeKind.Utc),
                CompletedAtMs = new DateTimeOffset(2026, 5, 21, 9, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
                DurationSeconds = null,
            };
            completions.Store[c2.Id] = c2;
            completions.Store[c1.Id] = c1;

            using var sut = new SessionListViewModel(completions, new FakeConfirmationDialog(), new FakeClock(Now));
            await sut.LoadAsync(habitId, DayBoundary.Utc, Today);

            sut.IsEmpty.Should().BeFalse();
            sut.Rows.Should().HaveCount(2);
            sut.Rows[0].CompletionId.Should().Be(c1.Id);
            sut.Rows[0].Number.Should().Be(1);
            sut.Rows[0].TimeRangeText.Should().Be("09:00");
            sut.Rows[0].NeedsDuration.Should().BeTrue();
            sut.Rows[0].DurationText.Should().Be(Strings.Sessions_AddDuration);

            sut.Rows[1].CompletionId.Should().Be(c2.Id);
            sut.Rows[1].Number.Should().Be(2);
            sut.Rows[1].TimeRangeText.Should().Be("14:05–16:20");
            sut.Rows[1].NeedsDuration.Should().BeFalse();
            sut.Rows[1].DurationText.Should().Be("2 h 15 min");

            sut.SummaryText.Should().Be("2 sessioni · 2 h 15 min");
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
            CultureInfo.CurrentUICulture = prevUi;
        }
    }

    [Fact]
    public async Task Reloads_when_completion_event_arrives_for_same_habit_and_stops_after_dispose()
    {
        var habitId = Guid.NewGuid();
        var completions = new FakeCompletionService();
        var bus = new EventBus();
        var sut = new SessionListViewModel(completions, new FakeConfirmationDialog(), new FakeClock(Now), bus);
        await sut.LoadAsync(habitId, DayBoundary.Utc, Today);
        sut.Rows.Should().BeEmpty();

        var c = new Completion
        {
            Id = Guid.NewGuid(),
            HabitNodeId = habitId,
            CompletedAt = Now.UtcDateTime,
            CompletedAtMs = Now.ToUnixTimeMilliseconds(),
            DurationSeconds = 1200,
        };
        completions.Store[c.Id] = c;
        bus.Publish(new CompletionRecordedPayload(c.Id, habitId, c.CompletedAt));
        await Task.Delay(30);

        sut.Rows.Should().ContainSingle().Which.CompletionId.Should().Be(c.Id);

        sut.Dispose();
        var c2 = new Completion
        {
            Id = Guid.NewGuid(),
            HabitNodeId = habitId,
            CompletedAt = Now.AddMinutes(10).UtcDateTime,
            CompletedAtMs = Now.AddMinutes(10).ToUnixTimeMilliseconds(),
            DurationSeconds = 600,
        };
        completions.Store[c2.Id] = c2;
        bus.Publish(new CompletionRecordedPayload(c2.Id, habitId, c2.CompletedAt));
        await Task.Delay(20);

        sut.Rows.Should().ContainSingle();
    }

    [Fact]
    public async Task OpenEdit_and_OpenAdd_populate_and_clear_ActiveEdit_on_completion()
    {
        var habitId = Guid.NewGuid();
        var completions = new FakeCompletionService();
        var c = new Completion
        {
            Id = Guid.NewGuid(),
            HabitNodeId = habitId,
            CompletedAt = Now.UtcDateTime,
            CompletedAtMs = Now.ToUnixTimeMilliseconds(),
            DurationSeconds = 1500,
        };
        completions.Store[c.Id] = c;
        using var sut = new SessionListViewModel(completions, new FakeConfirmationDialog(), new FakeClock(Now));
        await sut.LoadAsync(habitId, DayBoundary.Utc, Today);

        sut.OpenEditCommand.Execute(sut.Rows.Single());
        sut.ActiveEdit.Should().NotBeNull();
        sut.ActiveEdit!.CompletionId.Should().Be(c.Id);

        sut.ActiveEdit.DurationText = "30";   // TEL5-17: minuti
        await sut.ActiveEdit.SaveCommand.ExecuteAsync(null);
        sut.ActiveEdit.Should().BeNull();
        completions.CorrectSessionCalls.Should().ContainSingle().Which.DurationSeconds.Should().Be(1800);

        sut.OpenAddCommand.Execute(null);
        sut.ActiveEdit.Should().NotBeNull();
        sut.ActiveEdit!.IsNew.Should().BeTrue();
        await sut.ActiveEdit.AddCommand.ExecuteAsync(null);
        sut.ActiveEdit.Should().BeNull();
        completions.Store.Should().HaveCount(2);
    }

    [Fact]
    public async Task AddQuickCommand_records_completion_without_duration_and_reloads_rows()
    {
        var habitId = Guid.NewGuid();
        var completions = new FakeCompletionService();
        using var sut = new SessionListViewModel(completions, new FakeConfirmationDialog(), new FakeClock(Now));
        sut.AddQuickCommand.CanExecute(null).Should().BeFalse();

        await sut.LoadAsync(habitId, DayBoundary.Utc, Today);
        sut.AddQuickCommand.CanExecute(null).Should().BeTrue();

        Guid? recordedId = null;
        sut.QuickRecorded += (_, id) => recordedId = id;

        await sut.AddQuickCommand.ExecuteAsync(null);

        sut.Rows.Should().ContainSingle();
        recordedId.Should().Be(sut.Rows[0].CompletionId);
        sut.Rows[0].NeedsDuration.Should().BeTrue();
        sut.ActiveEdit.Should().BeNull();
    }

    [Fact]
    public async Task The_last_two_weeks_go_from_monday_to_sunday_and_the_longest_day_is_the_fullest()
    {
        // Il 21 maggio 2026 è un giovedì: due settimane sono da lunedì 11 a domenica 24, coi giorni che devono ancora venire.
        var habitId = Guid.NewGuid();
        var completions = new FakeCompletionService();
        completions.MagnitudeByHabit[habitId] =
        [
            new(new DateOnly(2026, 4, 30), 1, 36_000),   // fuori: non deve abbassare gli altri
            new(new DateOnly(2026, 5, 11), 2, 7200), new(new DateOnly(2026, 5, 13), 1, 1800), new(new DateOnly(2026, 5, 20), 1, 0),
        ];
        using var sut = new SessionListViewModel(completions, new FakeConfirmationDialog(), new FakeClock(Now));

        await sut.LoadAsync(habitId, DayBoundary.Utc, new DateOnly(2026, 5, 13));

        sut.LastWeeks.Should().HaveCount(14);
        sut.LastWeeks[0].Should().Be(new SessionDayCell(new DateOnly(2026, 5, 11), 4, false));
        sut.LastWeeks[2].Level.Should().Be(1);
        sut.LastWeeks[9].Level.Should().Be(1, "una sessione senza durata è avvenuta");
        sut.LastWeeks[1].Level.Should().Be(0);
        sut.LastWeeks[10].Should().Be(new SessionDayCell(Today, 0, false));
        sut.LastWeeks[11].IsAhead.Should().BeTrue();
    }
}

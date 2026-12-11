using FluentAssertions;
using Recordum.Core.Time;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Sessions;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Sessions;

public class SessionEditViewModelTests
{
    private static readonly TimeZoneInfo Rome = TimeZoneInfo.FindSystemTimeZoneById("Europe/Rome");

    [Fact]
    public async Task Save_calls_CorrectSessionAsync_with_parsed_duration_and_time()
    {
        var habitId = Guid.NewGuid();
        var completionId = Guid.NewGuid();
        var completions = new FakeCompletionService();
        var confirm = new FakeConfirmationDialog();
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 15, 0, 0, TimeSpan.Zero));
        var row = new SessionRowViewModel(completionId, new DateOnly(2026, 5, 21), 2, "10:00–10:25", 1500, "25:00", false, new TimeOnly(10, 0), true);
        var sut = SessionEditViewModel.ForEdit(habitId, row, DayBoundary.Utc, completions, confirm, clock);

        sut.DurationText = "40:00";
        sut.TimeText = "11:15";
        await sut.SaveCommand.ExecuteAsync(null);

        completions.CorrectSessionCalls.Should().ContainSingle().Which
            .Should().Be((completionId, 2400, new TimeOnly(11, 15)));
    }

    [Fact]
    public async Task Delete_requires_confirmation_before_calling_DeleteAsync()
    {
        var habitId = Guid.NewGuid();
        var completionId = Guid.NewGuid();
        var completions = new FakeCompletionService();
        var confirm = new FakeConfirmationDialog { Result = false };
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 15, 0, 0, TimeSpan.Zero));
        var row = new SessionRowViewModel(completionId, new DateOnly(2026, 5, 21), 1, "10:00", null, "", true, new TimeOnly(10, 0), false);
        var sut = SessionEditViewModel.ForEdit(habitId, row, DayBoundary.Utc, completions, confirm, clock);

        await sut.DeleteCommand.ExecuteAsync(null);
        confirm.Calls.Should().Be(1);
        completions.DeleteCalls.Should().BeEmpty();

        confirm.Result = true;
        await sut.DeleteCommand.ExecuteAsync(null);
        confirm.Calls.Should().Be(2);
        completions.DeleteCalls.Should().Equal(completionId);
    }

    [Fact]
    public async Task Add_on_past_day_with_non_midnight_reset_is_retroactive_noon()
    {
        // Reset alle 05:00 Roma. Ora = 21 maggio 02:30 CEST (00:30 UTC): per l'abitudine è ancora il 20 maggio.
        // Aggiunta sul 19 maggio (giorno passato) → stampigliata al mezzogiorno locale del 19 (12:00 CEST) e IsRetroactive = true.
        var habitId = Guid.NewGuid();
        var boundary = new DayBoundary(Rome, new TimeOnly(5, 0));
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 0, 30, 0, TimeSpan.Zero), Rome);
        var completions = new FakeCompletionService();
        var sut = SessionEditViewModel.ForAdd(habitId, new DateOnly(2026, 5, 19), boundary, completions, new FakeConfirmationDialog(), clock);
        sut.DurationText = "25:00";

        await sut.AddCommand.ExecuteAsync(null);

        var expectedNoon = boundary.NoonOf(new DateOnly(2026, 5, 19));
        completions.LastRecord.Should().NotBeNull();
        completions.LastRecord!.CompletedAt.Should().Be(expectedNoon.UtcDateTime);
        completions.LastRecord.CompletedAtMs.Should().Be(expectedNoon.ToUnixTimeMilliseconds());
        completions.LastRecord.IsRetroactive.Should().BeTrue();
        completions.LastRecord.DurationSeconds.Should().Be(1500);
    }

    [Fact]
    public async Task Invalid_duration_disables_Save_and_guard_prevents_call()
    {
        var habitId = Guid.NewGuid();
        var completions = new FakeCompletionService();
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 15, 0, 0, TimeSpan.Zero));
        var row = new SessionRowViewModel(Guid.NewGuid(), new DateOnly(2026, 5, 21), 1, "10:00", 600, "10:00", false, new TimeOnly(10, 0), false);
        var sut = SessionEditViewModel.ForEdit(habitId, row, DayBoundary.Utc, completions, new FakeConfirmationDialog(), clock);

        sut.DurationText = "99:99";

        sut.CanSave.Should().BeFalse();
        await sut.SaveCommand.ExecuteAsync(null);
        completions.CorrectSessionCalls.Should().BeEmpty();
    }

    [Fact]
    public void AddMinutes_accumulates_duration_from_null_or_existing_value_and_updates_DurationText()
    {
        var habitId = Guid.NewGuid();
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 15, 0, 0, TimeSpan.Zero));
        var row = new SessionRowViewModel(Guid.NewGuid(), new DateOnly(2026, 5, 21), 1, "10:00", null, "", true, new TimeOnly(10, 0), false);
        var sut = SessionEditViewModel.ForEdit(habitId, row, DayBoundary.Utc, new FakeCompletionService(), new FakeConfirmationDialog(), clock);

        sut.AddMinutesCommand.Execute(30);
        sut.DurationSeconds.Should().Be(1800);
        sut.DurationText.Should().Be("30:00");
        sut.IsDurationValid.Should().BeTrue();

        sut.AddMinutesCommand.Execute("15");
        sut.DurationSeconds.Should().Be(2700);
        sut.DurationText.Should().Be("45:00");

        sut.AddMinutesCommand.Execute(60);
        sut.DurationSeconds.Should().Be(6300);
        sut.DurationText.Should().Be("1:45:00");
    }
}

using FluentAssertions;
using Recordum.Core.Time;
using Recordum.Presentation.Resources;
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

        sut.DurationText = "40";   // TEL5-17: numero nudo = minuti
        sut.TimeText = "11:15";
        await sut.SaveCommand.ExecuteAsync(null);

        completions.CorrectSessionCalls.Should().ContainSingle().Which
            .Should().Be((completionId, 2400, new TimeOnly(11, 15)));
    }

    [Theory]
    [InlineData("45", 2700)]     // TEL5-17: prima erano 45 secondi
    [InlineData("1.30", 5400)]   // ore e minuti dalla tastiera numerica del telefono
    public async Task Add_reads_a_bare_number_as_minutes(string typed, int expectedSeconds)
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 15, 0, 0, TimeSpan.Zero));
        var completions = new FakeCompletionService();
        var sut = SessionEditViewModel.ForAdd(Guid.NewGuid(), new DateOnly(2026, 5, 21), DayBoundary.Utc, completions, new FakeConfirmationDialog(), clock);

        sut.DurationText = typed;
        await sut.AddCommand.ExecuteAsync(null);

        completions.LastRecord!.DurationSeconds.Should().Be(expectedSeconds);
    }

    [Fact]
    public void Edit_shows_the_existing_duration_in_words()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 15, 0, 0, TimeSpan.Zero));
        var row = new SessionRowViewModel(Guid.NewGuid(), new DateOnly(2026, 5, 21), 1, "10:00", 14, "0:14", false, new TimeOnly(10, 0), true);
        var sut = SessionEditViewModel.ForEdit(Guid.NewGuid(), row, DayBoundary.Utc, new FakeCompletionService(), new FakeConfirmationDialog(), clock);

        sut.DurationText.Should().Be("14 s");   // «0:14» ora si leggerebbe 0 h 14 min
    }

    [Fact]
    public async Task Add_today_without_time_ends_now_and_started_duration_ago()
    {
        // TEL5-18: «+30 min» con «Ora» vuota alle 12:43 dava 12:43–13:13, nel futuro. Fatta dopo: 12:13–12:43.
        var now = new DateTimeOffset(2026, 12, 15, 12, 43, 0, TimeSpan.Zero);
        var completions = new FakeCompletionService();
        var sut = SessionEditViewModel.ForAdd(Guid.NewGuid(), new DateOnly(2026, 12, 15), DayBoundary.Utc, completions, new FakeConfirmationDialog(), new FakeClock(now));

        sut.DurationText = "30";
        await sut.AddCommand.ExecuteAsync(null);

        var c = completions.LastRecord!;
        c.StartedAtMs.Should().Be(now.AddMinutes(-30).ToUnixTimeMilliseconds());
        c.EndedAtMs.Should().Be(now.ToUnixTimeMilliseconds());
        c.CompletedAtMs.Should().Be(now.ToUnixTimeMilliseconds());
        c.StartedAt.Should().Be(now.AddMinutes(-30).UtcDateTime);
        c.EndedAt.Should().Be(now.UtcDateTime);
        c.DurationSeconds.Should().Be(1800);
        c.IsRetroactive.Should().BeFalse();
    }

    [Fact]
    public async Task Add_with_time_starts_at_that_time_and_ends_after_the_duration()
    {
        var now = new DateTimeOffset(2026, 12, 15, 12, 43, 0, TimeSpan.Zero);
        var completions = new FakeCompletionService();
        var sut = SessionEditViewModel.ForAdd(Guid.NewGuid(), new DateOnly(2026, 12, 15), DayBoundary.Utc, completions, new FakeConfirmationDialog(), new FakeClock(now));

        sut.DurationText = "30";
        sut.TimeText = "9:30";
        await sut.AddCommand.ExecuteAsync(null);

        var c = completions.LastRecord!;
        var start = new DateTimeOffset(2026, 12, 15, 9, 30, 0, TimeSpan.Zero);
        c.StartedAtMs.Should().Be(start.ToUnixTimeMilliseconds());
        c.EndedAtMs.Should().Be(start.AddMinutes(30).ToUnixTimeMilliseconds());
        c.CompletedAtMs.Should().Be(start.AddMinutes(30).ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task Add_with_time_whose_end_falls_on_the_next_day_is_refused()
    {
        var now = new DateTimeOffset(2026, 12, 15, 23, 50, 0, TimeSpan.Zero);
        var completions = new FakeCompletionService();
        var sut = SessionEditViewModel.ForAdd(Guid.NewGuid(), new DateOnly(2026, 12, 15), DayBoundary.Utc, completions, new FakeConfirmationDialog(), new FakeClock(now));

        sut.DurationText = "60";
        sut.TimeText = "23:30";
        await sut.AddCommand.ExecuteAsync(null);

        completions.LastRecord.Should().BeNull();
        sut.ErrorMessage.Should().Be(Strings.Sessions_Edit_OutOfDay);
    }

    [Fact]
    public async Task Add_without_duration_stays_a_point_in_time()
    {
        var now = new DateTimeOffset(2026, 12, 15, 12, 43, 0, TimeSpan.Zero);
        var completions = new FakeCompletionService();
        var sut = SessionEditViewModel.ForAdd(Guid.NewGuid(), new DateOnly(2026, 12, 15), DayBoundary.Utc, completions, new FakeConfirmationDialog(), new FakeClock(now));

        await sut.AddCommand.ExecuteAsync(null);

        var c = completions.LastRecord!;
        c.StartedAtMs.Should().BeNull();
        c.EndedAtMs.Should().BeNull();
        c.CompletedAtMs.Should().Be(now.ToUnixTimeMilliseconds());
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
        sut.DurationText = "25";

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
        sut.DurationText.Should().Be("30 min");
        sut.IsDurationValid.Should().BeTrue();

        sut.AddMinutesCommand.Execute("15");
        sut.DurationSeconds.Should().Be(2700);
        sut.DurationText.Should().Be("45 min");

        sut.AddMinutesCommand.Execute(60);
        sut.DurationSeconds.Should().Be(6300);
        sut.DurationText.Should().Be("1 h 45 min");
    }

    // Copre punto 1 della review: ArgumentOutOfRangeException da Salva/Aggiungi mostra Strings.Sessions_Edit_OutOfDay e lascia il foglio aperto.
    [Fact]
    public async Task Save_and_Add_map_ArgumentOutOfRangeException_to_OutOfDay_and_keep_sheet_open()
    {
        var habitId = Guid.NewGuid();
        var completions = new FakeCompletionService();
        var confirm = new FakeConfirmationDialog();
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 15, 0, 0, TimeSpan.Zero));

        var row = new SessionRowViewModel(Guid.NewGuid(), new DateOnly(2026, 5, 21), 1, "10:00", 600, "10:00", false, new TimeOnly(10, 0), true);
        var editVm = SessionEditViewModel.ForEdit(habitId, row, DayBoundary.Utc, completions, confirm, clock);
        var editCompleted = 0;
        editVm.Completed += (_, _) => editCompleted++;
        completions.NextException = new ArgumentOutOfRangeException("newTime", "raw internal text");

        await editVm.SaveCommand.ExecuteAsync(null);

        editVm.ErrorMessage.Should().Be(Strings.Sessions_Edit_OutOfDay);
        editCompleted.Should().Be(0);

        var addVm = SessionEditViewModel.ForAdd(habitId, new DateOnly(2026, 5, 21), DayBoundary.Utc, completions, confirm, clock);
        var addCompleted = 0;
        addVm.Completed += (_, _) => addCompleted++;
        completions.NextException = new ArgumentOutOfRangeException("draft", "raw internal text");

        await addVm.AddCommand.ExecuteAsync(null);

        addVm.ErrorMessage.Should().Be(Strings.Sessions_Edit_OutOfDay);
        addCompleted.Should().Be(0);
    }

    [Fact]
    public async Task What_cannot_be_saved_is_told_in_words()
    {
        var completions = new FakeCompletionService();
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 15, 0, 0, TimeSpan.Zero));
        var row = new SessionRowViewModel(Guid.NewGuid(), new DateOnly(2026, 5, 21), 1, "10:00", 600, "10:00", false, new TimeOnly(10, 0), true);
        var edit = SessionEditViewModel.ForEdit(Guid.NewGuid(), row, DayBoundary.Utc, completions, new FakeConfirmationDialog(), clock);
        var add = SessionEditViewModel.ForAdd(Guid.NewGuid(), new DateOnly(2026, 5, 21), DayBoundary.Utc, completions, new FakeConfirmationDialog(), clock);

        completions.NextException = new InvalidOperationException("raw internal text");
        await edit.SaveCommand.ExecuteAsync(null);
        completions.NextException = new InvalidOperationException("raw internal text");
        await add.AddCommand.ExecuteAsync(null);

        edit.ErrorMessage.Should().Be(Strings.QuickAdd_Error_Unexpected);
        add.ErrorMessage.Should().Be(Strings.QuickAdd_Error_Unexpected);
    }

    // Copre punto 3 della review: svuotare la durata di una sessione che ne aveva una la rende non valida e spegne Salva; una senza può restare senza.
    [Fact]
    public async Task Clearing_duration_invalidates_only_when_session_had_initial_duration()
    {
        var habitId = Guid.NewGuid();
        var withDurationId = Guid.NewGuid();
        var withoutDurationId = Guid.NewGuid();
        var completions = new FakeCompletionService();
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 15, 0, 0, TimeSpan.Zero));

        var rowWithDuration = new SessionRowViewModel(withDurationId, new DateOnly(2026, 5, 21), 1, "10:00", 1800, "30:00", false, new TimeOnly(10, 0), false);
        var sutWithDuration = SessionEditViewModel.ForEdit(habitId, rowWithDuration, DayBoundary.Utc, completions, new FakeConfirmationDialog(), clock);

        sutWithDuration.DurationText = "";
        sutWithDuration.IsDurationValid.Should().BeFalse();
        sutWithDuration.CanSave.Should().BeFalse();
        await sutWithDuration.SaveCommand.ExecuteAsync(null);
        completions.CorrectSessionCalls.Should().BeEmpty();

        var rowWithoutDuration = new SessionRowViewModel(withoutDurationId, new DateOnly(2026, 5, 21), 2, "10:00", null, "", true, new TimeOnly(10, 0), false);
        var sutWithoutDuration = SessionEditViewModel.ForEdit(habitId, rowWithoutDuration, DayBoundary.Utc, completions, new FakeConfirmationDialog(), clock);

        sutWithoutDuration.TimeText = "11:00";
        sutWithoutDuration.DurationText = "";
        sutWithoutDuration.IsDurationValid.Should().BeTrue();
        sutWithoutDuration.CanSave.Should().BeTrue();
        await sutWithoutDuration.SaveCommand.ExecuteAsync(null);
        completions.CorrectSessionCalls.Should().ContainSingle().Which
            .Should().Be((withoutDurationId, null, new TimeOnly(11, 0)));
    }

    // Copre punto 4 della review: ResolveAddStamp / validazione ora rifiuta con IsTimeValid=false un'ora spinta dal DST fuori dal giorno scelto.
    [Fact]
    public async Task Add_with_time_that_dst_pushes_outside_day_marks_time_invalid_and_does_not_throw()
    {
        // Cambio all'ora legale in Europe/Rome: domenica 2026-03-29 alle 02:00 si salta alle 03:00.
        // Con reset 02:30 sul giorno 2026-03-28, l'ora 02:15 cade sul 29/03, salta alle 03:00 del 29/03 ed esce dal 28/03.
        var habitId = Guid.NewGuid();
        var boundary = new DayBoundary(Rome, new TimeOnly(2, 30));
        var clock = new FakeClock(new DateTimeOffset(2026, 3, 28, 12, 0, 0, TimeSpan.Zero), Rome);
        var completions = new FakeCompletionService();
        var sut = SessionEditViewModel.ForAdd(habitId, new DateOnly(2026, 3, 28), boundary, completions, new FakeConfirmationDialog(), clock);

        sut.TimeText = "02:15";

        sut.IsTimeValid.Should().BeFalse();
        sut.CanAdd.Should().BeFalse();
        await sut.AddCommand.ExecuteAsync(null);
        completions.RecordCalls.Should().Be(0);
        sut.ErrorMessage.Should().BeNull();
    }
}

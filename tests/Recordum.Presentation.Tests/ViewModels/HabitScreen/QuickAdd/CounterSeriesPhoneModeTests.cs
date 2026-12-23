using System.Globalization;
using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.QuickAdd;

/// <summary>Onda 5, Task 4: il foglio "A serie" del telefono registra una serie alla volta, mostra le serie del giorno e
/// precompila la prossima con l'ultima (fogli.html schermo 3). Il computer (LoadDayAsync/SaveAsync) non cambia.</summary>
public class CounterSeriesPhoneModeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 5, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly HabitNode Node = new() { Id = Guid.NewGuid(), HabitType = HabitType.Counter, Name = "Panca" };

    private sealed class Rig
    {
        public FakeCompletionService Completions { get; } = new();
        public FakeClock Clock { get; } = new(T0);
        public MetricDefinition Reps { get; } = new() { Id = Guid.NewGuid(), HabitNodeId = Node.Id, Name = "ripetizioni", Type = MetricType.Integer, SortOrder = 0 };
        public MetricDefinition Kg { get; } = new() { Id = Guid.NewGuid(), HabitNodeId = Node.Id, Name = "kg", Type = MetricType.Decimal, SortOrder = 1 };
        public CounterSeriesQuickAddViewModel Sut { get; }

        public Rig()
        {
            var metrics = new FakeMetricDefinitionService();
            metrics.Store[Reps.Id] = Reps;
            metrics.Store[Kg.Id] = Kg;
            Sut = new CounterSeriesQuickAddViewModel(Completions, metrics, new FakeReferenceData(), Clock,
                new FakeActiveTimerService(), new FakeHabitConfigService())
            {
                Node = Node,
                DayBoundary = DayBoundary.Utc,
                CompletionDate = T0.UtcDateTime.Date,
            };
        }

        /// <summary>Una registrazione già fatta (dal computer: più serie in una).</summary>
        public void Seed(DateTimeOffset at, params (long Reps, decimal Kg)[] sets)
        {
            var c = new Completion { Id = Guid.NewGuid(), HabitNodeId = Node.Id, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds() };
            var values = new List<CompletionValue>();
            for (var i = 0; i < sets.Length; i++)
            {
                values.Add(new CompletionValue { MetricDefinitionId = Reps.Id, SeriesIndex = i, ValueInteger = sets[i].Reps });
                values.Add(new CompletionValue { MetricDefinitionId = Kg.Id, SeriesIndex = i, ValueDecimal = sets[i].Kg });
            }
            c.Values = values;
            Completions.Store[c.Id] = c;
        }
    }

    private static string Summary(long reps, decimal kg) =>
        string.Format(CultureInfo.CurrentCulture, "{0} ripetizioni · {1:0.##} kg", reps, kg);

    [Fact]
    public async Task LoadPhoneSeries_lists_the_day_sets_in_order_and_prefills_the_last()
    {
        var rig = new Rig();
        rig.Seed(T0.AddHours(-2), (12, 30m), (10, 35m));   // dal computer: due serie in una registrazione
        rig.Seed(T0.AddHours(-1), (8, 40m));
        rig.Seed(T0.AddDays(-1), (99, 99m));                // ieri: non conta
        await rig.Sut.LoadMetricsAsync();

        await rig.Sut.LoadPhoneSeriesAsync();

        rig.Sut.TodayLoggedSets.Select(s => s.Number).Should().Equal(1, 2, 3);
        rig.Sut.TodayLoggedSets.Select(s => s.SummaryText).Should().Equal(Summary(12, 30m), Summary(10, 35m), Summary(8, 40m));
        rig.Sut.NextSetNumber.Should().Be(4);
        rig.Sut.Series[0].Cells[0].IntegerValue.Should().Be(8);
        rig.Sut.Series[0].Cells[1].DecimalValue.Should().Be(40m);
    }

    [Fact]
    public async Task LoadDay_of_the_computer_does_not_prefill()
    {
        var rig = new Rig();
        rig.Seed(T0.AddHours(-1), (8, 40m));
        await rig.Sut.LoadMetricsAsync();
        rig.Sut.Series[0].Cells[0].IntegerValue = 5;

        await rig.Sut.LoadDayAsync();

        rig.Sut.Series[0].Cells[0].IntegerValue.Should().Be(5, "il computer tiene quello che l'utente sta scrivendo");
        rig.Sut.TodayLoggedSets.Should().BeEmpty();
    }

    [Fact]
    public async Task RecordNextSet_writes_one_set_counts_on_and_keeps_the_values()
    {
        var rig = new Rig();
        rig.Seed(T0.AddHours(-2), (12, 30m));
        rig.Seed(T0.AddHours(-1), (10, 35m));
        await rig.Sut.LoadMetricsAsync();
        await rig.Sut.LoadPhoneSeriesAsync();
        rig.Sut.NextSetNumber.Should().Be(3);
        rig.Sut.Series[0].Cells[0].IntegerValue = 9;

        var ok = await rig.Sut.RecordNextSetAndContinueAsync();

        ok.Should().BeTrue();
        rig.Completions.LastValues.Should().NotBeNull();
        rig.Completions.LastValues!.Should().OnlyContain(v => v.SeriesIndex == 0, "una serie alla volta, una registrazione per serie");
        rig.Completions.LastValues!.Single(v => v.MetricDefinitionId == rig.Reps.Id).ValueInteger.Should().Be(9);
        rig.Completions.LastValues!.Single(v => v.MetricDefinitionId == rig.Kg.Id).ValueDecimal.Should().Be(35m);
        rig.Sut.NextSetNumber.Should().Be(4);
        rig.Sut.Series[0].Cells[0].IntegerValue.Should().Be(9, "la prossima parte da quella appena fatta");
        rig.Sut.Series[0].Cells[1].DecimalValue.Should().Be(35m);
        rig.Sut.TodayLoggedSets.Last().SummaryText.Should().Be(Summary(9, 35m));
    }

    [Fact]
    public async Task Two_sets_in_a_row_are_two_records()
    {
        var rig = new Rig();
        await rig.Sut.LoadMetricsAsync();
        await rig.Sut.LoadPhoneSeriesAsync();
        rig.Sut.Series[0].Cells[0].IntegerValue = 10;
        rig.Sut.Series[0].Cells[1].DecimalValue = 40m;

        (await rig.Sut.RecordNextSetAndContinueAsync()).Should().BeTrue();
        rig.Clock.Advance(TimeSpan.FromMinutes(2));
        (await rig.Sut.RecordNextSetAndContinueAsync()).Should().BeTrue();

        rig.Completions.Store.Should().HaveCount(2);
        rig.Sut.TodayLoggedSets.Select(s => s.Number).Should().Equal(1, 2);
        rig.Sut.NextSetNumber.Should().Be(3);
    }

    [Fact]
    public async Task An_empty_set_is_not_recorded()
    {
        var rig = new Rig();
        await rig.Sut.LoadMetricsAsync();
        await rig.Sut.LoadPhoneSeriesAsync();

        var ok = await rig.Sut.RecordNextSetAndContinueAsync();

        ok.Should().BeFalse();
        rig.Completions.Store.Should().BeEmpty();
        rig.Sut.ErrorMessage.Should().NotBeNull();
    }

    [Fact]
    public async Task RecordNextSet_cannot_run_twice_at_once()
    {
        var rig = new Rig();
        await rig.Sut.LoadMetricsAsync();
        await rig.Sut.LoadPhoneSeriesAsync();
        rig.Sut.Series[0].Cells[0].IntegerValue = 10;
        var gate = new TaskCompletionSource();
        rig.Completions.RecordGate = gate.Task;

        var first = rig.Sut.RecordNextSetAndContinueAsync();
        var second = rig.Sut.RecordNextSetAndContinueAsync();
        gate.SetResult();
        var results = await Task.WhenAll(first, second);

        rig.Completions.RecordCalls.Should().Be(1);
        results.Should().Equal(true, false);
    }

    [Fact]
    public async Task A_note_goes_with_its_set_and_is_cleared_for_the_next()
    {
        var rig = new Rig();
        await rig.Sut.LoadMetricsAsync();
        await rig.Sut.LoadPhoneSeriesAsync();
        rig.Sut.Series[0].Cells[0].IntegerValue = 10;
        rig.Sut.Notes = "spalla ok";

        await rig.Sut.RecordNextSetAndContinueAsync();

        rig.Completions.LastRecord!.Notes.Should().Be("spalla ok");
        rig.Sut.Notes.Should().BeNull();
    }
    // Review agy del Task 4: la guardia del doppio tocco resta accesa finché la rilettura delle serie non è finita,
    // sennò un secondo tocco in quella finestra registra un'altra serie col numero vecchio.
    [Fact]
    public async Task RecordNextSet_keeps_IsSaving_on_until_the_sets_are_reloaded()
    {
        var rig = new Rig();
        await rig.Sut.LoadMetricsAsync();
        rig.Sut.Series[0].Cells[0].IntegerValue = 10;
        var gate = new TaskCompletionSource();
        rig.Completions.ListGate = gate.Task;

        var first = rig.Sut.RecordNextSetAndContinueAsync();
        await Task.Delay(20);
        rig.Sut.IsSaving.Should().BeTrue("la rilettura è ancora in corso");
        (await rig.Sut.RecordNextSetAndContinueAsync()).Should().BeFalse("il secondo tocco non registra");

        gate.SetResult();
        (await first).Should().BeTrue();
        rig.Sut.IsSaving.Should().BeFalse();
        rig.Completions.RecordCalls.Should().Be(1);
        rig.Sut.NextSetNumber.Should().Be(2);
    }

    [Fact]
    public async Task RecordNextSet_saved_but_reload_failed_still_reports_saved_with_the_error()
    {
        var rig = new Rig();
        await rig.Sut.LoadMetricsAsync();
        rig.Sut.Series[0].Cells[0].IntegerValue = 10;
        var gate = new TaskCompletionSource();
        rig.Completions.ListGate = gate.Task;

        var task = rig.Sut.RecordNextSetAndContinueAsync();
        rig.Completions.NextException = new InvalidOperationException("boom");
        gate.SetResult();

        (await task).Should().BeTrue("la serie è registrata");
        rig.Sut.ErrorMessage.Should().NotBeNull();
        rig.Sut.IsSaving.Should().BeFalse();
    }
}

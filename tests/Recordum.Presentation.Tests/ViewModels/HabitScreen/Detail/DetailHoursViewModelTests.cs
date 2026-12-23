using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Charts;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Detail;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Detail;

/// <summary>A che ora del giorno.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class DetailHoursViewModelTests : IDisposable
{
    private readonly CultureScope _italian = new("it-IT");
    public void Dispose() => _italian.Dispose();

    private static readonly DateOnly Today = new(2026, 12, 22);
    private readonly FakeHourlyDistributionQueryService _hours = new();

    private static DetailSubject Subject() => new(
        new HabitNode { Id = Guid.NewGuid(), HabitType = HabitType.Action, NodeType = NodeType.Habit, Name = "h" }, null, DayBoundary.Utc, new DateOnly(2026, 1, 1), Today,
        ChartMeasures.Of(HabitType.Action, null, [], [], []), null);

    [Fact]
    public async Task Twenty_four_bars_and_the_usual_hour()
    {
        _hours.Buckets[7] = 12;
        _hours.Buckets[21] = 3;
        var vm = new DetailHoursViewModel(_hours);
        await vm.LoadAsync(Subject(), new DateOnly(2026, 11, 23));

        vm.Chart!.Kind.Should().Be(ChartKind.Bar);
        vm.Chart.Series.Single().Points.Select(p => (p.X, p.Y, p.Where, p.Reading)).Should().Equal((7, 12, "07:00–08:00", "12 volte"), (21, 3, "21:00–22:00", "3 volte"));
        vm.Chart.XAxis.Should().Match<ChartAxisModel>(a => a.From == 0 && a.To == 23);
        vm.Chart.XAxis.Ticks!.Select(t => (t.At, t.Text)).Should().Equal((0, "00:00"), (6, "06:00"), (12, "12:00"), (18, "18:00"));
        vm.Chart.YAxis.WholeNumbers.Should().BeTrue();
        vm.Caption.Should().Be("Di solito verso le 07:00.");
        _hours.LastRange.Should().Be((new DateOnly(2026, 11, 23), Today));
    }

    [Fact]
    public async Task The_last_hour_ends_at_midnight()
    {
        _hours.Buckets[23] = 1;
        var vm = new DetailHoursViewModel(_hours);
        await vm.LoadAsync(Subject(), Today);
        vm.Chart!.Series.Single().Points.Single().Should().Match<ChartPoint>(p => p.Where == "23:00–00:00" && p.Reading == "1 volta");
    }

    /// <summary>La stessa regola della testata: una volta sola non è un'abitudine, e chi registra verso le otto meno dieci non
    /// legge «verso le 07:00» sotto il grafico e «verso le 08:00» sopra.</summary>
    [Fact]
    public async Task The_usual_hour_is_the_one_the_head_says()
    {
        _hours.Buckets[8] = 1;
        var vm = new DetailHoursViewModel(_hours);
        await vm.LoadAsync(Subject(), Today);
        vm.Caption.Should().BeNull("una registrazione sola non dice a che ora si registra di solito");
        vm.Chart!.Summary.Should().BeEmpty();

        _hours.Buckets[8] = 2;
        _hours.Buckets[7] = 4;
        _hours.Minutes = [7 * 60 + 40, 7 * 60 + 45, 7 * 60 + 50, 7 * 60 + 55, 8 * 60 + 5, 8 * 60 + 10];
        await vm.LoadAsync(Subject(), Today);
        vm.Caption.Should().Be("Di solito verso le 08:00.");
    }

    [Fact]
    public async Task Hours_are_written_as_in_the_country()
    {
        using var _ = new CultureScope("en-US");
        _hours.Buckets[7] = 1;
        var vm = new DetailHoursViewModel(_hours);
        await vm.LoadAsync(Subject(), Today);
        vm.Chart!.XAxis.Ticks!.Select(t => t.Text.Replace('\u202f', ' ')).Should().Equal("12 AM", "6 AM", "12 PM", "6 PM");
    }

    [Fact]
    public async Task With_only_records_added_later_it_says_why_there_is_nothing()
    {
        var vm = new DetailHoursViewModel(_hours);
        await vm.LoadAsync(Subject(), Today);
        vm.Chart!.Series.Single().Points.Should().BeEmpty();
        vm.Chart.EmptyText.Should().Be("Nessun'ora in questo periodo: le registrazioni aggiunte dopo non ne hanno una.");
        vm.Caption.Should().BeNull();
    }
}

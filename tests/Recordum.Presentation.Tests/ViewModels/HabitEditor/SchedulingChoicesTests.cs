using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.HabitEditor.Sections;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitEditor;

/// <summary>Configura › Quando. «Mensile» si poteva scegliere e nessuna casella chiedeva i giorni: l'abitudine non era più
/// prevista, senza dirlo. Lo stesso scegliendo i giorni della settimana senza spuntarne uno; e quei giorni si leggevano in
/// inglese in tutte le lingue.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class SchedulingChoicesTests : IDisposable
{
    private readonly CultureScope _culture = new("it-IT");
    private readonly FakeHabitConfigService _configs = new();
    private readonly HabitNode _node = new() { Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Action };

    public void Dispose() => _culture.Dispose();

    private async Task<SchedulingSectionViewModel> OpenAsync(HabitConfig? config = null)
    {
        var sut = new SchedulingSectionViewModel(_configs);
        await sut.LoadAsync(_node, config ?? new HabitConfig { HabitNodeId = _node.Id });
        return sut;
    }

    private HabitConfig? Saved => _configs.Store.TryGetValue(_node.Id, out var c) ? c : null;

    [Fact]
    public async Task The_days_of_the_week_are_in_the_language_of_the_app()
        => (await OpenAsync()).DayOptions.Select(d => d.Label).Should().Equal("Lun", "Mar", "Mer", "Gio", "Ven", "Sab", "Dom");

    [Fact]
    public async Task Days_of_the_week_are_saved_when_there_is_one()
    {
        var sut = await OpenAsync();
        sut.ScheduleType = ScheduleType.SpecificDays;
        (sut.Status, sut.ErrorMessage).Should().Be((EditorStatus.Error, "Scegli almeno un giorno."));
        Saved.Should().BeNull("senza giorni non sarebbe mai prevista");

        sut.DayOptions[2].IsSelected = true;
        await Task.Delay(20);

        (Saved!.ScheduleType, Saved.ScheduleDaysJson).Should().Be((ScheduleType.SpecificDays, "[\"Wed\"]"));
        (sut.Status, sut.ErrorMessage).Should().Be((EditorStatus.Saved, null));
        sut.Summary.Should().Be("mer");
    }

    [Fact]
    public async Task Days_of_the_month_can_be_chosen()
    {
        var sut = await OpenAsync();
        sut.ScheduleType = ScheduleType.Monthly;
        (sut.Status, sut.ErrorMessage).Should().Be((EditorStatus.Error, "Scegli almeno un giorno."));
        sut.Summary.Should().Be("Nessun giorno scelto");
        Saved.Should().BeNull();
        sut.MonthDayOptions.Select(d => d.Label).Should().Equal(Enumerable.Range(1, 31).Select(d => $"{d}"));

        sut.MonthDayOptions[14].IsSelected = true;
        sut.MonthDayOptions[0].IsSelected = true;
        await Task.Delay(20);

        (Saved!.ScheduleType, Saved.ScheduleMonthlyDaysJson).Should().Be((ScheduleType.Monthly, "[1,15]"));
        sut.Status.Should().Be(EditorStatus.Saved);
        sut.Summary.Should().Be("Ogni mese, giorni 1, 15");
    }

    [Fact]
    public async Task Taking_the_last_day_away_says_so_and_keeps_what_was_saved()
    {
        var sut = await OpenAsync(new HabitConfig { ScheduleType = ScheduleType.Monthly, ScheduleMonthlyDaysJson = "[10]" });
        sut.MonthDayOptions.Where(d => d.IsSelected).Select(d => d.Label).Should().Equal("10");

        sut.MonthDayOptions[9].IsSelected = false;
        await Task.Delay(20);
        (sut.Status, sut.ErrorMessage).Should().Be((EditorStatus.Error, "Scegli almeno un giorno."));
        Saved.Should().BeNull();

        sut.MonthDayOptions[19].IsSelected = true;
        await Task.Delay(20);
        Saved!.ScheduleMonthlyDaysJson.Should().Be("[20]");
        sut.Status.Should().Be(EditorStatus.Saved);
    }

    [Fact]
    public async Task Shorter_months_are_explained_when_they_matter()
    {
        var sut = await OpenAsync(new HabitConfig { ScheduleType = ScheduleType.Monthly, ScheduleMonthlyDaysJson = "[1,28]" });
        sut.MonthDaysHelp.Should().BeNull("il 28 c'è sempre");

        var raised = new List<string?>();
        sut.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        sut.MonthDayOptions[30].IsSelected = true;

        sut.MonthDaysHelp.Should().Be("Nei mesi più corti i giorni che non ci sono si saltano.");
        raised.Should().Contain(nameof(SchedulingSectionViewModel.MonthDaysHelp));
    }

    [Fact]
    public async Task A_custom_schedule_was_every_day_and_reads_so()
    {
        var sut = await OpenAsync(new HabitConfig { ScheduleType = ScheduleType.Custom });

        sut.ScheduleType.Should().Be(ScheduleType.Daily);
        sut.Summary.Should().Be("Ogni giorno");
        sut.AvailableScheduleTypes.Should().Equal(ScheduleType.Daily, ScheduleType.SpecificDays, ScheduleType.WeeklyX,
            ScheduleType.EveryXDays, ScheduleType.Monthly, ScheduleType.Free);
        Saved.Should().BeNull("aprire non scrive");
    }
}

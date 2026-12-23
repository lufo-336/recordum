using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Plugins.Contracts.Events;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels;

/// <summary>Cambiare «Inizio della giornata» nelle Impostazioni vale subito nelle schermate aperte: alle due di notte, con
/// l'inizio alle quattro, oggi è ancora ieri.</summary>
public class DayStartChangeTests
{
    private static readonly DateTimeOffset TwoAtNight = new(2026, 12, 22, 2, 0, 0, TimeSpan.Zero);
    private static readonly DayBoundary FromFour = new(TimeZoneInfo.Utc, new TimeOnly(4, 0));

    private static async Task Eventually(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(2);
        while (!condition() && DateTime.UtcNow < until) await Task.Delay(10);
    }

    private static async Task<(HabitScreenRig Rig, FakeResetTimeResolver Resets)> OpenHabitAsync()
    {
        var resets = new FakeResetTimeResolver();
        var rig = HabitScreenViewModelFactory.CreateRig(TwoAtNight, resetTimes: resets);
        var id = Guid.NewGuid();
        rig.Nodes.Store[id] = new HabitNode
        {
            Id = id, NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "Corsa", Color = "#3f9fe0",
            CreatedAt = TwoAtNight.UtcDateTime.AddDays(-30),
        };
        await rig.Vm.LoadAsync(id);
        rig.Vm.SelectedDay.Should().Be(new DateOnly(2026, 12, 22));
        return (rig, resets);
    }

    [Fact]
    public async Task The_home_moves_to_the_new_today()
    {
        var bus = new FakeEventBus();
        var resets = new FakeResetTimeResolver();
        var home = new HomeViewModel(new FakeHabitTreeQueryService(), new FakeHabitNodeService(), new FakePurgeService(),
            events: bus, clock: new FakeClock(TwoAtNight), resetTimes: resets);
        await home.LoadCommand.ExecuteAsync(null);
        home.SelectedDay.Should().Be(new DateOnly(2026, 12, 22));

        resets.Boundary = FromFour;
        bus.Publish(new AppDayStartChangedPayload("04:00"));
        await Task.Yield();

        home.SelectedDay.Should().Be(new DateOnly(2026, 12, 21));
    }

    [Fact]
    public async Task An_open_habit_moves_too()
    {
        var (rig, resets) = await OpenHabitAsync();

        resets.Boundary = FromFour;
        rig.Bus.Publish(new AppDayStartChangedPayload("04:00"));
        await Eventually(() => rig.Vm.SelectedDay == new DateOnly(2026, 12, 21));

        rig.Vm.CurrentDay.Should().Be(new DateOnly(2026, 12, 21));
        rig.Vm.SelectedDay.Should().Be(new DateOnly(2026, 12, 21));
    }

    [Fact]
    public async Task A_text_being_written_stays_where_it_is()
    {
        var (rig, resets) = await OpenHabitAsync();
        rig.Vm.DayNote.Text = "a metà";

        resets.Boundary = FromFour;
        rig.Bus.Publish(new AppDayStartChangedPayload("04:00"));
        await Task.Delay(50);

        rig.Vm.DayNote.Text.Should().Be("a metà");
        rig.Vm.SelectedDay.Should().Be(new DateOnly(2026, 12, 22), "si sposta solo quando non si sta scrivendo");
    }

    [Fact]
    public void With_no_habit_open_nothing_happens()
    {
        var rig = HabitScreenViewModelFactory.CreateRig(TwoAtNight);

        var act = () => rig.Bus.Publish(new AppDayStartChangedPayload("04:00"));

        act.Should().NotThrow();
        rig.Vm.HasNode.Should().BeFalse();
    }
}

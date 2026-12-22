using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen;

/// <summary>La colonna Dettaglio nella schermata dell'abitudine: chi la apre la paga, chi non la apre no.</summary>
public sealed class DettaglioWiringTests
{
    private readonly HabitScreenRig _rig = HabitScreenViewModelFactory.CreateRig(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));

    private Guid Habit(HabitType type = HabitType.Action)
    {
        var id = Guid.NewGuid();
        _rig.Nodes.Store[id] = new HabitNode { Id = id, NodeType = NodeType.Habit, HabitType = type, Name = "h", Color = "#112233", CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        return id;
    }

    [Fact]
    public async Task Opening_a_habit_does_not_read_a_column_nobody_opened()
    {
        await _rig.Vm.LoadAsync(Habit());
        _rig.Vm.ShowDettaglio.Should().BeFalse();
        _rig.Series.Asked.Should().BeEmpty();

        _rig.Vm.ToggleColumnCommand.Execute(HabitColumn.Dettaglio);
        _rig.Vm.ShowDettaglio.Should().BeTrue();
        _rig.Series.Asked.Should().ContainSingle();
        _rig.Vm.Detail.ShowTrend.Should().BeTrue();
    }

    [Fact]
    public async Task Another_habit_with_the_column_open_is_read_once()
    {
        var (first, second) = (Habit(), Habit());
        await _rig.Vm.LoadAsync(first);
        _rig.Vm.ToggleColumnCommand.Execute(HabitColumn.Dettaglio);
        _rig.Series.Asked.Clear();
        await _rig.Vm.LoadAsync(second);
        _rig.Series.Asked.Select(a => a.Habit).Should().Equal(second);
    }

    [Fact]
    public async Task A_habit_that_brings_the_column_back_does_not_read_the_one_before()
    {
        var (open, closed) = (Habit(), Habit());
        await _rig.Vm.LoadAsync(open);
        _rig.Vm.ToggleColumnCommand.Execute(HabitColumn.Dettaglio);
        await _rig.Vm.LoadAsync(closed);
        _rig.Vm.ToggleColumnCommand.Execute(HabitColumn.Dettaglio);   // qui la chiude, e la sua scelta resta sua
        _rig.Vm.ToggleColumnCommand.Execute(HabitColumn.Configura);
        _rig.Bus.Publish(new Recordum.Plugins.Contracts.Events.CompletionRecordedPayload(Guid.NewGuid(), closed, default));
        _rig.Series.Asked.Clear();
        await _rig.Vm.LoadAsync(open);
        _rig.Vm.ShowDettaglio.Should().BeTrue();
        _rig.Series.Asked.Select(a => a.Habit).Should().Equal(open);
    }

    [Fact]
    public async Task A_group_does_not_have_the_column()
    {
        var id = Guid.NewGuid();
        _rig.Nodes.Store[id] = new HabitNode { Id = id, NodeType = NodeType.Group, Name = "g", Color = "#112233" };
        await _rig.Vm.LoadAsync(Habit());
        _rig.Vm.ToggleColumnCommand.Execute(HabitColumn.Dettaglio);
        await _rig.Vm.LoadAsync(id);
        _rig.Vm.ShowDettaglio.Should().BeFalse();
    }

    [Fact]
    public async Task Set_a_goal_opens_configure_on_its_section()
    {
        await _rig.Vm.LoadAsync(Habit());
        _rig.Vm.ToggleColumnCommand.Execute(HabitColumn.Dettaglio);
        _rig.Vm.Detail.SetGoalCommand.Execute(null);
        _rig.Vm.ShowConfigura.Should().BeTrue();
        _rig.Vm.Editor.Goal.IsExpanded.Should().BeTrue();
    }
}

using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Goals;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitEditor.Sections;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitBuilder;

[Collection(ProcessGlobalCultureCollection.Name)]
public class GoalBrickViewModelTests
{
    private static readonly Guid Node = Guid.NewGuid();

    [Fact]
    public void Starts_without_a_goal_and_a_new_one_is_for_each_day()
    {
        var vm = new GoalBrickViewModel();
        (vm.HasGoal, vm.Target, vm.IsAvailable, vm.AsksDays).Should().Be((false, null, false, false));
        vm.Period.Should().Be(GoalPeriodChoice.EachDay, "«2 l» vuol dire al giorno: «da sempre» lo raggiungerebbe una volta sola");
    }

    [Fact]
    public void Build_returns_null_when_goal_is_off()
    {
        new GoalBrickViewModel { HasGoal = false, Target = 2m }.Build(Node, "Acqua").Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public void Build_returns_null_when_target_is_missing_or_not_positive(int? target)
    {
        var vm = new GoalBrickViewModel { HasGoal = true, Target = target };
        vm.Build(Node, "Acqua").Should().BeNull();
        vm.IsComplete.Should().BeFalse();
    }

    [Fact]
    public void Build_binds_the_habit_name_and_what_the_goal_counts()
    {
        var field = Guid.NewGuid();
        var vm = new GoalBrickViewModel { HasGoal = true, Target = 2m, Measure = new GoalMeasure(field, "Quanta", "l", "l") };
        var goal = vm.Build(Node, "Acqua")!;
        goal.Name.Should().Be("Acqua");           // CR9: mai literal hardcoded
        (goal.HabitNodeId, goal.MetricDefinitionId, goal.TargetValue).Should().Be((Node, field, 2m));
        new GoalBrickViewModel { HasGoal = true, Target = 5m }.Build(Node, "Flessioni")!.MetricDefinitionId.Should().BeNull("conta le volte");
    }

    [Theory]
    [InlineData(GoalPeriodChoice.EachDay, 7, GoalPeriodType.Rolling, 1)]
    [InlineData(GoalPeriodChoice.LastDays, 14, GoalPeriodType.Rolling, 14)]
    [InlineData(GoalPeriodChoice.AllTime, 7, GoalPeriodType.Open, null)]
    public void The_period_is_written_as_configura_writes_it(GoalPeriodChoice period, int days, GoalPeriodType type, int? rolling)
    {
        var vm = new GoalBrickViewModel { HasGoal = true, Target = 2m, Name = "  Settimana  ", Period = period, Days = days };
        var goal = vm.Build(Node, "Acqua")!;
        (goal.Name, goal.PeriodType, goal.RollingDays).Should().Be(("Settimana", type, rolling));
        vm.AsksDays.Should().Be(period == GoalPeriodChoice.LastDays);
        vm.IsComplete.Should().BeTrue();
    }

    [Theory]
    [InlineData(GoalPeriodType.Rolling, 1, GoalPeriodChoice.EachDay, 7)]
    [InlineData(GoalPeriodType.Rolling, 14, GoalPeriodChoice.LastDays, 14)]
    [InlineData(GoalPeriodType.Rolling, null, GoalPeriodChoice.LastDays, null)]
    [InlineData(GoalPeriodType.Open, null, GoalPeriodChoice.AllTime, 7)]
    [InlineData(GoalPeriodType.Fixed, null, GoalPeriodChoice.AllTime, 7)]   // le due date restano a Configura
    public void A_loaded_goal_shows_its_period(GoalPeriodType type, int? rolling, GoalPeriodChoice period, int? days)
    {
        var vm = new GoalBrickViewModel();
        vm.Load(3m, "Estate", type, rolling);
        (vm.HasGoal, vm.Target, vm.Name, vm.Period, vm.Days).Should().Be((true, 3m, "Estate", period, days));
        vm.IsComplete.Should().Be(days is not null);
    }

    /// <summary>Mentre si scrive «14» la casella passa da «1»: la scelta non deve saltare a «Ogni giorno» e portarsela via.</summary>
    [Fact]
    public void Typing_the_days_never_changes_the_period()
    {
        var vm = new GoalBrickViewModel { HasGoal = true, Target = 2m, Period = GoalPeriodChoice.LastDays };
        vm.Days = 1;
        vm.Period.Should().Be(GoalPeriodChoice.LastDays);
        vm.Days = null;
        (vm.Period, vm.IsComplete).Should().Be((GoalPeriodChoice.LastDays, false));
        vm.Days = 0;
        vm.IsComplete.Should().BeFalse();
        vm.Days = 14;
        vm.IsComplete.Should().BeTrue();
    }

    [Fact]
    public void The_unit_beside_the_target_follows_the_number_and_the_measure()
    {
        using var _ = new CultureScope("it-IT");
        var vm = new GoalBrickViewModel { HasGoal = true, Target = 1m };
        vm.TargetUnit.Should().Be("volta");
        vm.Target = 5m;
        vm.TargetUnit.Should().Be("volte");
        vm.Measure = new GoalMeasure(Guid.NewGuid(), "Pagine", null, null);
        vm.TargetUnit.Should().Be("Pagine", "un campo senza unità si dice col suo nome");
        vm.Measure = new GoalMeasure(Guid.NewGuid(), "Quanta", "l", "l");
        vm.TargetUnit.Should().Be("l");
    }

    [Fact]
    public void Any_change_raises_Changed()
    {
        var vm = new GoalBrickViewModel();
        var raised = 0;
        vm.Changed += (_, _) => raised++;
        vm.HasGoal = true;
        vm.Target = 3m;
        vm.Name = "n";
        vm.Period = GoalPeriodChoice.LastDays;
        vm.Days = 3;
        raised.Should().Be(5);
    }

    [Fact]
    public void Turning_availability_off_forces_HasGoal_off_so_the_draft_never_carries_an_orphaned_goal()
    {
        var vm = new GoalBrickViewModel { IsAvailable = true, HasGoal = true, Target = 4m };
        vm.IsAvailable = false;
        vm.HasGoal.Should().BeFalse();
    }
}

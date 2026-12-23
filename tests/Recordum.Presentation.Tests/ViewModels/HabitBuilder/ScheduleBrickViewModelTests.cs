using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitBuilder;

public class ScheduleBrickViewModelTests
{
    [Fact]
    public void Defaults_match_seed_shape()
    {
        var vm = new ScheduleBrickViewModel();
        vm.ScheduleType.Should().Be(ScheduleType.Daily);
        vm.StreakMode.Should().Be(StreakMode.Daily);
        vm.StreakRecovery.Should().Be(StreakRecovery.GraceDay);
        vm.IsExpanded.Should().BeFalse();
        vm.Days.Should().HaveCount(7);
    }

    [Fact]
    public void ApplyTo_writes_specific_days_in_scheduling_section_format()
    {
        var vm = new ScheduleBrickViewModel { ScheduleType = ScheduleType.SpecificDays };
        vm.Days.Single(d => d.DayKey == "Mon").IsSelected = true;
        vm.Days.Single(d => d.DayKey == "Fri").IsSelected = true;
        var cfg = new HabitConfig();
        vm.ApplyTo(cfg);
        cfg.ScheduleType.Should().Be(ScheduleType.SpecificDays);
        cfg.ScheduleDaysJson.Should().Be("""["Mon","Fri"]""");
    }

    [Fact]
    public void Days_of_the_month_need_one_and_reach_the_config()
    {
        var vm = new ScheduleBrickViewModel { ScheduleType = ScheduleType.Monthly };
        vm.AvailableScheduleTypes.Should().Contain(ScheduleType.Monthly).And.NotContain(ScheduleType.Custom);
        vm.IsComplete.Should().BeFalse("senza giorni non sarebbe mai prevista");
        vm.MonthDays.Should().HaveCount(31);

        var raised = 0;
        vm.Changed += (_, _) => raised++;
        vm.MonthDays[30].IsSelected = true;
        vm.MonthDays[0].IsSelected = true;
        raised.Should().BeGreaterThan(0, "l'anteprima e il pulsante Crea seguono la scelta");
        vm.IsComplete.Should().BeTrue();
        vm.MonthDaysHelp.Should().Be(Strings.Editor_Schedule_MonthDays_Help);

        var cfg = new HabitConfig { ScheduleDaysJson = "[\"Mon\"]" };
        vm.ApplyTo(cfg);
        (cfg.ScheduleType, cfg.ScheduleMonthlyDaysJson, cfg.ScheduleDaysJson).Should().Be((ScheduleType.Monthly, "[1,31]", null));

        vm.ScheduleType = ScheduleType.Daily;
        vm.ApplyTo(cfg);
        cfg.ScheduleMonthlyDaysJson.Should().BeNull("un altro programma non si porta dietro i giorni del mese");
    }

    [Fact]
    public void ApplyTo_clears_fields_of_other_schedule_types()
    {
        var vm = new ScheduleBrickViewModel { ScheduleType = ScheduleType.WeeklyX, WeeklyTarget = 3 };
        var cfg = new HabitConfig { ScheduleDaysJson = "[\"Mon\"]", ScheduleEveryXDays = 2 };
        vm.ApplyTo(cfg);
        cfg.ScheduleWeeklyTarget.Should().Be(3);
        cfg.ScheduleDaysJson.Should().BeNull();
        cfg.ScheduleEveryXDays.Should().BeNull();
    }

    [Fact]
    public void Any_change_raises_Changed_and_updates_Summary()
    {
        var vm = new ScheduleBrickViewModel();
        var raised = 0;
        vm.Changed += (_, _) => raised++;
        var before = vm.Summary;
        vm.StreakRecovery = StreakRecovery.None;
        raised.Should().BeGreaterThan(0);
        vm.Summary.Should().NotBe(before);
    }

    [Fact]
    public void Summary_localizes_streak_mode_and_recovery_instead_of_the_raw_enum_name()
    {
        // F0-11: never show a raw enum name — Occurrences.ToString() would read "Occurrences", the
        // localized label reads "By occurrences" (Strings.HabitBuilder_StreakMode_Occurrences), so a
        // regression back to StreakMode.ToString() fails this even under the default (EN) culture.
        var vm = new ScheduleBrickViewModel { StreakMode = StreakMode.Occurrences, StreakRecovery = StreakRecovery.Retroactive };
        vm.Summary.Should().Contain(Strings.HabitBuilder_StreakMode_Occurrences);
        vm.Summary.Should().Contain(Strings.HabitBuilder_Recovery_Retroactive);
    }

    [Fact]
    public void Streak_tolerance_reaches_the_config_and_is_bounded_like_configura()
    {
        var vm = new ScheduleBrickViewModel();
        var cfg = new HabitConfig();
        vm.ApplyTo(cfg);
        cfg.StreakToleranceMinutes.Should().BeNull();

        vm.StreakToleranceMinutes = 90;
        vm.IsComplete.Should().BeTrue();
        vm.ApplyTo(cfg);
        cfg.StreakToleranceMinutes.Should().Be(90);

        vm.StreakToleranceMinutes = 0;
        vm.IsComplete.Should().BeFalse();
        vm.StreakToleranceMinutes = 1441;
        vm.IsComplete.Should().BeFalse();
    }

    [Fact]
    public void Free_summary_is_not_daily()
    {
        var vm = new ScheduleBrickViewModel
        {
            StreakToleranceMinutes = 0, // nascosta con Free: non deve bloccare
            ScheduleType = ScheduleType.Free,
        };

        vm.AvailableScheduleTypes.Should().Contain(ScheduleType.Free);
        vm.IsFree.Should().BeTrue();
        vm.ShowStreakControls.Should().BeFalse();
        vm.HelpText.Should().Be(Strings.Schedule_Free_Help);
        vm.Summary.Should().NotBe(Strings.HabitBuilder_Schedule_Daily);
        vm.Summary.Should().Be(Strings.Schedule_Free_Short);
        vm.IsComplete.Should().BeTrue();
    }
}

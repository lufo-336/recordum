using System.Globalization;
using FluentAssertions;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitBuilder;

[Collection(ProcessGlobalCultureCollection.Name)]
public class SessionBrickViewModelTests : IDisposable
{
    private readonly CultureInfo? _previousCulture = Strings.Culture;

    // I segmenti di partenza nascono nella lingua dell'app ("Work"/"Lavoro"): senza fissarla queste prove passavano solo in inglese.
    public SessionBrickViewModelTests() => Strings.Culture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose() => Strings.Culture = _previousCulture;

    [Fact]
    public void Defaults_have_no_session_and_are_unavailable()
    {
        var vm = new SessionBrickViewModel();
        vm.HasSession.Should().BeFalse();
        vm.Segments.Should().BeEmpty();
        vm.IsAvailable.Should().BeFalse();
    }

    [Fact]
    public void Enabling_session_seeds_work_and_rest()
    {
        var vm = new SessionBrickViewModel();
        vm.HasSession = true;
        vm.Segments.Select(s => (s.Name, s.IsRest)).Should()
            .Equal(("Work", false), ("Rest", true));
    }

    [Fact]
    public void Disabling_session_clears_the_seeded_segments()
    {
        var vm = new SessionBrickViewModel { HasSession = true };
        vm.Segments.Should().NotBeEmpty();

        vm.HasSession = false;

        vm.Segments.Should().BeEmpty();
    }

    [Fact]
    public void AddSegmentCommand_appends_an_empty_row()
    {
        var vm = new SessionBrickViewModel { HasSession = true };
        var before = vm.Segments.Count;

        vm.AddSegmentCommand.Execute(null);

        vm.Segments.Should().HaveCount(before + 1);
    }

    [Fact]
    public void RemoveSegmentCommand_removes_the_given_row()
    {
        var vm = new SessionBrickViewModel { HasSession = true };
        var row = vm.Segments[0];

        vm.RemoveSegmentCommand.Execute(row);

        vm.Segments.Should().NotContain(row);
    }

    [Fact]
    public void Any_change_raises_Changed()
    {
        var vm = new SessionBrickViewModel();
        var raised = 0;
        vm.Changed += (_, _) => raised++;

        vm.HasSession = true;
        vm.AddSegmentCommand.Execute(null);

        raised.Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public void Turning_availability_off_forces_HasSession_off_so_the_draft_never_carries_orphaned_segments()
    {
        var vm = new SessionBrickViewModel { IsAvailable = true, HasSession = true };

        vm.IsAvailable = false;

        vm.HasSession.Should().BeFalse();
        vm.Segments.Should().BeEmpty();
    }

    [Fact]
    public void A_session_without_a_named_interval_is_incomplete()
    {
        var vm = new SessionBrickViewModel { HasSession = true };
        vm.IsComplete.Should().BeTrue();

        foreach (var row in vm.Segments) row.Name = " ";

        vm.IsComplete.Should().BeFalse();
    }
}

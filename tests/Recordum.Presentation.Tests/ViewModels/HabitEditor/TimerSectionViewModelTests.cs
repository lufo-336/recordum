using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.HabitEditor.Sections;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitEditor;

public class TimerSectionViewModelTests
{
    private readonly FakeHabitConfigService _configs = new();
    private readonly HabitNode _node = new() { Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Counter };

    private TimerSectionViewModel CreateSut()
    {
        var sut = new TimerSectionViewModel(_configs);
        sut.LoadAsync(_node, new HabitConfig { Id = Guid.NewGuid(), HabitNodeId = _node.Id }).GetAwaiter().GetResult();
        return sut;
    }

    [Fact]
    public async Task Enabling_integrated_timer_persists()
    {
        var sut = CreateSut();
        sut.HasIntegratedTimer = true;
        await Task.Delay(20);
        _configs.Store[_node.Id].HasIntegratedTimer.Should().BeTrue();
    }

    /// <summary>Con la spunta e nessuna modalità il cronometro non compariva: chi lo accendeva non vedeva cambiare niente.</summary>
    [Fact]
    public async Task Turning_the_timer_on_gives_a_stopwatch_straight_away()
    {
        var sut = CreateSut();
        sut.TimerMode.Should().BeNull();

        sut.HasIntegratedTimer = true;
        await Task.Delay(20);

        sut.TimerMode.Should().Be(TimerMode.Stopwatch);
        _configs.Store[_node.Id].TimerMode.Should().Be(TimerMode.Stopwatch);
    }

    [Fact]
    public async Task Turning_the_timer_off_and_on_keeps_its_mode()
    {
        var sut = CreateSut();
        await sut.AddSegmentCommand.ExecuteAsync(null);
        sut.TimerMode = TimerMode.Session;
        sut.HasIntegratedTimer = true;
        sut.HasIntegratedTimer = false;
        sut.HasIntegratedTimer = true;
        await Task.Delay(20);

        sut.TimerMode.Should().Be(TimerMode.Session);
        _configs.Store[_node.Id].TimerMode.Should().Be(TimerMode.Session);
    }

    /// <summary>Gli intervalli messi da parte ricordano la loro modalità: da spento è quella che si rilegge, ma comanda la scelta a schermo.</summary>
    [Fact]
    public async Task Turning_the_timer_on_saves_the_mode_on_screen()
    {
        var sut = CreateSut();
        sut.TimerMode = TimerMode.Stopwatch;
        await Task.Delay(20);
        _configs.Store[_node.Id].TimerMode = TimerMode.Session;

        sut.HasIntegratedTimer = true;
        await Task.Delay(20);

        (sut.TimerMode, _configs.Store[_node.Id].TimerMode).Should().Be((TimerMode.Stopwatch, TimerMode.Stopwatch));
    }

    /// <summary>Il conto alla rovescia e il «cronometro principale» non sono mai esistiti oltre la scelta: il tempo saliva e basta.
    /// Si dice quello che l'abitudine fa, senza riscrivere ciò che è salvato.</summary>
    [Theory]
    [InlineData(TimerMode.Countdown)]
    [InlineData(TimerMode.Primary)]
    public async Task A_mode_that_never_worked_reads_as_the_stopwatch_it_is(TimerMode saved)
    {
        var sut = new TimerSectionViewModel(_configs);
        await sut.LoadAsync(_node, new HabitConfig { Id = Guid.NewGuid(), HabitNodeId = _node.Id, HasIntegratedTimer = true, TimerMode = saved });
        await Task.Delay(20);

        sut.TimerMode.Should().Be(TimerMode.Stopwatch);
        _configs.Store.Should().BeEmpty("aprire Configura non salva niente");
    }

    [Fact]
    public async Task The_first_segment_completes_the_interval_timer_that_was_waiting_for_it()
    {
        var sut = CreateSut();
        sut.TimerMode = TimerMode.Session;
        sut.Status.Should().Be(EditorStatus.Error);

        await sut.AddSegmentCommand.ExecuteAsync(null);

        _configs.Store[_node.Id].TimerMode.Should().Be(TimerMode.Session);
        _configs.Store[_node.Id].SessionBaseTimer.Should().BeTrue();
        sut.Status.Should().Be(EditorStatus.Saved);
        sut.ErrorMessage.Should().BeNull();
    }

    [Fact]
    public async Task Without_its_last_segment_the_interval_timer_goes_back_to_a_stopwatch()
    {
        var sut = CreateSut();
        await sut.AddSegmentCommand.ExecuteAsync(null);
        await sut.AddSegmentCommand.ExecuteAsync(null);
        sut.TimerMode = TimerMode.Session;

        await sut.RemoveSegmentCommand.ExecuteAsync(sut.Segments[0]);
        sut.TimerMode.Should().Be(TimerMode.Session);
        await sut.RemoveSegmentCommand.ExecuteAsync(sut.Segments[0]);
        await Task.Delay(20);

        sut.TimerMode.Should().Be(TimerMode.Stopwatch);
        _configs.Store[_node.Id].TimerMode.Should().Be(TimerMode.Stopwatch);
    }

    [Fact]
    public async Task Session_mode_without_segments_is_error()
    {
        var sut = CreateSut();
        sut.TimerMode = TimerMode.Session;
        await Task.Delay(20);
        sut.Status.Should().Be(EditorStatus.Error);
        _configs.Store.TryGetValue(_node.Id, out _).Should().BeFalse();
    }

    [Fact]
    public async Task Session_mode_with_segments_sets_SessionBaseTimer_and_persists()
    {
        var sut = CreateSut();
        await sut.AddSegmentCommand.ExecuteAsync(null);

        sut.TimerMode = TimerMode.Session;
        await Task.Delay(20);

        _configs.Store[_node.Id].TimerMode.Should().Be(TimerMode.Session);
        _configs.Store[_node.Id].SessionBaseTimer.Should().BeTrue();
        sut.Status.Should().Be(EditorStatus.Saved);
    }

    [Fact]
    public async Task AddSegmentCommand_appends_to_collection_and_service()
    {
        var sut = CreateSut();
        await sut.AddSegmentCommand.ExecuteAsync(null);
        sut.Segments.Should().HaveCount(1);
        _configs.Segments.Should().HaveCount(1);
    }

    [Fact]
    public async Task RemoveSegmentCommand_removes_from_collection_and_service()
    {
        var sut = CreateSut();
        await sut.AddSegmentCommand.ExecuteAsync(null);
        var row = sut.Segments[0];

        await sut.RemoveSegmentCommand.ExecuteAsync(row);

        sut.Segments.Should().BeEmpty();
        _configs.Segments.Should().BeEmpty();
    }

    [Fact]
    public async Task Renaming_segment_calls_UpdateSegmentAsync()
    {
        var sut = CreateSut();
        await sut.AddSegmentCommand.ExecuteAsync(null);
        var row = sut.Segments[0];

        row.Name = "Work";
        await Task.Delay(20);

        _configs.Segments.Single().Name.Should().Be("Work");
    }

    /// <summary>Un'astinenza ha il suo orologio: il timer non lo usava nessuna delle sue schermate.</summary>
    [Fact]
    public void IsApplicable_only_for_Counter()
    {
        var sut = new TimerSectionViewModel(_configs);
        sut.IsApplicable(NodeType.Habit, HabitType.Counter).Should().BeTrue();
        sut.IsApplicable(NodeType.Habit, HabitType.Resistance).Should().BeFalse();
        sut.IsApplicable(NodeType.Habit, HabitType.Action).Should().BeFalse();
        sut.IsApplicable(NodeType.Habit, HabitType.Journal).Should().BeFalse();
        sut.IsApplicable(NodeType.Habit, HabitType.State).Should().BeFalse();
        sut.IsApplicable(NodeType.Group, null).Should().BeFalse();
    }
}

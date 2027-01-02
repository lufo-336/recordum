using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Recordum.Plugins.Contracts.Events;
using Xunit;

namespace Recordum.Data.Tests.Integration;

public class HabitNodeUpdateEventTests
{
    [Fact]
    public async Task UpdateAsync_publishes_HabitUpdated_once_after_the_commit()
    {
        await using var fx = new DbFixture();
        var bus = new RecordingEventBus();
        var svc = new HabitNodeService(fx.Factory, fx.Clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, bus);
        var id = await svc.CreateAsync(new Old.HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "A" });

        await svc.UpdateAsync(id, n => n.Name = "B");

        var published = bus.Published.OfType<HabitUpdatedPayload>().ToList();
        Assert.Single(published);
        Assert.Equal(id, published[0].HabitNodeId);
    }

    private static Old.HabitNode Node(string name, Guid? parent = null, NodeType type = NodeType.Habit) =>
        new() { NodeType = type, HabitType = type == NodeType.Habit ? HabitType.Action : null, Name = name, ParentId = parent };

    [Fact]
    public async Task Being_born_moved_archived_and_restored_is_announced_too()
    {
        // Un gruppo aperto mostra le sue figlie: senza un annuncio resta com'era quando si è aperto.
        await using var fx = new DbFixture();
        var bus = new RecordingEventBus();
        var svc = new HabitNodeService(fx.Factory, fx.Clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, bus);

        var group = await svc.CreateAsync(Node("Mattina", type: NodeType.Group));
        var id = await svc.CreateAsync(Node("A"));
        Assert.Equal([group, id], bus.Published.OfType<HabitCreatedPayload>().Select(p => p.HabitNodeId));

        await svc.MoveAsync(id, group);
        await svc.MoveAndReorderAsync(id, group, null, placeAfter: true);
        await svc.SetArchivedAsync(id, archived: true);
        await svc.SetArchivedAsync(id, archived: true);   // già archiviata: non è successo niente
        await svc.SetArchivedAsync(id, archived: false);
        await svc.SoftDeleteAsync(id);
        await svc.RestoreAsync(id);
        Assert.Equal(5, bus.Published.OfType<HabitMovedPayload>().Count(p => p.HabitNodeId == id));
        Assert.Empty(bus.Published.OfType<HabitUpdatedPayload>());   // la Home rilegge tutto a ogni HabitUpdated: qui lo fa già da sé
    }

    [Fact]
    public async Task Trashing_a_group_announces_every_habit_that_goes_with_it()
    {
        await using var fx = new DbFixture();
        var bus = new RecordingEventBus();
        var svc = new HabitNodeService(fx.Factory, fx.Clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, bus);
        var group = await svc.CreateAsync(Node("Mattina", type: NodeType.Group));
        var child = await svc.CreateAsync(Node("A", group));
        var other = await svc.CreateAsync(Node("B"));

        await svc.SoftDeleteAsync(group);
        await svc.SoftDeleteAsync(group);   // già nel cestino

        var gone = bus.Published.OfType<HabitDeletedPayload>().Select(p => p.HabitNodeId).ToList();
        Assert.Equal(2, gone.Count);
        Assert.Contains(group, gone);
        Assert.Contains(child, gone);
        Assert.DoesNotContain(other, gone);
    }

    [Fact]
    public async Task A_habit_made_in_the_creator_is_announced_like_the_others()
    {
        await using var fx = new DbFixture();
        var bus = new RecordingEventBus();

        var id = await new ComposedHabitService(fx.Factory, bus).CreateComposedHabitAsync(new(Node("A"), null, Core.Content.HabitContent.Empty));

        Assert.Equal(id, Assert.Single(bus.Published.OfType<HabitCreatedPayload>()).HabitNodeId);
    }
}

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Data.Tests.Fixtures;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Mapping;

public class ActiveTimerMappingTests
{
    [Fact]
    public async Task ActiveTimer_unique_constraint_on_habit_node_id_rejects_duplicate()
    {
        await using var fx = new DbFixture();
        await using var db = await fx.Factory.CreateDbContextAsync();
        var habit = HabitRecipe.Tally().AddTo(db);
        db.AddRunningTimer(habit.Id, fx.Clock.UtcNow);
        db.AddRunningTimer(habit.Id, fx.Clock.UtcNow.AddMinutes(1));

        var act = async () => await db.SaveChangesAsync();
        await act.Should().ThrowAsync<DbUpdateException>();
    }
}

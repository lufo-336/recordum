using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Services;

namespace Recordum.Core.Tests.Services;

public sealed class DayIntensityTests
{
    [Theory]
    [InlineData(HabitType.Action)]
    [InlineData(HabitType.Journal)]
    [InlineData(HabitType.Resistance)]
    public void Done_is_full(HabitType type) => DayIntensity.Step(type, 1, 5).Should().Be(4);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(25, 1)]
    [InlineData(26, 2)]
    [InlineData(75, 3)]
    [InlineData(100, 4)]
    [InlineData(0, 1)]     // un giorno registrato si vede anche a zero
    public void A_quantity_compares_with_the_best_day(int value, int step)
        => DayIntensity.Step(HabitType.Counter, value, 100).Should().Be(step);

    [Fact]
    public void A_counter_with_no_best_day_is_still_recorded() => DayIntensity.Step(HabitType.Counter, 0, 0).Should().Be(1);

    [Fact]
    public void A_state_reads_its_place_on_the_scale()
    {
        DayIntensity.Step(HabitType.State, 0, 7, scaleFraction: 0m).Should().Be(1, "«nessun dolore» è una registrazione");
        DayIntensity.Step(HabitType.State, 5, 5, scaleFraction: 0.5m).Should().Be(2, "il massimo del mese non c'entra");
        DayIntensity.Step(HabitType.State, 10, 10, scaleFraction: 1m).Should().Be(4);
    }
}

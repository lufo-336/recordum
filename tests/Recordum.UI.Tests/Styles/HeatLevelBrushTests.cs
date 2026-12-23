using System.Globalization;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using FluentAssertions;
using Recordum.UI.Converters;
using Xunit;

namespace Recordum.UI.Tests.Styles;

/// <summary>I cinque gradini delle mappe: la cella vuota, poi il colore dell'abitudine al 25/50/75/100 % sul fondo della variante.</summary>
public sealed class HeatLevelBrushTests
{
    private const string Habit = "#2F7FC1";

    private static Color Of(object? step, ThemeVariant variant, string? hex = Habit) =>
        ((ISolidColorBrush)new HeatLevelBrushConverter().Convert([step, hex, variant], typeof(IBrush), null, CultureInfo.InvariantCulture)!).Color;

    [AvaloniaTheory]
    [InlineData("Light", new[] { "#F4F3F1", "#CBDFF0", "#97BFE0", "#639FD0", "#2F7FC1" })]
    [InlineData("Dark", new[] { "#2A2A28", "#253949", "#285071", "#2C6899", "#2F7FC1" })]
    public void Five_steps_of_the_colour_of_the_habit(string variant, string[] ramp)
        => Enumerable.Range(0, 5).Select(i => Of(i, variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light)).Should().Equal(ramp.Select(Color.Parse));

    [AvaloniaFact]
    public void Anything_else_is_the_empty_cell()
    {
        var empty = Of(0, ThemeVariant.Light);
        foreach (var other in new object?[] { -1, 5, 99, null, "3", 2.0 }) Of(other, ThemeVariant.Light).Should().Be(empty);
        Of(3, ThemeVariant.Light, "blu").Should().Be(empty, "un colore rotto non inventa una mappa");
    }
}

using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;

namespace Recordum.Core.Tests.Services;

/// <summary>I passi si sommano, il peso si legge.</summary>
public sealed class MeasureRulesTests
{
    private static UnitOfMeasure Unit(string code, bool official = true) => new() { Id = Guid.NewGuid(), Code = code, IsOfficial = official };

    [Fact]
    public void A_scale_is_read() => MeasureRules.Of(MetricType.Integer, hasScale: true, null).Should().Be(MeasureNature.Reads);

    [Fact]
    public void Kilos_are_read_even_if_they_are_a_quantity() => MeasureRules.Of(MetricType.Decimal, false, Unit("kg")).Should().Be(MeasureNature.Reads);

    [Theory]
    [InlineData("km")]
    [InlineData("steps")]
    [InlineData("pages")]
    [InlineData("reps")]
    public void What_accumulates_adds_up(string code) => MeasureRules.Of(MetricType.Decimal, false, Unit(code)).Should().Be(MeasureNature.Adds);

    [Fact]
    public void Time_adds_up_whatever_its_unit() => MeasureRules.Of(MetricType.Seconds, false, Unit("minutes")).Should().Be(MeasureNature.Adds);

    [Fact]
    public void A_bare_number_adds_up() => MeasureRules.Of(MetricType.Integer, false, null).Should().Be(MeasureNature.Adds);

    [Fact]
    public void Of_a_made_up_unit_nobody_knows() => MeasureRules.Of(MetricType.Decimal, false, Unit("kg", official: false)).Should().Be(MeasureNature.Both);
}

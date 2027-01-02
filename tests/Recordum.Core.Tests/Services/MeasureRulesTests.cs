using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;

namespace Recordum.Core.Tests.Services;

/// <summary>I passi si sommano, il peso si legge.</summary>
public sealed class MeasureRulesTests
{
    private static UnitOfMeasure Unit(string code, MeasureNature nature = MeasureNature.Adds) => new() { Id = Guid.NewGuid(), Code = code, Nature = nature };

    [Fact]
    public void A_scale_is_read() => MeasureRules.Of(MetricType.Integer, hasScale: true, null).Should().Be(MeasureNature.Reads);

    [Fact]
    public void A_unit_says_it_for_its_numbers() => MeasureRules.Of(MetricType.Decimal, false, Unit("battiti", MeasureNature.Reads)).Should().Be(MeasureNature.Reads);

    [Theory]
    [InlineData("km")]
    [InlineData("steps")]
    [InlineData("pages")]
    [InlineData("reps")]
    public void What_accumulates_adds_up(string code) => MeasureRules.Of(MetricType.Decimal, false, Unit(code)).Should().Be(MeasureNature.Adds);

    [Fact]
    public void Time_adds_up_whatever_its_unit() => MeasureRules.Of(MetricType.Seconds, false, Unit("minutes", MeasureNature.Reads)).Should().Be(MeasureNature.Adds);

    [Fact]
    public void A_bare_number_adds_up() => MeasureRules.Of(MetricType.Integer, false, null).Should().Be(MeasureNature.Adds);

    /// <summary>Chi inventa un'unità non risponde a nessuna domanda: si somma, come un numero nudo.</summary>
    [Fact]
    public void A_made_up_unit_adds_up() => MeasureRules.Of(MetricType.Decimal, false, new UnitOfMeasure { Code = "kg" }).Should().Be(MeasureNature.Adds);
}

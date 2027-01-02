using System.Reflection;
using FluentAssertions;
using Recordum.Core.Models;
using Recordum.Data.Bridge;
using Xunit;

namespace Recordum.Data.Tests.Bridge;

/// <summary>Le copie fra le righe e le forme vecchie: una proprietà aggiunta da una parte sola, o senza la sua copia, qui è rossa.</summary>
public sealed class BridgeMapsTests
{
    private static readonly Type[] Shapes =
        [.. typeof(Old.HabitNode).Assembly.GetTypes().Where(t => t.Namespace == "Recordum.Core.Bridge" && RowOf(t) is not null)];

    /// <summary>Le sole che viaggiano in un verso: le riempie chi legge, e per salvare non contano.</summary>
    private static readonly string[] OnlyRead = ["Completion.Values", "Completion.Segments"];

    /// <summary>Le sole che la riga non ha più: il cronometro lo dice il contenuto.</summary>
    private static readonly string[] OnlyOld =
    [
        "HabitConfig.HasIntegratedTimer", "HabitConfig.TimerMode", "HabitConfig.TimerTargetSeconds", "HabitConfig.TimerAutoPrompt", "HabitConfig.RestTimerSeconds",
        "HabitConfig.SessionBaseTimer", "HabitConfig.SessionCountdownSeconds", "HabitConfig.SessionRepeatCount",
    ];

    /// <summary>Le sole che nella riga hanno un nome nuovo.</summary>
    private static string Renamed(string property) => property switch { "MetricDefinitionId" => "ElementId", "ElementId" => "MetricDefinitionId", _ => property };

    public static TheoryData<string> Names() => new(Shapes.Select(t => t.Name).Order(StringComparer.Ordinal));

    [Fact]
    public void There_are_seven_shapes() => Shapes.Should().HaveCount(7);

    [Theory]
    [MemberData(nameof(Names))]
    public void A_row_and_its_old_shape_have_the_same_values(string name)
    {
        var (old, row) = Pair(name);
        Values(old).Select(p => $"{p.PropertyType} {(p.Name == "MetricDefinitionId" ? Renamed(p.Name) : p.Name)}").Should().BeEquivalentTo(Values(row).Select(p => $"{p.PropertyType} {p.Name}"));
        old.GetProperties().Where(p => !IsValue(p)).Select(p => $"{name}.{p.Name}").Should().BeSubsetOf(OnlyRead);
        OnlyOld.Where(p => p.StartsWith(name + ".", StringComparison.Ordinal)).Should().BeSubsetOf(old.GetProperties().Select(p => $"{name}.{p.Name}"));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_value_is_copied_both_ways(string name)
    {
        var (old, row) = Pair(name);
        AssertCopied(row, old);
        AssertCopied(old, row);
    }

    [Fact]
    public void What_was_loaded_with_a_recording_comes_along()
    {
        var row = new Completion { Values = [new() { ValueInteger = 3 }, new() { ValueInteger = 5 }], Segments = [new() { SegmentIndex = 2 }] };

        var old = row.ToOld();

        old.Values.Select(v => v.ValueInteger).Should().Equal(3, 5);
        old.Segments.Should().ContainSingle().Which.SegmentIndex.Should().Be(2);
    }

    /// <summary>Una proprietà alla volta: arriva lei e nient'altro cambia, così si vede anche una copia scambiata fra due dello stesso tipo.</summary>
    private static void AssertCopied(Type from, Type to)
    {
        var copy = typeof(BridgeMaps).GetMethod("CopyTo", BindingFlags.Static | BindingFlags.Public, [from, to]);
        copy.Should().NotBeNull($"manca la copia da {from} a {to}");
        foreach (var p in Values(from))
        {
            var source = Activator.CreateInstance(from)!;
            var sample = Sample(Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType);
            sample.Should().NotBe(p.GetValue(source), "un valore di partenza non proverebbe niente");
            p.SetValue(source, sample);

            var target = copy!.Invoke(null, [source, Activator.CreateInstance(to)])!;

            foreach (var q in Values(from))
                (to.GetProperty(q.Name) ?? to.GetProperty(Renamed(q.Name)))!.GetValue(target).Should().Be(q.GetValue(source), $"{from.FullName}.{q.Name}, avendo cambiato solo {p.Name}");
        }
    }

    private static object Sample(Type t) => t switch
    {
        _ when t == typeof(Guid) => new Guid("11111111-2222-3333-4444-555555555555"),
        _ when t == typeof(string) => "un valore",
        _ when t == typeof(bool) => true,
        _ when t == typeof(int) => 7,
        _ when t == typeof(long) => 7L,
        _ when t == typeof(decimal) => 7.5m,
        _ when t == typeof(DateTime) => new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
        _ when t == typeof(TimeOnly) => new TimeOnly(4, 30),
        _ when t.IsEnum => Enum.GetValues(t).GetValue(Enum.GetValues(t).Length - 1)!,
        _ => throw new NotSupportedException(t.ToString()),
    };

    private static (Type Old, Type Row) Pair(string name)
    {
        var old = Shapes.Single(t => t.Name == name);
        return (old, RowOf(old)!);
    }

    private static Type? RowOf(Type old) => old.Assembly.GetType("Recordum.Core.Models." + old.Name);

    private static PropertyInfo[] Values(Type t) =>
        [.. t.GetProperties().Where(p => IsValue(p) && !(t.Namespace == "Recordum.Core.Bridge" && OnlyOld.Contains($"{t.Name}.{p.Name}")))];

    private static bool IsValue(PropertyInfo p) => p.PropertyType.IsValueType || p.PropertyType == typeof(string);
}

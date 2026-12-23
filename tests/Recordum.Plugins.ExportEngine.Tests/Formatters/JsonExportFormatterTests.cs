using System.Text;
using System.Text.Json;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.ExtensionPoints;
using Recordum.Plugins.ExportEngine.Formatters;

namespace Recordum.Plugins.ExportEngine.Tests.Formatters;

public sealed class JsonExportFormatterTests
{
    private static string Text() => Encoding.UTF8.GetString(new JsonExportFormatter().Write(SampleModel.Data()).Document);

    [Fact]
    public void Identity_and_format()
    {
        var f = new JsonExportFormatter();
        Assert.Equal(WellKnownExtensionPoints.ExportFormat, f.PointId);
        Assert.Equal("io.recordum.export-engine", f.PluginId);
        Assert.Equal(ExportFormat.Json, f.Format);
        Assert.True(f.CanFormat(ExportFormat.Json));
        Assert.False(f.CanFormat(ExportFormat.Csv));
    }

    [Fact]
    public void It_says_what_it_is_and_in_which_version()
    {
        // Chi scrive un programma fra due anni deve sapere quale forma sta leggendo.
        using var doc = JsonDocument.Parse(Text());
        var root = doc.RootElement;
        Assert.Equal(["format", "version"], root.EnumerateObject().Take(2).Select(p => p.Name));
        Assert.Equal("recordum-export", root.GetProperty("format").GetString());
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        Assert.Equal("library", root.GetProperty("subject").GetString());
        Assert.Equal("2026-11-23", root.GetProperty("from").GetString());
        Assert.Equal("2026-12-22T18:30:00+01:00", root.GetProperty("generated_at").GetString());
        Assert.Equal(2, root.GetProperty("habits").GetArrayLength());
    }

    [Fact]
    public void Every_value_keeps_its_number_unit_and_set()
    {
        using var doc = JsonDocument.Parse(Text());
        var habit = doc.RootElement.GetProperty("habits")[0];
        Assert.Equal("counter", habit.GetProperty("habit_type").GetString());
        var row = habit.GetProperty("completions")[0];
        Assert.Equal("2026-12-20", row.GetProperty("day").GetString());
        Assert.Equal("spalla ok", row.GetProperty("note").GetString());
        var value = row.GetProperty("values")[0];
        Assert.Equal((62.5m, "kg", "Riscaldamento"), (value.GetProperty("value").GetDecimal(), value.GetProperty("unit").GetString(), value.GetProperty("series_name").GetString()));
        Assert.Equal("Massimale", habit.GetProperty("summary").GetProperty("goal_name").GetString());
    }

    [Fact]
    public void Periods_have_their_seconds_and_say_whether_they_are_open()
    {
        using var doc = JsonDocument.Parse(Text());
        var periods = doc.RootElement.GetProperty("habits")[1].GetProperty("periods");
        Assert.Equal((18 * 86400L, false), (periods[0].GetProperty("duration_seconds").GetInt64(), periods[0].GetProperty("open").GetBoolean()));
        Assert.Equal(JsonValueKind.Null, periods[1].GetProperty("ended_at").ValueKind);
        Assert.Equal((4 * 3600 + 1800L, true), (periods[1].GetProperty("duration_seconds").GetInt64(), periods[1].GetProperty("open").GetBoolean()));
    }

    [Fact]
    public void Accents_are_letters_and_pictures_stay_out()
    {
        var text = Text();
        Assert.Contains("Panca è", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(SampleModel.Pixel), text, StringComparison.Ordinal);
        Assert.DoesNotContain("heatmap", text, StringComparison.Ordinal);
        Assert.DoesNotContain("reading", text, StringComparison.Ordinal);
        Assert.Contains("lago.jpg", text, StringComparison.Ordinal);
    }
}

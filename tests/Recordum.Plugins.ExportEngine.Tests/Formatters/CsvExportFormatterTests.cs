using System.Text;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Export;
using Recordum.Plugins.ExportEngine.Formatters;

namespace Recordum.Plugins.ExportEngine.Tests.Formatters;

public sealed class CsvExportFormatterTests
{
    private static byte[] Write(char separator, params ExportCell[] cells)
    {
        var model = SampleModel.Read(SampleModel.Bench);
        return new CsvExportFormatter().Write(model with
        {
            Reading = model.Reading! with { Sheet = new ExportSheet(separator, ["Abitudine", "Valore"], [cells]) },
        }).Document;
    }

    /// <summary>La riga dei dati, senza il segno iniziale e le intestazioni.</summary>
    private static string Row(char separator, params ExportCell[] cells)
        => Encoding.UTF8.GetString(Write(separator, cells))[1..].Split("\r\n", 2)[1];

    [Fact]
    public void It_opens_in_the_spreadsheet_with_accents_and_columns()
    {
        Assert.Equal(ExportFormat.Csv, new CsvExportFormatter().Format);
        var bytes = Write(';', new("Caffè", true), new("7,5"));
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);   // senza, Excel legge «CaffÃ¨»
        Assert.Equal("Abitudine;Valore\r\nCaffè;7,5\r\n", Encoding.UTF8.GetString(bytes)[1..]);
        Assert.Equal("Caffè,7.5\r\n", Row(',', new("Caffè", true), new("7.5")));
    }

    [Fact]
    public void Text_with_separators_quotes_or_lines_stays_in_its_cell()
    {
        Assert.Equal("\"a;b\";\"disse \"\"ciao\"\"\"\r\n", Row(';', new("a;b", true), new("disse \"ciao\"", true)));
        Assert.Equal("\"uno\ndue\";a,b\r\n", Row(';', new("uno\ndue", true), new("a,b", true)));
    }

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+39 333")]
    [InlineData("-latte")]
    [InlineData("@casa")]
    [InlineData("\tx")]
    public void Words_never_run_as_a_formula(string text)
        => Assert.StartsWith("'" + text, Row(';', new ExportCell(text, true), new ExportCell("")).Trim('"'), StringComparison.Ordinal);

    [Fact]
    public void A_negative_number_stays_a_number() => Assert.Equal(";-5\r\n", Row(';', new ExportCell(""), new ExportCell("-5")));
}

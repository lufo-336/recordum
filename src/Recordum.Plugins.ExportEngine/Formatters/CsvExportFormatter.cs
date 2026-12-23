using System.Text;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Export;

namespace Recordum.Plugins.ExportEngine.Formatters;

/// <summary>La tabella per il foglio di calcolo, come lo apre quello dell'utente: il separatore del suo paese, e il segno
/// iniziale senza cui Excel sbaglia le lettere accentate.</summary>
public sealed class CsvExportFormatter : ExportFormatterBase
{
    public override ExportFormat Format => ExportFormat.Csv;

    public override ExportOutput Write(ExportModel model)
    {
        var sheet = Reading(model).Sheet ?? throw new ArgumentException("CSV lays out ExportReading.Sheet.", nameof(model));
        var sb = new StringBuilder("\uFEFF");
        sb.AppendJoin(sheet.Separator, sheet.Headers.Select(h => Quote(h, sheet.Separator))).Append("\r\n");
        foreach (var row in sheet.Rows)
            sb.AppendJoin(sheet.Separator, row.Select(c => Quote(c.IsText ? Harmless(c.Value) : c.Value, sheet.Separator))).Append("\r\n");
        return ExportOutput.Single(Encoding.UTF8.GetBytes(sb.ToString()));
    }

    /// <summary>Una cella che comincia così il foglio di calcolo la esegue: «=…» in una nota sarebbe una formula, e «-latte»
    /// un errore. L'apostrofo davanti è il modo in cui si scrive «questo è testo».</summary>
    private static string Harmless(string s) => s.Length > 0 && s[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + s : s;

    private static string Quote(string s, char separator) => s.AsSpan().ContainsAny([separator, '"', '\n', '\r'])
        ? "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
        : s;
}

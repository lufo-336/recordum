using System.Globalization;
using System.Text;
using Recordum.Core.Enums;

namespace Recordum.Presentation.Services;

/// <summary>Il nome che si propone per un documento esportato: quello dell'abitudine e il giorno, in una forma che
/// Windows, Linux e macOS accettano tutti (il file può finire su una chiavetta o in una cartella condivisa).</summary>
public static class ExportFileName
{
    private const string Forbidden = "\\/:*?\"<>|";

    /// <summary>Su Linux un nome tiene 255 byte, e un'emoji di famiglia ne occupa 25: si conta in byte.</summary>
    private const int MaxSubjectBytes = 160;

    public static string For(string? subject, DateOnly day, ExportFormat format)
    {
        var name = Clean(subject ?? "");
        return string.Create(CultureInfo.InvariantCulture, $"{(name.Length == 0 ? "Recordum" : name)} {day:yyyy-MM-dd}{Extension(format)}");
    }

    public static string Extension(ExportFormat format) => format switch
    {
        ExportFormat.Pdf => ".pdf",
        ExportFormat.Html => ".html",
        ExportFormat.Markdown => ".md",
        ExportFormat.Json => ".json",
        _ => ".csv",
    };

    /// <summary>Su Linux il selettore restituisce il nome come lo si è scritto: senza estensione il file non si aprirebbe
    /// con un doppio clic. Il nome allungato qui non è quello per cui il sistema ha chiesto «sostituire?»: se c'è già, si
    /// prende il primo libero.</summary>
    public static string WithExtension(string path, ExportFormat format, Func<string, bool> exists)
    {
        var typed = Path.GetExtension(path).TrimStart('.');
        if (typed.Length is > 0 and <= 8 && typed.All(char.IsAsciiLetterOrDigit) && typed.Any(char.IsAsciiLetter)) return path;
        var extension = Extension(format);
        var free = path + extension;
        for (var n = 2; exists(free); n++) free = $"{path} ({n}){extension}";
        return free;
    }

    private static string Clean(string subject)
    {
        var plain = string.Concat(subject.Select(c => char.IsControl(c) || Forbidden.Contains(c, StringComparison.Ordinal) ? ' ' : c));
        // Un punto in testa nasconde il file su Linux, uno in coda Windows lo toglie.
        plain = string.Join(' ', plain.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '.');
        var kept = new StringBuilder();
        var bytes = 0;
        var elements = StringInfo.GetTextElementEnumerator(plain);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            bytes += Encoding.UTF8.GetByteCount(element);
            if (bytes > MaxSubjectBytes) break;
            kept.Append(element);
        }
        return kept.ToString().TrimEnd(' ', '.');
    }
}

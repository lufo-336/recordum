using System.Globalization;

namespace Recordum.Presentation.Formatting;

/// <summary>Cercare come scrive una persona: senza badare alle maiuscole né agli accenti («caffe» trova «Caffè»).</summary>
public static class TextSearch
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    /// <summary>Vero se <paramref name="typed"/> sta in uno dei testi. Niente di scritto trova tutto.</summary>
    public static bool Finds(string? typed, params ReadOnlySpan<string?> texts)
    {
        if (string.IsNullOrWhiteSpace(typed)) return true;
        var wanted = typed.Trim();
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        foreach (var text in texts)
            if (text is not null && compare.IndexOf(text, wanted, Loose) >= 0) return true;
        return false;
    }
}

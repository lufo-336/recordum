namespace Recordum.Data.Backup;

/// <summary>
/// Compares Recordum schema versions ("major.minor", e.g. "2.10") numerically per component, so
/// "2.10" is correctly newer than "2.7" (a naive string/float compare gets this wrong). Used by the
/// restore compatibility guard to reject a backup whose schema is newer than the running build can read.
/// </summary>
internal static class SchemaVersionGuard
{
    /// <summary>Il primo schema con le abitudini fatte di elementi: quelli prima sono delle versioni di prova.</summary>
    public const string FirstSupported = "3.0";

    /// <summary>True if <paramref name="candidate"/> is a strictly newer schema than <paramref name="current"/>. One that is missing or unreadable is older than all.</summary>
    public static bool IsNewer(string? candidate, string? current) => Compare(candidate, current) > 0;

    /// <summary>Lo schema di una versione di prova, di prima che le abitudini fossero fatte di elementi (3.0): non si aggiorna e non si ripristina. Uno che non si
    /// legge non è di prova, è guasto.</summary>
    public static bool IsTrial(string schema) => Parse(schema).Major is 1 or 2;

    internal static int Compare(string? a, string? b)
    {
        var (aMaj, aMin) = Parse(a);
        var (bMaj, bMin) = Parse(b);
        return aMaj != bMaj ? aMaj.CompareTo(bMaj) : aMin.CompareTo(bMin);
    }

    private static (int Major, int Minor) Parse(string? version)
    {
        var parts = (version ?? string.Empty).Split('.');
        _ = int.TryParse(parts.ElementAtOrDefault(0), out var major);
        _ = int.TryParse(parts.ElementAtOrDefault(1), out var minor);
        return (major, minor);
    }
}

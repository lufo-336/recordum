namespace Recordum.Core.Recordings;

/// <summary>Un tempo fatto di più pezzi (gli intervalli di una sessione) di cui si corregge solo il totale.</summary>
public static class TimeShares
{
    /// <summary>La differenza va all'ultimo pezzo; se togliendo non basta si risale, e nessuno scende sotto zero.</summary>
    /// <param name="seconds">Almeno uno.</param>
    public static int[] Correct(IReadOnlyList<int> seconds, int total)
    {
        ArgumentNullException.ThrowIfNull(seconds);
        ArgumentOutOfRangeException.ThrowIfNegative(total);
        int[] next = [.. seconds];
        var missing = total - next.Sum();
        if (missing >= 0) next[^1] += missing;
        for (var i = next.Length - 1; i >= 0 && missing < 0; i--)
        {
            var taken = Math.Min(next[i], -missing);
            (next[i], missing) = (next[i] - taken, missing + taken);
        }
        return next;
    }
}

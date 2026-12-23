using System.Reflection;

namespace Recordum.Presentation.Services;

/// <summary>Versione e commit di questa build. Li scrive l'SDK in <see cref="AssemblyInformationalVersionAttribute"/>
/// ("1.0.0+8f86b45f…"): leggerli non lancia processi e funziona anche dove <c>git</c> non c'è, cioè da ogni utente.</summary>
public sealed record AppBuild(string Version, string? Commit)
{
    private const int ShortCommitLength = 8;

    // L'assembly di Presentation, non quello d'ingresso: su Android l'assembly d'ingresso è null.
    public static AppBuild Current { get; } =
        Parse(typeof(AppBuild).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    public static AppBuild Parse(string? informationalVersion)
    {
        if (string.IsNullOrWhiteSpace(informationalVersion)) return new AppBuild("0.0.0", null);
        var plus = informationalVersion.IndexOf('+', StringComparison.Ordinal);
        if (plus < 0) return new AppBuild(informationalVersion, null);
        var commit = informationalVersion[(plus + 1)..];
        return new AppBuild(informationalVersion[..plus],
            commit.Length == 0 ? null : commit[..Math.Min(ShortCommitLength, commit.Length)]);
    }
}

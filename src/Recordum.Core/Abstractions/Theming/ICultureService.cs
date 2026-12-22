using System.Globalization;
using Recordum.Core.Enums;

namespace Recordum.Core.Abstractions.Theming;

/// <summary>
/// Holds and persists the two culture choices. Mirrors <see cref="IAppFontService"/>, with one
/// difference that shapes the whole feature: there is no <c>Changed</c> event, because neither choice
/// can be applied to a running process — the .resx strings are resolved when the XAML loads, and the
/// visual tree's language comes from a metadata default that WPF allows to be overridden once. Both
/// take effect at the next start, and the Settings screen says so.
/// </summary>
public interface ICultureService
{
    /// <summary>Which .resx the UI strings come from.</summary>
    AppCulture Language { get; }

    /// <summary>Which culture formats dates and numbers — and therefore which decimal separator the
    /// numeric fields accept.</summary>
    AppCulture Format { get; }

    /// <summary>True while the saved choices would read differently from what the process started with: the only case in
    /// which "restart to see it" is worth saying. Choosing by name what the system already speaks changes nothing.</summary>
    bool RestartNeeded { get; }

    /// <summary>The culture a format choice stands for. <see cref="AppCulture.System"/> is the operating system's own, not
    /// the one currently applied to the process.</summary>
    CultureInfo ResolveFormat(AppCulture choice);

    ValueTask InitializeAsync(CancellationToken ct = default);

    ValueTask SetLanguageAsync(AppCulture culture, CancellationToken ct = default);

    ValueTask SetFormatAsync(AppCulture culture, CancellationToken ct = default);
}

using System.Globalization;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Tests.Fixtures;

/// <summary>La lingua dell'app fissata per la durata di un test e poi rimessa com'era. Tocca stato di processo: chi lo usa
/// sta in <see cref="ProcessGlobalCultureCollection"/>.</summary>
internal sealed class CultureScope : IDisposable
{
    private readonly CultureInfo? _strings = Strings.Culture;
    private readonly CultureInfo _current = CultureInfo.CurrentCulture;
    private readonly CultureInfo _ui = CultureInfo.CurrentUICulture;

    public CultureScope(string name)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        Strings.Culture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    public void Dispose()
    {
        Strings.Culture = _strings;
        CultureInfo.CurrentCulture = _current;
        CultureInfo.CurrentUICulture = _ui;
    }
}

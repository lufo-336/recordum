using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Recordum.Presentation.Services;
using Recordum.UI.Services.Null;

namespace Recordum.UI.Tests.Fixtures;

/// <summary>Doppi headless per le astrazioni di piattaforma che <c>AddRecordumPhoneShell</c> lascia ad
/// <c>AndroidHead</c> (onda 5, Task 10): i test su <c>net10.0</c> li registrano esplicitamente al posto
/// della testa Android senza rimettere <c>Null*</c> dentro la shell del telefono.</summary>
public static class PhoneTestDoubles
{
    public static IServiceCollection AddPhoneTestDoubles(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IClipboard, NullClipboard>();
        services.TryAddSingleton<ICameraCapture, NullCameraCapture>();
        services.TryAddSingleton<IFolderPicker, NullFolderPicker>();
        return services;
    }
}

/// <summary>Gli appunti di un telefono che non c'è: si può scrivere, non succede niente.</summary>
public sealed class NullClipboard : IClipboard
{
    public void SetText(string text) { }
}

using System.Globalization;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Theming;
using Recordum.Core.Enums;

namespace Recordum.Presentation.Services;

/// <summary>
/// Persists the two culture choices (AppSettings <c>ui.language</c> and <c>ui.format</c>). Mirrors
/// <see cref="AppFontService"/>, minus the change event: neither choice can be applied to a running
/// process, so there is nothing for a listener to do — the startup reads them once and Settings tells the user the
/// change lands at the next start.
/// <para>Built before the startup overwrites the process cultures, so what it captures is the operating system's
/// choice: without it, "same as the system" would describe whatever the app is running with.</para>
/// </summary>
public sealed class CultureService : ICultureService
{
    private const string LanguageKey = "ui.language";
    private const string FormatKey = "ui.format";
    private readonly IAppSettingService _settings;
    private readonly CultureInfo _systemLanguage;
    private readonly CultureInfo _systemFormat;
    private (AppCulture Language, AppCulture Format) _running;
    private bool _initialized;

    public CultureService(IAppSettingService settings) : this(settings, CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture)
    {
    }

    internal CultureService(IAppSettingService settings, CultureInfo systemLanguage, CultureInfo systemFormat)
    {
        _settings = settings;
        _systemLanguage = systemLanguage;
        _systemFormat = systemFormat;
    }

    public AppCulture Language { get; private set; } = AppCulture.System;

    public AppCulture Format { get; private set; } = AppCulture.System;

    public bool RestartNeeded =>
        !Equals(CultureResolution.Resolve(Language, _systemLanguage), CultureResolution.Resolve(_running.Language, _systemLanguage))
        || !Equals(ResolveFormat(Format), ResolveFormat(_running.Format));

    public CultureInfo ResolveFormat(AppCulture choice) => CultureResolution.Resolve(choice, _systemFormat);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        if (_initialized) return;
        _initialized = true;
        Language = (await _settings.GetEnumAsync<AppCulture>(LanguageKey, ct)) ?? AppCulture.System;
        Format = (await _settings.GetEnumAsync<AppCulture>(FormatKey, ct)) ?? AppCulture.System;
        _running = (Language, Format);
    }

    public async ValueTask SetLanguageAsync(AppCulture culture, CancellationToken ct = default)
    {
        if (Language == culture) return;
        Language = culture;
        await _settings.SetEnumAsync(LanguageKey, culture, ct);
    }

    public async ValueTask SetFormatAsync(AppCulture culture, CancellationToken ct = default)
    {
        if (Format == culture) return;
        Format = culture;
        await _settings.SetEnumAsync(FormatKey, culture, ct);
    }
}

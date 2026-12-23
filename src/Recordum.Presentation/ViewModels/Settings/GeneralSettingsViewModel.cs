using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Theming;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Settings;

/// <summary>"General" settings category: the app-wide start of the day (AppSetting daily_reset_time,
/// HH:mm) and the two culture knobs (F0-6). Culture lives here rather than under Appearance because it
/// changes how the app <em>behaves</em> — which strings it reads, how it writes dates, and which
/// decimal separator its numeric fields accept — not how it looks.</summary>
public sealed partial class GeneralSettingsViewModel : ObservableObject
{
    internal const string DailyResetTimeKey = "daily_reset_time";
    private const string DefaultDayStart = "00:00";
    private readonly IAppSettingService _settings;
    private readonly ICultureService _cultures;
    private readonly IClock _clock;
    private readonly IEventBus? _events;
    private readonly SequentialWrites _writes;
    private string? _savedDayStart = DefaultDayStart;   // null: l'ultima non è stata salvata, e riscriverla la riprova
    private bool _loading;

    public GeneralSettingsViewModel(IAppSettingService settings, ICultureService cultures, IClock clock, IEventBus? events = null)
    {
        (_settings, _cultures, _clock, _events) = (settings, cultures, clock, events);
        _writes = new SequentialWrites(failed =>
        {
            SaveFailed = failed;
            OnPropertyChanged(nameof(RestartNeeded));
        });
    }

    [ObservableProperty] private string _dailyResetTime = DefaultDayStart;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DayStartError))]
    private bool _hasError;

    /// <summary>Che cosa scrivere, quando l'ora non si capisce; null quando va bene.</summary>
    public string? DayStartError => HasError ? HourText.NotUnderstood : null;

    /// <summary>Which .resx the UI reads. Separate from <see cref="RegionalFormat"/> the way Windows
    /// separates them: an Italian user who wants the app in English still writes 2,5.</summary>
    [ObservableProperty] private AppCulture _uiLanguage;

    /// <summary>Which culture formats dates and numbers, and therefore which decimal separator the
    /// numeric fields accept (W2V-17c).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormatPreview))]
    private AppCulture _regionalFormat;

    /// <summary>Le scelte si vedono solo riavviando, e solo se cambierebbero qualcosa.</summary>
    public bool RestartNeeded => _cultures.RestartNeeded;

    /// <summary>L'ultima scelta non è stata salvata.</summary>
    [ObservableProperty] private bool _saveFailed;

    /// <summary>L'ultima scrittura partita da una scelta: le proprietà non si possono attendere.</summary>
    public Task PendingWrite => _writes.Pending;

    /// <summary>A worked example of the selected format, updated as the choice moves. A label
    /// reading "2,5" states a fact without saying what it is a fact about; this names both the date and
    /// the decimal number, in the culture being chosen, using the person's own today.</summary>
    public string FormatPreview
    {
        get
        {
            var culture = _cultures.ResolveFormat(RegionalFormat);
            var today = TimeZoneInfo.ConvertTime(_clock.UtcNow, _clock.LocalTimeZone).ToString("d", culture);
            var number = 2.5m.ToString("0.#", culture);
#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
            return string.Format(CultureInfo.CurrentCulture, Strings.Settings_Format_Preview, today, number);
#pragma warning restore CA1863
        }
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var dayStart = await _settings.GetAsync(DailyResetTimeKey, ct).ConfigureAwait(true) ?? DefaultDayStart;
        await _cultures.InitializeAsync(ct).ConfigureAwait(true);
        _loading = true;
        try
        {
            _savedDayStart = dayStart;
            DailyResetTime = HourText.TryParse(dayStart, out var time) ? HourText.Shown(time) : dayStart;
            UiLanguage = _cultures.Language;
            RegionalFormat = _cultures.Format;
            HasError = false;
        }
        finally { _loading = false; }
        OnPropertyChanged(nameof(FormatPreview));   // il formato di partenza può essere quello predefinito: nessun cambio lo dice
        OnPropertyChanged(nameof(RestartNeeded));
    }

    partial void OnDailyResetTimeChanged(string value)
    {
        if (_loading) return;
        if (!HourText.TryParse(value, out var time))
        {
            HasError = true;
            return;
        }

        HasError = false;
        if (HourText.Shown(time) is var shown && shown != value)
        {
            _loading = true;
            try { DailyResetTime = shown; }
            finally { _loading = false; }
        }

        var dayStart = HourText.Saved(time);
        if (dayStart == _savedDayStart) return;
        _savedDayStart = dayStart;
        _writes.Enqueue(async () =>
        {
            try { await _settings.SetAsync(DailyResetTimeKey, dayStart).ConfigureAwait(true); }
            catch { _savedDayStart = null; throw; }
            _events?.Publish(new AppDayStartChangedPayload(dayStart));
        });
    }

    partial void OnUiLanguageChanged(AppCulture value)
    {
        if (!_loading) _writes.Enqueue(() => _cultures.SetLanguageAsync(value).AsTask());
    }

    partial void OnRegionalFormatChanged(AppCulture value)
    {
        if (!_loading) _writes.Enqueue(() => _cultures.SetFormatAsync(value).AsTask());
    }
}

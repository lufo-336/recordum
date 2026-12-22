using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Theming;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.Settings;

/// <summary>"General" settings category: the app-wide start of the day (AppSetting daily_reset_time,
/// HH:mm) and the two culture knobs (F0-6). Culture lives here rather than under Appearance because it
/// changes how the app <em>behaves</em> — which strings it reads, how it writes dates, and which
/// decimal separator its numeric fields accept — not how it looks.</summary>
public sealed partial class GeneralSettingsViewModel(
    IAppSettingService settings, ICultureService cultures, IClock clock, IEventBus? events = null) : ObservableObject
{
    internal const string DailyResetTimeKey = "daily_reset_time";
    private const string DefaultDayStart = "00:00";
    // Il punto è come si scrive l'ora a mano in Italia; la sola ora intera ("4") è la scorciatoia più comune.
    private static readonly string[] HourFormats = ["H:mm", "HH:mm", "H.mm", "HH.mm", "%H", "HH"];
    private string _savedDayStart = DefaultDayStart;
    private bool _loading;

    [ObservableProperty] private string _dailyResetTime = DefaultDayStart;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DayStartError))]
    private bool _hasError;

    /// <summary>Che cosa scrivere, quando l'ora non si capisce; null quando va bene.</summary>
    public string? DayStartError => HasError ? Strings.Settings_General_DailyResetTime_Error : null;

    /// <summary>Which .resx the UI reads. Separate from <see cref="RegionalFormat"/> the way Windows
    /// separates them: an Italian user who wants the app in English still writes 2,5.</summary>
    [ObservableProperty] private AppCulture _uiLanguage;

    /// <summary>Which culture formats dates and numbers, and therefore which decimal separator the
    /// numeric fields accept (W2V-17c).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormatPreview))]
    private AppCulture _regionalFormat;

    /// <summary>Le scelte si vedono solo riavviando, e solo se cambierebbero qualcosa.</summary>
    public bool RestartNeeded => cultures.RestartNeeded;

    /// <summary>L'ultima scrittura partita da una scelta: le proprietà non si possono attendere.</summary>
    public Task PendingWrite { get; private set; } = Task.CompletedTask;

    /// <summary>A worked example of the selected format, updated as the choice moves. A label
    /// reading "2,5" states a fact without saying what it is a fact about; this names both the date and
    /// the decimal number, in the culture being chosen, using the person's own today.</summary>
    public string FormatPreview
    {
        get
        {
            var culture = cultures.ResolveFormat(RegionalFormat);
            var today = TimeZoneInfo.ConvertTime(clock.UtcNow, clock.LocalTimeZone).ToString("d", culture);
            var number = 2.5m.ToString("0.#", culture);
#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
            return string.Format(CultureInfo.CurrentCulture, Strings.Settings_Format_Preview, today, number);
#pragma warning restore CA1863
        }
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var dayStart = await settings.GetAsync(DailyResetTimeKey, ct).ConfigureAwait(true) ?? DefaultDayStart;
        await cultures.InitializeAsync(ct).ConfigureAwait(true);
        _loading = true;
        try
        {
            _savedDayStart = dayStart;
            DailyResetTime = dayStart;
            UiLanguage = cultures.Language;
            RegionalFormat = cultures.Format;
            HasError = false;
        }
        finally { _loading = false; }
        OnPropertyChanged(nameof(FormatPreview));   // il formato di partenza può essere quello predefinito: nessun cambio lo dice
        OnPropertyChanged(nameof(RestartNeeded));
    }

    partial void OnDailyResetTimeChanged(string value)
    {
        if (_loading) return;
        if (!TimeOnly.TryParseExact(value?.Trim(), HourFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            HasError = true;
            return;
        }

        HasError = false;
        var dayStart = time.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (dayStart != value)
        {
            _loading = true;
            try { DailyResetTime = dayStart; }
            finally { _loading = false; }
        }

        if (dayStart == _savedDayStart) return;
        _savedDayStart = dayStart;
        Enqueue(async () =>
        {
            await settings.SetAsync(DailyResetTimeKey, dayStart).ConfigureAwait(true);
            events?.Publish(new AppDayStartChangedPayload(dayStart));
        });
    }

    partial void OnUiLanguageChanged(AppCulture value)
    {
        if (!_loading) Enqueue(() => cultures.SetLanguageAsync(value).AsTask());
    }

    partial void OnRegionalFormatChanged(AppCulture value)
    {
        if (!_loading) Enqueue(() => cultures.SetFormatAsync(value).AsTask());
    }

    // In fila: due scelte veloci si scrivono nell'ordine in cui sono state fatte, e vince l'ultima.
    private void Enqueue(Func<Task> write)
    {
        PendingWrite = After(PendingWrite);

        async Task After(Task previous)
        {
            await previous.ConfigureAwait(true);
            await write().ConfigureAwait(true);
            OnPropertyChanged(nameof(RestartNeeded));
        }
    }
}

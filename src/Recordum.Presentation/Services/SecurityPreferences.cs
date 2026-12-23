using System.Globalization;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;

namespace Recordum.Presentation.Services;

/// <summary>Preferenze locali di sicurezza sul dispositivo (chiavi <c>app_settings</c> locali, mai sincronizzate).</summary>
public sealed class SecurityPreferences(IAppSettingService settings, IClock clock)
{
    public const string RelockKey = "inactivity_timeout_minutes";
    public const string HideInRecentsKey = "security.hide_in_recents";
    public const string ReminderDaysKey = "security.passphrase_reminder_days";
    public const string ReminderLastKey = "security.passphrase_reminder_last_utc";

    private const int DefaultRelockMinutes = 5;

    public static IReadOnlyList<int> RelockChoices { get; } = [0, 1, 5, 30, -1];
    public static IReadOnlyList<int> ReminderChoices { get; } = [0, 7, 14, 30];

    private readonly IAppSettingService _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    public int RelockMinutes { get; private set; } = DefaultRelockMinutes;
    public bool HideInRecents { get; private set; } = true;
    public int ReminderDays { get; private set; }
    public DateTimeOffset? ReminderLastUtc { get; private set; }

    public event EventHandler? Changed;

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var relockRaw = await _settings.GetAsync(RelockKey, ct);
        RelockMinutes = int.TryParse(relockRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes)
            && RelockChoices.Contains(minutes)
            ? minutes
            : DefaultRelockMinutes;

        var recentsRaw = await _settings.GetAsync(HideInRecentsKey, ct);
        HideInRecents = bool.TryParse(recentsRaw, out var hide) ? hide : true;

        var reminderRaw = await _settings.GetAsync(ReminderDaysKey, ct);
        ReminderDays = int.TryParse(reminderRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days)
            && ReminderChoices.Contains(days)
            ? days
            : 0;

        var lastRaw = await _settings.GetAsync(ReminderLastKey, ct);
        ReminderLastUtc = DateTimeOffset.TryParse(lastRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var last)
            ? last
            : null;
    }

    public async ValueTask SetRelockMinutesAsync(int minutes, CancellationToken ct = default)
    {
        if (!RelockChoices.Contains(minutes))
            throw new ArgumentOutOfRangeException(nameof(minutes), minutes, "Unsupported relock timeout.");
        if (RelockMinutes == minutes) return;

        await _settings.SetAsync(RelockKey, minutes.ToString(CultureInfo.InvariantCulture), ct);
        RelockMinutes = minutes;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask SetHideInRecentsAsync(bool value, CancellationToken ct = default)
    {
        if (HideInRecents == value) return;

        await _settings.SetAsync(HideInRecentsKey, value ? "true" : "false", ct);
        HideInRecents = value;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask SetReminderDaysAsync(int days, CancellationToken ct = default)
    {
        if (!ReminderChoices.Contains(days))
            throw new ArgumentOutOfRangeException(nameof(days), days, "Unsupported reminder period.");
        if (ReminderDays == days) return;

        var turningOn = ReminderDays == 0 && days > 0;
        await _settings.SetAsync(ReminderDaysKey, days.ToString(CultureInfo.InvariantCulture), ct);
        if (turningOn)
        {
            var now = _clock.UtcNow;
            await _settings.SetAsync(ReminderLastKey, now.ToString("O", CultureInfo.InvariantCulture), ct);
            ReminderLastUtc = now;
        }
        ReminderDays = days;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask MarkReminderCheckedAsync(CancellationToken ct = default)
    {
        var now = _clock.UtcNow;
        await _settings.SetAsync(ReminderLastKey, now.ToString("O", CultureInfo.InvariantCulture), ct);
        ReminderLastUtc = now;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

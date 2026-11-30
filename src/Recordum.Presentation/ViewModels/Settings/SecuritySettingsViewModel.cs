using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Settings;

/// <summary>Impostazioni › Sicurezza (schermi 2a e 2b della spec §8.4).</summary>
public sealed partial class SecuritySettingsViewModel : ObservableObject
{
    private readonly IDeviceKeyAccess _keys;
    private readonly SecurityPreferences _prefs;
    private bool _initializing;

    [ObservableProperty]
    private SecurityChoiceList _opening;

    [ObservableProperty]
    private SecurityChoiceList _relock;

    [ObservableProperty]
    private SecurityChoiceList _reminder;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsRelock))]
    private DeviceUnlockMode _currentMode;

    [ObservableProperty]
    private string _relockSummary = string.Empty;

    [ObservableProperty]
    private string _reminderSummary = string.Empty;

    [ObservableProperty]
    private bool _hideInRecents = true;

    [ObservableProperty]
    private string? _errorMessage;

    public SecuritySettingsViewModel(IDeviceKeyAccess keys, SecurityPreferences prefs)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(prefs);
        _keys = keys;
        _prefs = prefs;
        _opening = new SecurityChoiceList(Strings.Security_Group_Opening, null, [], SelectOpeningAsync);
        _relock = new SecurityChoiceList(Strings.Security_Relock, Strings.Security_Relock_Hint, [], SelectRelockAsync);
        _reminder = new SecurityChoiceList(Strings.Security_Reminder, null, [], SelectReminderAsync);
    }

    public Task PendingWrite { get; private set; } = Task.CompletedTask;

    public bool ShowsRelock => CurrentMode != DeviceUnlockMode.Remembered;

#pragma warning disable CA1822 // proprietà d'istanza per il binding della vista
    public bool CanChangePassphrase => false;
#pragma warning restore CA1822

    public async Task InitializeAsync()
    {
        _initializing = true;
        try
        {
            await _prefs.InitializeAsync();
            CurrentMode = await _keys.GetModeAsync();

            Opening = new SecurityChoiceList(
                Strings.Security_Group_Opening,
                null,
                _keys.SupportedModes.Select(BuildOpeningChoice),
                SelectOpeningAsync);
            Opening.Mark((int)CurrentMode);

            Relock = new SecurityChoiceList(
                Strings.Security_Relock,
                Strings.Security_Relock_Hint,
                SecurityPreferences.RelockChoices.Select(BuildRelockChoice),
                SelectRelockAsync);
            Relock.Mark(_prefs.RelockMinutes);
            RelockSummary = Relock.Choices.FirstOrDefault(c => c.IsSelected)?.Title ?? string.Empty;

            Reminder = new SecurityChoiceList(
                Strings.Security_Reminder,
                null,
                SecurityPreferences.ReminderChoices.Select(BuildReminderChoice),
                SelectReminderAsync);
            Reminder.Mark(_prefs.ReminderDays);
            ReminderSummary = Reminder.Choices.FirstOrDefault(c => c.IsSelected)?.Title ?? string.Empty;

            HideInRecents = _prefs.HideInRecents;
            ErrorMessage = null;
        }
        finally
        {
            _initializing = false;
        }
    }

    partial void OnHideInRecentsChanged(bool value)
    {
        if (_initializing) return;
        PendingWrite = _prefs.SetHideInRecentsAsync(value).AsTask();
    }

    private async Task<bool> SelectOpeningAsync(SecurityChoice choice)
    {
        var mode = (DeviceUnlockMode)choice.Value;
        ErrorMessage = null;
        try
        {
            await _keys.SetModeAsync(mode);
            CurrentMode = mode;
            Opening.Mark(choice.Value);
            return true;
        }
#pragma warning disable CA1031 // un guasto del portachiavi non deve far cadere la pagina: mostra il messaggio e lascia la scelta di prima
        catch (Exception)
#pragma warning restore CA1031
        {
            ErrorMessage = Strings.Security_ModeChangeFailed;
            Opening.Mark((int)CurrentMode);
            return false;
        }
    }

    private async Task<bool> SelectRelockAsync(SecurityChoice choice)
    {
        await _prefs.SetRelockMinutesAsync(choice.Value);
        Relock.Mark(choice.Value);
        RelockSummary = choice.Title;
        return true;
    }

    private async Task<bool> SelectReminderAsync(SecurityChoice choice)
    {
        await _prefs.SetReminderDaysAsync(choice.Value);
        Reminder.Mark(choice.Value);
        ReminderSummary = choice.Title;
        return true;
    }

    private static SecurityChoice BuildOpeningChoice(DeviceUnlockMode mode) => mode switch
    {
        DeviceUnlockMode.Biometric => new SecurityChoice
        {
            Value = (int)mode,
            Title = Strings.Security_Mode_Biometric,
            Hint = Strings.Security_Mode_Biometric_Hint,
        },
        DeviceUnlockMode.ScreenLock => new SecurityChoice
        {
            Value = (int)mode,
            Title = Strings.Security_Mode_ScreenLock,
            Hint = Strings.Security_Mode_ScreenLock_Hint,
        },
        DeviceUnlockMode.Remembered => new SecurityChoice
        {
            Value = (int)mode,
            Title = Strings.Security_Mode_Remembered,
            Hint = Strings.Security_Mode_Remembered_Hint,
        },
        _ => new SecurityChoice
        {
            Value = (int)mode,
            Title = Strings.Security_Mode_Passphrase,
            Hint = Strings.Security_Mode_Passphrase_Hint,
        },
    };

    private static SecurityChoice BuildRelockChoice(int minutes) => minutes switch
    {
        0 => new SecurityChoice { Value = 0, Title = Strings.Security_Relock_Immediately },
        1 => new SecurityChoice { Value = 1, Title = Strings.Security_Relock_OneMinute },
        < 0 => new SecurityChoice
        {
            Value = minutes,
            Title = Strings.Security_Relock_OnClose,
            Hint = Strings.Security_Relock_OnClose_Hint,
        },
        _ => new SecurityChoice
        {
            Value = minutes,
#pragma warning disable CA1863 // la cultura può cambiare nei test
            Title = string.Format(CultureInfo.CurrentCulture, Strings.Security_Relock_Minutes, minutes),
#pragma warning restore CA1863
        },
    };

    private static SecurityChoice BuildReminderChoice(int days) => days switch
    {
        7 => new SecurityChoice { Value = days, Title = Strings.Security_Reminder_Weekly },
        14 => new SecurityChoice { Value = days, Title = Strings.Security_Reminder_TwoWeeks },
        30 => new SecurityChoice { Value = days, Title = Strings.Security_Reminder_Monthly },
        _ => new SecurityChoice { Value = 0, Title = Strings.Security_Reminder_Never },
    };
}

namespace Recordum.Presentation.Services;

/// <summary>Regole temporali di "Blocca di nuovo" e del ripasso della passphrase.</summary>
public static class AccessPolicy
{
    /// <summary>Vero se al ritorno in primo piano l'app deve mostrare il velo di blocco.</summary>
    public static bool ShouldRelock(DateTimeOffset pausedAt, DateTimeOffset resumedAt, int timeoutMinutes)
    {
        if (timeoutMinutes < 0) return false;
        if (timeoutMinutes == 0) return true;
        if (resumedAt < pausedAt) return true;
        return resumedAt - pausedAt >= TimeSpan.FromMinutes(timeoutMinutes);
    }

    /// <summary>Vero se è passato almeno il periodo scelto dall'ultimo ripasso (o dalla sua accensione).</summary>
    public static bool IsReminderDue(DateTimeOffset? lastCheckUtc, DateTimeOffset nowUtc, int periodDays)
    {
        if (periodDays <= 0 || lastCheckUtc is not { } last) return false;
        return nowUtc - last >= TimeSpan.FromDays(periodDays);
    }

    /// <summary>Vero se passare da <paramref name="from"/> a <paramref name="to"/> riduce la protezione all'apertura.</summary>
    public static bool IsWeakerMode(DeviceUnlockMode from, DeviceUnlockMode to) =>
        Strength(to) < Strength(from);

    /// <summary>Vero se il nuovo tempo di blocco è strettamente più permissivo del precedente ("solo alla chiusura"
    /// è il più lungo di tutti).</summary>
    public static bool IsLongerRelock(int fromMinutes, int toMinutes)
    {
        if (fromMinutes < 0) return false;
        if (toMinutes < 0) return true;
        return toMinutes > fromMinutes;
    }

    /// <summary>Attesa dopo <paramref name="failures"/> passphrase sbagliate di fila: 0 sotto 5 errori, poi
    /// 30 s × 2^(failures − 5) con tetto a 15 minuti.</summary>
    public static TimeSpan PassphraseRetryDelay(int failures)
    {
        if (failures < 5) return TimeSpan.Zero;
        var shift = Math.Min(failures - 5, 5);
        var seconds = Math.Min(30 * (1 << shift), 900);
        return TimeSpan.FromSeconds(seconds);
    }

    private static int Strength(DeviceUnlockMode mode) => mode switch
    {
        DeviceUnlockMode.PassphraseEachTime => 3,
        DeviceUnlockMode.Biometric => 2,
        DeviceUnlockMode.ScreenLock => 1,
        DeviceUnlockMode.Remembered => 0,
        _ => 0,
    };
}

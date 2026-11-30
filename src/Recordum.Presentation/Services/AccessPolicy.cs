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
}

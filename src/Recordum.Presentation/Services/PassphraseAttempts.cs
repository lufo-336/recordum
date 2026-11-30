using Recordum.Core.Abstractions;

namespace Recordum.Presentation.Services;

/// <summary>Il conto delle passphrase sbagliate del processo, uno solo per il velo, il foglio di conferma di Sicurezza
/// e il ripasso: chiudere e riaprire una pagina non lo azzera. Vive in memoria (singleton); dopo 5 errori impone
/// l'attesa di <see cref="AccessPolicy.PassphraseRetryDelay"/>.</summary>
public sealed class PassphraseAttempts(IClock clock)
{
    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private int _failures;
    private DateTimeOffset? _retryAfter;

    /// <summary>Quanto manca prima di poter provare di nuovo; <see cref="TimeSpan.Zero"/> se si può provare ora.</summary>
    public TimeSpan RemainingWait()
    {
        if (_retryAfter is not { } retryAfter) return TimeSpan.Zero;
        var left = retryAfter - _clock.UtcNow;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>Conta un errore e restituisce l'attesa che ne segue (<see cref="TimeSpan.Zero"/> sotto i 5 errori).</summary>
    public TimeSpan RecordFailure()
    {
        _failures++;
        var delay = AccessPolicy.PassphraseRetryDelay(_failures);
        _retryAfter = delay > TimeSpan.Zero ? _clock.UtcNow + delay : null;
        return delay;
    }

    /// <summary>Uno sblocco riuscito (passphrase o dispositivo) azzera il conto.</summary>
    public void RecordSuccess()
    {
        _failures = 0;
        _retryAfter = null;
    }
}

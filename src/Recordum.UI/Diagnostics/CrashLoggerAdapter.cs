using Microsoft.Extensions.Logging;

namespace Recordum.UI.Diagnostics;

/// <summary>Porta nel registro di <see cref="CrashLogger"/> gli avvisi e gli errori che i servizi scrivono con
/// <see cref="ILogger"/>. Passa solo il testo già formattato e l'eccezione: i servizi non mettono passphrase né chiavi nei
/// messaggi, e qui non si aggiunge altro. Solo Warning e oltre: il registro è un diario dei guasti.</summary>
public class CrashLoggerAdapter(string category) : ILogger
{
    // Il nome corto: «BackupScheduler», non tutto lo spazio dei nomi.
    private readonly string _category = category[(category.LastIndexOf('.') + 1)..];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and not LogLevel.None;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        if (!IsEnabled(logLevel)) return;
        CrashLogger.Log($"{_category} [{logLevel}]: {formatter(state, exception)}", exception);
    }
}

/// <summary>Per i servizi che girano prima della DI (lo sblocco).</summary>
public sealed class CrashLoggerAdapter<T>() : CrashLoggerAdapter(typeof(T).Name), ILogger<T>;

/// <summary>Per tutti gli altri: senza, ciò che scrivono (un backup automatico fallito, un'unione interrotta) si perdeva.</summary>
public sealed class CrashLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new CrashLoggerAdapter(categoryName);

    public void Dispose() { }
}

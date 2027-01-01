using Microsoft.Extensions.Logging;
using Recordum.Data.Backup;
using Recordum.Data.Maintenance;
using Recordum.UI.Bootstrap;

namespace Recordum.UI.Diagnostics;

/// <summary>Porta nel registro di <see cref="CrashLogger"/> gli avvisi e gli errori che i servizi scrivono con
/// <see cref="ILogger"/>. Passa solo il testo già formattato e l'eccezione: i servizi non mettono passphrase né chiavi nei
/// messaggi, e qui non si aggiunge altro. Solo Warning e oltre: il registro è un diario dei guasti. Del backup automatico e
/// dell'aggiornamento dei dati anche quando riescono: sono rari, e se qualcosa va storto dopo si parte da lì.</summary>
/// <param name="report">Dove vanno le righe senza eccezione, se non basta il file del registro.</param>
public class CrashLoggerAdapter(string category, Action<string>? report = null) : ILogger
{
    private readonly Action<string> _report = report ?? CrashLogger.Info;

    // Il nome corto: «BackupScheduler», non tutto lo spazio dei nomi.
    private readonly string _category = category[(category.LastIndexOf('.') + 1)..];

    // Di Entity Framework solo gli errori: i suoi avvisi sono consigli a chi scrive il modello, gli stessi a ogni avvio.
    private readonly LogLevel _from =
        category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ? LogLevel.Error
        : category == typeof(BackupScheduler).FullName || category == typeof(DatabaseUpdater).FullName
            || category == typeof(ArchiveSetAside).FullName ? LogLevel.Information
        : LogLevel.Warning;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= _from && logLevel != LogLevel.None;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        if (!IsEnabled(logLevel)) return;
        var line = $"{_category} [{logLevel}]: {formatter(state, exception)}";
        if (exception is null) _report(line);
        else CrashLogger.Log(line, exception);
    }
}

/// <summary>Per i servizi che girano prima della DI (lo sblocco).</summary>
public sealed class CrashLoggerAdapter<T>() : CrashLoggerAdapter(typeof(T).Name), ILogger<T>;

/// <summary>Per tutti gli altri: senza, ciò che scrivono (un backup automatico fallito, un'unione interrotta) si perdeva. Le righe
/// passano dalla testa, che sul telefono le manda anche a logcat; gli errori restano nel file, possono portare nomi e percorsi.</summary>
public sealed class CrashLoggerProvider(IAppHead? head = null) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new CrashLoggerAdapter(categoryName, head is null ? null : head.Report);

    public void Dispose() { }
}

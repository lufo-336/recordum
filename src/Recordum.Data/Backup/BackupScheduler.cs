
using System.Diagnostics;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Core.Models;

namespace Recordum.Data.Backup;

public sealed partial class BackupScheduler(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IBackupService backupService,
    IAutoBackupDestination destination,
    IAutoBackupKeyStore keys,
    AutoBackupGate gate,
    ILogger<BackupScheduler> logger,
    IClock clock) : IBackupScheduler
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning,
        Message = "Auto-backup switched off: no readable passphrase in the key store")]
    private partial void LogSelfDisabled();

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning,
        Message = "Auto-backup skipped this time: the system keyring is unavailable")]
    private partial void LogKeyringUnavailable();

    [LoggerMessage(EventId = 3, Level = LogLevel.Information,
        Message = "Auto-backup done: {Bytes} bytes in {Seconds:0.0} s")]
    private partial void LogCreated(long bytes, double seconds);

    public bool IsEnabled { get; private set; } = true;
    public DateTime? NextRunUtc { get; private set; }

    public const string DisabledReasonKey = "backup.auto.disabled_reason";
    public const string NoPassphrase = "no_passphrase";

    /// <summary>Perche' l'ultimo backup automatico non e' riuscito (<see cref="FolderError"/>, <see cref="OtherError"/>);
    /// vuoto dopo uno riuscito. Locale al dispositivo: ogni computer fa i suoi.</summary>
    public const string LastErrorKey = "backup.auto.last_error";
    public const string FolderError = "folder";
    public const string OtherError = "failed";


    public Task<BackupRunOutcome> RunDueAsync(CancellationToken ct = default) => RunAsync(evenIfNotDue: false, ct);

    public Task<BackupRunOutcome> RunNowAsync(CancellationToken ct = default) => RunAsync(evenIfNotDue: true, ct);

    private async Task<BackupRunOutcome> RunAsync(bool evenIfNotDue, CancellationToken ct)
    {
        using var _ = await gate.EnterAsync(ct).ConfigureAwait(false);

        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var settings = await db.AppSettings.AsTracking()
            .Where(x => x.Key.StartsWith("backup.auto."))
            .ToDictionaryAsync(x => x.Key, ct).ConfigureAwait(false);

        var enabled = settings.TryGetValue("backup.auto.enabled", out var enabledSetting)
            && enabledSetting.Value == "true";
        IsEnabled = enabled;
        if (!enabled) return BackupRunOutcome.Disabled;

        var frequencyDays = settings.TryGetValue("backup.auto.frequency_days", out var freqSetting)
            && int.TryParse(freqSetting.Value, out var d) ? Math.Clamp(d, 1, 365) : 7;   // un numero assurdo non deve fermare il giro

        var lastRunStr = settings.TryGetValue("backup.auto.last_run_utc", out var lastRunSetting)
            ? lastRunSetting.Value : string.Empty;
        var lastRun = string.IsNullOrWhiteSpace(lastRunStr) ? DateTime.MinValue
            : DateTime.Parse(lastRunStr, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

        var nextRun = lastRun.AddDays(frequencyDays);
        NextRunUtc = nextRun;

        if (!evenIfNotDue && clock.UtcNow.UtcDateTime < nextRun) return BackupRunOutcome.NotDue;

        AutoBackupPlace? place;
        try
        {
            place = await destination.NextAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Put(LastErrorKey, FolderError);
            await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        if (place is null) return BackupRunOutcome.NoPlace;

        // Senza una passphrase leggibile l'auto-backup non può girare: si spegne, e ora lo scrive nel log. Prima si
        // spegneva in silenzio, e l'utente continuava a credere che i suoi dati fossero salvati (RV-5).
        // Si chiede solo ora che un backup e' dovuto (R11): un portachiavi bloccato non deve rispondere a ogni giro.
        string? passphrase;
        try { passphrase = keys.ReadKey(); }
        catch (SecretStoreUnavailableException)
        {
            // Portachiavi irraggiungibile (non "passphrase mancante"): si salta il giro, si riprova al prossimo.
            LogKeyringUnavailable();
            return BackupRunOutcome.KeyringUnavailable;
        }
        if (passphrase is null)
        {
            if (settings.TryGetValue("backup.auto.enabled", out var s))
            {
                s.Value = "false";
                s.UpdatedAt = clock.UtcNow.UtcDateTime;
                // Il segnale per la pagina Impostazioni (R10): senza, uno spegnimento da solo e' uguale a una scelta dell'utente.
                Put(DisabledReasonKey, NoPassphrase);
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            IsEnabled = false;
            LogSelfDisabled();
            return BackupRunOutcome.SwitchedOff;
        }

        try
        {
            var started = Stopwatch.GetTimestamp();
            var made = await backupService.CreateAsync(place.Path, passphrase, place.Options, ct).ConfigureAwait(false);
            var seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
            LogCreated(made.SizeBytes, seconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Il giro lo scrive nel log, che nessun utente legge: la pagina Impostazioni deve poterlo dire. L'ultimo giro
            // riuscito resta quello di prima, quindi al prossimo controllo si riprova.
            Put(LastErrorKey, ex is IOException or UnauthorizedAccessException ? FolderError : OtherError);
            await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        Put("backup.auto.last_run_utc", clock.UtcNow.UtcDateTime.ToString("O"));
        if (settings.ContainsKey(LastErrorKey)) Put(LastErrorKey, string.Empty);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return BackupRunOutcome.Created;

        void Put(string key, string value)
        {
            if (!settings.TryGetValue(key, out var row))
            {
                row = new AppSetting { Key = key, Value = value };
                settings[key] = row;
                db.AppSettings.Add(row);
            }
            row.Value = value;
            row.UpdatedAt = clock.UtcNow.UtcDateTime;
        }
    }
}

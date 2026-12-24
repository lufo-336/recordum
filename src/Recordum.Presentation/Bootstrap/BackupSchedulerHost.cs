using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Data.Backup;

namespace Recordum.Presentation.Bootstrap;

public sealed class BackupSchedulerHost(
    IServiceScopeFactory scopes,
    ILogger<BackupSchedulerHost> log,
    BackupSchedulerOptions options,
    IBackupStoragePaths paths,
    IClock clock) : IDisposable
{
    private PeriodicTimer? _timer;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public void Initialize()
    {
        if (_loop is not null) return; // idempotent — already started
        _cts = new CancellationTokenSource();
        var ct = _cts.Token; // read now: a Dispose racing the pool thread would make a later _cts.Token throw
        var started = clock.UtcNow.UtcDateTime.AddSeconds(-2);   // un file system può segnare un file un po' prima di adesso
        _loop = Task.Run(() =>
        {
            // Qui e non in chi avvia l'app: distruggere i resti di un archivio grande vuol dire riscriverli tutti.
            CleanupLeftovers(started);
            return LoopAsync(ct);
        });
    }

    /// <summary>Un controllo subito, oltre a quelli a tempo: sul telefono a ogni ritorno nell'app, perché in secondo piano Android la
    /// congela e il giro ogni mezz'ora non passa. Prima di <see cref="Initialize"/> e dopo il <see cref="Dispose"/> (un ripristino
    /// ha sostituito il database) non fa niente. Un guasto finisce nel log, come per gli altri giri.</summary>
    public Task CheckNowAsync()
    {
        CancellationToken ct;
        try
        {
            if (_cts is not { } cts) return Task.CompletedTask;
            ct = cts.Token;
        }
        catch (ObjectDisposedException) { return Task.CompletedTask; }   // fermato proprio adesso
        return Task.Run(() => TickAsync(ct), CancellationToken.None);
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        try
        {
            // Short initial delay so we don't race app-startup DB activity (seeded plugin
            // activators, first-run home tree), but a backup due at launch still runs minutes
            // later rather than after a full poll interval.
            await Task.Delay(options.InitialDelay, ct).ConfigureAwait(false);
            await TickAsync(ct).ConfigureAwait(false);

            _timer = new PeriodicTimer(options.Interval);
            while (await _timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                await TickAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { } // shutdown
    }

    private async Task TickAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var sched = scope.ServiceProvider.GetRequiredService<IBackupScheduler>();
            await sched.RunDueAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
#pragma warning disable CA1848
            log.LogWarning(ex, "auto-backup tick failed");
#pragma warning restore CA1848
        }
    }

    /// <summary>I resti di un backup o di un restore interrotti sono dump del database in chiaro: si distruggono
    /// come il backup distrugge i propri (CR4). Stanno nella cartella dati: nella temp di sistema non si va (RV-4).
    /// <para>La cartella dati è di un processo solo, quindi i nostri file nati prima di <paramref name="started"/> non servono più a
    /// nessuno, nemmeno se sono di un minuto fa: possono essere giga, e chi riprova un ripristino ne ha bisogno subito.</para></summary>
    internal void CleanupLeftovers(DateTime started)
    {
        try
        {
            WipeOlderThan(paths.TempDirectory, "recordum-*", started);
            // Le copie che un ripristino prepara accanto ai dati, prima dello scambio (RestoreService).
            WipeOlderThan(Path.GetDirectoryName(paths.DatabasePath)!, ".restore-new-*", started);
            // Il resto non si sa di chi è (una foto appena scattata): si aspetta un'ora.
            WipeOlderThan(paths.TempDirectory, "*", started.AddHours(-1));
        }
        catch (Exception ex)   // qualunque guasto: questo compito, subito dopo, fa i backup automatici
        {
#pragma warning disable CA1848
            log.LogWarning(ex, "leftover cleanup failed");
#pragma warning restore CA1848
        }
    }

    private void WipeOlderThan(string dir, string pattern, DateTime cutoff)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var entry in Directory.EnumerateFileSystemEntries(dir, pattern))
        {
            try
            {
                if (Directory.Exists(entry))
                {
                    if (Directory.GetCreationTimeUtc(entry) < cutoff) SecureWipe.DeleteDirectory(entry);
                }
                else if (File.GetCreationTimeUtc(entry) < cutoff)
                {
                    SecureWipe.DeleteFile(entry);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
#pragma warning disable CA1848
                log.LogWarning(ex, "could not wipe the leftover {Entry}", entry);
#pragma warning restore CA1848
            }
        }
    }

    public void Dispose()
    {
        var cts = Interlocked.Exchange(ref _cts, null);   // idempotente: il restore la ferma, poi la chiusura la ferma di nuovo
        cts?.Cancel();
        _timer?.Dispose();
        cts?.Dispose();
    }
}

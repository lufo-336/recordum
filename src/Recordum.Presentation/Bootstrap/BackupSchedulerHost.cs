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
    private FileSystemInfo[] _leftovers = [];

    /// <summary>Un giro a tempo ha lasciato qualcosa da vedere: un backup nuovo, il motivo per cui non è riuscito, o si è spento da solo.
    /// Arriva sul thread del giro, e chi ascolta non deve lanciare eccezioni.</summary>
    public event EventHandler? Ran;

    /// <summary>L'elenco di ciò che un backup o un restore interrotti hanno lasciato: dump del database in chiaro, anche di giga, che chi
    /// riprova un ripristino occuperebbe una seconda volta. Lo distrugge <see cref="Initialize"/>. Nella temp di sistema non si va (RV-4).
    /// <para>Va chiesto prima di mostrare la finestra. La cartella dati è di un processo solo, quindi fin lì quei file sono di uno morto; poi
    /// l'app ne crea con gli stessi nomi (l'unione parte appena la finestra è davanti), e le date non bastano a distinguerli.</para></summary>
    public void FindLeftovers()
    {
        try
        {
            var dbFolder = Path.GetDirectoryName(paths.DatabasePath)!;
            var attachDir = Path.TrimEndingDirectorySeparator(paths.AttachmentsDirectory);
            var attachOld = attachDir + ".old";
            var attachParent = Path.GetDirectoryName(attachDir)!;
            if (Directory.Exists(attachOld))
            {
                if (In(dbFolder, ".restore-new-*.db").Any())
                {
                    // Morto in CommitSwap prima di sostituire recordum.db: il database vivo è ancora quello di prima e rivuole le sue foto.
                    if (Directory.Exists(attachDir))
                        Directory.Move(attachDir, Path.Combine(attachParent, $".restore-new-attach-{Guid.NewGuid():N}"));
                    Directory.Move(attachOld, attachDir);
                }
                else
                {
                    // Morto dopo aver sostituito recordum.db e prima di cancellare le foto vecchie (in chiaro): vanno distrutte.
                    Directory.Move(attachOld, Path.Combine(attachParent, $".restore-new-attach-{Guid.NewGuid():N}"));
                }
            }

            var anHourAgo = clock.UtcNow.UtcDateTime.AddHours(-1);
            _leftovers =
            [
                .. In(paths.TempDirectory, "recordum-*"),
                // Le copie che un ripristino prepara accanto ai dati, prima dello scambio (RestoreService).
                .. In(dbFolder, ".restore-new-*"),
                .. (string.Equals(attachParent, dbFolder, StringComparison.Ordinal) ? [] : In(attachParent, ".restore-new-*")),
                // Il resto non si sa di chi è (una foto appena scattata): si aspetta un'ora.
                .. In(paths.TempDirectory, "*").Where(entry => entry.CreationTimeUtc < anHourAgo),
            ];
        }
        catch (Exception ex)   // qualunque guasto: senza la pulizia l'app funziona lo stesso
        {
#pragma warning disable CA1848
            log.LogWarning(ex, "could not list the leftovers");
#pragma warning restore CA1848
        }

        static IEnumerable<FileSystemInfo> In(string directory, string pattern)
        {
            var folder = new DirectoryInfo(directory);
            return folder.Exists ? folder.EnumerateFileSystemInfos(pattern) : [];
        }
    }

    public void Initialize()
    {
        if (_loop is not null) return; // idempotent — already started
        _cts = new CancellationTokenSource();
        var ct = _cts.Token; // read now: a Dispose racing the pool thread would make a later _cts.Token throw
        _loop = Task.Run(() =>
        {
            try
            {
                // Qui e non in chi avvia l'app: distruggere i resti di un archivio grande vuol dire riscriverli tutti.
                foreach (var entry in _leftovers)
                {
                    if (entry is DirectoryInfo) SecureWipe.DeleteDirectory(entry.FullName);
                    else SecureWipe.DeleteFile(entry.FullName);
                }
                _ = PreRestoreSnapshots.ListAndPrune(paths.BackupsDirectory, clock.UtcNow.UtcDateTime);
            }
            catch (Exception ex)
            {
#pragma warning disable CA1848
                log.LogWarning(ex, "startup backup cleanup failed");
#pragma warning restore CA1848
            }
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
            if (await sched.RunDueAsync(ct).ConfigureAwait(false) is not (BackupRunOutcome.Created or BackupRunOutcome.SwitchedOff)) return;
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
#pragma warning disable CA1848
            log.LogWarning(ex, "auto-backup tick failed");
#pragma warning restore CA1848
        }
        if (Ran is { } ran)
        {
            foreach (var handler in ran.GetInvocationList())
            {
                try { ((EventHandler)handler)(this, EventArgs.Empty); }
                catch (Exception ex)
                {
#pragma warning disable CA1848
                    log.LogWarning(ex, "auto-backup listener failed");
#pragma warning restore CA1848
                }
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

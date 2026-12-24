using System.Runtime.CompilerServices;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Errors;
using Recordum.Data.Backup;
using Recordum.Presentation;
using Recordum.Presentation.Bootstrap;
using Recordum.UI.Bootstrap;
using Recordum.UI.Diagnostics;
using Xunit;

namespace Recordum.UI.Tests.Diagnostics;

public class CrashLoggerTests
{
    private const UnixFileMode OwnerDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    [AvaloniaFact]
    public void The_log_and_its_folders_are_private_to_the_user_on_unix()
    {
        if (OperatingSystem.IsWindows()) return;   // ACL, non modi Unix

        // Mai la cartella vera dell'utente: una radice casuale, con DUE livelli da creare.
        var root = Path.Combine(Path.GetTempPath(), $"recordum-crashlog-{Guid.NewGuid():N}");
        var logs = Path.Combine(root, "Recordum", "logs");
        try
        {
            CrashLogger.ResetForTests();
            CrashLogger.WireUp(logs);

            CrashLogger.LogPath.Should().Be(Path.Combine(logs, "recordum.log"));
            File.GetUnixFileMode(logs).Should().Be(OwnerDirectory, "la cartella dei log e' 0700");
            File.GetUnixFileMode(Path.Combine(root, "Recordum")).Should().Be(OwnerDirectory,
                "anche la cartella padre creata ora e' 0700");
            File.GetUnixFileMode(CrashLogger.LogPath!).Should().Be(OwnerFile,
                "il file nasce 0600 con la prima scrittura (l'intestazione di sessione)");

            // Il file sparisce a meta' sessione: la scrittura successiva lo ricrea, ancora 0600.
            File.Delete(CrashLogger.LogPath!);
            CrashLogger.Log("ricreato", new InvalidOperationException("motivo"));
            ReadLog().Should().Contain("ricreato");
            File.GetUnixFileMode(CrashLogger.LogPath!).Should().Be(OwnerFile);
        }
        finally
        {
            CrashLogger.ResetForTests();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Il registro si apre per cercare un guasto: gli avvisi di Entity Framework sul modello, gli stessi a ogni avvio, lo
    /// coprivano (quattordici righe prima di ogni altra cosa).</summary>
    [AvaloniaFact]
    public void The_log_holds_the_failures_and_not_the_advice_meant_for_who_writes_the_code()
    {
        var root = Path.Combine(Path.GetTempPath(), $"recordum-crashlog-{Guid.NewGuid():N}");
        try
        {
            CrashLogger.ResetForTests();
            CrashLogger.WireUp(Path.Combine(root, "logs"));
            using var provider = new CrashLoggerProvider();
            static void Say(ILogger to, LogLevel level, string text, Exception? why = null) => to.Log(level, default, text, why, (s, _) => s);

            var ef = provider.CreateLogger("Microsoft.EntityFrameworkCore.Model.Validation");
            Say(ef, LogLevel.Warning, "un consiglio sul modello");
            Say(ef, LogLevel.Error, "una lettura fallita", new InvalidOperationException("disco pieno"));
            Say(provider.CreateLogger("Recordum.Data.Backup.BackupScheduler"), LogLevel.Warning, "la cartella non c'è");
            Say(provider.CreateLogger("Recordum.Data.Services.CompletionService"), LogLevel.Information, "tutto bene");

            var log = ReadLog();
            log.Should().NotContain("un consiglio sul modello").And.NotContain("tutto bene");
            log.Should().Contain("Validation [Error]: una lettura fallita").And.Contain("disco pieno");
            log.Should().Contain("BackupScheduler [Warning]: la cartella non c'è").And.NotContain("no exception object", "un avviso non ne ha bisogno");
        }
        finally
        {
            CrashLogger.ResetForTests();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>F2a-5: a schermo c'è solo «non riuscito», quando c'è. Il motivo deve restare da qualche parte anche nell'app installata.</summary>
    [AvaloniaFact]
    public void A_failure_the_app_absorbs_leaves_its_reason_in_the_log()
    {
        var root = Path.Combine(Path.GetTempPath(), $"recordum-crashlog-{Guid.NewGuid():N}");
        try
        {
            CrashLogger.ResetForTests();
            FailureLog.Write("prima del registro", new InvalidOperationException());
            CrashLogger.WireUp(Path.Combine(root, "logs"));

            FailureLog.Write("SaveLeftNote failed", new InvalidOperationException("la nota non c'è più"));

            ReadLog().Should().Contain("SaveLeftNote failed").And.Contain("InvalidOperationException: la nota non c'è più")
                .And.NotContain("prima del registro");
        }
        finally
        {
            CrashLogger.ResetForTests();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Quanto dura e quanto pesa un backup automatico si guarda anche quando riesce, e sul telefono il registro è un file
    /// che da fuori non si legge: la riga passa dalla testa, che la manda anche a logcat. Gli errori no: possono portare nomi e
    /// percorsi.</summary>
    [AvaloniaFact]
    public void A_backup_that_went_well_is_reported_by_the_head()
    {
        var head = new Fixtures.FakeAppHead();
        using var services = new ServiceCollection().AddLogging().AddSingleton<IAppHead>(head).AddRecordumAvaloniaCommon().BuildServiceProvider();
        var log = services.GetRequiredService<ILoggerFactory>();
        static void Say(ILogger to, LogLevel level, string text, Exception? why = null) => to.Log(level, default, text, why, (s, _) => s);

        Say(log.CreateLogger<BackupScheduler>(), LogLevel.Information, "fatto in 2 s");
        Say(log.CreateLogger<BackupScheduler>(), LogLevel.Warning, "non riuscito", new IOException("/percorso/privato"));
        Say(log.CreateLogger<BackupService>(), LogLevel.Information, "tutto bene");

        head.Reported.Should().Equal("BackupScheduler [Information]: fatto in 2 s");
    }

    [AvaloniaFact]
    public void Wiring_up_twice_in_one_process_does_not_log_a_failure_twice()
    {
        var root = Path.Combine(Path.GetTempPath(), $"recordum-crashlog-{Guid.NewGuid():N}");
        try
        {
            CrashLogger.ResetForTests();
            CrashLogger.WireUp(Path.Combine(root, "a"));
            CrashLogger.ResetForTests();   // deve staccare i gestori del primo giro
            CrashLogger.WireUp(Path.Combine(root, "b"));

            var marker = $"orfano-{Guid.NewGuid():N}";
            FaultAndAbandonATask(marker);
            // Il finalizzatore del Task parte quando vuole il GC: si insiste finche' il guasto compare.
            for (var i = 0; i < 50 && !ReadLog().Contains(marker, StringComparison.Ordinal); i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Thread.Sleep(20);
            }

            var log = ReadLog();
            log.Should().Contain(marker, "il GC non ha finalizzato il Task nei tentativi: non e' un difetto dell'aggancio");
            // Il marker compare due volte in una voce sola (AggregateException + interna): si contano le voci.
            log.Split("] TaskScheduler.UnobservedTaskException").Count(entry => entry.Contains(marker, StringComparison.Ordinal))
                .Should().Be(1, "un guasto non osservato compare una volta nel log: con i gestori agganciati due volte, due");
        }
        finally
        {
            CrashLogger.ResetForTests();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    // F2a-11: un errore di dominio sul thread dell'interfaccia (un timer non trovato, un'abitudine
    // sparita) non chiude più l'app: va nel log, l'app avvisa e continua. Un errore inatteso sì.
    [AvaloniaFact]
    public void A_domain_error_on_the_ui_thread_is_logged_and_reported_and_the_app_goes_on()
    {
        var root = Path.Combine(Path.GetTempPath(), $"recordum-crashlog-{Guid.NewGuid():N}");
        var reported = new List<Exception>();
        void OnRecoverable(Exception ex) => reported.Add(ex);
        try
        {
            CrashLogger.ResetForTests();
            CrashLogger.WireUp(root);
            CrashLogger.RecoverableError += OnRecoverable;
            var id = Guid.NewGuid();

            Avalonia.Threading.Dispatcher.UIThread.Post(() => throw new ActiveTimerNotFoundException(id));
            var run = () => Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            run.Should().NotThrow("l'errore di dominio è gestito, il ciclo dell'interfaccia continua");
            reported.Should().ContainSingle().Which.Should().BeOfType<ActiveTimerNotFoundException>();
            ReadLog().Should().Contain(id.ToString());
        }
        finally
        {
            CrashLogger.RecoverableError -= OnRecoverable;
            CrashLogger.ResetForTests();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [AvaloniaFact]
    public void An_unexpected_error_on_the_ui_thread_is_not_swallowed()
    {
        var root = Path.Combine(Path.GetTempPath(), $"recordum-crashlog-{Guid.NewGuid():N}");
        var reported = new List<Exception>();
        void OnRecoverable(Exception ex) => reported.Add(ex);
        try
        {
            CrashLogger.ResetForTests();
            CrashLogger.WireUp(root);
            CrashLogger.RecoverableError += OnRecoverable;

            Avalonia.Threading.Dispatcher.UIThread.Post(() => throw new InvalidOperationException("un bug vero"));
            var run = () => Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            run.Should().Throw<InvalidOperationException>("un errore inatteso continua a chiudere l'app");
            reported.Should().BeEmpty();
        }
        finally
        {
            CrashLogger.RecoverableError -= OnRecoverable;
            CrashLogger.ResetForTests();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    // Non inlined: il Task deve essere irraggiungibile quando parte il GC, o il finalizzatore non lo vede.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FaultAndAbandonATask(string marker)
    {
        var task = Task.Run(() => throw new InvalidOperationException(marker));
        // Aspetta senza osservare l'eccezione (Wait la osserverebbe): il Task deve restare "non osservato".
        ((IAsyncResult)task).AsyncWaitHandle.WaitOne();
    }

    [AvaloniaFact]
    public async Task A_failed_unlock_leaves_its_cause_in_the_log_and_never_the_passphrase()
    {
        var root = Path.Combine(Path.GetTempPath(), $"recordum-unlocklog-{Guid.NewGuid():N}");
        const string passphrase = "una-passphrase-lunga-e-segreta";
        try
        {
            CrashLogger.ResetForTests();
            CrashLogger.WireUp(Path.Combine(root, "logs"));
            var options = RecordumOptions.Resolve([RecordumOptions.DataDirectoryArgument, Path.Combine(root, "data")], _ => null);
            // Un salt che esiste gia' senza un database: CreateAsync non lo tronca mai (CreateNew) e
            // l'IOException diventa "non riuscito". E' il percorso di guasto che l'utente non vede.
            File.WriteAllBytes(options.SaltFilePath, new byte[16]);

            var service = AppComposition.CreateUnlockService(options, new Recordum.Data.Security.NullSecretStore());
            var result = await service.UnlockAsync(DbUnlockState.NeedsCreation, passphrase, remember: RememberChoice.LeaveAsIs);

            result.Outcome.Should().Be(UnlockOutcome.Failed);
            var log = ReadLog();
            log.Should().Contain("Unlock failed in state NeedsCreation")
                .And.Contain("IOException", "la causa vera, non solo il fatto che e' fallito");
            log.Should().NotContain(passphrase);
        }
        finally
        {
            CrashLogger.ResetForTests();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    // Windows: il logger tiene il file aperto in scrittura; si legge condividendo (CLAUDE.md §7).
    private static string ReadLog()
    {
        using var fs = new FileStream(CrashLogger.LogPath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(fs);
        return reader.ReadToEnd();
    }
}

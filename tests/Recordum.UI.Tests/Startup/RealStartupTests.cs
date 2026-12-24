using System.Diagnostics;
using System.Runtime.InteropServices;
using FluentAssertions;
using Xunit;

namespace Recordum.UI.Tests.Startup;

/// <summary>L'app vera, in un processo suo, con le finestre del sistema. Le altre prove usano finestre finte, che a certe richieste non
/// rispondono: così l'app non partiva su Windows (la barra del titolo) con tutte le prove verdi.</summary>
public sealed class RealStartupTests
{
    [Fact]
    [Trait("Category", "WindowsOnly")]
    public async Task The_app_opens_and_closes_on_Windows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "In CI, Linux non ha uno schermo.");
        var data = Directory.CreateTempSubdirectory("recordum-avvio-").FullName;
        var dotnet = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "../../../dotnet"));
        // Sempre con --data-dir: senza, aprirebbe i dati veri di chi lancia le prove.
        using var app = Process.Start(new ProcessStartInfo(dotnet, [Path.Combine(AppContext.BaseDirectory, "Recordum.Desktop.dll"), "--data-dir", data]) { UseShellExecute = false })!;
        try
        {
            var log = "";
            var waited = Stopwatch.StartNew();
            while (!log.Contains(" home=", StringComparison.Ordinal) && !log.Contains("Exception", StringComparison.Ordinal)
                && !app.HasExited && waited.Elapsed < TimeSpan.FromSeconds(90))
            {
                await Task.Delay(200, TestContext.Current.CancellationToken);
                log = ReadLog(data);
            }
            log = ReadLog(data);
            log.Should().Contain(" home=", "l'avvio arriva in fondo; registro:\n{0}", log);
            log.Should().NotContain("Exception");

            app.CloseMainWindow().Should().BeTrue("la finestra c'è");
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            limit.CancelAfter(TimeSpan.FromSeconds(30));
            await app.WaitForExitAsync(limit.Token);
            app.ExitCode.Should().Be(0);
            ReadLog(data).Should().NotContain("Exception", "la Home finisce di caricarsi dopo che la finestra è comparsa");
        }
        finally
        {
            if (!app.HasExited)
            {
                app.Kill();
                app.WaitForExit(5000);
            }
            try { Directory.Delete(data, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // un antivirus lo sta ancora leggendo
        }
    }

    private static string ReadLog(string data)
    {
        var path = Path.Combine(data, "logs", "recordum.log");
        if (!File.Exists(path)) return "";
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }
}

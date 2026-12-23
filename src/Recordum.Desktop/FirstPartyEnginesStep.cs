using Recordum.Plugins.ChartEngine;
using Recordum.Plugins.ExportEngine;
using Recordum.Presentation.Bootstrap;
using Recordum.UI.Diagnostics;

namespace Recordum.Desktop;

/// <summary>Accende i due plugin di casa, grafici ed esportazione. Uno che non parte toglie la sua funzione, non l'app: chi
/// la cerca se lo sente dire (la finestra di esportazione, la pagina dei grafici) e il motivo resta nel registro.</summary>
internal sealed class FirstPartyEnginesStep(IChartEngineActivator charts, IExportEngineActivator export) : IStartupStep
{
    public async Task RunAsync(CancellationToken ct = default)
    {
        await StartAsync("ChartEngine", charts.ActivateAsync, ct).ConfigureAwait(false);
        await StartAsync("ExportEngine", export.ActivateAsync, ct).ConfigureAwait(false);
    }

    private static async Task StartAsync(string name, Func<CancellationToken, Task> activate, CancellationToken ct)
    {
        try { await activate(ct).ConfigureAwait(false); }
        catch (Exception ex) when (!ct.IsCancellationRequested) { CrashLogger.Log($"FirstPartyEnginesStep ({name})", ex); }
    }
}

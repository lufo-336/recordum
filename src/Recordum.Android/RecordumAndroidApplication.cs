using Avalonia;
using Avalonia.Android;
using Recordum.UI;

namespace Recordum.Android;

// Il processo possiede lock, chiave e contenitore; l'activity riattacca la vista (spec §7.1b).
[global::Android.App.Application(Label = "Recordum", Icon = "@mipmap/ic_launcher")]
public class RecordumAndroidApplication : AvaloniaAndroidApplication<App>
{
    public RecordumAndroidApplication(nint handle, global::Android.Runtime.JniHandleOwnership ownership)
        : base(handle, ownership)
    {
    }

    // Il processo ":restart" di RestartActivity crea anch'esso l'Application: senza testa App non avvia la sequenza
    // d'avvio, così quel processo non prende il lock dei dati mentre l'app riparte.
    protected override AppBuilder CreateAppBuilder() =>
        AppBuilder.Configure(() => new App { Head = IsRestartProcess() ? null : new AndroidHead() }).UseAndroid();

    private static bool IsRestartProcess() =>
        global::Android.App.Application.ProcessName?.EndsWith(":restart", StringComparison.Ordinal) == true;
}

using Microsoft.Extensions.DependencyInjection;
using Recordum.Android.Security;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Startup;
using Recordum.UI.Bootstrap;
using Recordum.UI.Diagnostics;
using Recordum.UI.Phone;

namespace Recordum.Android;

/// <summary>La testa del telefono: cartella dati privata dell'app, portachiavi su Android Keystore e shell mobile.</summary>
public sealed class AndroidHead : IAppHead
{
    private AndroidKeystoreSecretStore? _secrets;

    public IReadOnlyList<string> Args => [];

    // La cartella predefinita: su Android LocalApplicationData sta dentro FilesDir (privata dell'app), e così
    // IsDefaultLocation è vero — sono i dati veri, --seed-demo li rifiuta (review Argon del Task 4).
    public RecordumOptions ResolveOptions() => RecordumOptions.Default();

    public ISecretStore CreateSecretStore(RecordumOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _secrets = new AndroidKeystoreSecretStore(options.DataDirectory, () => ProposedUnlockMode);
        return _secrets;
    }

    public RememberUnavailableReason MissingKeyringReason => RememberUnavailableReason.NoKeyring;

    public TimeSpan StoredKeyCap => Timeout.InfiniteTimeSpan;

    public bool UsesWindowsDpapi => false;

    public HomeRows DefaultHomeRows => HomeRows.Compact;

    public bool RunsSync => false;

    public DeviceUnlockMode? ProposedUnlockMode =>
        AndroidDeviceKeyAccess.ProbeProposedMode(global::Android.App.Application.Context);

    // Spenta anche dopo la scelta esplicita "Passphrase ogni volta": sennò al primo sblocco la casella già spuntata
    // riscrive la chiave e annulla la scelta (review del branch, 2026-12-04).
    public bool DefaultRememberOnDevice => ProposedUnlockMode is not null && _secrets?.PassphraseChosen != true;

    public DeviceUnlockMode? DeclinedUnlockMode(ISecretStore secrets) =>
        (secrets as AndroidKeystoreSecretStore)?.LastAttemptedDbKeyMode;

    public void AddShellServices(IServiceCollection services)
    {
        services.AddRecordumPhoneShell();
        services.AddSingleton<IApplicationLifetime, AndroidApplicationLifetime>();
        services.AddSingleton<IDeviceKeyAccess>(sp => new AndroidDeviceKeyAccess(
            global::Android.App.Application.Context,
            (AndroidKeystoreSecretStore)sp.GetRequiredService<ISecretStore>(),
            sp.GetRequiredService<IDbKeyProvider>()));
        // Onda 5, Task 5: fotocamera reale (senza NullCameraCapture in AddRecordumPhoneShell).
        services.AddSingleton(sp =>
        {
            var context = global::Android.App.Application.Context;
            var store = new global::Recordum.UI.Phone.PendingCameraCaptureStore(
                context.FilesDir!.AbsolutePath, sp.GetRequiredService<RecordumOptions>().TempDirectory);
            return new Media.AndroidCameraCapture(context, store, () => MainActivity.Current);
        });
        services.AddSingleton<global::Recordum.Presentation.Services.ICameraCapture>(
            sp => sp.GetRequiredService<Media.AndroidCameraCapture>());
        services.AddSingleton<IClipboard>(_ => new Services.AndroidClipboard(global::Android.App.Application.Context));
        services.AddSingleton<ITimerNotifier>(_ => new Notifications.AndroidTimerNotifier(
            global::Android.App.Application.Context, () => MainActivity.Current));
        services.AddSingleton<TimerNotifications>();
    }

    public Task<bool> CopyToClipboardAsync(string text) =>
        Services.AndroidClipboard.TrySetTextAsync(global::Android.App.Application.Context, text);

    public TimeSpan ElapsedSinceProcessStart() =>
        TimeSpan.FromMilliseconds(global::Android.OS.SystemClock.ElapsedRealtime() - global::Android.OS.Process.StartElapsedRealtime);

    public void Report(string line)
    {
        _ = global::Android.Util.Log.Info("Recordum", line);
        CrashLogger.Info(line);
    }

    /// <summary>Onda 5, Task 5: le righe MediaStore rimaste vuote da uno scatto interrotto (processo ucciso a
    /// fotocamera aperta) si cancellano, quelle con la foto restano nella Galleria; le copie <c>cam-*</c> rimaste in
    /// TempDirectory si cancellano. Fuori dal thread dell'interfaccia, una volta per processo anche se
    /// <c>ShowMain</c> si ripete: lo fa <see cref="Media.AndroidCameraCapture.SweepAtStartupAsync"/>.</summary>
    public void OnMainServicesReady(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _ = SweepCameraAsync(services.GetRequiredService<Media.AndroidCameraCapture>());
    }

    private async Task SweepCameraAsync(Media.AndroidCameraCapture camera)
    {
        try
        {
            var result = await camera.SweepAtStartupAsync().ConfigureAwait(false);
            if (result.Deleted + result.Kept > 0)
                Report($"camera sweep: {result.Deleted} righe vuote cancellate, {result.Kept} foto lasciate");
        }
#pragma warning disable CA1031 // pulizia di avvio: un guasto non deve fermare l'app
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("AndroidHead.CameraSweep", ex);
        }
    }
}

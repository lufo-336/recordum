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

namespace Recordum.Android;

/// <summary>La testa del telefono: cartella dati privata dell'app, portachiavi su Android Keystore e shell mobile.</summary>
public sealed class AndroidHead : IAppHead
{
    public IReadOnlyList<string> Args => [];

    // La cartella predefinita: su Android LocalApplicationData sta dentro FilesDir (privata dell'app), e così
    // IsDefaultLocation è vero — sono i dati veri, --seed-demo li rifiuta (review Argon del Task 4).
    public RecordumOptions ResolveOptions() => RecordumOptions.Default();

    public ISecretStore CreateSecretStore(RecordumOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new AndroidKeystoreSecretStore(options.DataDirectory, () => ProposedUnlockMode);
    }

    public RememberUnavailableReason MissingKeyringReason => RememberUnavailableReason.NoKeyring;

    public TimeSpan StoredKeyCap => Timeout.InfiniteTimeSpan;

    public bool UsesWindowsDpapi => false;

    public bool ShowsDeviceKeyInBackupPage => false;

    public HomeRows DefaultHomeRows => HomeRows.Compact;

    public bool RunsSync => false;

    public DeviceUnlockMode? ProposedUnlockMode =>
        AndroidDeviceKeyAccess.ProbeProposedMode(global::Android.App.Application.Context);

    public bool DefaultRememberOnDevice => ProposedUnlockMode is not null;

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
    }

    public TimeSpan ElapsedSinceProcessStart() =>
        TimeSpan.FromMilliseconds(global::Android.OS.SystemClock.ElapsedRealtime() - global::Android.OS.Process.StartElapsedRealtime);

    public void Report(string line)
    {
        _ = global::Android.Util.Log.Info("Recordum", line);
        CrashLogger.Info(line);
    }
}

using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Data.Security;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Startup;
using Recordum.UI.Bootstrap;

namespace Recordum.UI.Tests.Fixtures;

/// <summary>Una testa per i test: i default rispondono come quella del computer (DesktopHead), ogni proprieta' si
/// cambia per provare l'altro ramo (il "parametro muto"). Le registrazioni di shell sono quelle desktop.</summary>
public sealed class FakeAppHead : IAppHead
{
    public IReadOnlyList<string> Args { get; init; } = [];
    public RecordumOptions? Options { get; init; }
    public RememberUnavailableReason MissingKeyringReason { get; init; } =
        OperatingSystem.IsLinux() ? RememberUnavailableReason.NoKeyring : RememberUnavailableReason.NotSupported;
    public TimeSpan StoredKeyCap { get; init; } = StoredKeyUnlock.DefaultCap;
    public bool UsesWindowsDpapi { get; init; } = OperatingSystem.IsWindows();
    private bool? _showsDeviceKeyInBackupPage;
    public bool ShowsDeviceKeyInBackupPage
    {
        get => _showsDeviceKeyInBackupPage ?? !UsesWindowsDpapi;
        init => _showsDeviceKeyInBackupPage = value;
    }
    public HomeRows DefaultHomeRows { get; init; } = HomeRows.Comfortable;
    public bool RunsSync { get; init; } = true;
    public int ShellServicesCalls { get; private set; }
    public List<string> Reported { get; } = [];

    public RecordumOptions ResolveOptions() => Options ?? throw new InvalidOperationException("FakeAppHead senza Options");
    public Func<RecordumOptions, ISecretStore>? SecretStoreFactory { get; init; }
    public ISecretStore CreateSecretStore(RecordumOptions options) => SecretStoreFactory?.Invoke(options) ?? new NullSecretStore();

    public void AddShellServices(IServiceCollection services)
    {
        ShellServicesCalls++;
        services.AddRecordumDesktopShell();
    }

    public TimeSpan ElapsedSinceProcessStart() => TimeSpan.Zero;
    public void Report(string line) => Reported.Add(line);
    public DeviceUnlockMode? ProposedUnlockMode { get; init; }
    public bool DefaultRememberOnDevice { get; init; } = true;
    public DeviceUnlockMode? DeclinedMode { get; init; }
    public DeviceUnlockMode? DeclinedUnlockMode(ISecretStore secrets) => DeclinedMode;
    public IServiceProvider? MainServicesReadyWith { get; private set; }
    public int MainServicesReadyCalls { get; private set; }

    public Func<string, Task<bool>>? CopyToClipboardHandler { get; init; }
    public List<string> CopiedToClipboard { get; } = [];

    public Task<bool> CopyToClipboardAsync(string text)
    {
        CopiedToClipboard.Add(text);
        return CopyToClipboardHandler?.Invoke(text) ?? Task.FromResult(false);
    }

    public void OnMainServicesReady(IServiceProvider services)
    {
        MainServicesReadyCalls++;
        MainServicesReadyWith = services;
    }
}

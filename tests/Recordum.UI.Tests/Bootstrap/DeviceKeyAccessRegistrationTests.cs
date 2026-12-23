using Avalonia.Headless.XUnit;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Data.Security;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Services;
using Recordum.UI.Bootstrap;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Bootstrap;

public sealed class DeviceKeyAccessRegistrationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"recordum-dka-{Guid.NewGuid():N}");

    private sealed class FixedKey : IDbKeyProvider
    {
        public string ProviderId => "fixed-test-key";
        public ValueTask<KeyMaterial> GetKeyAsync(CancellationToken ct = default) =>
            ValueTask.FromResult(new KeyMaterial([.. Enumerable.Range(0, KeyMaterial.LengthBytes).Select(i => (byte)(i + 1))]));
    }

    private sealed class MemorySecretStore(bool available) : ISecretStore
    {
        private readonly Dictionary<SecretKind, string> _items = [];
        public bool IsAvailable => available;
        public string? TryRead(SecretKind kind) => _items.GetValueOrDefault(kind);
        public void Write(SecretKind kind, string value) => _items[kind] = value;
        public void Delete(SecretKind kind) => _items.Remove(kind);
    }

    private ServiceProvider Build(FakeAppHead head, ISecretStore secrets) => AppComposition.BuildServices(
        RecordumOptions.Resolve([RecordumOptions.DataDirectoryArgument, _dir], _ => null),
        new FixedKey(),
        secrets,
        head);

    [Fact]
    public void Desktop_shell_registers_IDeviceKeyAccess_and_phone_shell_defers_it_to_AndroidHead()
    {
        var desktop = new ServiceCollection().AddRecordumAvaloniaCommon().AddRecordumDesktopShell();
        var phone = new ServiceCollection().AddRecordumPhoneShell();

        desktop.Should().Contain(d => d.ServiceType == typeof(IDeviceKeyAccess));
        phone.Should().NotContain(d => d.ServiceType == typeof(IDeviceKeyAccess));
    }

    [AvaloniaFact]
    public async Task Desktop_with_Windows_DPAPI_offers_no_modes()
    {
        using var sp = Build(new FakeAppHead { UsesWindowsDpapi = true }, new NullSecretStore());

        var access = sp.GetRequiredService<IDeviceKeyAccess>();

        access.Should().BeOfType<DesktopDeviceKeyAccess>();
        access.SupportedModes.Should().BeEmpty();
        access.ProposedMode.Should().BeNull();
        await Assert.ThrowsAsync<NotSupportedException>(() => access.SetModeAsync(DeviceUnlockMode.Remembered));
    }

    [AvaloniaFact]
    public void Desktop_without_DPAPI_and_without_keyring_offers_only_passphrase()
    {
        using var sp = Build(new FakeAppHead { UsesWindowsDpapi = false }, new NullSecretStore());

        var access = sp.GetRequiredService<IDeviceKeyAccess>();

        access.SupportedModes.Should().Equal(DeviceUnlockMode.PassphraseEachTime);
        access.ProposedMode.Should().BeNull();
    }

    [AvaloniaFact]
    public async Task Desktop_with_an_available_keyring_reads_and_switches_between_Remembered_and_PassphraseEachTime()
    {
        var store = new MemorySecretStore(available: true);
        using var sp = Build(new FakeAppHead { UsesWindowsDpapi = false }, store);

        var access = sp.GetRequiredService<IDeviceKeyAccess>();

        access.SupportedModes.Should().Equal(DeviceUnlockMode.Remembered, DeviceUnlockMode.PassphraseEachTime);
        access.ProposedMode.Should().Be(DeviceUnlockMode.Remembered);
        (await access.GetModeAsync()).Should().Be(DeviceUnlockMode.PassphraseEachTime);

        await access.SetModeAsync(DeviceUnlockMode.Remembered);
        (await access.GetModeAsync()).Should().Be(DeviceUnlockMode.Remembered);
        store.TryRead(SecretKind.DbKey).Should().NotBeNullOrWhiteSpace();

        await access.SetModeAsync(DeviceUnlockMode.PassphraseEachTime);
        (await access.GetModeAsync()).Should().Be(DeviceUnlockMode.PassphraseEachTime);
        store.TryRead(SecretKind.DbKey).Should().BeNull();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }
}

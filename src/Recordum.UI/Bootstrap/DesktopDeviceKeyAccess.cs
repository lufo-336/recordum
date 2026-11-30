using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Services;

namespace Recordum.UI.Bootstrap;

/// <summary>Accesso alla chiave sul computer: su Windows (DPAPI) nessun modo selezionabile; altrove
/// "Senza chiedere" (libsecret) o "Passphrase ogni volta".</summary>
public sealed class DesktopDeviceKeyAccess(
    ISecretStore secrets,
    IDbKeyProvider keyProvider,
    bool usesWindowsDpapi) : IDeviceKeyAccess
{
    private readonly ISecretStore _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
    private readonly IDbKeyProvider _keyProvider = keyProvider ?? throw new ArgumentNullException(nameof(keyProvider));

    public bool CanHideInRecents => false;

    public bool IsConfirmingUser => false;

    public IReadOnlyList<DeviceUnlockMode> SupportedModes =>
        usesWindowsDpapi
            ? []
            : _secrets.IsAvailable
                ? [DeviceUnlockMode.Remembered, DeviceUnlockMode.PassphraseEachTime]
                : [DeviceUnlockMode.PassphraseEachTime];

    public DeviceUnlockMode? ProposedMode =>
        usesWindowsDpapi || !_secrets.IsAvailable ? null : DeviceUnlockMode.Remembered;

    public Task<DeviceUnlockMode> GetModeAsync(CancellationToken ct = default)
    {
        if (usesWindowsDpapi) return Task.FromResult(DeviceUnlockMode.PassphraseEachTime);
        return Task.Run(() =>
        {
            try
            {
                return _secrets.IsAvailable && _secrets.TryRead(SecretKind.DbKey) is not null
                    ? DeviceUnlockMode.Remembered
                    : DeviceUnlockMode.PassphraseEachTime;
            }
            catch (SecretStoreUnavailableException)
            {
                return DeviceUnlockMode.PassphraseEachTime;
            }
        }, ct);
    }

    public async Task SetModeAsync(DeviceUnlockMode mode, CancellationToken ct = default)
    {
        if (!SupportedModes.Contains(mode))
            throw new NotSupportedException($"Unlock mode {mode} is not supported on this desktop device.");

        if (mode == DeviceUnlockMode.Remembered)
        {
            using var key = await _keyProvider.GetKeyAsync(ct).ConfigureAwait(false);
            var encoded = Convert.ToBase64String(key.RawKey);
            await Task.Run(() => _secrets.Write(SecretKind.DbKey, encoded), ct).ConfigureAwait(false);
            return;
        }

        await Task.Run(() => _secrets.Delete(SecretKind.DbKey), ct).ConfigureAwait(false);
    }

    public Task<bool> ConfirmUserAsync(CancellationToken ct = default) => Task.FromResult(false);
}

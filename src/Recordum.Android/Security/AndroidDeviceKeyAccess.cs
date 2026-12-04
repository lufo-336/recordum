using System.Globalization;
using Android.App;
using Android.Hardware.Biometrics;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Services;

namespace Recordum.Android.Security;

/// <summary>Accesso alla configurazione del portachiavi Android: legge le capacità reali del dispositivo
/// (impronta forte, blocco schermo sicuro), legge e cambia il modo attivo su <see cref="AndroidKeystoreSecretStore"/>
/// e conferma la presenza dell'utente tramite <see cref="BiometricGate"/>.</summary>
public sealed class AndroidDeviceKeyAccess(
    global::Android.Content.Context context,
    AndroidKeystoreSecretStore secrets,
    IDbKeyProvider keyProvider) : IDeviceKeyAccess
{
    // Costanti da Android BiometricManager (API 30).
    private const int AuthBiometricStrong = 15;
    private const int BiometricSuccess = 0;

    private readonly global::Android.Content.Context _context = context ?? throw new ArgumentNullException(nameof(context));
    private readonly AndroidKeystoreSecretStore _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
    private readonly IDbKeyProvider _keyProvider = keyProvider ?? throw new ArgumentNullException(nameof(keyProvider));
    private int _confirmingCount;

    public bool CanHideInRecents => OperatingSystem.IsAndroidVersionAtLeast(33);

    public bool IsConfirmingUser => Volatile.Read(ref _confirmingCount) > 0;

    public IReadOnlyList<DeviceUnlockMode> SupportedModes =>
        BuildSupportedModes(HasBiometricStrong(_context), HasDeviceSecureLock(_context));

    public DeviceUnlockMode? ProposedMode => ProbeProposedMode(_context);

    public Task<DeviceUnlockMode> GetModeAsync(CancellationToken ct = default) =>
        Task.Run(() => _secrets.CurrentDbKeyMode(), ct);

    public async Task SetModeAsync(DeviceUnlockMode mode, CancellationToken ct = default)
    {
        if (!SupportedModes.Contains(mode))
            throw new NotSupportedException($"Unlock mode {mode} is not available on this device.");

        if (mode == DeviceUnlockMode.PassphraseEachTime)
        {
            await Task.Run(_secrets.ChoosePassphraseEachTime, ct).ConfigureAwait(false);
            return;
        }

        using var key = await _keyProvider.GetKeyAsync(ct).ConfigureAwait(false);
        var encoded = Convert.ToBase64String(key.RawKey);
        await Task.Run(() => _secrets.WriteDbKey(encoded, mode), ct).ConfigureAwait(false);
    }

    public async Task<bool> ConfirmUserAsync(CancellationToken ct = default)
    {
        Interlocked.Increment(ref _confirmingCount);
        try
        {
            var mode = await GetModeAsync(ct).ConfigureAwait(false);
            if (mode is not (DeviceUnlockMode.Biometric or DeviceUnlockMode.ScreenLock))
                return false;

            try
            {
                // La conferma decifra davvero la chiave salvata: il riquadro è legato alla chiave del Keystore
                // (CryptoObject), così un'impronta aggiunta da altri, che invalida "recordum.bio", non apre il velo
                // né abbassa la protezione (spec §2, review del branch 2026-12-04). Un riquadro senza cifra
                // accetterebbe qualunque impronta registrata sul telefono.
                var stored = await Task.Run(() => _secrets.TryRead(SecretKind.DbKey), ct).ConfigureAwait(false);
                return stored is not null;
            }
            catch (SecretStoreUnavailableException)
            {
                return false;
            }
        }
        finally
        {
            Interlocked.Decrement(ref _confirmingCount);
        }
    }

    internal static IReadOnlyList<DeviceUnlockMode> BuildSupportedModes(bool hasBiometric, bool hasScreenLock)
    {
        var modes = new List<DeviceUnlockMode>(4);
        if (hasBiometric) modes.Add(DeviceUnlockMode.Biometric);
        if (hasScreenLock) modes.Add(DeviceUnlockMode.ScreenLock);
        modes.Add(DeviceUnlockMode.Remembered);
        modes.Add(DeviceUnlockMode.PassphraseEachTime);
        return modes;
    }

    internal static DeviceUnlockMode? ProposeMode(bool hasBiometric, bool hasScreenLock) =>
        hasBiometric ? DeviceUnlockMode.Biometric
        : hasScreenLock ? DeviceUnlockMode.ScreenLock
        : null;

    internal static DeviceUnlockMode? ProbeProposedMode(global::Android.Content.Context context) =>
        ProposeMode(HasBiometricStrong(context), HasDeviceSecureLock(context));

    internal static bool HasBiometricStrong(global::Android.Content.Context context)
    {
        var manager = context.GetSystemService(global::Android.Content.Context.BiometricService) as BiometricManager;
        if (manager is null) return false;
        // VERIFICARE-API: BiometricManager.CanAuthenticate(int authenticators) vs enum su .NET for Android
        return Convert.ToInt32(manager.CanAuthenticate(AuthBiometricStrong), CultureInfo.InvariantCulture) == BiometricSuccess;
    }

    internal static bool HasDeviceSecureLock(global::Android.Content.Context context)
    {
        var keyguard = context.GetSystemService(global::Android.Content.Context.KeyguardService) as KeyguardManager;
        return keyguard?.IsDeviceSecure == true;
    }
}

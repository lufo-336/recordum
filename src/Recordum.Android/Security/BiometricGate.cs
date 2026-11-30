using System.Globalization;
using Android.Hardware.Biometrics;
using Javax.Crypto;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Android.Security;

/// <summary>Mostra il riquadro biometrico/blocco schermo di sistema sul thread UI e attende il risultato su un
/// <see cref="TaskCompletionSource{TResult}"/> (chiamabile da un thread del pool, come vuole <see cref="ISecretStore"/>).</summary>
internal static class BiometricGate
{
    private const int ErrorHwUnavailable = 1;
    private const int ErrorCanceled = 5;
    private const int ErrorLockout = 7;
    private const int ErrorLockoutPermanent = 9;
    private const int ErrorUserCanceled = 10;
    private const int ErrorNegativeButton = 13;

    // Costanti da Android BiometricManager.Authenticators (API 30).
    private const int AuthBiometricStrong = 15;
    private const int AuthDeviceCredential = 32768;

    internal static SecretDeclineReason MapErrorCode(int errorCode) => errorCode switch
    {
        ErrorUserCanceled or ErrorCanceled or ErrorNegativeButton => SecretDeclineReason.Cancelled,
        ErrorLockout or ErrorLockoutPermanent => SecretDeclineReason.TooManyAttempts,
        ErrorHwUnavailable or _ => SecretDeclineReason.Unavailable,
    };

    internal static int AuthenticatorsFor(DeviceUnlockMode mode) => mode switch
    {
        DeviceUnlockMode.Biometric => AuthBiometricStrong,
        DeviceUnlockMode.ScreenLock => AuthBiometricStrong | AuthDeviceCredential,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Interactive mode expected."),
    };

    public static async Task<Cipher?> AuthenticateAsync(
        DeviceUnlockMode mode,
        Cipher? cipher,
        CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested)
            throw new SecretStoreUnavailableException("Biometric authentication was cancelled.", SecretDeclineReason.Cancelled);

        var activity = MainActivity.Current
            ?? throw new SecretStoreUnavailableException("No active Android activity for biometric prompt.", SecretDeclineReason.Unavailable);

        var tcs = new TaskCompletionSource<Cipher?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var signal = new global::Android.OS.CancellationSignal();
        using var registration = ct.Register(() => signal.Cancel());

        activity.RunOnUiThread(() =>
        {
            try
            {
                var executor = activity.MainExecutor!;
                var builder = new BiometricPrompt.Builder(activity)
                    .SetTitle(Strings.Biometric_Title)
                    // VERIFICARE-API: SetAllowedAuthenticators(int) accetta le costanti BiometricStrong / DeviceCredential su API 30
                    .SetAllowedAuthenticators(AuthenticatorsFor(mode));

                if (mode == DeviceUnlockMode.Biometric)
                {
                    builder.SetSubtitle(Strings.Biometric_Subtitle);
                    builder.SetNegativeButton(
                        Strings.Biometric_UsePassphrase,
                        executor,
                        new NegativeClickListener(tcs));
                }
                else
                {
                    builder.SetSubtitle(Strings.Biometric_Subtitle_ScreenLock);
                    // Nessun pulsante negativo con DEVICE_CREDENTIAL: Android lo vieta (sonda 2).
                }

                var prompt = builder.Build();
                var callback = new AuthCallback(tcs, cipher);
                if (cipher is not null)
                {
                    var crypto = new BiometricPrompt.CryptoObject(cipher);
                    prompt.Authenticate(crypto, signal, executor, callback);
                }
                else
                {
                    prompt.Authenticate(signal, executor, callback);
                }
            }
#pragma warning disable CA1031 // una eccezione sul thread UI non deve lasciare appeso il thread chiamante
            catch (Exception ex)
#pragma warning restore CA1031
            {
                tcs.TrySetException(new SecretStoreUnavailableException(
                    "Unable to display the biometric prompt.",
                    ex,
                    SecretDeclineReason.Unavailable));
            }
        });

        return await tcs.Task.ConfigureAwait(false);
    }

    private sealed class NegativeClickListener(TaskCompletionSource<Cipher?> tcs)
        : Java.Lang.Object, global::Android.Content.IDialogInterfaceOnClickListener
    {
        public void OnClick(global::Android.Content.IDialogInterface? dialog, int which) =>
            tcs.TrySetException(new SecretStoreUnavailableException(
                "Biometric prompt dismissed with passphrase button.",
                SecretDeclineReason.Cancelled));
    }

    private sealed class AuthCallback(TaskCompletionSource<Cipher?> tcs, Cipher? fallbackCipher)
        : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result) =>
            tcs.TrySetResult(result?.CryptoObject?.Cipher ?? fallbackCipher);

        // VERIFICARE-API: firma OnAuthenticationError(BiometricErrorCode, ICharSequence?) vs (int, ICharSequence?)
        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString)
        {
            var code = Convert.ToInt32(errorCode, CultureInfo.InvariantCulture);
            var reason = MapErrorCode(code);
            tcs.TrySetException(new SecretStoreUnavailableException(
                $"Biometric authentication declined (code {code}).",
                reason));
        }

        public override void OnAuthenticationFailed()
        {
            // Singolo tentativo non riconosciuto: il riquadro resta aperto, non completare il Task.
        }
    }
}

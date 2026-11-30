using System.Globalization;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Startup;

namespace Recordum.Presentation.Tests.ViewModels.Startup;

[Collection(ProcessGlobalCultureCollection.Name)]
public class UnlockViewModelDeclinedTests
{
    private static readonly IDbKeyProvider Provider = new FixedKeyProvider(new byte[KeyMaterial.LengthBytes]);

    [Theory]
    [InlineData("en-US", SecretDeclineReason.Cancelled, null, "Unlock cancelled: type the passphrase, or try again.")]
    [InlineData("en-US", SecretDeclineReason.TooManyAttempts, null, "Too many attempts: the phone has paused the fingerprint for a while. Type the passphrase.")]
    [InlineData("en-US", SecretDeclineReason.Unavailable, null, "The phone's keystore is not available right now. Type the passphrase.")]
    [InlineData("en-US", SecretDeclineReason.KeyInvalidated, DeviceUnlockMode.Biometric, "A new fingerprint was added to the phone, so the saved key no longer opens Recordum. Type the passphrase once to turn the fingerprint back on.")]
    [InlineData("en-US", SecretDeclineReason.KeyInvalidated, DeviceUnlockMode.ScreenLock, "The phone's screen lock changed, so the saved key no longer opens Recordum. Type the passphrase once to turn it back on.")]
    [InlineData("it-IT", SecretDeclineReason.Cancelled, null, "Sblocco annullato: scrivi la passphrase, o riprova.")]
    [InlineData("it-IT", SecretDeclineReason.TooManyAttempts, null, "Troppi tentativi: il telefono ha sospeso l'impronta per un po'. Scrivi la passphrase.")]
    [InlineData("it-IT", SecretDeclineReason.Unavailable, null, "Il portachiavi del telefono ora non è disponibile. Scrivi la passphrase.")]
    [InlineData("it-IT", SecretDeclineReason.KeyInvalidated, DeviceUnlockMode.Biometric, "Sul telefono è stata aggiunta un'impronta, quindi la chiave salvata non apre più Recordum. Scrivi la passphrase una volta per riattivare l'impronta.")]
    [InlineData("it-IT", SecretDeclineReason.KeyInvalidated, DeviceUnlockMode.ScreenLock, "Il blocco schermo del telefono è cambiato, quindi la chiave salvata non apre più Recordum. Scrivi la passphrase una volta per riattivarlo.")]
    public void Each_decline_reason_maps_to_the_expected_localized_message(
        string culture,
        SecretDeclineReason reason,
        DeviceUnlockMode? declinedMode,
        string expected)
    {
        var previous = Strings.Culture;
        try
        {
            Strings.Culture = CultureInfo.GetCultureInfo(culture);
            var vm = new UnlockViewModel(
                new FakeDbUnlockService(),
                DbUnlockState.NeedsPassphrase,
                canRememberOnDevice: true,
                storedKeyRejected: false,
                declined: reason,
                declinedMode: declinedMode,
                proposedMode: declinedMode ?? DeviceUnlockMode.Biometric);

            Assert.True(vm.ShowDeclined);
            Assert.Equal(expected, vm.DeclinedMessage);
        }
        finally
        {
            Strings.Culture = previous;
        }
    }

    [Fact]
    public void Without_a_decline_reason_no_banner_and_no_retry_are_shown()
    {
        var vm = new UnlockViewModel(
            new FakeDbUnlockService(),
            DbUnlockState.NeedsPassphrase,
            canRememberOnDevice: true,
            storedKeyRejected: false);

        Assert.False(vm.ShowDeclined);
        Assert.Null(vm.DeclinedMessage);
        Assert.False(vm.ShowRetryBiometric);
    }

    [Theory]
    [InlineData(DeviceUnlockMode.Biometric, true)]
    [InlineData(DeviceUnlockMode.ScreenLock, false)]
    public void After_KeyInvalidated_the_checkbox_is_checked_by_default(DeviceUnlockMode mode, bool isReEnableLabel)
    {
        var previous = Strings.Culture;
        try
        {
            Strings.Culture = CultureInfo.GetCultureInfo("en-US");
            var vm = new UnlockViewModel(
                new FakeDbUnlockService(),
                DbUnlockState.NeedsPassphrase,
                canRememberOnDevice: true,
                storedKeyRejected: false,
                declined: SecretDeclineReason.KeyInvalidated,
                declinedMode: mode,
                proposedMode: mode,
                rememberOnDeviceDefault: false);

            Assert.True(vm.RememberOnDevice);
            Assert.Equal(
                isReEnableLabel ? Strings.Unlock_Biometric_ReEnable : Strings.Unlock_ScreenLock_Enable,
                vm.RememberLabel);
            Assert.Equal(Strings.Unlock_Biometric_Fallback, vm.BiometricFallbackHint);
        }
        finally
        {
            Strings.Culture = previous;
        }
    }

    [Theory]
    [InlineData(DeviceUnlockMode.Biometric)]
    [InlineData(DeviceUnlockMode.ScreenLock)]
    public void After_Cancelled_the_checkbox_keeps_its_initial_default_when_false(DeviceUnlockMode mode)
    {
        var vm = new UnlockViewModel(
            new FakeDbUnlockService(),
            DbUnlockState.NeedsPassphrase,
            canRememberOnDevice: true,
            storedKeyRejected: false,
            declined: SecretDeclineReason.Cancelled,
            declinedMode: mode,
            proposedMode: mode,
            rememberOnDeviceDefault: false);

        Assert.False(vm.RememberOnDevice);
    }

    [Theory]
    [InlineData(DeviceUnlockMode.Biometric, true, "Open with my fingerprint", true)]
    [InlineData(DeviceUnlockMode.ScreenLock, true, "Open with the phone's screen lock (fingerprint or PIN)", true)]
    [InlineData(null, false, "Remember on this device", false)]
    [InlineData(null, null, "Remember on this device", true)]
    public void Checkbox_label_and_default_state_follow_the_proposed_mode(
        DeviceUnlockMode? proposedMode,
        bool? defaultRemember,
        string expectedLabel,
        bool expectedChecked)
    {
        var previous = Strings.Culture;
        try
        {
            Strings.Culture = CultureInfo.GetCultureInfo("en-US");
            var vm = new UnlockViewModel(
                new FakeDbUnlockService(),
                DbUnlockState.NeedsCreation,
                canRememberOnDevice: true,
                storedKeyRejected: false,
                proposedMode: proposedMode,
                rememberOnDeviceDefault: defaultRemember);

            Assert.True(vm.ShowRemember);
            Assert.Equal(expectedLabel, vm.RememberLabel);
            Assert.Equal(expectedChecked, vm.RememberOnDevice);
            if (proposedMode is DeviceUnlockMode.Biometric or DeviceUnlockMode.ScreenLock)
                Assert.Equal(Strings.Unlock_Biometric_Fallback, vm.BiometricFallbackHint);
            else
                Assert.Null(vm.BiometricFallbackHint);
        }
        finally
        {
            Strings.Culture = previous;
        }
    }

    [Fact]
    public async Task Cancelled_shows_retry_button_and_a_successful_retry_completes_unlock()
    {
        var service = new FakeDbUnlockService
        {
            StoredKey = new StoredKeyResult(StoredKeyOutcome.Unlocked, Provider),
        };
        var vm = new UnlockViewModel(
            service,
            DbUnlockState.NeedsPassphrase,
            canRememberOnDevice: true,
            storedKeyRejected: false,
            declined: SecretDeclineReason.Cancelled,
            proposedMode: DeviceUnlockMode.Biometric);

        Assert.True(vm.ShowRetryBiometric);
        Assert.True(vm.RetryBiometricCommand.CanExecute(null));

        await vm.RetryBiometricCommand.ExecuteAsync(null);

        Assert.Same(Provider, await vm.Result);
    }

    [Fact]
    public async Task Retry_that_discovers_KeyInvalidated_updates_the_banner_and_hides_retry()
    {
        var previous = Strings.Culture;
        try
        {
            Strings.Culture = CultureInfo.GetCultureInfo("en-US");
            var service = new FakeDbUnlockService
            {
                StoredKey = new StoredKeyResult(StoredKeyOutcome.Declined, null, SecretDeclineReason.KeyInvalidated),
            };
            var vm = new UnlockViewModel(
                service,
                DbUnlockState.NeedsPassphrase,
                canRememberOnDevice: true,
                storedKeyRejected: false,
                declined: SecretDeclineReason.Cancelled,
                declinedMode: DeviceUnlockMode.Biometric,
                proposedMode: DeviceUnlockMode.Biometric);

            vm.RememberOnDevice = false;
            await vm.RetryBiometricCommand.ExecuteAsync(null);

            Assert.False(vm.ShowRetryBiometric);
            Assert.Equal(Strings.Unlock_Declined_KeyInvalidated, vm.DeclinedMessage);
            Assert.Equal(Strings.Unlock_Biometric_ReEnable, vm.RememberLabel);
            Assert.True(vm.RememberOnDevice);
            Assert.False(vm.Result.IsCompleted);
        }
        finally
        {
            Strings.Culture = previous;
        }
    }
}

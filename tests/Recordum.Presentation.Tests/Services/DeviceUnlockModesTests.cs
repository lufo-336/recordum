using Recordum.Presentation.Services;
using Xunit;

namespace Recordum.Presentation.Tests.Services;

public class DeviceUnlockModesTests
{
    [Theory]
    // L'impronta resta solo se il telefono ha ancora un'impronta forte (proposto = Biometric).
    [InlineData(DeviceUnlockMode.Biometric, DeviceUnlockMode.Biometric, DeviceUnlockMode.Biometric)]
    [InlineData(DeviceUnlockMode.Biometric, DeviceUnlockMode.ScreenLock, DeviceUnlockMode.ScreenLock)]
    [InlineData(DeviceUnlockMode.Biometric, null, null)]
    // Il blocco schermo resta finché il telefono ha un blocco sicuro.
    [InlineData(DeviceUnlockMode.ScreenLock, DeviceUnlockMode.Biometric, DeviceUnlockMode.ScreenLock)]
    [InlineData(DeviceUnlockMode.ScreenLock, DeviceUnlockMode.ScreenLock, DeviceUnlockMode.ScreenLock)]
    [InlineData(DeviceUnlockMode.ScreenLock, null, null)]
    // "Senza chiedere" non dipende dal telefono.
    [InlineData(DeviceUnlockMode.Remembered, null, DeviceUnlockMode.Remembered)]
    [InlineData(DeviceUnlockMode.Remembered, DeviceUnlockMode.Biometric, DeviceUnlockMode.Remembered)]
    public void PreferUsable_keeps_the_preferred_mode_only_while_the_device_supports_it(
        DeviceUnlockMode preferred, DeviceUnlockMode? proposed, DeviceUnlockMode? expected) =>
        Assert.Equal(expected, DeviceUnlockModes.PreferUsable(preferred, proposed));

    [Theory]
    [InlineData(null, DeviceUnlockMode.Biometric, DeviceUnlockMode.Biometric)]
    [InlineData(null, null, null)]
    [InlineData(DeviceUnlockMode.PassphraseEachTime, DeviceUnlockMode.ScreenLock, DeviceUnlockMode.ScreenLock)]
    public void PreferUsable_falls_back_to_the_proposed_mode(
        DeviceUnlockMode? preferred, DeviceUnlockMode? proposed, DeviceUnlockMode? expected) =>
        Assert.Equal(expected, DeviceUnlockModes.PreferUsable(preferred, proposed));
}

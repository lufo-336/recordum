using Recordum.Presentation.ViewModels.Quick;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Services.Null;
using Recordum.UI.Tests.Services;
using Xunit;

namespace Recordum.UI.Tests.Phone;

public class PhoneShellServicesTests
{
    private static ServiceProvider BuildPhone()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppSettingService, FakeAppSettingService>();
        services.AddRecordumPhoneShell();
        return services.BuildServiceProvider();
    }

    [AvaloniaFact]
    public void All_launchers_resolve_to_PhoneNavigator()
    {
        var sp = BuildPhone();
        var navigator = sp.GetRequiredService<PhoneNavigator>();
        sp.GetRequiredService<IHabitNavigator>().Should().BeSameAs(navigator);
        sp.GetRequiredService<IHabitTemplatePickerLauncher>().Should().BeSameAs(navigator);
        sp.GetRequiredService<IHabitBuilderLauncher>().Should().BeSameAs(navigator);
        sp.GetRequiredService<ISettingsWindowLauncher>().Should().BeSameAs(navigator);
    }

    [AvaloniaFact]
    public async Task Launchers_before_the_pages_exist_resolve_cancelled_not_throw()
    {
        // Fino al Task 8 il selettore e il creatore non hanno pagina: annullato, mai un'eccezione.
        var navigator = BuildPhone().GetRequiredService<PhoneNavigator>();
        (await navigator.PickAsync(ct: TestContext.Current.CancellationToken)).Should().BeNull();
        (await navigator.LaunchAsync(ct: TestContext.Current.CancellationToken)).Should().BeNull();
        (await navigator.LaunchFromTemplateAsync(Guid.NewGuid(), ct: TestContext.Current.CancellationToken)).Should().BeNull();
        await navigator.Invoking(n => n.ShowAsync()).Should().NotThrowAsync("senza cornice non fa niente");
        await navigator.Invoking(n => n.OpenHabitAtDayAsync(Guid.NewGuid(), "x", new DateOnly(2026, 3, 15)))
            .Should().NotThrowAsync("senza cornice non fa niente");
    }

    [Fact]
    public void The_phone_turns_on_the_session_timer_from_the_Home_whatever_the_order_with_the_core()
    {
        // AddRecordumCore registra il default spento con TryAdd: prima o dopo la cornice, sul telefono vince l'acceso.
        var phoneFirst = new ServiceCollection().AddRecordumPhoneShell();
        phoneFirst.TryAddSingleton(new QuickActionOptions());
        var coreFirst = new ServiceCollection();
        coreFirst.TryAddSingleton(new QuickActionOptions());
        coreFirst.AddRecordumPhoneShell();

        phoneFirst.BuildServiceProvider().GetRequiredService<QuickActionOptions>().SessionTimerFromHome.Should().BeTrue();
        coreFirst.BuildServiceProvider().GetRequiredService<QuickActionOptions>().SessionTimerFromHome.Should().BeTrue();
        new ServiceCollection().AddRecordumAvaloniaCommon().AddRecordumDesktopShell()
            .Should().NotContain(d => d.ServiceType == typeof(QuickActionOptions), "il computer resta col default del core");
    }

    [Fact]
    public void Every_host_abstraction_registered_by_the_desktop_head_is_also_registered_by_the_phone_head()
    {
        // La guardia che nessuna astrazione della shell resta senza implementazione sul telefono: un servizio mancante
        // compila e muore all'avvio (CLAUDE.md §4). IApplicationLifetime e IDeviceKeyAccess li registra la testa Android stessa.
        var desktop = new ServiceCollection().AddRecordumAvaloniaCommon().AddRecordumDesktopShell()
            .Select(d => d.ServiceType).ToHashSet();
        var phone = new ServiceCollection().AddRecordumPhoneShell().Select(d => d.ServiceType).ToHashSet();

        desktop.Remove(typeof(IApplicationLifetime));
        desktop.Remove(typeof(IDeviceKeyAccess));
        desktop.Except(phone).Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task The_confirmation_is_the_phone_sheet_and_says_no_without_a_shell()
    {
        var dialog = BuildPhone().GetRequiredService<IConfirmationDialog>();
        dialog.Should().BeOfType<PhoneConfirmationDialog>();
        (await dialog.ConfirmAsync("t", "m", Strings.Confirm_Delete)).Should().BeFalse("prima della cornice non c'è un foglio: mai una conferma silenziosa");
    }

    [Fact]
    public async Task Camera_capture_resolves_to_null_and_reports_unavailable()
    {
        var sp = BuildPhone();
        var camera = sp.GetRequiredService<ICameraCapture>();
        camera.Should().BeOfType<NullCameraCapture>();
        camera.IsAvailable.Should().BeFalse();
        (await camera.CaptureAsync(TestContext.Current.CancellationToken))
            .Should().Be(new CameraCaptureResult(CameraCaptureStatus.Unavailable));
    }
}

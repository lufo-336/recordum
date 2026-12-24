using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Data.Backup;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Export;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.Quick;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Services.Null;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Tests.Services;
using Xunit;

namespace Recordum.UI.Tests.Phone;

public class PhoneShellServicesTests
{
    // Elenco chiuso dei servizi piattaforma lasciati ad AndroidHead.AddShellServices (mai mascherati con Null* in AddRecordumPhoneShell).
    private static readonly Type[] DeferredToAndroidHead =
    [
        typeof(IApplicationLifetime),
        typeof(IDeviceKeyAccess),
        typeof(ICameraCapture),
        typeof(IClipboard),
        typeof(ITimerNotifier),
        typeof(TimerNotifications),
    ];

    // Funzioni spente per contratto sul telefono (unica eccezione ammessa per implementazioni Null* in AddRecordumPhoneShell).
    // IFolderPicker: i backup automatici del telefono vanno in due file scelti (IAutoBackupDocuments), non in una cartella.
    private static readonly HashSet<Type> AllowedNullOnPhone =
    [
        typeof(IFolderOpener),
        typeof(IExportDialogLauncher),
        typeof(ISaveFileDialog),
        typeof(IScreenColorPicker),
        typeof(IEditorAvailability),
        typeof(IFolderPicker),
    ];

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
    public void The_automatic_backup_goes_to_two_files_on_the_phone_and_to_a_folder_on_the_computer()
    {
        var phone = new PrivateDbHost("phone-backup-place", s => s.AddRecordumPhoneShell()).Provider;
        phone.GetRequiredService<IAutoBackupDestination>().Should().BeOfType<PhoneBackupDocuments>()
            .And.BeSameAs(phone.GetRequiredService<IAutoBackupDocuments>(), "chi sceglie i file e chi li scrive sono la stessa cosa");
        phone.GetRequiredService<IAutoBackupDocuments>().IsAvailable.Should().BeTrue();

        var computer = new PrivateDbHost("computer-backup-place").Provider;
        computer.GetRequiredService<IAutoBackupDestination>().Should().BeOfType<FolderBackupDestination>();
        computer.GetRequiredService<IAutoBackupDocuments>().Should().BeOfType<NullAutoBackupDocuments>().Which.IsAvailable.Should().BeFalse();
    }

    [Fact]
    public void The_first_backup_check_comes_soon_after_the_Home_on_the_phone_and_two_minutes_later_on_the_computer()
    {
        new PrivateDbHost("phone-backup-delay", s => s.AddRecordumPhoneShell()).Provider
            .GetRequiredService<BackupSchedulerOptions>().InitialDelay.Should().Be(TimeSpan.FromSeconds(10));
        new PrivateDbHost("computer-backup-delay").Provider
            .GetRequiredService<BackupSchedulerOptions>().InitialDelay.Should().Be(TimeSpan.FromMinutes(2));
    }

    [Fact]
    public void Every_host_abstraction_registered_by_the_desktop_head_is_also_registered_by_the_phone_head()
    {
        // La guardia che nessuna astrazione della shell resta senza implementazione sul telefono: un servizio mancante
        // compila e muore all'avvio (CLAUDE.md §4). I servizi in DeferredToAndroidHead li registra AndroidHead.AddShellServices.
        var required = new ServiceCollection().AddRecordumAvaloniaCommon().AddRecordumDesktopShell()
            .Select(d => d.ServiceType)
            .ToHashSet();
        required.UnionWith([
            typeof(ICameraCapture),
            typeof(IFolderPicker),
            typeof(IClipboard),
            typeof(IApplicationLifetime),
            typeof(IDeviceKeyAccess),
        ]);

        var phone = new ServiceCollection().AddRecordumPhoneShell().Select(d => d.ServiceType).ToHashSet();
        var missing = required
            .Except(phone)
            .Except(DeferredToAndroidHead)
            .Select(t => t.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        missing.Should().BeEmpty("ogni astrazione della shell deve stare in AddRecordumPhoneShell oppure in DeferredToAndroidHead");
    }

    [Fact]
    public void Phone_shell_never_registers_Null_implementations_except_explicitly_disabled_features()
    {
        var phoneDescriptors = new ServiceCollection().AddRecordumPhoneShell().ToList();

        var maskedDeferred = phoneDescriptors
            .Select(d => d.ServiceType)
            .Where(t => DeferredToAndroidHead.Contains(t))
            .Select(t => t.Name)
            .Distinct()
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
        maskedDeferred.Should().BeEmpty(
            $"AddRecordumPhoneShell non deve mascherare servizi di DeferredToAndroidHead: {string.Join(", ", maskedDeferred)}");

        var unexpectedNulls = phoneDescriptors
            .Where(d =>
            {
                var implName = d.ImplementationType?.Name ?? d.ImplementationInstance?.GetType().Name;
                return implName is not null && implName.StartsWith("Null", StringComparison.Ordinal);
            })
            .Where(d => !AllowedNullOnPhone.Contains(d.ServiceType))
            .Select(d => $"{d.ServiceType.Name} -> {(d.ImplementationType ?? d.ImplementationInstance!.GetType()).Name}")
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
        unexpectedNulls.Should().BeEmpty(
            $"AddRecordumPhoneShell non deve registrare Null* salvo l'elenco esplicito del piano: {string.Join(", ", unexpectedNulls)}");
    }

    [Fact]
    public void AndroidHead_explicitly_registers_every_deferred_host_abstraction()
    {
        var androidHeadPath = Path.Combine(FindRepositoryRoot(), "src", "Recordum.Android", "AndroidHead.cs");
        var source = File.ReadAllText(androidHeadPath);
        var body = ExtractAddShellServicesBody(source);

        var missing = DeferredToAndroidHead
            .Where(t => !HasExplicitRegistration(body, t))
            .Select(t => t.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        missing.Should().BeEmpty(
            $"AndroidHead.AddShellServices deve registrare esplicitamente (AddSingleton/AddScoped, mai TryAdd) ogni servizio in DeferredToAndroidHead; mancanti: {string.Join(", ", missing)}");
    }

    [Fact]
    public void AndroidHead_registration_guard_rejects_TryAdd_and_commented_out_lines()
    {
        HasExplicitRegistration("services.TryAddSingleton<IClipboard, AndroidClipboard>();", typeof(IClipboard)).Should().BeFalse();
        HasExplicitRegistration("// services.AddSingleton<IClipboard>(_ => new AndroidClipboard(ctx));", typeof(IClipboard)).Should().BeFalse();
        HasExplicitRegistration("/* services.AddSingleton<IClipboard, AndroidClipboard>(); */", typeof(IClipboard)).Should().BeFalse();
        HasExplicitRegistration("services.AddSingleton<global::Recordum.Presentation.Services.ICameraCapture>(sp => x);", typeof(ICameraCapture)).Should().BeTrue();
        HasExplicitRegistration("services.AddSingleton<IClipboard>(_ => new Services.AndroidClipboard(ctx));", typeof(IClipboard)).Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task The_confirmation_is_the_phone_sheet_and_says_no_without_a_shell()
    {
        var dialog = BuildPhone().GetRequiredService<IConfirmationDialog>();
        dialog.Should().BeOfType<PhoneConfirmationDialog>();
        (await dialog.ConfirmAsync("t", "m", Strings.Confirm_Delete)).Should().BeFalse("prima della cornice non c'è un foglio: mai una conferma silenziosa");
    }

    [Fact]
    public async Task Phone_test_doubles_supply_headless_camera_and_clipboard_without_registering_them_in_phone_shell()
    {
        var barePhone = BuildPhone();
        barePhone.GetService<ICameraCapture>().Should().BeNull();
        barePhone.GetService<IClipboard>().Should().BeNull();

        var services = new ServiceCollection();
        services.AddSingleton<IAppSettingService, FakeAppSettingService>();
        services.AddRecordumPhoneShell().AddPhoneTestDoubles();
        var sp = services.BuildServiceProvider();

        var camera = sp.GetRequiredService<ICameraCapture>();
        camera.Should().BeOfType<NullCameraCapture>();
        camera.IsAvailable.Should().BeFalse();
        (await camera.CaptureAsync(TestContext.Current.CancellationToken))
            .Should().Be(new CameraCaptureResult(CameraCaptureStatus.Unavailable));

        var clipboard = sp.GetRequiredService<IClipboard>();
        clipboard.Should().BeOfType<NullClipboard>();
        clipboard.Invoking(c => c.SetText("details")).Should().NotThrow();
    }

    private static string FindRepositoryRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var current = new DirectoryInfo(start);
            while (current is not null)
            {
                if (File.Exists(Path.Combine(current.FullName, "Recordum.slnx"))
                    && File.Exists(Path.Combine(current.FullName, "src", "Recordum.Android", "AndroidHead.cs")))
                    return current.FullName;
                current = current.Parent;
            }
        }
        throw new FileNotFoundException("Could not locate repository root containing Recordum.slnx and src/Recordum.Android/AndroidHead.cs.");
    }

    private static string ExtractAddShellServicesBody(string source)
    {
        var signatureIndex = source.IndexOf("AddShellServices(", StringComparison.Ordinal);
        signatureIndex.Should().BeGreaterThanOrEqualTo(0, "AndroidHead.cs deve definire AddShellServices");
        var openBrace = source.IndexOf('{', signatureIndex);
        openBrace.Should().BeGreaterThan(signatureIndex);

        var depth = 0;
        var inString = false;
        var inLineComment = false;
        var inBlockComment = false;
        for (var i = openBrace; i < source.Length; i++)
        {
            var c = source[i];
            var next = i + 1 < source.Length ? source[i + 1] : '\0';
            if (inLineComment)
            {
                if (c is '\r' or '\n') inLineComment = false;
                continue;
            }
            if (inBlockComment)
            {
                if (c == '*' && next == '/') { inBlockComment = false; i++; }
                continue;
            }
            if (inString)
            {
                if (c == '\\') { i++; continue; }
                if (c == '"') inString = false;
                continue;
            }
            if (c == '/' && next == '/') { inLineComment = true; i++; continue; }
            if (c == '/' && next == '*') { inBlockComment = true; i++; continue; }
            if (c == '"') { inString = true; continue; }
            if (c == '{') depth++;
            else if (c == '}')
            {
                depth--;
                if (depth == 0)
                    return source[(openBrace + 1)..i];
            }
        }
        throw new InvalidOperationException("AddShellServices method body is not balanced.");
    }

    private static string StripComments(string code)
    {
        var sb = new StringBuilder(code.Length);
        var inString = false;
        var inLineComment = false;
        var inBlockComment = false;
        for (var i = 0; i < code.Length; i++)
        {
            var c = code[i];
            var next = i + 1 < code.Length ? code[i + 1] : '\0';
            if (inLineComment)
            {
                if (c is '\r' or '\n') { inLineComment = false; sb.Append(c); }
                continue;
            }
            if (inBlockComment)
            {
                if (c == '*' && next == '/') { inBlockComment = false; i++; }
                continue;
            }
            if (inString)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < code.Length) { sb.Append(code[++i]); continue; }
                if (c == '"') inString = false;
                continue;
            }
            if (c == '/' && next == '/') { inLineComment = true; i++; continue; }
            if (c == '/' && next == '*') { inBlockComment = true; i++; continue; }
            if (c == '"') { inString = true; sb.Append(c); continue; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static bool HasExplicitRegistration(string methodBody, Type serviceType)
    {
        var clean = StripComments(methodBody);
        var pattern = $@"\bAdd(?:Singleton|Scoped|Transient)\s*<\s*(?:(?:global::)?[\w.]+\.)?{Regex.Escape(serviceType.Name)}\s*(?:,|>|\()";
        return Regex.IsMatch(clean, pattern, RegexOptions.CultureInvariant);
    }
}

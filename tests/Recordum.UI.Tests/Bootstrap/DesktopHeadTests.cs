using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Enums;
using Recordum.Data.Security;
using Recordum.Desktop;
using Recordum.Plugins.ChartEngine;
using Recordum.Plugins.Contracts.Export;
using Recordum.Plugins.Contracts.ExtensionPoints;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Plugins.ExportEngine;
using Recordum.Presentation.Bootstrap;
using Recordum.UI.Bootstrap;
using Recordum.UI.Charts;
using Recordum.UI.Diagnostics;
using Recordum.UI.Views;
using Xunit;

namespace Recordum.UI.Tests.Bootstrap;

/// <summary>La testa del computer montata com'è in produzione: composizione vera, avvio vero, archivio in una cartella sua.</summary>
public sealed class DesktopHeadTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"recordum-desktop-head-{Guid.NewGuid():N}");

    public void Dispose()
    {
        CrashLogger.ResetForTests();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private sealed class Key : IDbKeyProvider
    {
        public string ProviderId => "desktop-head-test";
        public ValueTask<KeyMaterial> GetKeyAsync(CancellationToken ct = default) => ValueTask.FromResult(new KeyMaterial(new byte[KeyMaterial.LengthBytes]));
    }

    private sealed class BrokenCharts : IChartEngineActivator
    {
        public Task ActivateAsync(CancellationToken ct = default) => throw new InvalidOperationException("i grafici non partono");
    }

    private async Task<ServiceProvider> StartAsync(Action<IServiceCollection>? configure = null)
    {
        CrashLogger.ResetForTests();
        CrashLogger.WireUp(Path.Combine(_dir, "logs"));
        var head = new DesktopHead([RecordumOptions.DataDirectoryArgument, _dir]);
        var services = AppComposition.BuildServices(head.ResolveOptions(), new Key(), new NullSecretStore(), head, configure);
        await AppComposition.InitializeAsync(services);
        return services;
    }

    [AvaloniaFact]
    public async Task The_computer_starts_with_both_engines_ready()
    {
        await using var services = await StartAsync();
        services.GetRequiredService<IExtensionPointRegistry>().GetExtensions(WellKnownExtensionPoints.ExportFormat)
            .OfType<IExportFormatter>().Select(f => f.Format).Should().BeEquivalentTo(Enum.GetValues<ExportFormat>());
        services.GetRequiredService<IPluginManager>().ListActivatedManifests().Select(m => m.Id)
            .Should().BeEquivalentTo([ExportEngineManifest.PluginId, ChartEngineManifest.PluginId]);
        services.GetRequiredService<IExtensionPointRegistry>().GetExtensions(WellKnownExtensionPoints.ChartRenderer)
            .Should().ContainSingle().Which.Should().BeOfType<AvaloniaChartRenderer>();
    }

    /// <summary>La finestra vera sa chi disegna i grafici: senza, ogni grafico direbbe «non sono partiti».</summary>
    [AvaloniaFact]
    public async Task The_main_window_knows_who_draws_the_charts()
    {
        await using var services = await StartAsync();
        var window = services.GetRequiredService<MainWindow>();
        ChartHost.GetRegistry(window).Should().BeSameAs(services.GetRequiredService<IExtensionPointRegistry>());
        var inside = new ChartHost();
        window.Content = new Border { Child = inside };
        ChartHost.GetRegistry(inside).Should().NotBeNull("si eredita");
    }

    [AvaloniaFact]
    public async Task An_engine_that_does_not_start_stops_neither_the_app_nor_the_other_one()
    {
        await using var services = await StartAsync(s => s.AddSingleton<IChartEngineActivator, BrokenCharts>());
        services.GetRequiredService<IPluginManager>().ListActivatedManifests().Select(m => m.Id).Should().Equal(ExportEngineManifest.PluginId);
        (await File.ReadAllTextAsync(CrashLogger.LogPath!)).Should().Contain("i grafici non partono");
    }

    [AvaloniaFact]
    public async Task What_a_service_reports_ends_up_in_the_log_of_the_app()
    {
        await using var services = await StartAsync();
        var log = services.GetRequiredService<ILogger<DesktopHeadTests>>();
#pragma warning disable CA1848, CA2254, CA1873 // una riga sola, in un test
        log.LogError(new InvalidOperationException("disco pieno"), "Il backup {Name} non si è scritto", "notturno");
        log.LogInformation("va tutto bene");
#pragma warning restore CA1848, CA2254, CA1873
        var written = await File.ReadAllTextAsync(CrashLogger.LogPath!);
        written.Should().Contain("DesktopHeadTests [Error]: Il backup notturno non si è scritto").And.Contain("disco pieno");
        written.Should().NotContain("va tutto bene");
    }
}

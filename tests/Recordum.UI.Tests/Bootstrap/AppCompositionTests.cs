using Avalonia.Headless.XUnit;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Data.Security;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.UI.Bootstrap;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Bootstrap;

public sealed class AppCompositionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"recordum-comp-{Guid.NewGuid():N}");

    private sealed class FixedKey : IDbKeyProvider
    {
        public string ProviderId => "fixed-test-key";
        public ValueTask<KeyMaterial> GetKeyAsync(CancellationToken ct = default) =>
            ValueTask.FromResult(new KeyMaterial([.. Enumerable.Range(0, KeyMaterial.LengthBytes).Select(i => (byte)(i + 1))]));
    }

    private sealed class CountingSecretStore : ISecretStore
    {
        public List<SecretKind> Reads { get; } = [];
        public bool IsAvailable => true;
        public string? TryRead(SecretKind kind)
        {
            Reads.Add(kind);
            return null;
        }
        public void Write(SecretKind kind, string value) { }
        public void Delete(SecretKind kind) { }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_head_decides_whether_Sync_opens_and_only_Security_reads_the_device_key(bool runsSync)
    {
        var options = RecordumOptions.Resolve([RecordumOptions.DataDirectoryArgument, _dir], _ => null);
        var secrets = new CountingSecretStore();
        using var sp = AppComposition.BuildServices(options, new FixedKey(), secrets, new FakeAppHead { UsesWindowsDpapi = false, RunsSync = runsSync });
        await AppComposition.InitializeAsync(sp);

        await using var scope = sp.CreateAsyncScope();
        var settings = scope.ServiceProvider.GetRequiredService<SettingsWindowViewModel>();
        settings.Categories.Single(c => c.Id == SettingsCategoryId.Sync).IsEnabled.Should().Be(runsSync);

        await settings.SelectAsync(SettingsCategoryId.General);
        await settings.SelectAsync(SettingsCategoryId.Backup);
        secrets.Reads.Should().NotContain(SecretKind.DbKey, "chi guarda un'altra categoria non deve vedere il portachiavi aprirsi");

        await settings.SelectAsync(SettingsCategoryId.Security);
        settings.Page.Should().BeOfType<SecuritySettingsViewModel>();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}

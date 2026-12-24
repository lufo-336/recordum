using System.Reflection;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Recordum.Core.Backup;

namespace Recordum.Data.Tests.Backup;

public sealed class BackupFormatDocTests
{
    private static readonly Type[] ManifestTypes =
    [
        typeof(BackupManifest),
        typeof(BackupCounts),
        typeof(PluginManifestSnapshot),
        typeof(PermissionState),
    ];

    [Fact]
    public void DocListsEveryManifestField()
    {
        var doc = File.ReadAllText(DocPath(), Encoding.UTF8);

        foreach (var type in ManifestTypes)
        {
            foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var snake = JsonNamingPolicy.SnakeCaseLower.ConvertName(prop.Name);
                doc.Should().Contain($"`{snake}`",
                    $"the doc must list {type.Name}.{prop.Name} as `{snake}`");
            }
        }
    }

    private static string DocPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Recordum.slnx")))
                return Path.Combine(dir.FullName, "docs", "formats", "backup-file.md");
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Repository root (Recordum.slnx) not found.");
    }
}

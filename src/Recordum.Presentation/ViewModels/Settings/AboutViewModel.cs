using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Theming;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Settings;

/// <summary>Una riga dei dettagli tecnici: etichetta e valore, in inglese in ogni lingua.</summary>
public sealed record DetailRow(string Label, string Value);

/// <summary>Impostazioni › Informazioni: che versione è, dove stanno i dati, le scorciatoie e i dettagli da copiare in una
/// segnalazione. Nei dettagli niente dell'utente: né nomi di abitudini, né testi, né il nome del suo account.</summary>
public sealed partial class AboutViewModel(
    IAppSettingService settings,
    IThemeService theme,
    IBackupStoragePaths paths,
    IBackupLogService backups,
    IPluginManager plugins,
    IClipboard clipboard,
    IFolderOpener folders,
    ShortcutList shortcuts) : ObservableObject
{
    private const string None = "none";

    [ObservableProperty] private bool _detailsCopied;

    [ObservableProperty] private IReadOnlyList<DetailRow> _details = [];

    /// <summary>"Versione 1.0.0 · build 8f86b45f": la build serve a chi legge una segnalazione, non a chi la scrive.</summary>
#pragma warning disable CA1822 // proprietà d'istanza per il binding della vista
#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
    public string VersionText => AppBuild.Current is { Commit: { } commit } build
        ? string.Format(CultureInfo.CurrentCulture, Strings.About_Version_Commit, build.Version, commit)
        : string.Format(CultureInfo.CurrentCulture, Strings.About_Version, AppBuild.Current.Version);
#pragma warning restore CA1863
#pragma warning restore CA1822

    public string DataFolder { get; } = Path.GetDirectoryName(paths.DatabasePath) ?? paths.DatabasePath;

    /// <summary>Dove non c'è un gestore dei file (il telefono) la cartella non si apre e non si nomina.</summary>
    public bool CanOpenDataFolder => folders.IsAvailable;

    public IReadOnlyList<ShortcutRow> Shortcuts { get; } = shortcuts.Rows;

    public bool HasShortcuts => Shortcuts.Count > 0;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var schema = await settings.GetAsync("schema_version", ct).ConfigureAwait(true) ?? "unknown";
        var last = await backups.ListAsync(take: 1, ct).ConfigureAwait(true) is [var newest, ..] ? newest : null;
        var active = plugins.ListActivatedManifests();
        var build = AppBuild.Current;
        Details =
        [
            new("Recordum", build.Commit is null ? build.Version : $"{build.Version} ({build.Commit})"),
            new("Database schema", schema),
            new("System", $"{RuntimeInformation.OSDescription.Trim()} ({RuntimeInformation.OSArchitecture})"),
            new(".NET", RuntimeInformation.FrameworkDescription),
            new("Theme", $"{theme.CurrentMode} (now {theme.EffectiveTheme})"),
            new("Language and format", $"{CultureInfo.CurrentUICulture.Name}, {CultureInfo.CurrentCulture.Name}"),
            new("Data folder", WithoutHome(DataFolder)),
            new("Last backup", last is null ? None : string.Create(CultureInfo.InvariantCulture, $"{last.CreatedAt:yyyy-MM-dd HH:mm} UTC ({last.Kind})")),
            new("Plugins", active.Count == 0 ? None : string.Join(", ", active.Select(m => $"{m.Id} {m.Version}"))),
        ];
    }

    [RelayCommand]
    private Task OpenDataFolderAsync() => folders.OpenAsync(DataFolder);

    [RelayCommand]
    private void CopyDetails()
    {
        clipboard.SetText(string.Join('\n', Details.Select(r => $"{r.Label}: {r.Value}")));
        DetailsCopied = true;
    }

    // La cartella personale porta il nome dell'account: in una segnalazione pubblica non serve a nessuno.
    private static string WithoutHome(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home.Length > 1 && path.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? "~" + path[home.Length..] : path;
    }
}

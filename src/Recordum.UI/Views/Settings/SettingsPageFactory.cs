using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Settings;

namespace Recordum.UI.Views.Settings;

/// <summary>Dal ViewModel di una categoria alla sua pagina, per la finestra del computer e per il telefono. La pagina nasce
/// a ogni apertura; quello che si è scelto vive nel ViewModel. Senza contenuto non risponde (<see cref="Match"/>): un
/// template fisso costruirebbe una pagina vuota anche per null.</summary>
public sealed class SettingsPageFactory : IDataTemplate
{
    public static SettingsPageFactory Instance { get; } = new();

    public bool Match(object? data) => data is not null && TryCreate(data) is not null;

    public Control? Build(object? param) => param is null ? null : TryCreate(param);

    public static Control Create(object viewModel) =>
        TryCreate(viewModel) ?? throw new ArgumentException($"No settings page for {viewModel?.GetType().Name}.", nameof(viewModel));

    private static UserControl? TryCreate(object viewModel)
    {
        UserControl? page = viewModel switch
        {
            GeneralSettingsViewModel => new GeneralPage(),
            SettingsViewModel => new AppearancePage(),
            PhotoImportSettingsViewModel => new DiaryPhotosPage(),
            DataAndBackupPageViewModel => new DataAndBackupPage(),
            SecuritySettingsViewModel { ConfirmsOnPage: true } => new ComputerSecurityPage(),
            SecuritySettingsViewModel => new SecurityPage(),
            SyncSettingsViewModel => new SyncPage(),
            AboutViewModel => new AboutPage(),
            _ => null,
        };
        if (page is not null) page.DataContext = viewModel;
        return page;
    }
}

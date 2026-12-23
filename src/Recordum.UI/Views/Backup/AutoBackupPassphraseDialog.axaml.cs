using System.ComponentModel;
using Avalonia.Interactivity;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.UI.Views.Backup;

/// <summary>Imposta la passphrase dei backup automatici; si chiude da sola quando il portachiavi l'ha presa.</summary>
public partial class AutoBackupPassphraseDialog : RecordumWindow
{
    public AutoBackupPassphraseDialog()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is AutoBackupPassphraseViewModel vm) vm.PropertyChanged += OnVmChanged;
        };
        Opened += (_, _) => PassphraseBox.Focus();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AutoBackupPassphraseViewModel.IsSaved) && sender is AutoBackupPassphraseViewModel { IsSaved: true })
            Close();
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}

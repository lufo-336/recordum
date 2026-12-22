using Avalonia.Controls;
using Avalonia.Interactivity;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.UI.Views.Backup;

/// <summary>Ripristina un backup. A ripristino riuscito resta aperta e lo dice: sparire di colpo con tutta l'app sembrava un
/// guasto. Chiusa la finestra, il launcher chiude Recordum.</summary>
public partial class RestoreDialog : RecordumWindow
{
    public RestoreDialog() => InitializeComponent();

    // Chiudere mentre l'operazione gira lascerebbe il lanciatore senza risultato e l'app su un database sostituito.
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (DataContext is RestoreDialogViewModel { IsRunning: true }) e.Cancel = true;
        base.OnClosing(e);
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}

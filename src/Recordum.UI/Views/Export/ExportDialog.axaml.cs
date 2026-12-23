using Avalonia.Interactivity;

namespace Recordum.UI.Views.Export;

/// <summary>«Esporta…». Si può chiudere anche mentre scrive: chi l'ha aperta ferma il lavoro e aspetta che finisca.</summary>
public partial class ExportDialog : RecordumWindow
{
    public ExportDialog() => InitializeComponent();

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}

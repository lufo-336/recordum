using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Recordum.UI.Views.HabitScreen.Head;

public partial class JournalCommandView : UserControl
{
    public JournalCommandView() => InitializeComponent();

    /// <summary>Sul telefono il gesto Diario apre la pagina a tutto schermo al posto della colonna Diario (onda 5, Task 7).</summary>
    public void UseDiaryPage(EventHandler<RoutedEventArgs> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        PrimaryButton.Command = null;
        PrimaryButton.Click += open;
    }
}

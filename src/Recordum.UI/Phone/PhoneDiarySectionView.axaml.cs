using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;

namespace Recordum.UI.Phone;

/// <summary>Sezione Diario in <see cref="PhoneHabitView"/> per il gesto Diario: elenco voci del giorno in sola
/// lettura (senza AvaloniaEdit) con pulsante "Modifica" che apre <see cref="PhoneDiaryPage"/>.</summary>
public partial class PhoneDiarySectionView : UserControl
{
    public event EventHandler<JournalEntryRowViewModel>? EditRequested;

    public PhoneDiarySectionView() => InitializeComponent();

    private void OnEditClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: JournalEntryRowViewModel row })
            EditRequested?.Invoke(this, row);
    }

    private void OnEntryBodyTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: JournalEntryRowViewModel row })
            EditRequested?.Invoke(this, row);
    }
}

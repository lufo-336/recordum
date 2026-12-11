using Avalonia.Controls;
using Avalonia.Interactivity;
using Recordum.Presentation.ViewModels.HabitScreen.Sessions;

namespace Recordum.UI.Phone;

/// <summary>Foglio dal basso «Correggi / Nuova sessione» (TEL5-5, mockup riquadro 3): intestazione con Annulla e Salva
/// larghi e testuali, campo durata, scorciatoie +15 min / +30 min / +1 h, campo ora ed Elimina sessione in rosso.</summary>
public sealed partial class PhoneSessionSheet : UserControl
{

    public event EventHandler? CancelRequested;

    public PhoneSessionSheet()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => BindSaveCommand();
    }

    private void BindSaveCommand()
    {
        if (DataContext is SessionEditViewModel vm)
            SaveButton.Command = vm.IsNew ? vm.AddCommand : vm.SaveCommand;
        else
            SaveButton.Command = null;
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) =>
        CancelRequested?.Invoke(this, EventArgs.Empty);
}

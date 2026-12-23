using Recordum.Presentation.ViewModels.HabitEditor;

namespace Recordum.UI.Views;

/// <summary>Finestra modale del selettore sul computer: ospita <see cref="HabitTemplatePickerView"/> e si chiude su
/// <see cref="HabitTemplatePickerView.Finished"/>; il lanciatore legge poi il risultato dal ViewModel.</summary>
public partial class HabitTemplatePickerWindow : RecordumWindow
{
    /// <summary>Sotto questa larghezza il dettaglio della scheda scende sotto le schede: a 720 px, con i 340 del dettaglio,
    /// due schede per riga non ci starebbero.</summary>
    public const double NarrowWidth = HabitTemplatePickerView.NarrowWidth;

    public HabitTemplatePickerView View => PickerView;

    public HabitTemplatePickerWindow(HabitTemplatePickerViewModel vm)
    {
        InitializeComponent();
        ClosesOnEscape = true;
        DataContext = vm;
        PickerView.Finished += OnFinished;
        Closed += (_, _) => PickerView.Finished -= OnFinished;
    }

    private void OnFinished(object? sender, EventArgs e) => Close();
}

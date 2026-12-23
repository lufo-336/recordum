using Avalonia.Controls;
using Recordum.Presentation.ViewModels.HabitEditor.Sections;

namespace Recordum.UI.Views.HabitEditor.Sections;

public partial class TagsSectionView : UserControl
{
    public TagsSectionView()
    {
        InitializeComponent();
        // Come le altre caselle di Configura: ciò che è scritto si salva uscendo, non solo con Invio.
        NewTagBox.LostFocus += (_, _) =>
        {
            if (DataContext is TagsSectionViewModel { NewTag.Length: > 0 } vm) vm.AddTagCommand.Execute(null);
        };
    }
}

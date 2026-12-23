using Avalonia.Controls;
using Avalonia.Data.Converters;
using Recordum.Presentation.ViewModels.Goals;

namespace Recordum.UI.Views.HabitEditor.Sections;

public partial class GoalSectionView : UserControl
{
    public static readonly IValueConverter PeriodLabel = new FuncValueConverter<GoalPeriodChoice, string>(GoalPeriods.Label);

    public GoalSectionView()
    {
        InitializeComponent();
    }
}

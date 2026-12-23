using Avalonia.Controls;
using Avalonia.Data.Converters;
using Recordum.Core.Enums;
using Recordum.Presentation.Formatting;

namespace Recordum.UI.Views.HabitEditor.Sections;

public partial class SchedulingSectionView : UserControl
{
    public static readonly IReadOnlyList<ScheduleType> ScheduleTypes = ScheduleChoices.All;
    public static readonly IValueConverter ScheduleLabel = new FuncValueConverter<ScheduleType, string>(ScheduleChoices.For);

    public SchedulingSectionView()
    {
        InitializeComponent();
    }
}

using Avalonia.Controls;
using Avalonia.Data.Converters;
using Recordum.Core.Enums;
using Recordum.Presentation.Resources;

namespace Recordum.UI.Views.HabitEditor.Sections;

public partial class TimerSectionView : UserControl
{
    public static readonly IValueConverter ModeLabel = new FuncValueConverter<TimerMode, string>(v =>
        v == TimerMode.Session ? Strings.Editor_TimerMode_Session : Strings.Editor_TimerMode_Stopwatch);

    public TimerSectionView()
    {
        InitializeComponent();
    }
}

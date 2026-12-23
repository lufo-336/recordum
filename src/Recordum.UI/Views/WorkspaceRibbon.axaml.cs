using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Converters;

namespace Recordum.UI.Views;

public partial class WorkspaceRibbon : UserControl
{
    private DiaryEntranceViewModel? _diary;
    private MenuFlyout? _diaryMenu;

    // InitializeComponent(), non AvaloniaXamlLoader.Load(this): vedi Views/MainWindow.axaml.cs.
    public WorkspaceRibbon()
    {
        InitializeComponent();
        Rail.PointerReleased += OnRailPointerReleased;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_diary is not null) _diary.PropertyChanged -= OnDiaryPropertyChanged;
        _diary = (DataContext as MainWindowViewModel)?.Diary;
        if (_diary is not null) _diary.PropertyChanged += OnDiaryPropertyChanged;
    }

    // Quanti diari ci sono lo sa il ViewModel, e solo dopo averli letti: il menu si costruisce quando lo chiede lui.
    private void OnDiaryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DiaryEntranceViewModel.IsMenuOpen) || _diary is null) return;
        if (!_diary.IsMenuOpen) { _diaryMenu?.Hide(); return; }
        var diary = _diary;
        _diaryMenu = new MenuFlyout { Placement = PlacementMode.RightEdgeAlignedTop };
        if (diary.IsEmpty)
        {
            _diaryMenu.Items.Add(new MenuItem { Header = Strings.Rail_Diary_None, IsEnabled = false });
            _diaryMenu.Items.Add(new MenuItem { Header = Strings.Rail_Diary_Create, Command = diary.CreateCommand });
        }
        foreach (var choice in diary.Diaries)
        {
            // Un TextBlock, non la stringa: in un'intestazione di menu «_» è il segno del tasto di scelta e sparirebbe dal nome.
            var item = new MenuItem
            {
                Header = new TextBlock { Text = choice.Name, MaxWidth = 280, TextTrimming = TextTrimming.CharacterEllipsis },
                Icon = new Ellipse { Width = 10, Height = 10, Fill = HexToBrushConverter.Instance.Convert(choice.ColorHex, typeof(IBrush), null, System.Globalization.CultureInfo.InvariantCulture) as IBrush },
                Command = diary.ChooseCommand,
                CommandParameter = choice,
            };
            AutomationProperties.SetName(item, choice.Name);
            _diaryMenu.Items.Add(item);
        }
        _diaryMenu.Closed += (_, _) => diary.IsMenuOpen = false;
        _diaryMenu.ShowAt(DiaryButton);
    }

    // Clic sul vuoto del rail = deseleziona (spec §B.3): con un albero pieno non resta spazio
    // vuoto da cliccare nella Home. I clic sui pulsanti non arrivano qui (Button li marca
    // Handled), ma si risale comunque l'albero per difesa, come faceva WPF.
    private void OnRailPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        if (IsInsideButton(e.Source as Visual)) return;
        if (DataContext is MainWindowViewModel { Home.SelectedRow: not null } vm)
            vm.Home.SelectedRow = null;
    }

    // Avalonia 12 NON espone ButtonBase (Button deriva direttamente da ContentControl): il
    // controllo si fa su Button. Verificato per reflection su Avalonia.Controls 12.1.2.
    private static bool IsInsideButton(Visual? source)
    {
        while (source is not null)
        {
            if (source is Button) return true;
            source = source.GetVisualParent();
        }
        return false;
    }
}

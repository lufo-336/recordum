using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Recordum.Presentation.ViewModels.HabitScreen;

namespace Recordum.UI.Views.HabitScreen.Group;

/// <summary>La testa di un gruppo. Sotto i 640 px l'avanzamento va sotto il nome, sotto i 420 i numeri su due colonne
/// (le stesse soglie della testa dell'abitudine).</summary>
public partial class GroupHeadView : UserControl
{
    private const double StackBelow = 640, TwoFiguresBelow = 420;

    public static readonly StyledProperty<bool> ShowColumnButtonsProperty =
        AvaloniaProperty.Register<GroupHeadView, bool>(nameof(ShowColumnButtons), true);

    /// <summary>Mostra i chip delle colonne sotto i numeri: vero sul computer, falso sul telefono dove ci sono i segmenti. Con loro va
    /// il menu ⋯: la sua unica voce, «Esporta…», sul telefono non fa niente.</summary>
    public bool ShowColumnButtons
    {
        get => GetValue(ShowColumnButtonsProperty);
        set => SetValue(ShowColumnButtonsProperty, value);
    }

    private HabitScreenViewModel? _vm;

    public GroupHeadView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Rebind();
        UpdateColumnButtonsVisibility();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Rebind();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Unhook();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowColumnButtonsProperty)
        {
            UpdateColumnButtonsVisibility();
            return;
        }
        if (change.Property != BoundsProperty || Bounds.Width <= 0) return;
        var stacked = Bounds.Width < StackBelow;
        Grid.SetRow(Progress, stacked ? 1 : 0);
        Grid.SetColumn(Progress, stacked ? 0 : 1);
        // Affiancato: un blocco di 150 px a destra, testi a destra. Sotto il nome: tutta la larghezza, testi a sinistra.
        Progress.Width = stacked ? double.NaN : 150;
        Progress.HorizontalAlignment = stacked ? Avalonia.Layout.HorizontalAlignment.Stretch : Avalonia.Layout.HorizontalAlignment.Right;
        var textSide = stacked ? Avalonia.Layout.HorizontalAlignment.Left : Avalonia.Layout.HorizontalAlignment.Right;
        ProgressCount.HorizontalAlignment = ProgressCaption.HorizontalAlignment = textSide;
        Progress.Margin = stacked ? new Thickness(0, 10, 0, 0) : default;
        NameBlock.Margin = stacked ? default : new Thickness(0, 0, 16, 0);
        Figures.Columns = Bounds.Width < TwoFiguresBelow ? 2 : 4;
    }

    private void Rebind()
    {
        Unhook();
        _vm = DataContext as HabitScreenViewModel;
        if (_vm is not null && VisualRoot is not null) _vm.PropertyChanged += OnVmPropertyChanged;
        UpdateColumnButtonsVisibility();
    }

    private void Unhook()
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm = null;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HabitScreenViewModel.ShowChipBar))
            UpdateColumnButtonsVisibility();
    }

    private void UpdateColumnButtonsVisibility()
    {
        ColumnButtons.IsVisible = ShowColumnButtons && (_vm?.ShowChipBar ?? false);
        Menu.IsVisible = ShowColumnButtons;
    }
}

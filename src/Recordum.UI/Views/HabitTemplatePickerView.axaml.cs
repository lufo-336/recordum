using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Recordum.Presentation.ViewModels.HabitEditor;

namespace Recordum.UI.Views;

/// <summary>Contenuto riusabile del selettore di modelli: schede ufficiali e dell'utente, ricerca, dettaglio della
/// scheda scelta e azioni "Da zero" / "Gruppo vuoto" / "Usa questo modello" / "Personalizza…". Quando il ViewModel
/// completa o chiede il creatore alza <see cref="Finished"/> senza chiudere finestre.</summary>
public partial class HabitTemplatePickerView : UserControl
{
    /// <summary>Sotto questa larghezza il dettaglio della scheda scende sotto le schede: a 720 px, con i 340 del dettaglio,
    /// due schede per riga non ci starebbero.</summary>
    public const double NarrowWidth = 760;

    public static readonly StyledProperty<bool> DetailDockedAtBottomProperty =
        AvaloniaProperty.Register<HabitTemplatePickerView, bool>(nameof(DetailDockedAtBottom));

    /// <summary>Nella disposizione stretta fissa il dettaglio scelto in basso, fuori dallo scorrimento delle schede.</summary>
    public bool DetailDockedAtBottom
    {
        get => GetValue(DetailDockedAtBottomProperty);
        set => SetValue(DetailDockedAtBottomProperty, value);
    }

    /// <summary>Alzato quando il ViewModel ha creato l'abitudine o chiede di aprire il creatore.</summary>
    public event EventHandler? Finished;

    private HabitTemplatePickerViewModel? _vm;
    private bool _narrow;
    private bool _finished;

    public HabitTemplatePickerView()
    {
        InitializeComponent();
        OfficialList.SelectionChanged += OnListSelectionChanged;
        CustomList.SelectionChanged += OnListSelectionChanged;
        // In tunnel: la lista si terrebbe Invio e, su una griglia a due colonne, le frecce non le saprebbe muovere.
        OfficialList.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        CustomList.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        LayoutGrid.SizeChanged += (_, e) => Arrange(e.NewSize.Width < NarrowWidth);
        DataContextChanged += (_, _) =>
        {
            _finished = false;
            HookViewModel(DataContext as HabitTemplatePickerViewModel);
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_vm is null && DataContext is HabitTemplatePickerViewModel vm)
            HookViewModel(vm);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        HookViewModel(null);
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DetailDockedAtBottomProperty)
            ApplyDetailPlacement();
    }

    private void HookViewModel(HabitTemplatePickerViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm)) return;
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.VisibleCustom.CollectionChanged -= OnCustomChanged;
        }
        _vm = vm;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.VisibleCustom.CollectionChanged += OnCustomChanged;
            YoursSection.IsVisible = _vm.VisibleCustom.Count > 0;
            ShowSelection(OfficialList, _vm.VisibleOfficial);
            ShowSelection(CustomList, _vm.VisibleCustom);
            CheckFinished();
        }
        else
        {
            YoursSection.IsVisible = false;
        }
        UpdateDetailVisibility();
    }

    private void OnCustomChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        YoursSection.IsVisible = _vm is { VisibleCustom.Count: > 0 };

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null) return;
        switch (e.PropertyName)
        {
            case nameof(HabitTemplatePickerViewModel.OpenBuilderRequested) when _vm.OpenBuilderRequested:
            case nameof(HabitTemplatePickerViewModel.CreatedHabitNodeId) when _vm.CreatedHabitNodeId is not null:
            case nameof(HabitTemplatePickerViewModel.CustomizeTemplateRequested) when _vm.CustomizeTemplateRequested is not null:
                RaiseFinished();
                break;
            case nameof(HabitTemplatePickerViewModel.Selected):
                ShowSelection(OfficialList, _vm.VisibleOfficial);
                ShowSelection(CustomList, _vm.VisibleCustom);
                UpdateDetailVisibility();
                break;
        }
    }

    private void CheckFinished()
    {
        if (_vm is null) return;
        if (_vm.OpenBuilderRequested || _vm.CreatedHabitNodeId is not null || _vm.CustomizeTemplateRequested is not null)
            RaiseFinished();
    }

    private void RaiseFinished()
    {
        if (_finished) return;
        _finished = true;
        Finished?.Invoke(this, EventArgs.Empty);
    }

    private void ShowSelection(ListBox list, ObservableCollection<PickerOption> items) =>
        list.SelectedItem = _vm?.Selected is { } s && items.Contains(s) ? s : null;

    // Solo cio' che si aggiunge diventa la scelta: una lista che si svuota (la scelta e' passata all'altra, la ricerca l'ha
    // tolta) non la azzera; ci pensa il ViewModel.
    private void OnListSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_vm is not null && ((ListBox)sender!).SelectedItem is PickerOption option)
            _vm.Selected = option;
    }

    // Invio su una scheda = Usa questo modello; le frecce si muovono nella griglia a due colonne (destra/sinistra di una scheda,
    // su/giu' di una riga). Solo i tasti della scheda: quelli del ⋮ (Invio apre il suo menu) e della casella di rinomina
    // passano in tunnel di qui ma restano loro.
    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not ListBoxItem || _vm is null) return;
        var list = (ListBox)sender!;
        if (e.Key == Key.Enter)
        {
            _vm.UseSelectedCommand.Execute(null);
            e.Handled = true;
            return;
        }
        var step = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -Columns, Key.Down => Columns, _ => 0 };
        if (step == 0 || list.ItemCount == 0) return;
        var next = Math.Clamp(Math.Max(list.SelectedIndex, 0) + step, 0, list.ItemCount - 1);
        list.SelectedIndex = next;
        list.ContainerFromIndex(next)?.Focus(NavigationMethod.Directional);
        e.Handled = true;
    }

    private const int Columns = 2;   // le UniformGrid delle due liste

    private void Arrange(bool narrow)
    {
        if (narrow == _narrow) return;
        _narrow = narrow;
        MainStack.Margin = narrow ? new Thickness(16, 16) : new Thickness(24, 20);
        SearchBox.Width = narrow ? 190 : 220;
        ActionBar.Padding = narrow ? new Thickness(12, 10) : new Thickness(16, 12);
        CustomizeButton.Padding = narrow ? new Thickness(12, 6) : new Thickness(14, 6);
        UseButton.Padding = narrow ? new Thickness(14, 6) : new Thickness(18, 6);
        ApplyDetailPlacement();
    }

    private void ApplyDetailPlacement()
    {
        ((Panel)DetailHost.Parent!).Children.Remove(DetailHost);
        if (_narrow && DetailDockedAtBottom)
        {
            LayoutGrid.ColumnDefinitions[1].Width = new GridLength(0);
            DetailHost.BorderThickness = new Thickness(0, 1, 0, 0);
            DetailHost.Margin = default;
            DetailHost.Padding = new Thickness(16, 12);
            DetailHost.MaxHeight = 260;
            DockPanel.SetDock(DetailHost, Dock.Bottom);
            RootDock.Children.Insert(1, DetailHost);
        }
        else if (_narrow)
        {
            LayoutGrid.ColumnDefinitions[1].Width = new GridLength(0);
            DetailHost.BorderThickness = new Thickness(0, 1, 0, 0);
            DetailHost.Margin = new Thickness(0, 12, 0, 0);
            DetailHost.Padding = new Thickness(20);
            DetailHost.MaxHeight = double.PositiveInfinity;
            MainStack.Children.Add(DetailHost);
        }
        else
        {
            LayoutGrid.ColumnDefinitions[1].Width = new GridLength(340);
            DetailHost.BorderThickness = new Thickness(1, 0, 0, 0);
            DetailHost.Margin = default;
            DetailHost.Padding = new Thickness(20);
            DetailHost.MaxHeight = double.PositiveInfinity;
            LayoutGrid.Children.Add(DetailHost);
        }
        UpdateDetailVisibility();
    }

    private void UpdateDetailVisibility() =>
        DetailHost.IsVisible = !(_narrow && DetailDockedAtBottom) || _vm?.Selected?.TemplateId is not null;

    // ===== Menu della scheda: Rinomina in linea, Elimina =====

    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null && ((Control)sender!).DataContext is PickerOption option)
            _vm.DeleteCustomCommand.Execute(option);
    }

    private void OnRename(object? sender, RoutedEventArgs e)
    {
        if (((Control)sender!).DataContext is not PickerOption option) return;
        if (RenameBoxOf(option) is not { } box) return;
        box.Text = option.Name;
        box.IsVisible = true;
        box.Focus();
        box.SelectAll();
    }

    private TextBox? RenameBoxOf(PickerOption option) =>
        CustomList.ContainerFromItem(option)?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.Name == "RenameBox");

    private void OnRenameKeyDown(object? sender, KeyEventArgs e)
    {
        var box = (TextBox)sender!;
        if (e.Key == Key.Enter) CommitRename(box);
        else if (e.Key == Key.Escape) box.IsVisible = false;
        else return;
        e.Handled = true;
    }

    private void OnRenameLostFocus(object? sender, RoutedEventArgs e) => CommitRename((TextBox)sender!);

    private void CommitRename(TextBox box)
    {
        if (!box.IsVisible) return;
        box.IsVisible = false;
        if (_vm is not null && box.DataContext is PickerOption option && !string.Equals(box.Text?.Trim(), option.Name, StringComparison.Ordinal))
            _vm.RenameCustomCommand.Execute((option, box.Text ?? string.Empty));
    }
}

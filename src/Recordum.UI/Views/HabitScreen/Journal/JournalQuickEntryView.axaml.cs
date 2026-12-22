using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;

namespace Recordum.UI.Views.HabitScreen.Journal;

/// <summary>Il composer della nota veloce. Il menu <c>#</c> sotto il cursore della TextBox e' di
/// <see cref="TagMenuController"/>, lo stesso del diario.</summary>
public partial class JournalQuickEntryView : UserControl, IWritingSurface
{
    private readonly TagMenuController _tagMenu;

    public JournalQuickEntryView()
    {
        InitializeComponent();
        _tagMenu = new TagMenuController(TagMenu, InlineList, DraftBox,
            () => DraftBox.Text ?? string.Empty,
            () => DraftBox.CaretIndex,
            (text, caret) => { DraftBox.Text = text; DraftBox.CaretIndex = caret; },
            CaretRect,
            () => DraftBox.Focus());
        DataContextChanged += (_, _) => _tagMenu.ViewModel = DataContext as JournalQuickEntryViewModel;
        DraftBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty || e.Property == TextBox.CaretIndexProperty) _tagMenu.OnTextOrCaretChanged();
        };
        // In tunnel: una casella a più righe si tiene l'Invio, anche con Ctrl.
        AddHandler(KeyDownEvent, OnKeyDownTunnel, RoutingStrategies.Tunnel);
    }

    /// <summary>Dove si scrive adesso: nella riga di una voce in modifica, sennò nella casella in alto.</summary>
    public void TakeFocus()
    {
        var box = EntriesList.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.Name == "RowEditBox" && b.IsEffectivelyVisible) ?? DraftBox;
        box.Focus();
        if (box.CaretIndex == 0) box.CaretIndex = box.Text?.Length ?? 0;   // un testo appena arrivato si continua
    }

    // Ctrl+Invio salva, come nel diario. Con una voce in modifica il composer è spento: salva quella.
    private void OnKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        if (e is not { Key: Key.Enter, KeyModifiers: KeyModifiers.Control } || DataContext is not JournalQuickEntryViewModel vm) return;
        IAsyncRelayCommand save = vm.SaveCommand.CanExecute(null) ? vm.SaveCommand : vm.SaveEditCommand;
        if (save.CanExecute(null)) save.Execute(null);
        e.Handled = true;
    }

    // Il menu si ancora alla riga del cursore, non al fondo dell'intera TextBox.
    private Rect? CaretRect()
    {
        var presenter = DraftBox.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        if (presenter?.TextLayout is not { } layout) return null;
        var caret = layout.HitTestTextPosition(DraftBox.CaretIndex);
        return presenter.TranslatePoint(caret.TopLeft, DraftBox) is { } p ? new Rect(p.X, p.Y, 1, caret.Height) : null;
    }
}

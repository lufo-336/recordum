using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Recordum.Core.Enums;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitScreen.Notes;

namespace Recordum.UI.Views.HabitScreen.Notes;

public partial class NotesColumnView : UserControl
{
    public static IReadOnlyList<EntriesPeriod> Periods { get; } = Enum.GetValues<EntriesPeriod>();

    public static readonly FuncValueConverter<EntriesPeriod, string> PeriodLabel = new(p => p switch
    {
        EntriesPeriod.Settimana => Strings.Period_Week,
        EntriesPeriod.Mese => Strings.Period_Month,
        EntriesPeriod.Anno => Strings.Period_Year,
        EntriesPeriod.Tutto => Strings.Period_All,
        _ => Strings.Period_Custom,
    });

    private NotesViewModel? _followed;

    // Esc chiude il visore: lo gestisce MainWindow (in tunnel, prima di chiudere una colonna).
    public NotesColumnView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => { if (this.IsAttachedToVisualTree()) Follow(DataContext as NotesViewModel); };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Follow(DataContext as NotesViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Follow(null);
        base.OnDetachedFromVisualTree(e);
    }

    // Le note vivono quanto la schermata, la colonna si apre e si chiude: chi resta iscritto non si libera più.
    private void Follow(NotesViewModel? vm)
    {
        if (_followed is not null) _followed.WritingRequested -= OnWritingRequested;
        _followed = vm;
        if (_followed is not null) _followed.WritingRequested += OnWritingRequested;
    }

    // Dopo la disposizione: alla prima nota l'editor non è ancora a schermo.
    private void OnWritingRequested(object? sender, EventArgs e) => Dispatcher.UIThread.Post(NoteEditor.TakeFocus, DispatcherPriority.Loaded);
}

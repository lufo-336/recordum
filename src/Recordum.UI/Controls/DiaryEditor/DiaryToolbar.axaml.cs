using Avalonia.Controls;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;

namespace Recordum.UI.Controls;

/// <summary>I pulsanti dell'editor del diario, sopra <see cref="MarkdownToolbarEditor"/>. Chi li ospita dice a quale
/// <see cref="Editor"/> parlano e apre lui la scelta dell'immagine.</summary>
public partial class DiaryToolbar : UserControl
{
    public DiaryToolbar()
    {
        InitializeComponent();
        On(HeadingButton, (text, start, length) => MarkdownToolbarEditor.ToggleHeadingLevel(text, start, length, 1));
        On(SmallHeadingButton, (text, start, length) => MarkdownToolbarEditor.ToggleHeadingLevel(text, start, length, 2));
        On(BoldButton, MarkdownToolbarEditor.ToggleBold);
        On(ItalicButton, MarkdownToolbarEditor.ToggleItalic);
        On(BulletsButton, MarkdownToolbarEditor.ToggleBullets);
        On(NumberedButton, MarkdownToolbarEditor.ToggleNumberedList);
        On(QuoteButton, MarkdownToolbarEditor.ToggleQuote);
        On(TagButton, MarkdownToolbarEditor.InsertHash);
        ImageButton.Click += (_, _) => ImageRequested?.Invoke(this, EventArgs.Empty);
    }

    public DiaryEditor? Editor { get; set; }

    public event EventHandler? ImageRequested;

    private void On(Button button, Func<string?, int, int, TextEditResult> command) => button.Click += (_, _) =>
    {
        // Prima il cursore: il menu dei tag si apre solo se si sta scrivendo, e chi veniva dalla riga dei tag torna al testo.
        Editor?.TakeFocus();
        Editor?.Apply(command);
    };
}

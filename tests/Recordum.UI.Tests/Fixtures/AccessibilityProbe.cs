using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Recordum.UI.Controls;

namespace Recordum.UI.Tests.Fixtures;

/// <summary>TEL5-22: quello che un lettore di schermo legge è il nome del peer di automazione; senza un nome Avalonia ripiega
/// sul ToString() del contenuto («Avalonia.Controls.Shapes.Path», «…NoteRowViewModel»). Elenca i controlli visibili che
/// espongono un nome di tipo.</summary>
internal static partial class AccessibilityProbe
{
    /// <summary>Tutto ciò che un lettore di schermo direbbe male qui sotto.</summary>
    public static List<string> Problems(Visual root) =>
        [.. TypeNamedControls(root), .. NamelessCommands(root), .. MisreadChoices(root), .. SpokenShortcuts(root), .. SpokenThemeParts(root)];

    public static List<string> TypeNamedControls(Visual root)
    {
        var offenders = new List<string>();
        foreach (var (c, peer) in Exposed(root))
        {
            var name = peer.GetName() ?? string.Empty;
            if (TypeName().IsMatch(name) || RecordText().IsMatch(name))
                offenders.Add($"{c.GetType().Name}#{c.Name}: {name}");
        }
        return offenders;
    }

    /// <summary>I comandi e i campi che un lettore di schermo chiamerebbe soltanto «pulsante» o «casella».</summary>
    public static List<string> NamelessCommands(Visual root) =>
        [.. Exposed(root)
            .Where(x => x.Control.Focusable && x.Control.IsEffectivelyEnabled && x.Control is not (ScrollViewer or ListBox or UserControl or ContextMenu)
                && string.IsNullOrWhiteSpace(x.Peer.GetName()))
            .Select(x => $"{x.Control.GetType().Name}#{x.Control.Name} in {x.Control.FindAncestorOfType<UserControl>()?.GetType().Name}: senza nome")];

    /// <summary>Una casella a discesa legge il ToString() della voce scelta: dev'essere quello che si vede scritto.</summary>
    public static List<string> MisreadChoices(Visual root)
    {
        var offenders = new List<string>();
        foreach (var (c, peer) in Exposed(root).Where(x => x.Control is ComboBox { SelectedItem: not null }))
        {
            var read = ((IValueProvider)peer).Value;
            var seen = string.Join(' ', c.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
            if (read != seen) offenders.Add($"{c.Name}: legge «{read}», si vede «{seen}»");
        }
        return offenders;
    }

    /// <summary>Il suggerimento di un pulsante lo legge anche TalkBack: su un telefono «Giorno prima (←)» non vuol dire niente.</summary>
    public static List<string> SpokenShortcuts(Visual root) =>
        [.. Exposed(root).Where(x => HomeRowsMetrics.GetTouch(x.Control))
            .Select(x => (x.Control, Said: $"{x.Peer.GetName()} {x.Peer.GetHelpText()}")).Where(x => ShortcutText().IsMatch(x.Said))
            .Select(x => $"{x.Control.GetType().Name}#{x.Control.Name}: scorciatoia letta sul telefono «{x.Said}»")];

    /// <summary>Le frecce e i vuoti di una barra di scorrimento hanno nomi scritti in inglese nel tema («Line up»).</summary>
    public static List<string> SpokenThemeParts(Visual root) =>
        [.. Exposed(root).Where(x => x.Control is RepeatButton { TemplatedParent: ScrollBar })
            .Select(x => $"{x.Control.GetType().Name}#{x.Control.Name}: parte del tema letta «{x.Peer.GetName()}»")];

    private static IEnumerable<(Control Control, AutomationPeer Peer)> Exposed(Visual root) =>
        root.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible)
            .Select(c => (c, ControlAutomationPeer.CreatePeerForElement(c))).Where(x => x.Item2.IsControlElement());

    [GeneratedRegex(@"^(Avalonia|Recordum|System)\.[A-Za-z.`0-9\[\]]+$")]
    private static partial Regex TypeName();

    [GeneratedRegex(@"\((Ctrl|Alt|Esc|F\d|Spazio|Space|←|→)")]
    private static partial Regex ShortcutText();

    [GeneratedRegex(@"^\w+ \{ .+ \}$")]
    private static partial Regex RecordText();
}

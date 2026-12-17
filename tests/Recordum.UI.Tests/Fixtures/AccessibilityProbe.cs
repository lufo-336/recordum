using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Recordum.UI.Tests.Fixtures;

/// <summary>TEL5-22: quello che TalkBack legge è il nome del peer di automazione; senza un nome Avalonia ripiega sul
/// ToString() del contenuto («Avalonia.Controls.Shapes.Path», «…NoteRowViewModel»). Elenca i controlli visibili che
/// espongono un nome di tipo.</summary>
internal static partial class AccessibilityProbe
{
    public static List<string> TypeNamedControls(Visual root)
    {
        var offenders = new List<string>();
        foreach (var c in root.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible))
        {
            var peer = ControlAutomationPeer.CreatePeerForElement(c);
            if (!peer.IsControlElement()) continue;
            var name = peer.GetName() ?? string.Empty;
            if (TypeName().IsMatch(name))
                offenders.Add($"{c.GetType().Name}#{c.Name}: {name}");
        }
        return offenders;
    }

    [GeneratedRegex(@"^(Avalonia|Recordum|System)\.[A-Za-z.`0-9\[\]]+$")]
    private static partial Regex TypeName();
}

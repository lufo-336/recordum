using System.Globalization;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Recordum.Presentation.Resources;

namespace Recordum.UI.Phone;

/// <summary>Le quattro voci in basso, che a un lettore di schermo dicono quale è davanti nella lingua dell'app: Avalonia da
/// sola dice «Tab 1 of 4: Oggi», e un nome messo da fuori lo mette davanti al suo senza toglierlo.</summary>
internal sealed class PhoneTabs : TabbedPage
{
    protected override Type StyleKeyOverride => typeof(TabbedPage);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(PhoneTabs owner) : TabbedPageAutomationPeer(owner)
    {
        protected override string GetNameCore() =>
            Position(Strings.Phone_Tab_Position, owner.SelectedIndex + 1, owner.Pages!.Cast<Page>().Count(), owner.SelectedPage?.Header);

        private static string Position(string format, int number, int count, object? header) =>
            string.Format(CultureInfo.CurrentCulture, format, number, count, header);
    }
}

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Recordum.UI.Views.Rows;

/// <summary>Aggancia il menu della riga alla prima richiesta (tasto destro, tasto menu, Shift+F10)
/// invece che alla costruzione: la risorsa <c>RowMenu</c> del dizionario XAML nasce solo quando la si
/// chiede. Da lì è il <see cref="ContextMenu"/> agganciato a gestire le richieste, anche quella che l'ha fatto nascere.</summary>
internal static class RowMenu
{
    private const string HostName = "MenuHost";

    /// <param name="block">Il riquadro della riga: finché il menu è aperto dice di quale riga è. Chiederlo non la sceglie.</param>
    public static void AttachOnDemand(Control owner, Control host, Control block) =>
        host.ContextRequested += (_, e) =>
        {
            if (host.ContextMenu is not null) return;
            // Nella colonna Panoramica di un gruppo le righe non hanno menu: lo dà la Home.
            if (owner.FindAncestorOfType<HabitScreen.Group.PanoramicaColumnView>() is not null) { e.Handled = true; return; }
            var menu = (ContextMenu)owner.Resources["RowMenu"]!;
            menu.Opened += (_, _) => block.Classes.Add("menuopen");
            menu.Closed += (_, _) => block.Classes.Remove("menuopen");
            host.ContextMenu = menu;
            // La stessa richiesta: sa se viene dal mouse (sotto il puntatore) o dalla tastiera (sotto la riga).
            host.RaiseEvent(new ContextRequestedEventArgs(e));
            e.Handled = true;
        };

    /// <summary>Il menu di una riga chiesto da tastiera, che non ha un punto: si apre sotto la riga.</summary>
    public static void Request(Control row) =>
        row.GetVisualDescendants().OfType<Control>().First(c => c.Name == HostName).RaiseEvent(new ContextRequestedEventArgs());
}

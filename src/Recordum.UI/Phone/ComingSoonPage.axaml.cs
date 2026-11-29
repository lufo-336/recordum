using Avalonia.Controls;

namespace Recordum.UI.Phone;

/// <summary>Pagina segnaposto per le schede non ancora disponibili sul telefono.</summary>
public sealed partial class ComingSoonPage : ContentPage
{
    public ComingSoonPage() : this(string.Empty, null) { }

    public ComingSoonPage(string header, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(header);
        InitializeComponent();
        Header = header;
        if (message is not null)
        {
            MessageText.Text = message;
            MessageText.IsVisible = true;
        }
    }
}

using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.UI.Phone;

/// <summary>Conferma sì/no sul telefono dentro <see cref="SheetHost"/>: titolo, messaggio e due pulsanti a tutta
/// larghezza Sì in alto (senza rosso decorativo, CLAUDE.md §11) e No sotto: le stesse parole della conferma del computer.</summary>
public sealed class PhoneConfirmationDialog : IConfirmationDialog
{
    private readonly Func<SheetHost?> _host;

    public PhoneConfirmationDialog(Func<SheetHost?> host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirmLabel)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(confirmLabel);

        var sheet = _host();
        if (sheet is null) return false;

        var titleBlock = new TextBlock
        {
            Text = title,
            FontSize = 17,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };
        titleBlock[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("Brush.Text");

        var messageBlock = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
        };
        messageBlock[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("Brush.TextMuted");

        var asOverlay = sheet.IsOpen;
        var yesButton = new Button
        {
            Content = confirmLabel,
            Classes = { "primary" },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            MinHeight = 44,
        };
        yesButton.Click += (_, _) =>
        {
            if (asOverlay) sheet.CloseOverlay(true);
            else sheet.Close(true);
        };

        var noButton = new Button
        {
            Content = Strings.Dialog_Cancel,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            MinHeight = 44,
        };
        noButton.Click += (_, _) =>
        {
            if (asOverlay) sheet.CloseOverlay(false);
            else sheet.Close(false);
        };

        var content = new StackPanel
        {
            Spacing = 10,
            Children = { titleBlock, messageBlock, yesButton, noButton },
        };

        return await (asOverlay ? sheet.ShowOverlayAsync(content) : sheet.ShowAsync(content))
            .ConfigureAwait(true) is true;
    }
}

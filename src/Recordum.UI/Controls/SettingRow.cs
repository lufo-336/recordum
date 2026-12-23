using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;

namespace Recordum.UI.Controls;

/// <summary>Una voce delle Impostazioni: titolo, spiegazione ed eventuale errore da un lato, il comando dall'altro.
/// L'aspetto sta in <c>Themes/SettingsStyles.axaml</c>. Il comando prende titolo e spiegazione anche come nome e aiuto
/// per il lettore di schermo, se non ne ha di suoi.</summary>
public sealed class SettingRow : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<SettingRow, string?>(nameof(Title));
    public static readonly StyledProperty<string?> HintProperty = AvaloniaProperty.Register<SettingRow, string?>(nameof(Hint));
    public static readonly StyledProperty<string?> ErrorProperty = AvaloniaProperty.Register<SettingRow, string?>(nameof(Error));

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Hint { get => GetValue(HintProperty); set => SetValue(HintProperty, value); }

    /// <summary>Perché quello che è stato scritto non va bene, sotto la spiegazione; null quando va tutto bene.</summary>
    public string? Error { get => GetValue(ErrorProperty); set => SetValue(ErrorProperty, value); }

    private string? _givenHelp;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ContentProperty && change.Property != TitleProperty && change.Property != HintProperty) return;
        if (Content is not Control command) return;
        // I pulsanti si leggono già dalla loro scritta («Sfoglia…»): il titolo della voce la nasconderebbe. Un interruttore, che
        // per Avalonia è un pulsante, di scritte non ne ha.
        if (command is not Button or ToggleSwitch && !command.IsSet(AutomationProperties.NameProperty) && Title is { } title)
            AutomationProperties.SetName(command, title);
        // La spiegazione può cambiare (dove vanno i backup, com'è andata la prova): l'aiuto messo da qui la segue.
        if (Hint is { } hint && (!command.IsSet(AutomationProperties.HelpTextProperty) || AutomationProperties.GetHelpText(command) == _givenHelp))
            AutomationProperties.SetHelpText(command, _givenHelp = hint);
    }
}

/// <summary>Testo e comando di una <see cref="SettingRow"/>: affiancati finché al testo resta spazio per leggersi, poi il
/// comando va sotto (la finestra al minimo, il telefono).</summary>
public sealed class SettingRowPanel : Panel
{
    private const double Gap = 24;
    private const double RowGap = 8;
    private const double MinTextWidth = 200;
    private bool _stacked;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children is not [var text, var command]) return base.MeasureOverride(availableSize);
        command.Measure(availableSize.WithWidth(double.PositiveInfinity));
        var width = command.DesiredSize.Width;
        if (width <= 0)
        {
            _stacked = false;
            text.Measure(availableSize);
            return text.DesiredSize;
        }

        _stacked = availableSize.Width - width - Gap < MinTextWidth;
        if (_stacked)
        {
            text.Measure(availableSize);
            command.Measure(availableSize);
            return new Size(Math.Max(text.DesiredSize.Width, command.DesiredSize.Width),
                text.DesiredSize.Height + RowGap + command.DesiredSize.Height);
        }

        text.Measure(availableSize.WithWidth(availableSize.Width - width - Gap));
        return new Size(text.DesiredSize.Width + Gap + width, Math.Max(text.DesiredSize.Height, command.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children is not [var text, var command]) return base.ArrangeOverride(finalSize);
        var textSize = text.DesiredSize;
        var commandSize = command.DesiredSize;
        if (commandSize.Width <= 0)
        {
            text.Arrange(new Rect(finalSize));
            command.Arrange(default);
        }
        else if (_stacked)
        {
            text.Arrange(new Rect(0, 0, finalSize.Width, textSize.Height));
            command.Arrange(new Rect(0, textSize.Height + RowGap, Math.Min(commandSize.Width, finalSize.Width), commandSize.Height));
        }
        else
        {
            text.Arrange(new Rect(0, (finalSize.Height - textSize.Height) / 2, finalSize.Width - commandSize.Width - Gap, textSize.Height));
            command.Arrange(new Rect(finalSize.Width - commandSize.Width, (finalSize.Height - commandSize.Height) / 2,
                commandSize.Width, commandSize.Height));
        }

        return finalSize;
    }
}

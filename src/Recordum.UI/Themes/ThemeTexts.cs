using Avalonia.Controls;
using Avalonia.Styling;
using Recordum.Presentation.Resources;

namespace Recordum.UI.Themes;

/// <summary>Le scritte che il tema di Avalonia porta con sé in inglese (Taglia/Copia/Incolla, il menu delle barre di
/// scorrimento, i segnaposto di data e ora, il selettore di file di ripiego di Linux), dette con le parole dell'app. Sta
/// fra le risorse dell'applicazione, che vincono su quelle del tema; la parola si cerca quando serve, perché la lingua
/// scelta si conosce solo dopo l'apertura del database.</summary>
public sealed class ThemeTexts : ResourceProvider
{
    private static readonly Dictionary<string, Func<string>> Texts = new(StringComparer.Ordinal)
    {
        ["StringTextFlyoutCutText"] = () => Strings.Text_Cut,
        ["StringTextFlyoutCopyText"] = () => Strings.Text_Copy,
        ["StringTextFlyoutPasteText"] = () => Strings.Text_Paste,
        ["StringScrollBarScrollHere"] = () => Strings.Scroll_Here,
        ["StringScrollBarTop"] = () => Strings.Scroll_Top,
        ["StringScrollBarBottom"] = () => Strings.Scroll_Bottom,
        ["StringScrollBarPageUp"] = () => Strings.Scroll_PageUp,
        ["StringScrollBarPageDown"] = () => Strings.Scroll_PageDown,
        ["StringScrollBarScrollUp"] = () => Strings.Scroll_Up,
        ["StringScrollBarScrollDown"] = () => Strings.Scroll_Down,
        ["StringScrollBarLeftEdge"] = () => Strings.Scroll_LeftEdge,
        ["StringScrollBarRightEdge"] = () => Strings.Scroll_RightEdge,
        ["StringScrollBarPageLeft"] = () => Strings.Scroll_PageLeft,
        ["StringScrollBarPageRight"] = () => Strings.Scroll_PageRight,
        ["StringScrollBarScrollLeft"] = () => Strings.Scroll_Left,
        ["StringScrollBarScrollRight"] = () => Strings.Scroll_Right,
        ["StringDatePickerDayText"] = () => Strings.DatePart_Day,
        ["StringDatePickerMonthText"] = () => Strings.DatePart_Month,
        ["StringDatePickerYearText"] = () => Strings.DatePart_Year,
        ["StringTimePickerHourText"] = () => Strings.TimePart_Hour,
        ["StringTimePickerMinuteText"] = () => Strings.TimePart_Minute,
        ["StringTimePickerSecondText"] = () => Strings.TimePart_Second,
        ["StringManagedFileChooserFileNamePlaceholder"] = () => Strings.FileChooser_FileName,
        ["StringManagedFileChooserShowHiddenFilesText"] = () => Strings.FileChooser_ShowHidden,
        ["StringManagedFileChooserOkText"] = () => Strings.FileChooser_Ok,
        ["StringManagedFileChooserCancelText"] = () => Strings.FileChooser_Cancel,
        ["StringManagedFileChooserNameColumn"] = () => Strings.FileChooser_Name,
        ["StringManagedFileChooserDateModifiedColumn"] = () => Strings.FileChooser_Modified,
        ["StringManagedFileChooserTypeColumn"] = () => Strings.FileChooser_Type,
        ["StringManagedFileChooserSizeColumn"] = () => Strings.FileChooser_Size,
        ["StringManagedFileChooserOverwritePromptFileAlreadyExistsText"] = () => Strings.FileChooser_Exists,
        ["StringManagedFileChooserOverwritePromptConfirmText"] = () => Strings.FileChooser_Yes,
        ["StringManagedFileChooserOverwritePromptCancelText"] = () => Strings.FileChooser_No,
        // Le nostre: gli stili dell'app si caricano prima di sapere la lingua scelta, quindi non possono dirle con x:Static.
        ["Text.DatePicker.Open"] = () => Strings.DatePicker_Open,
        ["Text.DatePicker.Placeholder"] = () => Strings.DatePicker_Placeholder,
        ["Text.Calendar.Previous"] = () => Strings.Calendar_Previous,
        ["Text.Calendar.Next"] = () => Strings.Calendar_Next,
    };

    public static IReadOnlyCollection<string> Keys => Texts.Keys;

    public override bool HasResources => true;

    public override bool TryGetResource(object key, ThemeVariant? theme, out object? value)
    {
        value = key is string name && Texts.TryGetValue(name, out var text) ? text() : null;
        return value is not null;
    }
}

using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Settings;

namespace Recordum.UI.Services;

/// <summary>Le scorciatoie del computer, come le elenca Impostazioni › Informazioni. Chi le esegue è altrove
/// (<c>MainWindow</c>, <c>HomeView</c>, <c>DiaryEditor</c>): un test confronta quelle della finestra con questo elenco.</summary>
internal static class DesktopShortcuts
{
    public static ShortcutList Create() => new(
    [
        new("↑ ↓", Strings.Shortcut_MoveRows),
        new("← →", Strings.Shortcut_ChangeDay),
        new(Strings.Shortcut_Key_Space, Strings.Shortcut_Record),
        new(Strings.Shortcut_Key_Enter, Strings.Shortcut_Open),
        new("Ctrl+N", Strings.Shortcut_New),
        new("Ctrl+F", Strings.Shortcut_Search),
        new(Strings.Shortcut_Key_CtrlClick, Strings.Shortcut_Select),
        new("F2", Strings.Shortcut_Rename),
        new("Ctrl+E", Strings.Shortcut_Archive),
        new(Strings.Shortcut_Key_Delete, Strings.Shortcut_Trash),
        new("Ctrl+R", Strings.Shortcut_Restore),
        new("Ctrl+1 Ctrl+2 Ctrl+3", Strings.Shortcut_Views),
        new("Ctrl+4", Strings.Rail_Stats),
        new("Ctrl+W", Strings.Shortcut_CloseTab),
        new("Ctrl+,", Strings.Shortcut_Settings),
        new("Esc", Strings.Shortcut_Back),
        new("Ctrl+B Ctrl+I", Strings.Shortcut_BoldItalic),
        new(Strings.Shortcut_Key_CtrlEnter, Strings.Shortcut_SaveEntry),
        new("F11", Strings.Shortcut_FullScreen),
        new(Strings.Shortcut_Key_CtrlShiftB, Strings.Shortcut_DiaryBar),
    ]);
}

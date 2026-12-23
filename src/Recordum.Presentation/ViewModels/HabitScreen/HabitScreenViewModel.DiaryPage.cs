using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Recordum.Presentation.ViewModels.HabitScreen;

/// <summary>Quanto è grande il diario (spec §7.5): nella sua colonna, a tutta finestra, a schermo intero.</summary>
public enum DiarySize { Column, Window, FullScreen }

/// <summary>Il diario come pagina. A tutta finestra è il focus della sua colonna, esteso alla scheda; a schermo intero resta
/// solo l'editor. È stato della sessione: di salvato c'è solo se nella finestra si vuole la barra dell'editor.</summary>
public sealed partial class HabitScreenViewModel
{
    internal const string DiaryBarSettingKey = "ui.diary_bar";

    // Un diario col gesto «scrivi la voce»: una nota veloce è un campo di poche righe, non una pagina che cresce.
    private bool _isDiaryPage;
    private bool _fullScreenFromWindow;
    private bool _barInWindow = true;
    private bool _barFullScreen;
    private bool _writeRequested;

    [ObservableProperty] private bool _isFullScreen;

    public DiarySize DiarySize =>
        !_isDiaryPage || !ShowDiario || FocusedColumn != HabitColumn.Diario ? DiarySize.Column
        : IsFullScreen ? DiarySize.FullScreen
        : DiarySize.Window;

    /// <summary>La barra dell'editor: nella finestra come l'utente l'ha lasciata, a schermo intero solo se la richiama.</summary>
    public bool IsDiaryBarShown => DiarySize switch
    {
        DiarySize.Window => _barInWindow,
        DiarySize.FullScreen => _barFullScreen,
        _ => false,
    };

    /// <summary>La testa dell'abitudine: la pagina del diario ha la sua, col nome e il giorno.</summary>
    public bool ShowHabitHead => !IsGroupNode && DiarySize == DiarySize.Column;

    /// <summary>«Torna alle colonne»: anche questo la pagina del diario ce l'ha nella sua testa.</summary>
    public bool ShowExitFocus => IsFocusActive && DiarySize == DiarySize.Column;

    /// <summary>Si vuole scrivere adesso: chi mostra il diario mette il cursore nell'editor.</summary>
    public event EventHandler? WriteRequested;

    private void RequestWriting()
    {
        _writeRequested = true;
        WriteRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Chi mette il cursore la prende, e vale una volta. L'editor può nascere dopo la richiesta: la scheda si apre
    /// adesso, la colonna era chiusa.</summary>
    public bool TakeWriteRequest()
    {
        var requested = _writeRequested;
        _writeRequested = false;
        return requested;
    }

    partial void OnIsFullScreenChanged(bool value) => NotifyDiaryPage();

    private void NotifyDiaryPage()
    {
        OnPropertyChanged(nameof(DiarySize));
        OnPropertyChanged(nameof(IsDiaryBarShown));
        OnPropertyChanged(nameof(ShowHabitHead));
        OnPropertyChanged(nameof(ShowExitFocus));
    }

    /// <summary>F11: a schermo intero, e di nuovo alla misura di prima.</summary>
    [RelayCommand]
    private void ToggleFullScreen()
    {
        if (IsFullScreen)
        {
            if (_fullScreenFromWindow) IsFullScreen = false;
            else FocusedColumn = null;
            return;
        }
        if (!_isDiaryPage || !ShowDiario) return;
        _fullScreenFromWindow = FocusedColumn == HabitColumn.Diario;
        _barFullScreen = false;
        FocusedColumn = HabitColumn.Diario;
        IsFullScreen = true;
    }

    /// <summary>Lo schermo intero finisce senza che l'utente l'abbia chiesto qui: un'altra scheda, la finestra uscita da sola.</summary>
    public void LeaveFullScreen() => IsFullScreen = false;

    /// <summary>Esc: una misura alla volta, poi chiude l'ultima colonna.</summary>
    public void StepBack()
    {
        if (IsFullScreen) LeaveFullScreen();
        else if (IsFocusActive) FocusedColumn = null;
        else CloseLastColumn();
    }

    /// <summary>«Diario» nella barra a sinistra: la pagina a tutta finestra, anche se la colonna era chiusa.</summary>
    public void OpenDiaryPage()
    {
        if (!_isDiaryPage) return;
        IsDiarioOpen = true;
        FocusedColumn = HabitColumn.Diario;
        RequestWriting();
    }

    /// <summary>Ctrl+Maiusc+B. Nella colonna la barra non c'è, e la scorciatoia non cambia una cosa che non si vede.</summary>
    [RelayCommand]
    private void ToggleDiaryBar()
    {
        switch (DiarySize)
        {
            case DiarySize.Window:
                _barInWindow = !_barInWindow;
                _ = SaveDiaryBarAsync();
                break;
            case DiarySize.FullScreen:
                _barFullScreen = !_barFullScreen;
                break;
            default:
                return;
        }
        OnPropertyChanged(nameof(IsDiaryBarShown));
    }

    private async Task SaveDiaryBarAsync()
    {
        try { await _appSettings.SetAsync(DiaryBarSettingKey, _barInWindow ? "shown" : "hidden").ConfigureAwait(true); }
        catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine($"Diary bar preference not saved: {ex}"); }
    }

    private async Task LoadDiaryPageAsync(bool isDiaryPage, CancellationToken ct)
    {
        _barInWindow = await _appSettings.GetAsync(DiaryBarSettingKey, ct).ConfigureAwait(true) != "hidden";
        _isDiaryPage = isDiaryPage;
        NotifyDiaryPage();
    }
}

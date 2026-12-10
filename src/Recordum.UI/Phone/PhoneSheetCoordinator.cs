using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Views.HabitScreen.Head;

namespace Recordum.UI.Phone;

/// <summary>Apre nel <see cref="SheetHost"/> il foglio giusto per l'abitudine (onda 5, Task 3): il foglio del valore per un
/// contatore misurato non ripetibile, quello dello Stato per uno Stato a scaglioni, altrimenti il comando della testa
/// come prima. Dalla Home crea e libera uno schermo suo (<see cref="ISubjectScreenFactory"/>) e resta sulla Home; da
/// <see cref="PhoneHabitView"/> riusa lo schermo già carico.</summary>
public sealed class PhoneSheetCoordinator
{
    /// <summary>Dalla riga della Home: carica l'abitudine sul giorno della Home (<paramref name="day"/>, null = il suo
    /// oggi), apre il suo foglio e, chiuso, libera lo schermo. Null se il caso non ha un foglio suo (serie, sessione,
    /// Stato senza scaglioni): chi chiama apre la pagina come prima. Altrimenti true se il foglio ha registrato.</summary>
    public async Task<bool?> OpenForHomeRowAsync(PhoneShell shell, ISubjectScreenFactory screens, Guid habitNodeId, DateOnly? day)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(screens);
        if (shell.Sheet.IsOpen) return false;
        var subject = screens.Create();
        try
        {
            await subject.Screen.LoadAsync(habitNodeId).ConfigureAwait(true);
            if (!HasOwnSheet(subject.Screen)) return null;
            if (day is { } d && subject.Screen.SelectedDay != d)
                await subject.Screen.SelectDayAsync(d).ConfigureAwait(true);
            return await OpenForHabitScreenAsync(shell.Sheet, subject.Screen, shell).ConfigureAwait(true);
        }
        finally
        {
            // La bozza della nota veloce scritta in differita finisce prima che lo scope liberi i suoi servizi.
            try
            {
                if (subject.Screen.JournalQuickEntry is { } journal)
                    await journal.FlushDraftAsync().ConfigureAwait(true);
            }
            finally { subject.Scope.Dispose(); }
        }
    }

    /// <summary>Apre il foglio per uno schermo già carico. <paramref name="shown"/> riceve il contenuto appena aperto
    /// (chi ospita il foglio lo chiude se sparisce prima). True se il foglio ha registrato.</summary>
    public async Task<bool> OpenForHabitScreenAsync(SheetHost sheet, HabitScreenViewModel screen, Control themeAnchor,
        Action<Control>? shown = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(themeAnchor);
        if (sheet.IsOpen) return false;
        var shell = themeAnchor as PhoneShell ?? themeAnchor.FindAncestorOfType<PhoneShell>();
        var content = Build(screen, shell?.Undo);
        if (content is null) return false;
        PhoneHabitView.ApplyAccent(content.Resources, screen.Node?.Color, themeAnchor.ActualThemeVariant);

        void OnRecorded(object? s, EventArgs e) => sheet.Close(true);
        void OnCloseRequested(object? s, bool recorded) => sheet.Close(recorded);
        var recording = content as IPhoneRecordingSheet;
        var closable = content as IPhoneClosableSheet;
        if (recording is not null) recording.Recorded += OnRecorded;
        if (closable is not null) closable.CloseRequested += OnCloseRequested;
        try
        {
            var shownTask = sheet.ShowAsync(content);
            shown?.Invoke(content);
            return await shownTask.ConfigureAwait(true) is true;
        }
        finally
        {
            if (recording is not null) recording.Recorded -= OnRecorded;
            if (closable is not null) closable.CloseRequested -= OnCloseRequested;
        }
    }

    /// <summary>Il contenuto del foglio per il caso dell'abitudine; null se non ha niente da registrare.</summary>
    public static Control? Build(HabitScreenViewModel screen, UndoToastViewModel? undo = null)
    {
        ArgumentNullException.ThrowIfNull(screen);
        if (BuildOwnSheet(screen, undo) is { } own) return own;
        var command = HeadCommandTemplate.Build(screen);
        if (command is null) return null;
        return new HabitCommandScope
        {
            DataContext = screen,
            Content = command,
            CommandAlignment = HorizontalAlignment.Stretch,
            Padding = new Avalonia.Thickness(0, 4, 0, 8),
        };
    }

    /// <summary>Se il caso ha un foglio suo (la stessa scelta di <see cref="BuildOwnSheet"/>, senza costruirlo).</summary>
    public static bool HasOwnSheet(HabitScreenViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        return (screen.Case, screen.QuickAdd) switch
        {
            (HabitCase.Measured, CounterSeriesQuickAddViewModel { IsRepeatable: false } c) => c.Series.Count > 0,
            (HabitCase.Series, CounterSeriesQuickAddViewModel s) => s.Series.Count > 0,
            (HabitCase.State, MeasuredQuickAddViewModel { HasSteps: true }) => true,
            (HabitCase.Abstinence, AbstinenceQuickAddViewModel { CanLapse: true }) => true,
            (HabitCase.Journal, _) when screen.JournalQuickEntry is { IsDiaryMode: false } => true,
            _ => false,
        };
    }

    /// <summary>Il foglio proprio del caso (valore, serie, Stato, ricaduta, nota veloce); null per i casi che usano ancora il comando
    /// della testa. <paramref name="undo"/> è la barra "Annulla" della cornice, per ■ nel foglio "A serie".</summary>
    public static Control? BuildOwnSheet(HabitScreenViewModel screen, UndoToastViewModel? undo = null)
    {
        ArgumentNullException.ThrowIfNull(screen);
        if (!HasOwnSheet(screen)) return null;
        // Il caso lo decide HabitCase, la stessa scelta della schermata: una sessione ha un valore in secondi ma il suo
        // comando è il cronometro; un contatore a serie (più campi o ripetibile) scrive una serie alla volta.
        switch (screen.Case, screen.QuickAdd)
        {
            case (HabitCase.Measured, CounterSeriesQuickAddViewModel { IsRepeatable: false } counter) when counter.Series.Count > 0:
                return new PhoneMeasuredSheet(screen, counter);
            case (HabitCase.Series, CounterSeriesQuickAddViewModel series) when series.Series.Count > 0:
                return new PhoneSeriesSheet(screen, series, undo);
            case (HabitCase.State, MeasuredQuickAddViewModel { HasSteps: true } state):
                return new PhoneStateSheet(screen, state);
            case (HabitCase.Abstinence, AbstinenceQuickAddViewModel { CanLapse: true } abstinence):
                return new PhoneRelapseSheet(screen, abstinence);
            case (HabitCase.Journal, _) when screen.JournalQuickEntry is { IsDiaryMode: false } composer:
                return new PhoneQuickNoteSheet(screen, composer);
        }
        return null;
    }
}

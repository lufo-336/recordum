using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using FluentAssertions;
using Recordum.Presentation.Resources;
using Recordum.UI.Services;
using Recordum.UI.Views.Startup;
using Xunit;

namespace Recordum.UI.Tests.Services;

/// <summary>La dialog di conferma vera (Home Elimina/Purge non può fidarsi di un Null che risponde
/// sempre <c>true</c>). I test cliccano DAVVERO i due bottoni via <c>Avalonia.Headless</c>
/// (MouseDown/MouseUp su una coordinata reale, non <c>button.RaiseEvent(ClickEvent)</c>): se il
/// cablaggio Click→Close si rompesse, un test che invocasse Click a mano non se ne accorgerebbe.</summary>
public class AvaloniaConfirmationDialogTests
{
    [AvaloniaFact]
    public async Task Clicking_Yes_resolves_true()
    {
        var owner = new Window { Width = 200, Height = 100 };
        owner.Show();
        var sut = new AvaloniaConfirmationDialog(() => owner);
        ConfirmationWindow? dialog = null;
        sut.DialogCreatedForTests += w => dialog = w;

        var task = sut.ConfirmAsync("Elimina", "Sei sicuro?", Strings.Confirm_Delete);
        Dispatcher.UIThread.RunJobs();

        Click(dialog!, dialog!.YesButton);

        (await task).Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Clicking_No_resolves_false()
    {
        var owner = new Window { Width = 200, Height = 100 };
        owner.Show();
        var sut = new AvaloniaConfirmationDialog(() => owner);
        ConfirmationWindow? dialog = null;
        sut.DialogCreatedForTests += w => dialog = w;

        var task = sut.ConfirmAsync("Elimina", "Sei sicuro?", Strings.Confirm_Delete);
        Dispatcher.UIThread.RunJobs();

        Click(dialog!, dialog!.NoButton);

        (await task).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task With_no_owner_it_still_shows_and_resolves()
    {
        // Fase di avvio senza MainWindow ancora assegnata, o un test headless: ShowDialog non è
        // disponibile (vuole un owner), quindi la classe ripiega su Show()+attesa della chiusura —
        // v. commento in AvaloniaConfirmationDialog.ShowWithoutOwnerAsync.
        var sut = new AvaloniaConfirmationDialog(() => null);
        ConfirmationWindow? dialog = null;
        sut.DialogCreatedForTests += w => dialog = w;

        var task = sut.ConfirmAsync("Elimina", "Sei sicuro?", Strings.Confirm_Delete);
        Dispatcher.UIThread.RunJobs();

        Click(dialog!, dialog!.YesButton);

        (await task).Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task With_no_owner_clicking_No_resolves_false()
    {
        var sut = new AvaloniaConfirmationDialog(() => null);
        ConfirmationWindow? dialog = null;
        sut.DialogCreatedForTests += w => dialog = w;

        var task = sut.ConfirmAsync("Elimina", "Sei sicuro?", Strings.Confirm_Delete);
        Dispatcher.UIThread.RunJobs();

        Click(dialog!, dialog!.NoButton);

        (await task).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Closing_dialog_via_X_without_owner_resolves_false()
    {
        // L'utente chiude la finestra via X senza premere un bottone — di default rispondi false
        // (il handler Closed nella no-owner path risolve false).
        var sut = new AvaloniaConfirmationDialog(() => null);
        ConfirmationWindow? dialog = null;
        sut.DialogCreatedForTests += w => dialog = w;

        var task = sut.ConfirmAsync("Elimina", "Sei sicuro?", Strings.Confirm_Delete);
        Dispatcher.UIThread.RunJobs();

        dialog!.Close(); // Chiudi senza premere alcun bottone

        (await task).Should().BeFalse("chiudere senza premere un bottone deve risolvere false");
    }

    [AvaloniaFact]
    public async Task Closing_dialog_via_X_with_owner_resolves_false()
    {
        // Con owner (ShowDialog<bool>(owner)), chiudere la finestra ritorna false nativamente.
        var owner = new Window { Width = 200, Height = 100 };
        owner.Show();
        var sut = new AvaloniaConfirmationDialog(() => owner);
        ConfirmationWindow? dialog = null;
        sut.DialogCreatedForTests += w => dialog = w;

        var task = sut.ConfirmAsync("Elimina", "Sei sicuro?", Strings.Confirm_Delete);
        Dispatcher.UIThread.RunJobs();

        dialog!.Close(); // Chiudi senza premere alcun bottone

        (await task).Should().BeFalse("ShowDialog con owner ritorna false per Close senza parametro");
    }

    [AvaloniaFact]
    public void The_dialog_shows_the_title_and_message_it_was_given()
    {
        var window = new ConfirmationWindow("Elimina abitudine", "Non si può annullare.");
        window.Show(); // v. commento nel finally: senza Show() la pulizia di fine test corre su un altro thread
        try
        {
            window.Title.Should().Be("Elimina abitudine");
            // Anche dentro, non solo nella barra: in fondo allo schermo la barra non si legge, e su alcuni desktop non c'è.
            var texts = ((StackPanel)window.Content!).Children.OfType<TextBlock>().ToList();
            texts.Select(t => t.Text).Should().Equal("Elimina abitudine", "Non si può annullare.");
            texts[0].FontSize.Should().BeGreaterThan(texts[1].FontSize);
            Recordum.UI.Tests.Fixtures.AccessibilityProbe.Problems(window).Should().BeEmpty();
        }
        finally
        {
            // Una Window Avalonia mai mostrata NÉ chiusa esplicitamente sopravvive al termine del
            // test e la sua pulizia finisce su un thread diverso da quello del test (misurato:
            // "InvalidOperationException: The calling thread cannot access this object because a
            // different thread owns it" — un errore di CLEANUP del test, non un fallimento
            // dell'asserzione, ma xunit lo conta come rosso lo stesso). Chiuderla qui evita il
            // problema per qualunque Window costruita e mai mostrata in questo progetto di test.
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Buttons_show_the_action_verb_and_cancel()
    {
        var window = new ConfirmationWindow("t", "m", Strings.Confirm_Delete);
        window.Show();
        try
        {
            window.YesButton.Content.Should().Be(Strings.Confirm_Delete);
            window.NoButton.Content.Should().Be(Strings.Dialog_Cancel);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(PhysicalKey.Escape)]
    [InlineData(PhysicalKey.Enter)]   // appena aperta il fuoco è su «Annulla»: un Invio di troppo non elimina niente
    public async Task Escape_and_a_stray_Enter_answer_no(PhysicalKey key)
    {
        var sut = new AvaloniaConfirmationDialog(() => null);
        ConfirmationWindow? dialog = null;
        sut.DialogCreatedForTests += w => dialog = w;
        var task = sut.ConfirmAsync("Elimina", "Sei sicuro?", Strings.Confirm_Delete);
        Dispatcher.UIThread.RunJobs();

        Press(dialog!, key);

        task.IsCompleted.Should().BeTrue();
        (await task).Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData(PhysicalKey.Escape)]
    [InlineData(PhysicalKey.Enter)]
    public void A_notice_goes_away_with_either_key(PhysicalKey key)
    {
        var notice = new ConfirmationWindow("Operazione non completata", "I dettagli sono nel log.", okOnly: true);
        notice.YesButton.Click += (_, _) => notice.Close();
        notice.Show();
        Dispatcher.UIThread.RunJobs();

        Press(notice, key);

        notice.IsVisible.Should().BeFalse();
    }

    private static void Press(Window w, PhysicalKey key)
    {
        w.KeyPressQwerty(key, RawInputModifiers.None);
        if (w.IsVisible) w.KeyReleaseQwerty(key, RawInputModifiers.None);   // il tasto premuto può averla già chiusa
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(Window dialog, Button button)
    {
        Dispatcher.UIThread.RunJobs();
        var center = new Point(button.Bounds.Width / 2, button.Bounds.Height / 2);
        var inWindow = button.TranslatePoint(center, dialog) ?? throw new InvalidOperationException(
            "il bottone non è ancora nell'albero visivo della finestra: manca un giro di Dispatcher");
        dialog.MouseDown(inWindow, MouseButton.Left);
        dialog.MouseUp(inWindow, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}

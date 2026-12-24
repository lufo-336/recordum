using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>TEL5-4: con la tastiera aperta la pagina è alta la metà, e il campo in cui si scrive deve restare sotto gli occhi.</summary>
public class PhoneKeyboardTests
{
    private const double KeyboardTop = 497;
    private static readonly Rect Keyboard = new(0, KeyboardTop, 360, 780 - KeyboardTop);

    private static async Task SettleAsync()
    {
        for (var i = 0; i < 5; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
    }

    private static Control LongForm(TextBox field) => new ScrollViewer
    {
        Content = new StackPanel { Children = { new Border { Height = 560 }, field, new Border { Height = 400 } } },
    };

    private static (double Top, double Bottom) InWindow(Control c, Window w) =>
        (c.TranslatePoint(default, w)!.Value.Y, c.TranslatePoint(new Point(0, c.Bounds.Height), w)!.Value.Y);

    [AvaloniaFact]
    public async Task On_a_page_the_field_being_written_stays_above_the_keyboard()
    {
        var db = new PrivateDbHost("phonekeys", s => s.AddRecordumPhoneShell());
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var shell = new PhoneShell(home, db.Provider.GetRequiredService<TimerStatusBarViewModel>(), db.Provider.GetRequiredService<ISubjectScreenFactory>());
        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        try
        {
            await home.LoadCommand.ExecuteAsync(null);
            var field = new TextBox { Height = 44 };
            await shell.Today.PushAsync(new ContentPage { Header = "Prova", Content = LongForm(field) });
            await SettleAsync();
            field.Focus();
            await SettleAsync();
            InWindow(field, window).Bottom.Should().BeInRange(KeyboardTop, 780, "si parte da un campo che si vede, dove poi arriva la tastiera");

            shell.ApplyKeyboardInsetForTest(InputPaneState.Open, Keyboard);
            await SettleAsync();

            var (top, bottom) = InWindow(field, window);
            bottom.Should().BeLessThanOrEqualTo(KeyboardTop, "sotto c'è la tastiera");
            top.Should().BeGreaterThan(0);
        }
        finally { window.Close(); shell.Dispose(); }
    }

    [AvaloniaFact]
    public async Task On_a_sheet_too()
    {
        var host = new SheetHost();
        var window = new Window { Width = 360, Height = 780, Content = host };
        window.Show();
        try
        {
            var field = new TextBox { Height = 44 };
            _ = host.ShowAsync(LongForm(field));
            await SettleAsync();
            field.Focus();
            await SettleAsync();

            host.ApplyKeyboardForTest(InputPaneState.Open, Keyboard);
            await SettleAsync();

            var (top, bottom) = InWindow(field, window);
            bottom.Should().BeLessThanOrEqualTo(KeyboardTop);
            top.Should().BeGreaterThan(0);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Of_a_long_text_it_is_the_line_being_written_that_stays()
    {
        var field = new TextBox { AcceptsReturn = true, Text = string.Join("\n", Enumerable.Range(1, 60).Select(n => $"riga {n}")) };
        var scroll = new ScrollViewer { Content = new StackPanel { Children = { field, new Border { Height = 200 } } } };
        var page = new UserControl { Content = scroll };
        var tracker = KeyboardInsetTracker.TrackContentPadding(page);
        var window = new Window { Width = 360, Height = 780, Content = page };
        window.Show();
        try
        {
            field.CaretIndex = field.Text!.IndexOf("riga 40", StringComparison.Ordinal);
            await SettleAsync();
            field.Focus();
            var presenter = field.GetVisualDescendants().OfType<TextPresenter>().Single();
            double LineBottom() => presenter.TranslatePoint(presenter.TextLayout.HitTestTextPosition(field.CaretIndex).BottomLeft, window)!.Value.Y;
            scroll.Offset = new Vector(0, scroll.Offset.Y + LineBottom() - 740);   // la riga si vede, in fondo
            await SettleAsync();
            LineBottom().Should().BeInRange(KeyboardTop, 780);

            tracker.Apply(InputPaneState.Open, Keyboard);
            await SettleAsync();

            LineBottom().Should().BeInRange(1, KeyboardTop);
        }
        finally { window.Close(); tracker.Dispose(); }
    }

    [AvaloniaFact]
    public async Task A_field_that_scrolls_by_itself_does_not_keep_the_page_still()
    {
        // La nota di una sessione: il campo è basso e il testo gli scorre dentro.
        var field = new TextBox { AcceptsReturn = true, Height = 90, Text = string.Join("\n", Enumerable.Range(1, 60).Select(n => $"riga {n}")) };
        var page = new UserControl { Content = LongForm(field) };
        var tracker = KeyboardInsetTracker.TrackContentPadding(page);
        var window = new Window { Width = 360, Height = 780, Content = page };
        window.Show();
        try
        {
            field.Focus();
            field.CaretIndex = field.Text!.IndexOf("riga 40", StringComparison.Ordinal);
            await SettleAsync();

            tracker.Apply(InputPaneState.Open, Keyboard);
            await SettleAsync();

            var presenter = field.GetVisualDescendants().OfType<TextPresenter>().Single();
            var line = presenter.TextLayout.HitTestTextPosition(field.CaretIndex);
            presenter.TranslatePoint(line.BottomLeft, window)!.Value.Y.Should().BeInRange(1, KeyboardTop);
        }
        finally { window.Close(); tracker.Dispose(); }
    }

    [AvaloniaFact]
    public async Task On_the_lock_and_on_the_passphrase_reminder_too()
    {
        var field = new TextBox { Height = 44 };
        var page = new UserControl { Content = LongForm(field) };   // fatte così: lo scorrimento sta dentro la pagina che si accorcia
        var tracker = KeyboardInsetTracker.TrackContentPadding(page);
        var window = new Window { Width = 360, Height = 780, Content = page };
        window.Show();
        try
        {
            await SettleAsync();
            field.Focus();
            await SettleAsync();

            tracker.Apply(InputPaneState.Open, Keyboard);
            await SettleAsync();

            InWindow(field, window).Bottom.Should().BeLessThanOrEqualTo(KeyboardTop);
        }
        finally { window.Close(); tracker.Dispose(); }
    }
}

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.ViewModels;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Recordum.UI.Views.Startup;
using Xunit;

namespace Recordum.UI.Tests.Phone;

public class PhoneStartupHostTests
{
    private sealed class FakeSingleView
    {
        public Control? MainView { get; set; }
    }

    [AvaloniaFact]
    public void The_constructor_puts_a_root_in_the_main_view()
    {
        var fake = new FakeSingleView();
        _ = new PhoneStartupHost(root => fake.MainView = root);
        fake.MainView.Should().NotBeNull();
    }

    [AvaloniaFact]
    public void Waiting_then_fatal_shows_the_message_and_the_log_path()
    {
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowWaiting("x");
            host.ShowFatal("boom", "/tmp/log.txt");
            Dispatcher.UIThread.RunJobs();

            var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            texts.Should().Contain("boom");
            texts.Should().Contain("/tmp/log.txt");
            window.GetVisualDescendants().OfType<SelectableTextBlock>().Should().ContainSingle(t => t.Text == "/tmp/log.txt");
            window.GetVisualDescendants().OfType<WaitingView>().Should().BeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ShowMain_puts_the_home_view_in_the_main_view()
    {
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var db = new PrivateDbHost("phonehost", s => s.AddRecordumPhoneShell());
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            PrivateDbHost.Pump();

            var home = window.GetVisualDescendants().OfType<HomeView>().Should().ContainSingle().Subject;
            home.DataContext.Should().BeOfType<HomeViewModel>();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RebuildShell_after_home_gives_a_new_shell_on_Today_with_the_same_HomeViewModel()
    {
        // Review Focus 1 / sonda 1: un'activity nuova vuole una cornice nuova (la vecchia riattaccata non disegna),
        // costruita dagli stessi servizi e dallo stesso ViewModel, senza una seconda inizializzazione.
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var db = new PrivateDbHost("phonehost", s => s.AddRecordumPhoneShell());
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            PrivateDbHost.Pump();
            var first = host.Shell.Should().NotBeNull().And.Subject.As<PhoneShell>();
            first.Tabs.SelectedIndex = 3;
            var home = first.DataContext;

            host.RebuildShell();
            PrivateDbHost.Pump();

            var second = host.Shell!;
            second.Should().NotBeSameAs(first);
            second.Tabs.SelectedPage.Should().BeSameAs(second.Today);
            second.DataContext.Should().BeOfType<HomeViewModel>().And.BeSameAs(home);
            first.DataContext.Should().BeNull("la cornice vecchia non tiene viva la Home");
            window.GetVisualDescendants().OfType<PhoneShell>().Should().ContainSingle().Which.Should().BeSameAs(second);
            db.Provider.GetRequiredService<PhoneNavigator>().Shell.Should().BeSameAs(second);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RebuildShell_before_home_does_nothing()
    {
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowWaiting("x");
            host.RebuildShell();
            Dispatcher.UIThread.RunJobs();

            host.Shell.Should().BeNull();
            window.GetVisualDescendants().OfType<WaitingView>().Should().ContainSingle();
        }
        finally
        {
            window.Close();
        }
    }
}

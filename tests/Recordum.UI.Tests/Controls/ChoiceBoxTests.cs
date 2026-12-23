using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.RegularExpressions;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.UI.Controls;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Controls;

/// <summary>La casella a discesa dell'app dice al lettore di schermo le parole che si vedono, non il ToString() della voce
/// («Daily», «Recordum.…ChartMeasure»).</summary>
public sealed class ChoiceBoxTests
{
    private static readonly FuncValueConverter<object?, string> Words =
        new(o => o switch { ScheduleType.Daily => "Ogni giorno", ScheduleType.SpecificDays => "Alcuni giorni", _ => "Altro" });

    private static (Window Window, ChoiceBox Box) Open(Action<ChoiceBox> how)
    {
        var box = new ChoiceBox { ItemsSource = Enum.GetValues<ScheduleType>(), SelectedItem = ScheduleType.Daily };
        how(box);
        var w = new Window { Width = 400, Height = 300, Content = box };
        w.Show();
        PrivateDbHost.Pump();
        return (w, box);
    }

    private static string? Read(ChoiceBox box) => ((IValueProvider)ControlAutomationPeer.CreatePeerForElement(box)).Value;
    private static IEnumerable<string?> Selection(ChoiceBox box) =>
        ((ISelectionProvider)ControlAutomationPeer.CreatePeerForElement(box)).GetSelection().Select(p => p.GetName());

    [AvaloniaFact]
    public void It_reads_the_words_on_screen()
    {
        var (w, box) = Open(b => b.DisplayMemberBinding = new Binding { Converter = Words });

        Read(box).Should().Be("Ogni giorno");
        Selection(box).Should().Equal("Ogni giorno");

        box.SelectedItem = ScheduleType.SpecificDays;
        PrivateDbHost.Pump();
        Read(box).Should().Be("Alcuni giorni");
        Selection(box).Should().Equal("Alcuni giorni");

        box.SelectedItem = null;
        PrivateDbHost.Pump();
        Read(box).Should().BeNullOrEmpty();
        Selection(box).Should().BeEmpty();
        w.Close();
    }

    [AvaloniaFact]
    public void A_choice_with_a_dot_beside_its_name_reads_the_name()
    {
        var (w, box) = Open(b => b.ItemTemplate = new FuncDataTemplate<ScheduleType>((v, _) => new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Children = { new Ellipse { Width = 8, Height = 8 }, new TextBlock { Text = $"Corsa {(int)v}" }, new TextBlock { Text = "nascosto", IsVisible = false } },
        }));

        Read(box).Should().Be("Corsa 0");
        w.Close();
    }

    /// <summary>Aperta, le voci sono righe vere e ognuna dice le sue parole.</summary>
    [AvaloniaFact]
    public void Open_it_reads_its_rows()
    {
        var (w, box) = Open(b => b.DisplayMemberBinding = new Binding { Converter = Words });
        box.IsDropDownOpen = true;
        PrivateDbHost.Pump();

        Selection(box).Should().Equal("Ogni giorno");
        w.Close();
    }

    /// <summary>Con la tastiera si scrive l'iniziale di ciò che si legge.</summary>
    [AvaloniaFact]
    public void Typing_a_letter_picks_the_word_that_starts_with_it()
    {
        var (w, box) = Open(b => b.DisplayMemberBinding = new Binding { Converter = Words });
        box.Focus();

        w.KeyTextInput("a");
        PrivateDbHost.Pump();

        box.SelectedItem.Should().Be(ScheduleType.SpecificDays);
        w.Close();
    }

    /// <summary>Nessuna vista usa più quella di Avalonia, e chi ha solo un testo lo dichiara con <c>DisplayMemberBinding</c>, che fa
    /// funzionare anche la ricerca per iniziale.</summary>
    [Theory]
    [InlineData(@"<ComboBox[\s>]")]              // la casella è ChoiceBox
    [InlineData(@"(?<![\w.])SelectedValue\s*=")]  // e il suo valore si lega con Value
    public void Every_view_uses_the_box_of_the_app(string forbidden)
    {
        var root = RepoRoot();
        var offenders = Directory.EnumerateFiles(System.IO.Path.Combine(root, "src"), "*.axaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{System.IO.Path.DirectorySeparatorChar}obj{System.IO.Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{System.IO.Path.DirectorySeparatorChar}bin{System.IO.Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), forbidden))
            .Select(System.IO.Path.GetFileName);
        offenders.Should().BeEmpty();
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "Recordum.slnx"))) dir = dir.Parent;
        return dir!.FullName;
    }

    // ---- la casella scrive solo ciò che si sceglie ---------------------------------------------------------

    private sealed record Unit(string Id, string Name);

    /// <summary>Una riga con una scelta, che tiene il conto di ogni valore che qualcuno le scrive.</summary>
    private sealed class Row(string? chosen, params string[] ids) : INotifyPropertyChanged
    {
        private IReadOnlyList<Unit> _units = [.. ids.Select(i => new Unit(i, i.ToUpperInvariant()))];
        private string? _chosen = chosen;
        public event PropertyChangedEventHandler? PropertyChanged;
        public List<string?> Writes { get; } = [];
        public IReadOnlyList<Unit> Units { get => _units; set { _units = value; Raise(nameof(Units)); } }
        /// <summary>Una voce che non vale: chi la riceve resta com'era («Nuova unità…» apre una scheda).</summary>
        public string? Refused { get; init; }
        public string? Chosen
        {
            get => _chosen;
            set { Writes.Add(value); if (value != Refused) _chosen = value; Raise(nameof(Chosen)); }
        }
        public void Load(string? value) { _chosen = value; Raise(nameof(Chosen)); }
        private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private static (Window Window, ChoiceBox Box) OpenRow(Row row)
    {
        var box = new ChoiceBox { SelectedValueBinding = new Binding(nameof(Unit.Id)), DisplayMemberBinding = new Binding(nameof(Unit.Name)) };
        box.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(Row.Units)));
        box.Bind(ChoiceBox.ValueProperty, new Binding(nameof(Row.Chosen)));
        var w = new Window { Width = 400, Height = 300, Content = box, DataContext = row };
        w.Show();
        PrivateDbHost.Pump();
        return (w, box);
    }

    [AvaloniaFact]
    public void Showing_a_value_does_not_write_it()
    {
        var row = new Row("l", "ml", "l");
        var (w, box) = OpenRow(row);

        Read(box).Should().Be("L");
        row.Writes.Should().BeEmpty();
        w.Close();
    }

    [AvaloniaFact]
    public void A_value_that_is_not_among_the_choices_stays_where_it_is()
    {
        var row = new Row("kg", "min", "h");
        var (w, box) = OpenRow(row);

        Read(box).Should().BeNullOrEmpty();
        row.Writes.Should().BeEmpty();
        row.Chosen.Should().Be("kg");
        w.Close();
    }

    /// <summary>Una casella che passa a un'altra riga, anche con lo stesso valore, non porta con sé la scelta di prima.</summary>
    [AvaloniaTheory]
    [InlineData("ml")] [InlineData("l")] [InlineData(null)] [InlineData("kg")]
    public void Passing_to_another_row_writes_in_neither(string? other)
    {
        var (first, second) = (new Row("l", "ml", "l"), new Row(other, "l", "ml"));
        var (w, box) = OpenRow(first);
        foreach (var row in new[] { second, first, second })
        {
            w.DataContext = row;
            PrivateDbHost.Pump();
            (Read(box) ?? "").Should().Be(row.Chosen is null or "kg" ? "" : row.Chosen.ToUpperInvariant());
        }
        first.Writes.Concat(second.Writes).Should().BeEmpty();
        w.Close();
    }

    [AvaloniaFact]
    public void A_new_list_or_a_refilled_one_keeps_the_choice()
    {
        var row = new Row("l", "ml", "l");
        var (w, box) = OpenRow(row);

        row.Units = [new Unit("l", "Litri"), new Unit("ml", "Millilitri")];
        PrivateDbHost.Pump();
        Read(box).Should().Be("Litri");

        var filling = new ObservableCollection<Unit>();
        row.Units = filling;
        PrivateDbHost.Pump();
        Read(box).Should().BeNullOrEmpty();
        foreach (var u in new[] { new Unit("cl", "Centilitri"), new Unit("l", "Litri"), new Unit("ml", "Millilitri") }) filling.Add(u);
        PrivateDbHost.Pump();
        Read(box).Should().Be("Litri");
        filling.Clear();
        filling.Add(new Unit("l", "Litri di nuovo"));
        PrivateDbHost.Pump();
        Read(box).Should().Be("Litri di nuovo");
        box.SelectedIndex.Should().Be(0);

        row.Writes.Should().BeEmpty();
        w.Close();
    }

    /// <summary>La casella mostra ciò che è rimasto scelto, non la voce rifiutata: vale con una scelta di prima e senza.</summary>
    [AvaloniaTheory]
    [InlineData("l", "L")]
    [InlineData(null, "")]
    public void A_choice_that_is_refused_goes_back(string? before, string shown)
    {
        var row = new Row(before, "ml", "l", "new") { Refused = "new" };
        var (w, box) = OpenRow(row);

        for (var i = 0; i < 2; i++)
        {
            box.SelectedIndex = 2;
            PrivateDbHost.Pump();
            (Read(box) ?? "").Should().Be(shown);
        }

        row.Writes.Should().Equal("new", "new");
        row.Chosen.Should().Be(before);
        box.SelectedIndex = 0;
        PrivateDbHost.Pump();
        row.Chosen.Should().Be("ml");
        w.Close();
    }

    [AvaloniaFact]
    public void Picking_writes_once_and_the_row_can_still_change_it()
    {
        var row = new Row("l", "ml", "l");
        var (w, box) = OpenRow(row);

        box.SelectedIndex = 0;
        PrivateDbHost.Pump();
        row.Writes.Should().Equal("ml");

        row.Load("l");
        PrivateDbHost.Pump();
        Read(box).Should().Be("L");
        row.Load(null);
        PrivateDbHost.Pump();
        Read(box).Should().BeNullOrEmpty();
        row.Writes.Should().Equal("ml");
        w.Close();
    }
}

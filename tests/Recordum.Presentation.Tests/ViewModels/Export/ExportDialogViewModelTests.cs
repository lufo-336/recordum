using System.Globalization;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Plugins.Contracts.Export;
using Recordum.Plugins.Contracts.ExtensionPoints;
using Recordum.Plugins.ExtensionPoints;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Export;

namespace Recordum.Presentation.Tests.ViewModels.Export;

/// <summary>La finestra «Esporta…»: scrive su disco vero, in una cartella sua.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class ExportDialogViewModelTests : IDisposable
{
    private static readonly Guid Run = Guid.NewGuid();

    private readonly CultureInfo? _prev = Strings.Culture;
    private readonly CultureInfo _format = CultureInfo.CurrentCulture;
    private readonly string _dir = Directory.CreateTempSubdirectory("recordum-export-").FullName;
    private readonly FakeSaveFileDialog _picker = new();
    private readonly FakeExportJobService _jobs = new();
    private readonly FakeExportQueryService _query = new();
    private readonly FakeFolderOpener _folders = new();
    private readonly FakeResetTimeResolver _days = new();
    // Le 23:30 UTC del 21: a Roma è già il 22.
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 21, 23, 30, 0, TimeSpan.Zero), TestTimeZones.RomeLike);
    private readonly Dictionary<ExportFormat, FakeExportFormatter> _formats = Enum.GetValues<ExportFormat>().ToDictionary(f => f, f => new FakeExportFormatter(f));

    public ExportDialogViewModelTests() => Strings.Culture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("it-IT");

    public void Dispose()
    {
        Strings.Culture = _prev;
        CultureInfo.CurrentCulture = _format;
        Directory.Delete(_dir, recursive: true);
    }

    private ExportDialogViewModel Build(bool engine = true, IExportJobService? jobs = null)
    {
        var registry = new ExtensionPointRegistry();
        if (engine)
            foreach (var f in _formats.Values) registry.Register(new ExtensionRegistration(f.PluginId, f.PointId, f));
        var vm = new ExportDialogViewModel(_query, jobs ?? _jobs, registry, _picker, new FakeReferenceData(), _folders, _clock, _days);
        vm.LoadForNode(Run, "Corsa", isGroup: false);
        return vm;
    }

    private string At(string name) => Path.Combine(_dir, name);

    private async Task<ExportDialogViewModel> ExportAsync(ExportFormat format, string name, Action<ExportDialogViewModel>? choose = null)
    {
        var vm = Build();
        vm.Format = format;
        choose?.Invoke(vm);
        _picker.Result = At(name);
        await vm.ExportCommand.ExecuteAsync(null);
        return vm;
    }

    // ---- che cosa si esporta ----

    [Fact]
    public async Task One_habit_a_group_and_everything_ask_for_their_own_data()
    {
        var vm = await ExportAsync(ExportFormat.Pdf, "a.pdf");
        vm.Title.Should().Be("Esporta «Corsa»");
        (_query.LastRequest!.Subject, _query.LastRequest.HabitNodeId).Should().Be((ExportSubject.SingleHabit, (Guid?)Run));

        vm.LoadForNode(Run, "Salute", isGroup: true);
        await vm.ExportCommand.ExecuteAsync(null);
        vm.Title.Should().Be("Esporta «Salute»");
        _query.LastRequest!.Subject.Should().Be(ExportSubject.Group);

        vm.LoadForLibrary();
        await vm.ExportCommand.ExecuteAsync(null);
        vm.Title.Should().Be("Esporta tutto");
        (_query.LastRequest!.Subject, _query.LastRequest.HabitNodeId).Should().Be((ExportSubject.Library, (Guid?)null));
    }

    [Fact]
    public async Task The_proposed_name_is_the_habit_and_the_day_of_who_reads_the_clock()
    {
        var vm = Build();
        vm.LoadForNode(Run, "Palestra / corsa", isGroup: false);
        vm.Format = ExportFormat.Csv;
        await vm.ExportCommand.ExecuteAsync(null);
        vm.LoadForLibrary();
        await vm.ExportCommand.ExecuteAsync(null);
        _picker.Asked.Should().Equal(("Palestra corsa 2026-12-22.csv", ExportFormat.Csv), ("Recordum 2026-12-22.csv", ExportFormat.Csv));
    }

    [Theory]
    [InlineData(ExportPeriod.All, null)]
    [InlineData(ExportPeriod.Year, "2025-12-23")]
    [InlineData(ExportPeriod.Days90, "2026-09-24")]
    [InlineData(ExportPeriod.Days30, "2026-11-23")]
    public async Task The_period_ends_today_and_everything_starts_from_the_first_thing_recorded(ExportPeriod period, string? from)
    {
        _days.Boundary = new DayBoundary(TestTimeZones.RomeLike, TimeOnly.MinValue);
        await ExportAsync(ExportFormat.Pdf, "a.pdf", vm => vm.Period = period);
        _query.LastRequest!.To.Should().Be(new DateOnly(2026, 12, 22));
        _query.LastRequest.From.Should().Be(from is null ? null : DateOnly.Parse(from, CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Today_is_the_one_of_the_habit_when_its_day_starts_later()
    {
        // Mezzanotte e mezza: per chi va a letto tardi è ancora il 21.
        _days.Boundary = new DayBoundary(TestTimeZones.RomeLike, TimeOnly.MinValue);
        _days.PerHabit[Run] = new DayBoundary(TestTimeZones.RomeLike, new TimeOnly(4, 0));
        await ExportAsync(ExportFormat.Pdf, "a.pdf");
        _query.LastRequest!.To.Should().Be(new DateOnly(2026, 12, 21));
    }

    // ---- che cosa ci va dentro ----

    [Theory]
    [InlineData(ExportFormat.Pdf, true, true, true)]
    [InlineData(ExportFormat.Html, true, true, true)]
    [InlineData(ExportFormat.Markdown, true, false, true)]
    [InlineData(ExportFormat.Csv, false, false, false)]
    [InlineData(ExportFormat.Json, false, false, false)]
    public async Task A_format_offers_only_what_it_can_hold(ExportFormat format, bool figures, bool map, bool photos)
    {
        var vm = await ExportAsync(format, "a" + format);
        (vm.OffersFigures, vm.OffersMap, vm.OffersRecords, vm.OffersPhotos).Should().Be((figures, map, figures, photos));
        // Quello che non si offre non dipende da un interruttore che non si vede: i valori ci sono sempre, mappa e foto mai.
        var layout = _query.LastRequest!.Layout;
        (layout.Summary, layout.Completions, layout.Notes).Should().Be((true, true, true));
        (layout.Heatmap, layout.Photos).Should().Be((map, photos));
    }

    [Fact]
    public async Task What_is_switched_off_stays_out()
    {
        await ExportAsync(ExportFormat.Pdf, "a.pdf", vm => (vm.IncludeFigures, vm.IncludeMap, vm.IncludeRecords, vm.IncludePhotos) = (false, false, false, false));
        var layout = _query.LastRequest!.Layout;
        (layout.Summary, layout.Heatmap, layout.Completions, layout.Notes, layout.Photos).Should().Be((false, false, false, true, false));
    }

    [Fact]
    public async Task A_switch_moved_for_one_format_does_not_empty_another()
    {
        // Spento per il PDF e poi scelto il CSV: lì l'interruttore non si vede, e i valori non possono mancare.
        await ExportAsync(ExportFormat.Csv, "a.csv", vm => (vm.IncludeFigures, vm.IncludeRecords) = (false, false));
        (_query.LastRequest!.Layout.Summary, _query.LastRequest.Layout.Completions).Should().Be((true, true));
    }

    [Fact]
    public async Task Without_notes_there_are_no_photos_either()
    {
        var vm = await ExportAsync(ExportFormat.Html, "a.html", vm => vm.IncludeNotes = false);
        vm.OffersPhotos.Should().BeFalse("le foto stanno nelle note");
        (_query.LastRequest!.Layout.Notes, _query.LastRequest.Layout.Photos).Should().Be((false, false));
    }

    [Fact]
    public void An_empty_document_is_not_offered()
    {
        var vm = Build();
        (vm.IncludeFigures, vm.IncludeMap, vm.IncludeRecords, vm.IncludeNotes) = (false, false, false, false);
        vm.ExportCommand.CanExecute(null).Should().BeFalse();
        vm.IncludeMap = true;
        vm.ExportCommand.CanExecute(null).Should().BeTrue();
        vm.IncludeMap = false;
        vm.Format = ExportFormat.Csv;
        vm.ExportCommand.CanExecute(null).Should().BeTrue("nel foglio di calcolo i valori ci sono sempre");
    }

    [Fact]
    public async Task Documents_get_the_words_of_the_app_and_programs_get_the_data()
    {
        await ExportAsync(ExportFormat.Pdf, "a.pdf");
        _formats[ExportFormat.Pdf].Written!.Reading!.Period.Should().NotBeEmpty();
        await ExportAsync(ExportFormat.Json, "a.json");
        _formats[ExportFormat.Json].Written!.Reading.Should().BeNull();
    }

    // ---- com'è andata ----

    [Fact]
    public async Task Once_saved_it_says_where_and_how_heavy_and_opens_the_folder()
    {
        var vm = await ExportAsync(ExportFormat.Pdf, "Corsa.pdf");
        (await File.ReadAllBytesAsync(At("Corsa.pdf"))).Should().Equal(1, 2, 3);
        vm.SavedMessage.Should().Be($"Salvato in {At("Corsa.pdf")} (3\u00A0B)");
        (vm.IsBusy, vm.ErrorMessage).Should().Be((false, null));
        _jobs.Recorded.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Format = ExportFormat.Pdf, FilePath = At("Corsa.pdf") });

        vm.CanOpenFolder.Should().BeTrue();
        await vm.OpenFolderCommand.ExecuteAsync(null);
        _folders.Opened.Should().Equal(_dir);
    }

    [Fact]
    public async Task With_photos_the_folder_to_open_is_the_new_one()
    {
        _formats[ExportFormat.Markdown].Output = new ExportOutput([7], [new ExportFile("images/a.jpg", [1])]);
        var vm = await ExportAsync(ExportFormat.Markdown, "Diario.md");
        vm.SavedMessage.Should().StartWith($"Salvato in {Path.Combine(At("Diario"), "Diario.md")}");
        await vm.OpenFolderCommand.ExecuteAsync(null);
        _folders.Opened.Should().Equal(At("Diario"));
    }

    [Fact]
    public async Task A_name_typed_without_extension_gets_the_one_of_the_format()
    {
        await ExportAsync(ExportFormat.Html, "pagina");
        File.Exists(At("pagina.html")).Should().BeTrue();
    }

    [Fact]
    public async Task Changing_your_mind_in_the_file_window_does_nothing()
    {
        var vm = Build();
        await vm.ExportCommand.ExecuteAsync(null);
        (_query.LastRequest, vm.SavedMessage, vm.ErrorMessage).Should().Be((null, null, null));
        _jobs.Recorded.Should().BeEmpty();
    }

    [Fact]
    public async Task A_file_open_elsewhere_is_explained_and_left_alone()
    {
        Directory.CreateDirectory(At("Corsa.csv"));   // non si lascia sostituire, come un foglio aperto in Excel
        var vm = await ExportAsync(ExportFormat.Csv, "Corsa.csv");
        vm.ErrorMessage.Should().Be(Strings.Export_Error_Taken);
        (vm.SavedMessage, vm.CanOpenFolder, vm.IsBusy).Should().Be((null, false, false));
        _jobs.Recorded.Should().BeEmpty();
    }

    [Fact]
    public async Task A_folder_that_is_gone_is_explained()
        => (await ExportAsync(ExportFormat.Csv, Path.Combine("via", "Corsa.csv"))).ErrorMessage.Should().Be(Strings.Export_Error_Folder);

    [Fact]
    public async Task Anything_else_that_breaks_is_said_and_the_window_stays_usable()
    {
        _formats[ExportFormat.Pdf].Writing = () => throw new InvalidOperationException("carattere rotto");
        var vm = await ExportAsync(ExportFormat.Pdf, "a.pdf");
        vm.ErrorMessage.Should().Be("L'esportazione non è riuscita: carattere rotto");
        Directory.GetFileSystemEntries(_dir).Should().BeEmpty();

        _formats[ExportFormat.Pdf].Writing = null;
        await vm.ExportCommand.ExecuteAsync(null);
        (vm.ErrorMessage, File.Exists(At("a.pdf"))).Should().Be((null, true));
    }

    [Fact]
    public async Task A_history_that_cannot_be_written_does_not_undo_the_document()
    {
        var vm = Build(jobs: new BrokenHistory());
        _picker.Result = At("a.pdf");
        await vm.ExportCommand.ExecuteAsync(null);
        (vm.ErrorMessage, vm.SavedMessage is null).Should().Be((null, false));
    }

    [Fact]
    public async Task Stopped_half_way_it_leaves_no_file_and_no_message()
    {
        using var reached = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        _formats[ExportFormat.Pdf].Writing = () => { reached.Set(); go.Wait(TimeSpan.FromSeconds(20)); };
        var vm = Build();
        vm.StopCommand.CanExecute(null).Should().BeFalse("non c'è niente da fermare");
        _picker.Result = At("a.pdf");

        var running = vm.ExportCommand.ExecuteAsync(null);
        reached.Wait(TimeSpan.FromSeconds(20)).Should().BeTrue("il documento si prepara fuori dal thread dell'interfaccia");
        (vm.IsBusy, vm.ExportCommand.CanExecute(null), vm.StopCommand.CanExecute(null)).Should().Be((true, false, true));

        vm.StopCommand.Execute(null);
        await running.WaitAsync(TimeSpan.FromSeconds(20));   // torna subito, anche se il lavoro sotto non ha ancora finito
        (vm.IsBusy, vm.SavedMessage, vm.ErrorMessage).Should().Be((false, null, null));

        go.Set();
        await vm.StopAsync();                                // chiudendo la finestra si aspetta che finisca davvero
        Directory.GetFileSystemEntries(_dir).Should().BeEmpty();
        _jobs.Recorded.Should().BeEmpty();
    }

    [Fact]
    public void Without_the_engine_the_window_says_so_instead_of_doing_nothing()
    {
        var vm = Build(engine: false);
        vm.ErrorMessage.Should().Be(Strings.Export_Error_Engine);
        vm.ExportCommand.CanExecute(null).Should().BeFalse();
    }

    private sealed class BrokenHistory : IExportJobService
    {
        public ValueTask<Guid> RecordAsync(ExportJob job, CancellationToken ct = default) => throw new InvalidOperationException("database occupato");
        public ValueTask<IReadOnlyList<ExportJob>> ListAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }
}

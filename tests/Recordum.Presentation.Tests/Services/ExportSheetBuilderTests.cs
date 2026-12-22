using System.Globalization;
using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Data.SeedData;
using Recordum.Plugins.Contracts.Export;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.Tests.Services;

/// <summary>La tabella per il foglio di calcolo: si apre in Excel o LibreOffice del paese dell'utente e ci si fanno i conti.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class ExportSheetBuilderTests : IDisposable
{
    private readonly CultureInfo? _prev = Strings.Culture;
    private readonly CultureInfo _format = CultureInfo.CurrentCulture, _language = CultureInfo.CurrentUICulture;
    private static readonly DateOnly From = new(2026, 11, 23), To = new(2026, 12, 22);

    public ExportSheetBuilderTests() => Speak("it-IT");

    public void Dispose()
    {
        Strings.Culture = _prev;
        CultureInfo.CurrentCulture = _format;
        CultureInfo.CurrentUICulture = _language;
    }

    private static void Speak(string name)
        => Strings.Culture = CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);

    private static DateTimeOffset At(int day, int hour = 9, int minute = 0) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(1));

    private static ExportHabitModel Habit(string name, HabitType type) => new(
        Guid.NewGuid(), name, type, null, new ExportSummary(0, 0, 1, null, null), [], [], null) { From = From, Groups = ["Salute", "Mattina"] };

    private static ExportCompletionRow Row(DateTimeOffset at, params ExportValueRow[] values)
        => new(DateOnly.FromDateTime(at.DateTime), at, false) { Values = values };

    private static ExportMeasure Measure(string name, MetricType type, string? unit = null) => new(Guid.NewGuid(), name, type, unit)
    {
        UnitId = unit is null ? null : UnitOfMeasureSeed.All.Single(u => u.Code == unit).Id,
    };

    private static ExportSheet Sheet(params ExportHabitModel[] habits) => ExportReadingBuilder.For(ExportFormat.Csv,
        new ExportModel(ExportSubject.Library, "", From, To, At(22), habits), new ExportLayout(), UnitOfMeasureSeed.All, ScaleTemplateSeed.All)!.Sheet!;

    private static string[] Lines(ExportSheet s) => s.Rows.Select(r => string.Join("|", r.Select(c => c.Value))).ToArray();

    [Fact]
    public void Only_the_format_that_needs_the_table_gets_it()
    {
        var model = new ExportModel(ExportSubject.Library, "", From, To, At(22), [Habit("Corsa", HabitType.Action)]);
        ExportReadingBuilder.For(ExportFormat.Pdf, model, new ExportLayout(), [], [])!.Sheet.Should().BeNull();
        ExportReadingBuilder.For(ExportFormat.Pdf, model, new ExportLayout(), [], [])!.Habits.Should().ContainSingle();
        ExportReadingBuilder.For(ExportFormat.Csv, model, new ExportLayout(), [], [])!.Habits.Should().BeEmpty();
        ExportReadingBuilder.For(ExportFormat.Json, model, new ExportLayout(), [], []).Should().BeNull("i programmi leggono i dati, non le parole");
    }

    [Fact]
    public void The_separator_is_the_one_the_country_opens()
    {
        // Excel italiano divide sul punto e virgola: con la virgola tutto il file finisce nella prima colonna.
        Sheet().Separator.Should().Be(';');
        Sheet().Headers.Should().Equal("Abitudine", "Gruppo", "Tipo", "Giorno", "Ora", "Misura", "Valore", "Unità", "Scaglione", "Serie", "Testo", "Tag", "Aggiunta dopo");
        Speak("en-US");
        Sheet().Separator.Should().Be(',');
        Sheet().Headers[0].Should().Be("Habit");
    }

    [Fact]
    public void Each_value_has_its_own_row_and_the_note_appears_once()
    {
        var reps = Measure("Ripetizioni", MetricType.Integer);
        var kg = Measure("Carico", MetricType.Decimal, "kg");
        var bench = Habit("Panca", HabitType.Counter) with
        {
            Measures = [reps, kg],
            Completions = [Row(At(20, 18), new(reps.Id, reps.Name, 0, 12, null) { SeriesName = "Riscaldamento" }, new(kg.Id, kg.Name, 0, 1062.5m, "kg") { SeriesName = "Riscaldamento" },
                new(reps.Id, reps.Name, 1, 8, null)) with { Note = "spalla **ok**" }],
        };
        Lines(Sheet(bench)).Should().Equal(
            "Panca|Salute › Mattina|Contatore|2026-12-20|18:00|Ripetizioni|12|||Riscaldamento|spalla ok||",
            "Panca|Salute › Mattina|Contatore|2026-12-20|18:00|Carico|1062,5|kg||Riscaldamento|||",
            "Panca|Salute › Mattina|Contatore|2026-12-20|18:00|Ripetizioni|8|||Serie 2|||");
    }

    [Fact]
    public void An_action_is_a_day_and_a_tap_can_be_added_up()
    {
        Lines(Sheet(Habit("Corsa", HabitType.Action) with { Completions = [Row(At(20, 8, 5))] }))
            .Should().Equal("Corsa|Salute › Mattina|Azione|2026-12-20|08:05||||||||");
        Lines(Sheet(Habit("Acqua", HabitType.Counter) with { Completions = [Row(At(20, 8, 5))] }))
            .Should().Equal("Acqua|Salute › Mattina|Contatore|2026-12-20|08:05|Volte|1||||||");
    }

    [Fact]
    public void A_record_added_later_has_no_time_and_says_so()
        => Lines(Sheet(Habit("Corsa", HabitType.Action) with { Completions = [Row(At(20, 12)) with { Retroactive = true }] }))
            .Should().Equal("Corsa|Salute › Mattina|Azione|2026-12-20||||||||" + "|sì");

    [Fact]
    public void A_mark_on_a_scale_has_its_number_and_its_name()
    {
        var level = Measure("Livello", MetricType.Decimal) with { ScaleId = ScaleTemplateSeed.All.Single(s => s.Code == "mood-5").Id };
        var mood = Habit("Umore", HabitType.State) with
        {
            Measures = [level], Completions = [Row(At(20), new ExportValueRow(level.Id, level.Name, 0, 4, null)), Row(At(21), new ExportValueRow(level.Id, level.Name, 0, 3.5m, null))],
        };
        var scales = ScaleTemplateSeed.All.Select(s => new Recordum.Core.Models.ScaleTemplate
        {
            Id = s.Id, Code = s.Code, Name = s.Name, MinValue = s.MinValue, MaxValue = s.MaxValue, Precision = s.Precision, IsOfficial = true,
            Anchors = Enumerable.Range(s.MinValue, s.MaxValue - s.MinValue + 1).Select(v => new Recordum.Core.Models.ScaleAnchor { Value = v, Label = "x" }).ToList(),
        }).ToList();
        var sheet = ExportReadingBuilder.For(ExportFormat.Csv, new ExportModel(ExportSubject.Library, "", From, To, At(22), [mood]), new ExportLayout(), [], scales)!.Sheet!;
        Lines(sheet).Select(l => string.Join("|", l.Split('|')[5..9])).Should().Equal("Livello|4||Buono", "Livello|3,5||");
    }

    [Fact]
    public void A_session_gives_its_minutes()
    {
        var study = Habit("Studio", HabitType.Counter) with
        {
            Completions = [Row(At(20, 15, 30)) with { StartedAt = At(20, 14, 45), EndedAt = At(20, 15, 30), DurationSeconds = 2730, Note = "cap. 3" }],
        };
        Lines(Sheet(study)).Should().Equal("Studio|Salute › Mattina|Contatore|2026-12-20|14:45|Durata|45,5|min|||cap. 3||");
    }

    [Fact]
    public void An_abstinence_gives_a_row_per_period()
    {
        var smoke = Habit("Niente fumo", HabitType.Resistance) with
        {
            Periods = [new ExportPeriodRow(At(1), At(8, 21), new TimeSpan(7, 12, 0, 0), false), new ExportPeriodRow(At(9), null, new TimeSpan(13, 0, 0, 0), true)],
        };
        Lines(Sheet(smoke)).Should().Equal(
            "Niente fumo|Salute › Mattina|Astinenza|2026-12-01|09:00|Tempo libero da ricadute|7,5|giorni|||Ricaduta: 2026-12-08 21:00||",
            "Niente fumo|Salute › Mattina|Astinenza|2026-12-09|09:00|Tempo libero da ricadute|13|giorni|||in corso||");
    }

    [Fact]
    public void A_diary_entry_is_plain_text_with_its_tags()
    {
        var diary = Habit("Diario", HabitType.Journal) with
        {
            Completions = [Row(At(20, 22, 15)) with { Note = "# Lago\n- **freddo**" }],
            Notes = [new ExportNoteRow(new DateOnly(2026, 12, 20), At(20, 22, 15), true, "# Lago\n- **freddo**") { Tags = ["amici", "mare"] },
                new ExportNoteRow(new DateOnly(2026, 12, 21), null, false, "quaderno")],
        };
        Lines(Sheet(diary)).Should().Equal(
            "Diario|Salute › Mattina|Diario|2026-12-20|22:15|||||" + "|Lago\n• freddo|amici, mare|",
            "Diario|Salute › Mattina|Diario|2026-12-21||Nota||||" + "|quaderno||");
    }

    [Fact]
    public void A_diary_without_its_text_still_says_when_it_was_written()
        => Lines(Sheet(Habit("Diario", HabitType.Journal) with { Completions = [Row(At(20, 22, 15))] }))
            .Should().Equal("Diario|Salute › Mattina|Diario|2026-12-20|22:15||||||||");

    [Fact]
    public void Words_are_marked_so_that_none_becomes_a_formula()
    {
        var row = Sheet(Habit("=SOMMA(A1)", HabitType.Action) with { Completions = [Row(At(20))] }).Rows[0];
        row[0].IsText.Should().BeTrue();
        row[3].IsText.Should().BeFalse("il giorno resta una data");
    }
}

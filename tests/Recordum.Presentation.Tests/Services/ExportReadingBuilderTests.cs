using System.Globalization;
using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.SeedData;
using Recordum.Plugins.Contracts.Export;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.Tests.Services;

/// <summary>Le parole di un export: quelle dell'app, nella lingua e coi numeri dell'utente.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class ExportReadingBuilderTests : IDisposable
{
    private readonly CultureInfo? _prev = Strings.Culture;
    private readonly CultureInfo _format = CultureInfo.CurrentCulture, _language = CultureInfo.CurrentUICulture;

    private static readonly DateOnly From = new(2026, 11, 23), To = new(2026, 12, 22);
    private static readonly TimeSpan Rome = TimeSpan.FromHours(1);

    public ExportReadingBuilderTests() => Speak("it-IT");

    public void Dispose()
    {
        Strings.Culture = _prev;
        CultureInfo.CurrentCulture = _format;
        CultureInfo.CurrentUICulture = _language;
    }

    private static void Speak(string name)
        => Strings.Culture = CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);

    // ---- un modello da raccontare ----

    private static DateTimeOffset At(int month, int day, int hour = 9, int minute = 0) => new(2026, month, day, hour, minute, 0, Rome);

    private static ExportHabitModel Habit(string name, HabitType type, ExportSummary? summary = null) => new(
        Guid.NewGuid(), name, type, "#3B82F6", summary ?? new ExportSummary(0, 0, 0, null, null), [], [], null) { From = From };

    private static ExportReading Read(ExportHabitModel habit, ExportLayout? layout = null) => Read([habit], ExportSubject.SingleHabit, layout);

    private static ExportReading Read(IReadOnlyList<ExportHabitModel> habits, ExportSubject subject, ExportLayout? layout = null)
        => ExportReadingBuilder.Build(new ExportModel(subject, habits.Count == 1 ? habits[0].Name : "Salute", From, To, At(12, 22, 18, 30), habits),
            layout ?? new ExportLayout(), [.. UnitOfMeasureSeed.All, s_euro], ScaleTemplateSeed.All.Select(WithAnchors).ToList());

    private static readonly UnitOfMeasure s_euro = new() { Id = Guid.NewGuid(), Code = "euro", Name = "Euro", Symbol = "€" };

    /// <summary>Gli scaglioni ufficiali come li dà il database.</summary>
    private static ScaleTemplate WithAnchors(ScaleTemplate s) => new()
    {
        Id = s.Id, Code = s.Code, Name = s.Name, MinValue = s.MinValue, MaxValue = s.MaxValue, Precision = s.Precision, IsOfficial = true,
        Anchors = Enumerable.Range(s.MinValue, s.MaxValue - s.MinValue + 1).Select(v => new ScaleAnchor { Value = v, Label = "x" }).ToList(),
    };

    private static UnitOfMeasure Unit(string code) => UnitOfMeasureSeed.All.Single(u => u.Code == code);

    private static ExportMeasure Measure(string name, MetricType type, string? unit = null, params decimal[] values) => new(Guid.NewGuid(), name, type, unit)
    {
        UnitId = unit is null || unit == "seconds" ? null : Unit(unit).Id,
        Count = values.Length,
        Total = values.Length == 0 ? null : values.Sum(),
        Average = values.Length == 0 ? null : values.Average(),
        Minimum = values.Length == 0 ? null : values.Min(),
        Maximum = values.Length == 0 ? null : values.Max(),
    };

    private static ExportCompletionRow Row(DateTimeOffset at, params ExportValueRow[] values)
        => new(DateOnly.FromDateTime(at.DateTime), at, false) { Values = values };

    private static ExportValueRow Value(ExportMeasure m, decimal value, int series = 0) => new(m.Id, m.Name, series, value, m.Unit);

    private static string Facts(ExportReadingHabit h) => string.Join(" | ", h.Facts.Select(f => $"{f.Label}: {f.Value}"));

    private static string Table(ExportTable? t) => t is null ? "" : string.Join(" ; ", t.Rows.Select(r => string.Join(" , ", r)));

    // ---- testata ----

    [Fact]
    public void The_head_says_what_and_which_days()
    {
        var r = Read(Habit("Corsa", HabitType.Action));
        r.Language.Should().Be("it");
        r.Title.Should().Be("Corsa");
        r.Period.Should().Be("23 novembre 2026 – 22 dicembre 2026");
        r.Generated.Should().Be("Esportato con Recordum · 22 dicembre 2026, 18:30");
        r.Page.Should().Be("Pagina {0} di {1}");
    }

    [Fact]
    public void Dates_are_written_the_way_the_country_writes_them()
    {
        Speak("en-US");
        var r = Read(Habit("Run", HabitType.Action, new ExportSummary(0, 0, 1, null, null)) with
        {
            Completions = [Row(At(12, 20, 20, 5))], Notes = [new ExportNoteRow(new DateOnly(2026, 12, 20), null, false, "rain")],
        });
        r.Period.Should().Be("November 23, 2026 – December 22, 2026");
        r.Habits[0].Records!.Rows[0][0].Should().Be("Sun, Dec 20, 2026");
        r.Habits[0].Entries[0].When.Should().Be("Sunday, December 20, 2026");
    }

    [Fact]
    public void Everything_is_called_so_in_the_language_of_the_app()
    {
        Read([], ExportSubject.Library).Title.Should().Be("Tutte le abitudini");
        Speak("en-US");
        Read([], ExportSubject.Library).Title.Should().Be("All habits");
        Read([], ExportSubject.Library).Language.Should().Be("en");
    }

    [Fact]
    public void Under_the_name_the_type_and_where_it_lives()
    {
        var pain = Habit("Dolore", HabitType.State) with { Groups = ["Salute", "Sintomi"], Archived = true };
        Read([pain, Habit("Altro", HabitType.Action)], ExportSubject.Library).Habits[0].Kind.Should().Be("Stato · Salute › Sintomi · archiviata");
        // Nel documento di un gruppo il suo nome è già il titolo.
        Read([pain, pain with { Groups = ["Salute"] }], ExportSubject.Group).Habits.Select(h => h.Kind)
            .Should().Equal("Stato · Sintomi · archiviata", "Stato · archiviata");
    }

    /// <summary>Se tutte le abitudini del gruppo stanno nello stesso sottogruppo, il suo nome non è scritto da nessun'altra parte.</summary>
    [Fact]
    public void In_the_document_of_a_group_only_the_names_up_to_its_title_are_left_out()
    {
        var pain = Habit("Dolore", HabitType.State) with { Groups = ["Salute", "Sintomi"] };
        Read([pain, pain], ExportSubject.Group).Habits.Select(h => h.Kind).Should().Equal("Stato · Sintomi", "Stato · Sintomi");
        // Il gruppo esportato sta a sua volta dentro un altro: anche quello è sopra il titolo.
        var nested = pain with { Groups = ["Casa", "Salute", "Sintomi"] };
        Read([nested, nested], ExportSubject.Group).Habits.Select(h => h.Kind).Should().Equal("Stato · Sintomi", "Stato · Sintomi");
    }

    // ---- i casi ----

    [Fact]
    public void An_action_says_how_many_of_the_expected_days()
    {
        var run = Habit("Corsa", HabitType.Action, new ExportSummary(12, 30, 27, null, null) { DaysDone = 27, DaysExpected = 29, ExpectedDaysDone = 27 }) with
        {
            Completions = [Row(At(12, 20, 8, 5)), Row(At(12, 21, 22, 40)) with { Note = "sotto la pioggia" }, Row(At(12, 22, 12)) with { Retroactive = true }],
        };

        var h = Read(run).Habits[0];

        Facts(h).Should().Be("Giorni fatti: 27 su 29 (93%) | Di fila ora: 12 giorni | Record di fila: 30 giorni");
        h.Records!.Title.Should().Be("Registrazioni");
        h.Records.Headers.Should().Equal("Giorno", "Ora", "Nota");
        // L'ora di una registrazione aggiunta dopo è un segnaposto: meglio vuota che falsa.
        h.Records.Rows.Select(r => string.Join(",", r)).Should().Equal("dom 20 dic 2026,08:05,", "lun 21 dic 2026,22:40,sotto la pioggia", "mar 22 dic 2026,,");
    }

    [Fact]
    public void Days_beyond_the_expected_ones_are_counted_apart()
        // Due volte a settimana e se ne sono fatte tre: «17 su 17» accanto a venti registrazioni sembrava un errore.
        => Facts(Read(Habit("Palestra", HabitType.Action, new ExportSummary(0, 0, 20, null, null) { DaysDone = 20, DaysExpected = 17, ExpectedDaysDone = 17 })).Habits[0])
            .Should().Be("Giorni fatti: 17 su 17 (100%), 3 in più");

    [Fact]
    public void One_day_is_one_day()
        => Facts(Read(Habit("Corsa", HabitType.Action, new ExportSummary(1, 1, 1, null, null) { DaysDone = 1, DaysExpected = 1, ExpectedDaysDone = 1 })).Habits[0])
            .Should().Contain("Di fila ora: 1 giorno |");

    [Fact]
    public void A_weekly_streak_counts_weeks()
        => Facts(Read(Habit("Palestra", HabitType.Action, new ExportSummary(4, 9, 12, null, null) { StreakInWeeks = true, DaysDone = 12, DaysExpected = 12, ExpectedDaysDone = 12 })).Habits[0])
            .Should().EndWith("Di fila ora: 4 settimane | Record di fila: 9 settimane");

    [Fact]
    public void Without_a_schedule_there_is_no_streak_to_report()
        => Facts(Read(Habit("Passeggiata", HabitType.Action, new ExportSummary(3, 3, 5, null, null) { DaysDone = 4 })).Habits[0])
            .Should().Be("Registrazioni: 5 | Giorni fatti: 4");

    [Fact]
    public void A_tapped_counter_reads_by_day()
    {
        // Otto bicchieri al giorno per un anno sono tremila righe: per chi legge conta il giorno.
        var water = Habit("Acqua", HabitType.Counter, new ExportSummary(0, 0, 3, null, null) { DaysDone = 2, DaysExpected = 29, ExpectedDaysDone = 2 }) with
        {
            Completions = [Row(At(12, 20, 8, 5)), Row(At(12, 20, 13, 0)), Row(At(12, 21, 9, 30))],
        };

        var h = Read(water).Habits[0];

        h.Records!.Headers.Should().Equal("Giorno", "Volte", "Alle");
        Table(h.Records).Should().Be("dom 20 dic 2026 , 2 , 08:05, 13:00 ; lun 21 dic 2026 , 1 , 09:30");
        Facts(h).Should().StartWith("In tutto: 3 | Media al giorno: 0,1");
    }

    [Fact]
    public void Quantities_that_add_up_have_a_total_and_a_daily_average()
    {
        var pages = Measure("Pagine", MetricType.Integer, "pages", 1200, 34.5m);
        var read = Habit("Lettura", HabitType.Counter, new ExportSummary(0, 0, 2, null, null) { DaysDone = 2 }) with
        {
            Measures = [pages], Completions = [Row(At(12, 20), Value(pages, 1200)), Row(At(12, 21), Value(pages, 34.5m))],
        };

        var h = Read(read).Habits[0];

        Facts(h).Should().Be("In tutto: 1.234,5 pagine | Media al giorno: 41,2 pagine | Giorni fatti: 2");
        h.Records!.Headers.Should().Equal("Giorno", "Ora", "Pagine");
        Table(h.Records).Should().Contain("1.200 pagine").And.Contain("34,5 pagine");
    }

    [Fact]
    public void A_weight_is_read_not_added_up()
    {
        // «In tutto 160 kg» di pesate non vuol dire niente.
        var kg = Measure("Peso", MetricType.Decimal, "kg", 79.5m, 80.5m);
        var weight = Habit("Peso", HabitType.Counter, new ExportSummary(0, 0, 2, null, null) { DaysDone = 2 }) with
        {
            Measures = [kg], Completions = [Row(At(12, 20), Value(kg, 79.5m)), Row(At(12, 21), Value(kg, 80.5m))],
        };
        Facts(Read(weight).Habits[0]).Should().Be("Media: 80 kg | Minimo e massimo: da 79,5 kg a 80,5 kg | Giorni fatti: 2");
    }

    [Fact]
    public void A_unit_of_the_user_tells_both_the_total_and_the_range()
    {
        // Di «€» conta la somma, di «battiti» la media: l'app non lo sa, e non sceglie per lui.
        var euros = Measure("Spesa", MetricType.Decimal, null, 5, 40) with { UnitId = s_euro.Id, Unit = "euro" };
        var spent = Habit("Spese", HabitType.Counter, new ExportSummary(0, 0, 2, null, null) { DaysDone = 2 }) with
        {
            Measures = [euros], Completions = [Row(At(12, 20), Value(euros, 5)), Row(At(12, 21), Value(euros, 40))],
        };
        Facts(Read(spent).Habits[0]).Should().Be("In tutto: 45 € | Media al giorno: 1,5 € | Media: 22,5 € | Minimo e massimo: da 5 € a 40 € | Giorni fatti: 2");
    }

    [Fact]
    public void Sets_read_one_per_line_with_a_column_per_field()
    {
        var reps = Measure("Ripetizioni", MetricType.Integer, null, 12, 8);
        var kg = Measure("Carico", MetricType.Decimal, "kg", 40, 62.5m);
        var bench = Habit("Panca", HabitType.Counter, new ExportSummary(0, 0, 1, null, null) { DaysDone = 1 }) with
        {
            Measures = [reps, kg],
            Completions = [Row(At(12, 20, 18), Value(reps, 12) with { SeriesName = "Riscaldamento" }, Value(kg, 40) with { SeriesName = "Riscaldamento" },
                Value(reps, 8, 1), Value(kg, 62.5m, 1)) with { Note = "spalla ok" }],
        };

        var h = Read(bench).Habits[0];

        h.Records!.Headers.Should().Equal("Giorno", "Ora", "Serie", "Ripetizioni", "Carico", "Nota");
        Table(h.Records).Should().Be("dom 20 dic 2026 , 18:00 , Riscaldamento , 12 , 40 kg , spalla ok ;  ,  , Serie 2 , 8 , 62,5 kg , ");
        Facts(h).Should().Be("Registrazioni: 1 | Ripetizioni: 20 in tutto, media 10 | Carico: media 51,3 kg, da 40 kg a 62,5 kg | Giorni fatti: 1");
    }

    /// <summary>Ogni serie è una registrazione: quella col nome lo dice, quella senza non diventa «Serie 1».</summary>
    [Fact]
    public void A_set_recorded_on_its_own_says_only_the_name_it_was_given()
    {
        var kg = Measure("Carico", MetricType.Integer, "kg", 40, 60);
        var bench = Habit("Panca", HabitType.Counter, new ExportSummary(0, 0, 2, null, null) { DaysDone = 1 }) with
        {
            Measures = [kg], Completions = [Row(At(12, 20, 18), Value(kg, 40) with { SeriesName = "Riscaldamento" }), Row(At(12, 20, 19), Value(kg, 60))],
        };

        Table(Read(bench).Habits[0].Records).Should().Be("dom 20 dic 2026 , 18:00 , Riscaldamento , 40 kg ; dom 20 dic 2026 , 19:00 ,  , 60 kg");
    }

    [Fact]
    public void A_duration_reads_in_words_never_as_a_time_of_day()
    {
        var slept = Measure("Ore dormite", MetricType.Seconds, "hours", 6, 7.5m);
        var sleep = Habit("Sonno", HabitType.Counter, new ExportSummary(0, 0, 2, null, null) { DaysDone = 2 }) with
        {
            Measures = [slept], Completions = [Row(At(12, 20), Value(slept, 7.5m) with { Seconds = 27000 })],
        };
        var h = Read(sleep).Habits[0];
        Table(h.Records).Should().Contain("7 h 30 min");
        Facts(h).Should().StartWith("In tutto: 13 h 30 min | Media al giorno: 27 min |");
    }

    [Fact]
    public void A_timed_session_says_from_when_to_when_and_how_long()
    {
        var study = Habit("Studio", HabitType.Counter, new ExportSummary(0, 0, 2, null, null) { DaysDone = 1, TotalSeconds = 8100 }) with
        {
            Completions = [Row(At(12, 20, 15, 30)) with { StartedAt = At(12, 20, 14, 45), EndedAt = At(12, 20, 15, 30), DurationSeconds = 2700 },
                Row(At(12, 20, 18)) with { DurationSeconds = 5400 }],
        };

        var h = Read(study).Habits[0];

        h.Records!.Headers.Should().Equal("Giorno", "Ora", "Durata");
        Table(h.Records).Should().Be("dom 20 dic 2026 , 14:45–15:30 , 45 min ; dom 20 dic 2026 , 18:00 , 1 h 30 min");
        Facts(h).Should().Be("Sedute: 2 | In tutto: 2 h 15 min | Media al giorno: 4 min 30 s | Giorni fatti: 1");
    }

    [Fact]
    public void A_state_reads_with_the_names_of_its_marks()
    {
        var scale = ScaleTemplateSeed.All.Single(s => s.Code == "nrs-pain");
        var level = Measure("Livello", MetricType.Decimal, null, 0, 3.5m) with { ScaleId = scale.Id };
        var pain = Habit("Dolore", HabitType.State, new ExportSummary(0, 0, 2, null, null) { DaysDone = 2, DaysExpected = 29, ExpectedDaysDone = 2 }) with
        {
            Measures = [level], Completions = [Row(At(12, 20), Value(level, 0)), Row(At(12, 21), Value(level, 3.5m))],
        };

        var h = Read(pain).Habits[0];

        h.Records!.Rows[0][2].Should().Be("Nessun dolore");
        Facts(h).Should().Be("Media: 1,8 | Minimo e massimo: da 0 a 3,5 | Scala: da 0 (Nessun dolore) a 10 (Dolore massimo) | Giorni segnati: 2 su 29 (7%)");
    }

    [Fact]
    public void An_abstinence_tells_its_periods()
    {
        var smoke = Habit("Niente fumo", HabitType.Resistance, new ExportSummary(0, 0, 2, null, null) { DaysDone = 28 }) with
        {
            Periods =
            [
                new ExportPeriodRow(At(11, 1), At(11, 30, 22, 15), new TimeSpan(29, 13, 15, 0), false),
                new ExportPeriodRow(At(12, 2, 8), null, new TimeSpan(20, 10, 30, 0), true),
            ],
        };

        var h = Read(smoke).Habits[0];

        Facts(h).Should().Be("Libero da: 20g 10h | Periodo più lungo: 29g 13h | Giorni liberi: 28 | Ricadute: 1");
        h.Records!.Title.Should().Be("Periodi");
        h.Records.Headers.Should().Equal("Dal", "Ricaduta", "Durata");
        Table(h.Records).Should().Be("dom 1 nov 2026, 09:00 , lun 30 nov 2026, 22:15 , 29g 13h ; mer 2 dic 2026, 08:00 , In corso , 20g 10h");
    }

    [Fact]
    public void An_abstinence_after_a_relapse_does_not_claim_to_be_running()
    {
        var smoke = Habit("Niente fumo", HabitType.Resistance, new ExportSummary(0, 0, 1, null, null) { DaysDone = 7 }) with
        {
            Periods = [new ExportPeriodRow(At(12, 1), At(12, 8), TimeSpan.FromDays(7), false)],
        };
        Facts(Read(smoke).Habits[0]).Should().Be("Periodo più lungo: 7g 0h | Giorni liberi: 7 | Ricadute: 1");
    }

    [Fact]
    public void A_diary_reads_as_entries_without_a_table_of_records()
    {
        var photo = new ExportAttachmentRef(Guid.NewGuid(), "lago.jpg", "image/jpeg", "images/x.jpg") { Content = [1] };
        var diary = Habit("Diario", HabitType.Journal, new ExportSummary(2, 5, 2, null, null) { DaysDone = 2, DaysExpected = 29, ExpectedDaysDone = 2 }) with
        {
            Completions = [Row(At(12, 20, 22, 15)) with { Note = "Al **lago**" }],
            Notes =
            [
                new ExportNoteRow(new DateOnly(2026, 12, 20), At(12, 20, 22, 15), true, "Al **lago**") { Tags = ["amici"], Attachments = [photo] },
                new ExportNoteRow(new DateOnly(2026, 12, 21), null, true, "aggiunta dopo"),
                new ExportNoteRow(new DateOnly(2026, 12, 21), null, false, "comprare un quaderno"),
            ],
        };

        var h = Read(diary).Habits[0];

        h.Records.Should().BeNull();
        h.EntriesTitle.Should().Be("Voci");
        h.Entries.Select(e => e.When).Should().Equal("domenica 20 dicembre 2026, 22:15", "lunedì 21 dicembre 2026", "lunedì 21 dicembre 2026 · nota");
        h.Entries[0].Tags.Should().Equal("amici");
        h.Entries[0].Attachments.Should().Equal(photo);
        Facts(h).Should().StartWith("Voci: 2 | Giorni fatti: 2 su 29 (7%)");
    }

    [Fact]
    public void Notes_on_any_other_habit_are_called_notes()
    {
        var run = Habit("Corsa", HabitType.Action) with { Notes = [new ExportNoteRow(new DateOnly(2026, 12, 20), null, false, "scarpe nuove")] };
        var h = Read(run).Habits[0];
        h.EntriesTitle.Should().Be("Note");
        h.Entries.Should().ContainSingle().Which.When.Should().Be("domenica 20 dicembre 2026");
    }

    [Fact]
    public void The_goal_is_said_with_its_name_and_unit()
    {
        var pages = Measure("Pagine", MetricType.Integer, "pages", 40);
        var read = Habit("Lettura", HabitType.Counter, new ExportSummary(0, 0, 1, 40, 100) { GoalName = "Settimana di lettura", GoalUnit = "pages", GoalMeasureId = pages.Id, DaysDone = 1 }) with
        {
            Measures = [pages],
        };
        Facts(Read(read).Habits[0]).Should().EndWith("Settimana di lettura: 40 di 100 pagine");
    }

    [Fact]
    public void A_habit_with_nothing_in_the_period_says_so()
    {
        var h = Read(Habit("Corsa", HabitType.Action, new ExportSummary(0, 0, 0, null, null) { DaysExpected = 29, ExpectedDaysDone = 0 })).Habits[0];
        h.Empty.Should().Be("Nessuna registrazione in questo periodo.");
        h.Records.Should().BeNull();
        h.Facts.Should().BeEmpty();
    }

    // ---- che cosa includere ----

    [Fact]
    public void What_was_left_out_does_not_appear()
    {
        var run = Habit("Corsa", HabitType.Action, new ExportSummary(1, 1, 1, null, null) { DaysDone = 1 }) with
        {
            Completions = [Row(At(12, 20))],
            Notes = [new ExportNoteRow(new DateOnly(2026, 12, 20), null, false, "nota")],
            Heatmap = new ExportHeatmap(new DateOnly(2026, 11, 23), 5, [new ExportHeatmapCell(3, 6, 4)]),
        };
        var h = Read(run, new ExportLayout(Summary: false, Heatmap: false, Completions: false, Notes: false)).Habits[0];
        h.Facts.Should().BeEmpty();
        h.Map.Should().BeNull();
        h.Records.Should().BeNull();
        h.Entries.Should().BeEmpty();
        h.Empty.Should().BeNull("c'è qualcosa, l'utente ha scelto di non metterlo");
    }

    [Fact]
    public void A_note_in_a_table_has_no_marks_in_it()
        => Read(Habit("Corsa", HabitType.Action, new ExportSummary(0, 0, 1, null, null)) with { Completions = [Row(At(12, 20)) with { Note = "- spalla **rigida**" }] })
            .Habits[0].Records!.Rows[0][2].Should().Be("• spalla rigida");

    [Fact]
    public void A_tag_already_in_the_text_is_not_repeated_above_it()
    {
        var diary = Habit("Diario", HabitType.Journal) with
        {
            Notes = [new ExportNoteRow(new DateOnly(2026, 12, 20), null, true, "con #Amici") { Tags = ["amici", "mare"] }],
        };
        Read(diary).Habits[0].Entries[0].Tags.Should().Equal("mare");
    }

    [Fact]
    public void Photos_left_out_on_purpose_are_not_called_missing()
    {
        Read(Habit("Diario", HabitType.Journal)).MissingPhoto.Should().Be("[foto non disponibile: {0}]");
        Read(Habit("Diario", HabitType.Journal), new ExportLayout(Photos: false)).MissingPhoto.Should().Be("[foto]");
    }

    // ---- mappa ----

    private static ExportMap? MapOf(HabitType type, DateOnly firstMonday, int weeks, DateOnly from) => Read(
        Habit("X", type, new ExportSummary(0, 0, 1, null, null) { DaysDone = 1 }) with
        {
            From = from, Completions = [Row(At(12, 20))], Heatmap = new ExportHeatmap(firstMonday, weeks, [new ExportHeatmapCell(weeks - 2, 6, 4)]),
        }).Habits[0].Map;

    [Fact]
    public void The_map_names_its_months_where_they_begin()
    {
        var map = MapOf(HabitType.Counter, new DateOnly(2026, 11, 23), 5, From)!;
        (map.Caption, map.Weeks, map.Less, map.More).Should().Be(("Mappa dei giorni", 5, "meno", "più"));
        map.Months.Should().Equal(new ExportMapMonth(0, "nov"), new ExportMapMonth(1, "dic"));
    }

    [Fact]
    public void The_map_has_no_squares_before_the_period_nor_after_today()
    {
        // Un quadratino vuoto dice «non fatto»: di domani non si può dire.
        var map = MapOf(HabitType.Action, new DateOnly(2026, 11, 23), 5, new DateOnly(2026, 11, 25))!;
        (map.FirstDay, map.LastDay).Should().Be((2, 29));
    }

    [Fact]
    public void Done_or_not_done_needs_no_legend()
    {
        MapOf(HabitType.Action, new DateOnly(2026, 11, 23), 5, From)!.Less.Should().BeEmpty();
        MapOf(HabitType.State, new DateOnly(2026, 11, 23), 5, From)!.Less.Should().Be("meno");
    }

    [Fact]
    public void Two_weeks_are_not_a_map() => MapOf(HabitType.Action, new DateOnly(2026, 12, 14), 2, new DateOnly(2026, 12, 14)).Should().BeNull();
}

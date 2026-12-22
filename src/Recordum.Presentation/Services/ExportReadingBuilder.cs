using System.Globalization;
using Recordum.Core.Enums;
using Recordum.Core.Formatting;
using Recordum.Core.Models;
using Recordum.Core.Text;
using Recordum.Data.SeedData;
using Recordum.Plugins.Contracts.Export;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Templates;

namespace Recordum.Presentation.Services;

/// <summary>Scrive un export nelle parole dell'utente: la lingua dell'app, date e numeri del suo paese, i nomi che ha dato
/// lui. Sono le stesse forme dell'app (<see cref="ScaleText"/>, <see cref="DurationFormat"/>, <see cref="UnitLabel"/>):
/// un documento non deve dire una cosa in un modo e la schermata in un altro.</summary>
public static class ExportReadingBuilder
{
    /// <summary>Che cosa vuol dire mettere insieme i valori di una misura. Dei chili di due pesate la somma non dice
    /// niente; di chilometri, pagine o numeri senza unità è la cifra che si cerca; di un'unità inventata dall'utente
    /// (€, battiti) non si sa, e si dicono sia la somma sia la media coi suoi estremi.</summary>
    private enum Together { Adds, Reads, Both }

    /// <summary>Sotto le tre settimane una mappa è una colonnina di quadratini: la tabella dice già tutto.</summary>
    private const int MapWeeks = 3;

    /// <summary>Quel che serve a <paramref name="format"/>: le pagine da leggere, la tabella per il foglio di calcolo, o
    /// niente per il JSON, che i programmi leggono dai dati.</summary>
    public static ExportReading? For(ExportFormat format, ExportModel model, ExportLayout layout, IReadOnlyList<UnitOfMeasure> units, IReadOnlyList<ScaleTemplate> scales)
        => format switch
        {
            ExportFormat.Json => null,
            ExportFormat.Csv => Build(model with { Habits = [] }, layout, units, scales) with { Sheet = ExportSheetBuilder.Build(model, new ExportWords(units, scales)) },
            _ => Build(model, layout, units, scales),
        };

    public static ExportReading Build(ExportModel model, ExportLayout layout, IReadOnlyList<UnitOfMeasure> units, IReadOnlyList<ScaleTemplate> scales)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(layout);
        var words = new ExportWords(units, scales);
        var shared = SharedGroups(model);
        return new ExportReading(
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
            model.Subject == ExportSubject.Library ? Strings.ExportDoc_AllHabits : model.Title,
            Period(model.From, model.To),
            Fmt(Strings.ExportDoc_Generated, $"{LongDay(model.GeneratedAt)}, {ExportWords.Time(model.GeneratedAt)}"),
            model.Habits.Select(h => Habit(h, model, layout, words, shared)).ToList())
        {
            MissingPhoto = layout.Photos ? Strings.ExportDoc_MissingPhoto : Strings.Diario_Photo_Label,
            Page = Strings.ExportDoc_Page,
            Contents = Strings.ExportDoc_Contents,
        };
    }

    private static ExportReadingHabit Habit(ExportHabitModel h, ExportModel model, ExportLayout layout, ExportWords words, int sharedGroups)
    {
        var kind = string.Join(" · ", new[]
        {
            ExportWords.Type(h.HabitType),
            string.Join(" › ", h.Groups.Skip(sharedGroups)),
            h.Archived ? Strings.ExportDoc_Archived : "",
        }.Where(s => s.Length > 0));
        var reading = new ExportReadingHabit(h.Name, kind, h.ColorHex ?? "#808080") { Description = h.Description };
        if (h.Summary.TotalCompletions == 0 && h.Notes.Count == 0) return reading with { Empty = Strings.ExportDoc_Empty };

        return reading with
        {
            Facts = layout.Summary ? Facts(h, model, words) : [],
            Map = layout.Heatmap && h.Heatmap is { Weeks: >= MapWeeks } map ? Map(map, h, model.To) : null,
            Records = h.HabitType switch
            {
                HabitType.Journal => null,   // un diario si legge nelle voci: la tabella le ripeterebbe
                _ when !layout.Completions => null,
                HabitType.Resistance => Periods(h),
                _ => Records(h, words),
            },
            EntriesTitle = h.HabitType == HabitType.Journal ? Strings.ExportDoc_Section_Entries : Strings.ExportDoc_Section_Notes,
            Entries = layout.Notes ? h.Notes.Select(n => Entry(n, h.HabitType)).ToList() : [],
        };
    }

    /// <summary>Nel documento di un gruppo i suoi nomi sono già il titolo: quanti gruppi hanno in comune tutte le abitudini.</summary>
    private static int SharedGroups(ExportModel model)
    {
        if (model.Subject != ExportSubject.Group || model.Habits.Count == 0) return 0;
        var first = model.Habits[0].Groups;
        var shared = 0;
        while (shared < first.Count && model.Habits.All(h => h.Groups.Count > shared && h.Groups[shared] == first[shared])
               && first.Take(shared + 1).Contains(model.Title) | !first.Take(shared).Contains(model.Title)) shared++;
        return shared;
    }

    // ---- cifre ----

    private static List<ExportFact> Facts(ExportHabitModel h, ExportModel model, ExportWords words)
    {
        var s = h.Summary;
        var facts = new List<ExportFact>();
        void Add(string label, string value) => facts.Add(new ExportFact(label, value));

        if (h.HabitType == HabitType.Resistance)
        {
            if (h.Periods.FirstOrDefault(p => p.IsOpen) is { } open) Add(Strings.Abstinence_CleanFor, DurationFormat.FormatElapsed(open.Duration));
            if (h.Periods.Count > 0) Add(Strings.ExportDoc_Fact_LongestPeriod, DurationFormat.FormatElapsed(h.Periods.Max(p => p.Duration)));
            Add(Strings.ExportDoc_Fact_FreeDays, Int(s.DaysDone));
            Add(Strings.ExportDoc_Fact_Relapses, Int(h.Periods.Count(p => !p.IsOpen)));
            return facts;
        }

        var days = Math.Max(1, model.To.DayNumber - h.From.DayNumber + 1);
        var isState = h.HabitType == HabitType.State;
        if (h.HabitType == HabitType.Journal)
        {
            Add(Strings.ExportDoc_Fact_Entries, Int(h.Notes.Count(n => n.IsEntry) is > 0 and var n ? n : s.TotalCompletions));
        }
        else if (s.TotalSeconds is { } seconds)
        {
            Add(Strings.ExportDoc_Fact_Sessions, Int(s.TotalCompletions));
            Add(Strings.ExportDoc_Fact_Total, ExportWords.Span(seconds));
            Add(Strings.ExportDoc_Fact_PerDay, ExportWords.Span(seconds / days));
            foreach (var m in h.Measures.Where(m => m.Count > 0)) Add(m.Name, Several(m, words));
        }
        else if (h.Measures is [var only] && only.Count > 0)
        {
            One(only, isState, days, words, Add);
        }
        else if (h.Measures.Count > 0)
        {
            Add(Strings.ExportDoc_Fact_Records, Int(s.TotalCompletions));
            foreach (var m in h.Measures.Where(m => m.Count > 0)) Add(m.Name, Several(m, words));
        }
        else if (h.HabitType == HabitType.Counter)
        {
            Add(Strings.ExportDoc_Fact_Total, Int(s.TotalCompletions));
            Add(Strings.ExportDoc_Fact_PerDay, ExportWords.Number((decimal)s.TotalCompletions / days, 1));
        }
        else if (s.DaysExpected is null)
        {
            Add(Strings.ExportDoc_Fact_Records, Int(s.TotalCompletions));
        }

        var daysLabel = isState ? Strings.ExportDoc_Fact_DaysMarked : Strings.ExportDoc_Fact_DaysDone;
        if (s is { DaysExpected: > 0 and var expected, ExpectedDaysDone: { } hit })
            Add(daysLabel, Fmt(s.DaysDone > hit ? Strings.ExportDoc_Fact_DaysOfMore : Strings.ExportDoc_Fact_DaysOf,
                Int(hit), Int(expected), Int((int)Math.Round(100.0 * hit / expected, MidpointRounding.AwayFromZero)), Int(s.DaysDone - hit)));
        else
            Add(daysLabel, Int(s.DaysDone));

        // Senza programma non c'è una fila da tenere; di uno Stato non si dice, come nella testa dell'abitudine.
        if (s.DaysExpected is not null && !isState && s.LongestStreak > 0)
        {
            Add(Strings.Detail_Streak_Current, Streak(s.CurrentStreak, s.StreakInWeeks));
            Add(Strings.Detail_Streak_Longest, Streak(s.LongestStreak, s.StreakInWeeks));
        }

        if (s is { GoalTarget: { } target, GoalActual: { } actual })
        {
            var field = h.Measures.FirstOrDefault(m => m.Id == s.GoalMeasureId);
            var unit = words.Unit(field?.UnitId) ?? (s.GoalUnit == "seconds" ? "s" : null);
            Add(s.GoalName ?? Strings.ExportDoc_Fact_Goal,
                UnitLabel.WithValue(Fmt(Strings.ExportDoc_Fact_GoalOf, ExportWords.Number(actual, 1), ExportWords.Number(target)), unit));
        }
        return facts;
    }

    /// <summary>L'unica misura dell'abitudine, una cifra per volta.</summary>
    private static void One(ExportMeasure m, bool isState, int days, ExportWords words, Action<string, string> add)
    {
        var scale = words.Scale(m.ScaleId);
        var together = isState ? Together.Reads : Of(m);
        if (together != Together.Reads)
        {
            add(Strings.ExportDoc_Fact_Total, words.Amount(m, m.Total!.Value));
            add(Strings.ExportDoc_Fact_PerDay, words.Amount(m, m.Total.Value / days));
            if (together == Together.Adds) return;
        }
        add(Strings.ExportDoc_Fact_Average, words.Amount(m, m.Average!.Value));
        if (m.Minimum != m.Maximum) add(Strings.ExportDoc_Fact_Range, Range(m, words));
        if (scale is null) return;
        var names = ScaleText.Named(scale);
        string End(int v) => names.FirstOrDefault(n => n.Value == v) is { } a && a.Name != v.ToString(CultureInfo.InvariantCulture) ? $"{Int(v)} ({a.Name})" : Int(v);
        add(Strings.ExportDoc_Fact_Scale, Fmt(Strings.ExportDoc_Fact_RangeValue, End(scale.MinValue), End(scale.MaxValue)));
    }

    /// <summary>Una di più misure, in una riga sola.</summary>
    private static string Several(ExportMeasure m, ExportWords words)
    {
        var average = words.Amount(m, m.Average!.Value);
        if (Of(m) != Together.Reads) return Fmt(Strings.ExportDoc_Fact_SeveralTotal, words.Amount(m, m.Total!.Value), average);
        return m.Minimum == m.Maximum ? Fmt(Strings.ExportDoc_Fact_AverageOnly, average) : Fmt(Strings.ExportDoc_Fact_Several, average, Range(m, words));
    }

    private static string Range(ExportMeasure m, ExportWords words)
        => Fmt(Strings.ExportDoc_Fact_RangeValue, words.Amount(m, m.Minimum!.Value), words.Amount(m, m.Maximum!.Value));

    private static Together Of(ExportMeasure m)
    {
        if (m.ScaleId is not null) return Together.Reads;
        if (m.UnitId is null || m.Type == MetricType.Seconds) return Together.Adds;
        if (!UnitOfMeasureSeed.All.Any(u => u.Id == m.UnitId)) return Together.Both;
        return m.Unit == "kg" ? Together.Reads : Together.Adds;
    }

    private static string Streak(int n, bool weeks) => weeks
        ? n == 1 ? Strings.Count_Weeks_One : Fmt(Strings.Count_Weeks_Many, Int(n))
        : n == 1 ? Strings.Count_Days_One : Fmt(Strings.Count_Days_Many, Int(n));

    // ---- tabelle ----

    private static ExportTable Periods(ExportHabitModel h) => new(Strings.ExportDoc_Section_Periods,
        [Strings.ExportDoc_Table_From, Strings.Abstinence_Lapse, Strings.ExportDoc_Table_Duration],
        h.Periods.Select(IReadOnlyList<string> (p) =>
            [Moment(p.StartedAt), p.EndedAt is { } end ? Moment(end) : Strings.Abstinence_InProgress, DurationFormat.FormatElapsed(p.Duration)]).ToList());

    private static ExportTable? Records(ExportHabitModel h, ExportWords words)
    {
        if (h.Completions.Count == 0) return null;
        var noted = h.Completions.Any(c => c.Note is not null);
        if (h.HabitType == HabitType.Counter && !noted && h.Completions.All(c => c.Values.Count == 0 && c.DurationSeconds is null)) return Tapped(h);

        var timed = h.Completions.Any(c => c.DurationSeconds is not null);
        var sets = h.Completions.Any(c => c.Values.Any(v => v.Series > 0 || v.SeriesName is not null));
        var headers = new List<string> { Strings.ExportDoc_Table_Day, Strings.ExportDoc_Table_Time };
        if (sets) headers.Add(Strings.ExportDoc_Table_Set);
        headers.AddRange(h.Measures.Select(m => m.Name));
        if (timed) headers.Add(Strings.ExportDoc_Table_Duration);
        if (noted) headers.Add(Strings.ExportDoc_Table_Note);

        var rows = new List<IReadOnlyList<string>>();
        foreach (var c in h.Completions)
        {
            var series = c.Values.GroupBy(v => v.Series).Select(g => g.ToList()).DefaultIfEmpty([]).ToList();
            for (var i = 0; i < series.Count; i++)
            {
                // Le serie di una registrazione stanno una sotto l'altra: giorno, ora, durata e nota si scrivono una volta.
                var first = i == 0;
                var row = new List<string> { first ? ShortDay(c.Day) : "", first ? When(c) : "" };
                if (sets) row.Add(series[i].FirstOrDefault() is { } v ? ExportWords.Series(v) : "");
                row.AddRange(h.Measures.Select(m => series[i].FirstOrDefault(v => v.MeasureId == m.Id) is { } value ? words.Value(m, value) : ""));
                if (timed) row.Add(first && c.DurationSeconds is { } s ? ExportWords.Span(s) : "");
                // In una cella i segni del Markdown restano asterischi: il testo va senza.
                if (noted) row.Add(first && c.Note is { } note ? DiaryText.Plain(note, _ => Strings.Diario_Photo_Label) : "");
                rows.Add(row);
            }
        }
        return new ExportTable(Strings.ExportDoc_Section_Records, headers, rows);
    }

    /// <summary>Il contatore a tocco per giorno: otto bicchieri al giorno per un anno sarebbero tremila righe.</summary>
    private static ExportTable Tapped(ExportHabitModel h) => new(Strings.ExportDoc_Section_Records,
        [Strings.ExportDoc_Table_Day, Strings.ExportDoc_Table_Times, Strings.ExportDoc_Table_At],
        h.Completions.GroupBy(c => c.Day).Select(IReadOnlyList<string> (g) =>
            [ShortDay(g.Key), Int(g.Count()), string.Join(", ", g.Where(c => !c.Retroactive).Select(c => ExportWords.Time(c.CompletedAt)))]).ToList());

    /// <summary>L'ora, o da quando a quando. Di una registrazione aggiunta dopo l'ora salvata è un segnaposto: niente.</summary>
    private static string When(ExportCompletionRow c) => c switch
    {
        { StartedAt: { } start, EndedAt: { } end } => $"{ExportWords.Time(start)}–{ExportWords.Time(end)}",
        { Retroactive: true } => "",
        _ => ExportWords.Time(c.CompletedAt),
    };

    // ---- voci, mappa ----

    private static ExportEntry Entry(ExportNoteRow n, HabitType type)
    {
        var when = LongDayWithName(n.Day) + (n.At is { } at ? ", " + ExportWords.Time(at) : "");
        if (type == HabitType.Journal && !n.IsEntry) when = Fmt(Strings.ExportDoc_QuickNote, when);
        // I tag scritti nel testo si leggono già lì; sopra stanno solo quelli messi a parte.
        return new ExportEntry(when, n.BodyMd) { Tags = n.Tags.Except(InlineTags.Parse(n.BodyMd), StringComparer.OrdinalIgnoreCase).ToList(), Attachments = n.Attachments };
    }

    private static ExportMap Map(ExportHeatmap map, ExportHabitModel h, DateOnly to)
    {
        // Il nome di un mese sta sulla prima colonna che ne contiene il primo giorno; quello di partenza sulla prima.
        var months = new List<ExportMapMonth>();
        for (var w = 0; w < map.Weeks; w++)
        {
            var monday = map.FirstMonday.AddDays(w * 7);
            var sunday = monday.AddDays(6);
            if (w == 0 || sunday.Day <= 7) months.Add(new ExportMapMonth(w, (w == 0 ? monday : sunday).ToString("MMM", CultureInfo.CurrentCulture)));
        }
        // Un mese che comincia a fine tabella o subito dopo il primo nome non ha posto per la sua scritta: resta il secondo.
        if (months.Count > 1 && months[1].Week - months[0].Week < 3 && map.Weeks > 8) months.RemoveAt(0);
        // «Fatto» non ha gradini: la legenda serve dove un giorno può essere più pieno di un altro.
        var steps = h.HabitType is HabitType.Counter or HabitType.State;
        return new ExportMap(Strings.ExportDoc_Map, map.Weeks, map.Cells, months, steps ? Strings.ExportDoc_Map_Less : "", steps ? Strings.ExportDoc_Map_More : "")
        {
            FirstDay = Math.Max(0, h.From.DayNumber - map.FirstMonday.DayNumber),
            LastDay = Math.Min(map.Weeks * 7 - 1, to.DayNumber - map.FirstMonday.DayNumber),
        };
    }

    // ---- forme ----

    private static string Period(DateOnly from, DateOnly to) => from == to ? LongDay(to) : $"{LongDay(from)} – {LongDay(to)}";
    // I giorni nell'ordine del paese («20 dicembre 2026», «December 20, 2026»), dalla sua data per esteso.
    private static string LongDayWithName(DateOnly d) => d.ToString("D", CultureInfo.CurrentCulture);
    private static string LongDay(IFormattable day) => day.ToString(Pattern().Replace("dddd", "", StringComparison.Ordinal).Trim(' ', ','), CultureInfo.CurrentCulture);
    // Un giorno, oppure la data scritta sull'orologio di un istante: lì si legge soltanto, non si decide a che giorno appartiene.
    private static string ShortDay(IFormattable day) => day.ToString(Pattern().Replace("dddd", "ddd", StringComparison.Ordinal).Replace("MMMM", "MMM", StringComparison.Ordinal), CultureInfo.CurrentCulture);
    private static string Pattern() => CultureInfo.CurrentCulture.DateTimeFormat.LongDatePattern;
    private static string Moment(DateTimeOffset at) => $"{ShortDay(at)}, {ExportWords.Time(at)}";
    private static string Int(int n) => n.ToString("N0", CultureInfo.CurrentCulture);

#pragma warning disable CA1863 // un documento per volta
    private static string Fmt(string format, params object[] args) => string.Format(CultureInfo.CurrentCulture, format, args);
#pragma warning restore CA1863
}

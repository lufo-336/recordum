using System.Globalization;
using Recordum.Core.Enums;
using Recordum.Core.Text;
using Recordum.Plugins.Contracts.Export;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Services;

/// <summary>Tutto l'export in una tabella sola per il foglio di calcolo: una riga per misura, giorno e ora di ognuna, così
/// si filtra e si fa una tabella pivot. Separatore e virgola sono quelli del paese dell'utente: un file coi punti e le
/// virgole inglesi, aperto in Excel italiano, sta tutto in una colonna e legge 7.5 come il 7 maggio.</summary>
internal static class ExportSheetBuilder
{
    public static ExportSheet Build(ExportModel model, ExportWords words)
    {
        var rows = new List<IReadOnlyList<ExportCell>>();
        foreach (var h in model.Habits)
        {
            void Add(IFormattable day, string time = "", string field = "", string value = "", string unit = "", string mark = "",
                string set = "", string text = "", string tags = "", bool later = false) => rows.Add(
            [
                Words(h.Name), Words(string.Join(" › ", h.Groups)), new(ExportWords.Type(h.HabitType)),
                new(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), new(time),
                Words(field), new(value), Words(unit), Words(mark), Words(set), Words(text), Words(tags),
                new(later ? Strings.ExportSheet_Yes : ""),
            ]);

            foreach (var p in h.Periods)
                Add(p.StartedAt, Time(p.StartedAt), Strings.ExportSheet_FreeTime,
                    Number(Math.Round((decimal)p.Duration.TotalDays, 2)), Strings.ExportSheet_Days,
                    text: p.EndedAt is { } end ? $"{Strings.Abstinence_Lapse}: {end.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}" : Strings.ExportSheet_InProgress);

            foreach (var c in h.Completions)
            {
                // Una voce di diario ha già la sua riga, col testo e i tag; senza le note resta almeno quando è stata scritta.
                if (h.HabitType == HabitType.Journal && h.Notes.Any(n => n.IsEntry)) continue;
                var time = c.Retroactive && c.StartedAt is null ? "" : Time(c.StartedAt ?? c.CompletedAt);
                var note = Plain(c.Note);
                if (c.DurationSeconds is { } seconds)
                {
                    Add(c.Day, time, Strings.ExportDoc_Table_Duration, Number(Math.Round(seconds / 60m, 2)), Strings.ExportSheet_Minutes, text: note, later: c.Retroactive);
                    note = "";
                }
                else if (c.Values.Count == 0 && h.HabitType == HabitType.Counter)
                    Add(c.Day, time, Strings.ExportDoc_Table_Times, "1", text: note, later: c.Retroactive);   // un tocco: così si somma
                else if (c.Values.Count == 0) Add(c.Day, time, text: note, later: c.Retroactive);

                var sets = c.Values.Any(v => v.Series > 0 || v.SeriesName is not null);
                foreach (var v in c.Values)
                {
                    var m = h.Measures.FirstOrDefault(x => x.Id == v.MeasureId);
                    var scale = words.Scale(m?.ScaleId);
                    Add(c.Day, time, v.Measure, v.Value is { } n ? Number(n) : "",
                        v.Value is null ? "" : words.Unit(m?.UnitId) ?? (v.Seconds is null ? "" : "s"),
                        scale is not null && v.Value is { } at && ScaleText.Named(scale).FirstOrDefault(a => a.Value == at) is { } mark ? mark.Name : "",
                        sets ? ExportWords.Series(v) : "",
                        string.Join(" — ", new[] { v.Text ?? "", note }.Where(s => s.Length > 0)), later: c.Retroactive);
                    note = "";   // la nota è della registrazione: una volta, non su ogni misura
                }
            }

            foreach (var n in h.Notes)
                Add(n.Day, n.At is { } at ? Time(at) : "", n.IsEntry ? "" : Strings.ExportDoc_Table_Note, text: Plain(n.BodyMd), tags: string.Join(", ", n.Tags));
        }

        return new ExportSheet(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator == "," ? ';' : ',',
        [
            Strings.ExportSheet_Habit, Strings.ExportSheet_Group, Strings.ExportSheet_Type, Strings.ExportSheet_Day, Strings.ExportSheet_Time,
            Strings.ExportSheet_Field, Strings.ExportSheet_Value, Strings.ExportSheet_Unit, Strings.ExportSheet_Mark, Strings.ExportSheet_Set,
            Strings.ExportSheet_Text, Strings.ExportSheet_Tags, Strings.ExportSheet_AddedLater,
        ], rows);
    }

    private static ExportCell Words(string s) => new(s, IsText: true);

    private static string Time(DateTimeOffset at) => at.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Senza separatore delle migliaia: dentro una cella è un numero, non una scritta.</summary>
    private static string Number(decimal n) => n.ToString("0.####", CultureInfo.CurrentCulture);

    /// <summary>Il testo senza i segni del Markdown: in una cella «- latte» è una formula rotta e «**» sono asterischi.</summary>
    private static string Plain(string? markdown)
        => string.IsNullOrWhiteSpace(markdown) ? "" : DiaryText.Plain(markdown, _ => Strings.Diario_Photo_Label);
}

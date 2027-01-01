using Recordum.Core.Bridge;
using Recordum.Core.Enums;
using Recordum.Core.Text;
using Recordum.Plugins.Contracts.Export;

namespace Recordum.Plugins.ExportEngine.Tests;

internal static class SampleModel
{
    public static readonly Guid PhotoId = Guid.Parse("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");

    /// <summary>Un PNG vero di un pixel: un'immagine si decodifica, byte qualsiasi no.</summary>
    public static readonly byte[] Pixel = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    private static readonly DateTimeOffset At = new(2026, 12, 20, 18, 0, 0, TimeSpan.FromHours(1));

    public static ExportAttachmentRef Photo(byte[]? content, string name = "lago.jpg", Guid? id = null)
        => new(id ?? PhotoId, name, "image/jpeg", $"images/{id ?? PhotoId:N}.jpg") { Content = content };

    // ---- i dati, per il JSON ----

    public static ExportModel Data() => new(ExportSubject.Library, "Recordum", new DateOnly(2026, 11, 23), new DateOnly(2026, 12, 22),
        new DateTimeOffset(2026, 12, 22, 18, 30, 0, TimeSpan.FromHours(1)),
        [
            new ExportHabitModel(Guid.Parse("11111111-1111-1111-1111-111111111111"), "Panca è", HabitType.Counter, "#3B82F6",
                new ExportSummary(3, 7, 1, 12.5m, 20m) { GoalUnit = "kg", GoalName = "Massimale" },
                [
                    new ExportCompletionRow(new DateOnly(2026, 12, 20), At, false)
                    {
                        Note = "spalla ok",
                        Values = [new(Guid.Parse("22222222-2222-2222-2222-222222222222"), "Carico", 0, 62.5m, "kg") { SeriesName = "Riscaldamento" }],
                    },
                ],
                [new ExportNoteRow(new DateOnly(2026, 12, 20), At, false, "nota") { Tags = ["mare"], Attachments = [Photo(Pixel)] }],
                new ExportHeatmap(new DateOnly(2026, 11, 23), 5, [new ExportHeatmapCell(3, 6, 4)])),
            new ExportHabitModel(Guid.Parse("33333333-3333-3333-3333-333333333333"), "Niente fumo", HabitType.Resistance, null,
                new ExportSummary(20, 29, 2, null, null), [], [], null)
            {
                Periods = [new(At.AddDays(-20), At.AddDays(-2), new TimeSpan(18, 0, 0, 0), false), new(At.AddDays(-1), null, new TimeSpan(4, 30, 0), true)],
            },
        ]);

    // ---- le parole, per gli altri ----

    public static ExportReadingHabit Bench { get; } = new("Panca", "Contatore · Palestra", "#3B82F6")
    {
        Description = "Tre volte a settimana",
        Facts = [new("In tutto", "20 ripetizioni"), new("Media", "10")],
        Map = new ExportMap("Mappa dei giorni", 5, [new(3, 6, 4), new(4, 0, 1)], [new(0, "nov"), new(2, "dic")], "meno", "più") { FirstDay = 2, LastDay = 29 },
        Records = new ExportTable("Registrazioni", ["Giorno", "Serie", "Carico", "Nota"],
            [["dom 20 dic 2026", "Riscaldamento", "40 kg", "spalla | ok\nbene"], ["", "Serie 2", "62,5 kg", ""]]),
    };

    public static ExportReadingHabit Diary(string body, params ExportAttachmentRef[] photos) => new("Diario", "Diario", "#D97706")
    {
        EntriesTitle = "Voci",
        Entries = [new ExportEntry("domenica 20 dicembre 2026, 22:15", body) { Attachments = photos, Tags = ["amici", "casa"] }],
    };

    public static ExportModel Read(params ExportReadingHabit[] habits) => Read(ExportSubject.Library, habits);

    public static ExportModel Read(ExportSubject subject, params ExportReadingHabit[] habits) => Data() with
    {
        Subject = subject,
        Reading = new ExportReading("it", subject == ExportSubject.SingleHabit ? habits[0].Name : "Tutte le abitudini",
            "23 novembre 2026 – 22 dicembre 2026", "Esportato con Recordum · 22 dicembre 2026, 18:30", habits)
        {
            Contents = "Abitudini",
            MissingPhoto = "[foto non disponibile: {0}]",
            Page = "Pagina {0} di {1}",
        },
    };

    public static ExportModel ReadBody(string body, params ExportAttachmentRef[] photos) => Read(ExportSubject.SingleHabit, Diary(body, photos));

    public static string PhotoRef(string name = "lago.jpg", Guid? id = null) => PhotoRefs.Format(id ?? PhotoId, name);
}

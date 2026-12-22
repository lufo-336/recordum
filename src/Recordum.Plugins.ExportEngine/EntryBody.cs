using Recordum.Core.Text;
using Recordum.Plugins.Contracts.Export;

namespace Recordum.Plugins.ExportEngine;

internal enum BodyKind { Paragraph, Heading, Bullets, Numbers, Quote, Photo }

/// <param name="Number">Il numero scritto dall'utente davanti a una voce numerata.</param>
internal sealed record BodyLine(IReadOnlyList<DiaryRun> Runs, int Number = 0);

/// <summary>Un pezzo di una voce da impaginare: righe dello stesso genere, o una foto.</summary>
internal sealed record BodyBlock(BodyKind Kind, List<BodyLine> Lines, int Level = 0)
{
    /// <summary>La foto coi suoi byte, o null se non c'è: allora si scrive <see cref="PhotoName"/>.</summary>
    public ExportAttachmentRef? Photo { get; init; }
    public string PhotoName { get; init; } = "";
}

/// <summary>Il testo di una voce a blocchi, per HTML e PDF. Legge la marcatura con <see cref="DiaryLineScanner"/>, lo
/// stesso dell'editor: ciò che nell'app è un titolo lo è anche nel documento, e nient'altro lo diventa.</summary>
internal static class EntryBody
{
    public static List<BodyBlock> Read(ExportEntry entry)
    {
        var blocks = new List<BodyBlock>();
        var placed = new HashSet<Guid>();
        var open = false;   // il blocco precedente può continuare: una riga vuota lo chiude
        foreach (var line in DiaryText.Lines(entry.BodyMd))
        {
            if (string.IsNullOrWhiteSpace(line)) { open = false; continue; }
            var scan = DiaryLineScanner.Scan(line);
            var kind = scan.Block switch
            {
                DiaryBlock.Heading => BodyKind.Heading,
                DiaryBlock.Bullet => BodyKind.Bullets,
                DiaryBlock.Numbered => BodyKind.Numbers,
                DiaryBlock.Quote => BodyKind.Quote,
                _ => BodyKind.Paragraph,
            };
            var text = new List<DiaryRun>();
            foreach (var run in DiaryText.Runs(line, scan))
            {
                if (run.Photo is not { } id) { text.Add(run); continue; }
                Close(text, kind, scan.Level);
                placed.Add(id);
                var photo = entry.Attachments.FirstOrDefault(a => a.Id == id);
                blocks.Add(new BodyBlock(BodyKind.Photo, []) { Photo = WithBytes(photo), PhotoName = photo?.Filename ?? run.Text });
                (text, kind) = ([], BodyKind.Paragraph);   // dopo la foto non si è più nella voce d'elenco o nel titolo
            }
            Close(text, kind, scan.Level);
        }

        // Le foto della voce che il testo non nomina vanno in fondo; senza byte e senza un posto non c'è niente da dire.
        foreach (var photo in entry.Attachments.Where(a => !placed.Contains(a.Id) && WithBytes(a) is not null))
            blocks.Add(new BodyBlock(BodyKind.Photo, []) { Photo = photo, PhotoName = photo.Filename });
        return blocks;

        void Close(List<DiaryRun> runs, BodyKind kind, int level)
        {
            if (runs.All(r => string.IsNullOrWhiteSpace(r.Text))) return;
            var line = new BodyLine(runs, kind == BodyKind.Numbers ? level : 0);
            if (open && kind != BodyKind.Heading && blocks[^1].Kind == kind) blocks[^1].Lines.Add(line);
            else blocks.Add(new BodyBlock(kind, [line], kind == BodyKind.Heading ? level : 0));
            open = true;
        }
    }

    private static ExportAttachmentRef? WithBytes(ExportAttachmentRef? a) => a?.Content is { Length: > 0 } ? a : null;
}

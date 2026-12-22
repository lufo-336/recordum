using Recordum.Plugins.Contracts.Export;

namespace Recordum.Presentation.Services;

/// <summary>Dov'è finito un documento esportato e quanto pesa, foto comprese.</summary>
public sealed record SavedExport(string Path, long Bytes);

/// <summary>Perché un documento non si è potuto scrivere, distinto per come l'utente può rimediare.</summary>
public enum ExportWriteProblem
{
    /// <summary>La cartella non c'è più o non si può scrivere.</summary>
    Folder,
    /// <summary>Il file da sostituire non si lascia sostituire: di solito è aperto in un altro programma.</summary>
    Taken,
    /// <summary>Il disco è pieno.</summary>
    Space,
    Other,
}

public sealed class ExportWriteException(ExportWriteProblem problem, Exception cause) : IOException(cause.Message, cause)
{
    public ExportWriteProblem Problem { get; } = problem;
}

/// <summary>Scrive un documento esportato. Tutto va prima in una bozza accanto alla destinazione e prende il suo posto a
/// cose fatte: un disco pieno, un'interruzione o un errore non lasciano un file troncato dove ce n'era uno buono, né una
/// cartella a metà. Un documento con file accessori (le foto del Markdown) diventa la cartella <c>nome/</c>, mai una che
/// c'è già.</summary>
public static class ExportFileWriter
{
    public static async Task<SavedExport> WriteAsync(string path, ExportOutput output, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        foreach (var file in output.Files)
        {
            if (!StaysInside(file.RelativePath)) throw new InvalidDataException($"Unsafe export path: '{file.RelativePath}'.");
        }

        var parent = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var name = Path.GetFileName(path);
        var draft = Path.Combine(parent, $".recordum-{Guid.NewGuid():N}.part");
        var bytes = output.Document.LongLength + output.Files.Sum(f => f.Content.LongLength);
        try
        {
            if (!Directory.Exists(parent)) throw new DirectoryNotFoundException(parent);
            if (output.Files.Count == 0)
            {
                await WriteAsync(draft, output.Document, ct).ConfigureAwait(false);
                TakePlace(() => File.Move(draft, path, overwrite: true));
                return new SavedExport(path, bytes);
            }

            Directory.CreateDirectory(draft);
            await WriteAsync(Path.Combine(draft, name), output.Document, ct).ConfigureAwait(false);
            foreach (var file in output.Files)
            {
                var at = Path.Combine([draft, .. file.RelativePath.Split('/', '\\')]);
                Directory.CreateDirectory(Path.GetDirectoryName(at)!);
                await WriteAsync(at, file.Content, ct).ConfigureAwait(false);
            }

            var stem = Path.Combine(parent, Path.GetFileNameWithoutExtension(name));
            var folder = stem;
            for (var n = 2; Path.Exists(folder); n++) folder = $"{stem} ({n})";
            TakePlace(() => Directory.Move(draft, folder));
            return new SavedExport(Path.Combine(folder, name), bytes);
        }
        catch (Exception ex) when (ex is IOException and not ExportWriteException or UnauthorizedAccessException)
        {
            throw new ExportWriteException(Explain(ex), ex);
        }
        finally
        {
            Discard(draft);
        }
    }

    /// <summary>Il motivo di un errore mentre si scrive la bozza.</summary>
    internal static ExportWriteProblem Explain(Exception error) => error switch
    {
        UnauthorizedAccessException or DirectoryNotFoundException => ExportWriteProblem.Folder,
        // ENOSPC su Unix; ERROR_DISK_FULL ed ERROR_HANDLE_DISK_FULL su Windows.
        IOException { HResult: 28 or unchecked((int)0x80070070) or unchecked((int)0x80070027) } => ExportWriteProblem.Space,
        _ => ExportWriteProblem.Other,
    };

    /// <summary>La bozza è già scritta in quella cartella: se non prende il posto del file, è il file a non lasciarlo.</summary>
    private static void TakePlace(Action move)
    {
        try { move(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new ExportWriteException(ExportWriteProblem.Taken, ex); }
    }

    private static async Task WriteAsync(string path, byte[] content, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await stream.WriteAsync(content, ct).ConfigureAwait(false);
        // Un disco di rete o una quota possono dire «pieno» solo qui: va saputo prima di togliere il file di prima.
        stream.Flush(flushToDisk: true);
    }

    private static bool StaysInside(string relative)
        => !Path.IsPathRooted(relative) && relative.Split('/', '\\').All(part => part is not ("" or "." or ".."));

    private static void Discard(string draft)
    {
        try
        {
            if (Directory.Exists(draft)) Directory.Delete(draft, recursive: true);
            else File.Delete(draft);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* una bozza rimasta non vale un errore in più */ }
    }
}

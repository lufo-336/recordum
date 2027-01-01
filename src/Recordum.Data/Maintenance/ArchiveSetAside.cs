using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;

namespace Recordum.Data.Maintenance;

/// <summary>
/// «Mettilo da parte e ricomincia»: l'archivio di una versione di prova va in una cartella fra i backup, fatta come una cartella dati, così l'app di allora la apre
/// con <c>--data-dir</c>. Non si cancella niente.
/// <para>Salt e chiave si copiano, perché l'archivio nuovo usa la stessa passphrase. Le foto su file e il database si spostano, il database per ultimo: finché è al
/// suo posto l'avvio rifà la domanda, e una cartella senza database è un tentativo interrotto che si riprende.</para>
/// <para>Va chiamato dopo che l'avvio ha letto il database: quella lettura rimette a posto ciò che un processo morto ha lasciato a metà.</para>
/// </summary>
/// <param name="after">Chiamato dopo ogni passaggio. Solo le prove lo usano, per morire in mezzo.</param>
public sealed partial class ArchiveSetAside(
    IBackupStoragePaths paths, IClock clock, ILogger<ArchiveSetAside> logger, Action<ArchiveSetAside.Stage>? after = null)
{
    public enum Stage { Folder, Keys, Photos, Database }

    [GeneratedRegex(@"^archivio-[\d.]*-\d{4}-\d{2}-\d{2}-\d{6}(-\d+)?$")]
    private static partial Regex OurFolder();

    private string DatabaseName => Path.GetFileName(paths.DatabasePath);

    /// <param name="schema">Lo schema che i dati dichiarano: finisce nel nome.</param>
    /// <returns>La cartella.</returns>
    /// <exception cref="IOException">Qualcuno tiene aperto il database, o un passaggio non è riuscito: riaprendo l'app si riprende.</exception>
    public Task<string> RunAsync(string schema, CancellationToken ct = default) => Task.Run(() => Run(schema), ct);

    private string Run(string schema)
    {
        DatabaseUpdater.Release(paths.DatabasePath);

        var folder = NewFolder(schema);
        CreatePrivate(paths.BackupsDirectory);
        if (Interrupted() is { } interrupted) Directory.Move(interrupted, folder);
        else CreatePrivate(folder);
        after?.Invoke(Stage.Folder);

        foreach (var key in new[] { paths.SaltFilePath, paths.KeyFilePath })
            if (File.Exists(key)) DatabaseUpdater.CopyToDisk(key, Path.Combine(folder, Path.GetFileName(key)), overwrite: true);   // un tentativo interrotto può averne lasciata mezza
        after?.Invoke(Stage.Keys);

        MovePhotos(Path.Combine(folder, Path.GetFileName(Path.TrimEndingDirectorySeparator(paths.AttachmentsDirectory))));
        after?.Invoke(Stage.Photos);

        File.Move(paths.DatabasePath, Path.Combine(folder, DatabaseName));
        after?.Invoke(Stage.Database);

        LogSetAside(schema, folder);
        return folder;
    }

    /// <summary>Lo schema viene dal database, che può essere stato ripristinato da un file altrui: nel nome entrano solo cifre e punti.</summary>
    private string NewFolder(string schema)
    {
        var version = string.Concat(schema.Where(c => char.IsAsciiDigit(c) || c == '.'));
        var stamp = clock.UtcNow.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture);
        var folder = Path.Combine(paths.BackupsDirectory, $"archivio-{version}-{stamp}");
        var free = folder;
        for (var n = 2; Directory.Exists(free); n++) free = $"{folder}-{n}";
        return free;
    }

    private string? Interrupted() => Directory.EnumerateDirectories(paths.BackupsDirectory, "archivio-*")
        .FirstOrDefault(folder => OurFolder().IsMatch(Path.GetFileName(folder)) && !File.Exists(Path.Combine(folder, DatabaseName)));

    /// <summary>La cartella intera: all'avvio un file senza la sua riga si cancella, e con un archivio vuoto nessuno ce l'ha.</summary>
    private void MovePhotos(string target)
    {
        var source = paths.AttachmentsDirectory;
        if (!Directory.Exists(source)) return;
        if (!Directory.Exists(target))
        {
            Directory.Move(source, target);
        }
        else   // il tentativo di prima le aveva già portate, e l'app di allora, riaperta, può averne aggiunte
        {
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).ToList())
            {
                var place = Path.Combine(target, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(place)!);
                while (File.Exists(place)) place += ".2";   // i nomi sono Guid: non succede, e se succede restano tutte e due
                File.Move(file, place);
            }
            Directory.Delete(source, recursive: true);   // restano solo cartelle vuote
        }

        CreatePrivate(source);
    }

    /// <summary>Su Unix solo del proprietario: le foto su file sono in chiaro.</summary>
    private static void CreatePrivate(string folder)
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(folder);
        else Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "The archive at schema {Schema} was set aside in {Folder}")]
    private partial void LogSetAside(string schema, string folder);
}

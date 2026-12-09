using System.Text.Json;
using Recordum.Data.Backup;

namespace Recordum.UI.Phone;

/// <summary>Esito di <see cref="PendingCameraCaptureStore.Sweep"/>: righe vuote cancellate, righe con la foto lasciate.</summary>
public readonly record struct CameraSweepResult(int Deleted, int Kept);

/// <summary>Gli URI delle righe MediaStore create prima di aprire la fotocamera (onda 5, Task 5, Sonda 4). Si scrivono su
/// un piccolo JSON in <c>FilesDir</c> prima di lanciare la fotocamera: se Android uccide Recordum mentre è aperta, all'avvio
/// dopo <see cref="Sweep"/> cancella le righe rimaste vuote (niente tessere grigie in Galleria) e lascia quelle con la
/// foto (decisione T8: l'originale resta nella Galleria). Logica pura, senza Android: la usa
/// <c>AndroidCameraCapture</c>, che passa lunghezza e cancellazione del <c>ContentResolver</c>.</summary>
public sealed class PendingCameraCaptureStore
{
    public const string FileName = "pending-camera-uris.json";
    private const string TempPrefix = "cam-";

    private readonly string _path;
    private readonly string _tempDirectory;
    private readonly object _gate = new();

    public PendingCameraCaptureStore(string filesDirectory, string tempDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(filesDirectory);
        ArgumentException.ThrowIfNullOrEmpty(tempDirectory);
        _path = Path.Combine(filesDirectory, FileName);
        _tempDirectory = tempDirectory;
    }

    /// <summary>Gli URI in sospeso, nell'ordine in cui sono stati aggiunti. Un file mancante o rovinato vale vuoto.</summary>
    public IReadOnlyList<string> Load()
    {
        lock (_gate) return Read();
    }

    public void Add(string uri)
    {
        ArgumentException.ThrowIfNullOrEmpty(uri);
        lock (_gate)
        {
            var list = Read().ToList();
            if (list.Contains(uri, StringComparer.Ordinal)) return;
            list.Add(uri);
            Write(list);
        }
    }

    public void Remove(string uri)
    {
        ArgumentException.ThrowIfNullOrEmpty(uri);
        lock (_gate)
        {
            var list = Read().ToList();
            if (list.RemoveAll(u => string.Equals(u, uri, StringComparison.Ordinal)) == 0) return;
            Write(list);
        }
    }

    /// <summary>Per ogni URI in sospeso: lunghezza 0 o illeggibile (<paramref name="byteLength"/> null) → si cancella la
    /// riga; con byte → si lascia nella Galleria. Ogni URI esaminato esce dal file, tranne quelli la cui cancellazione è
    /// fallita (si riprova al prossimo avvio) e di quelli per cui <paramref name="isActive"/> è vero (lo scatto in corso:
    /// la riga è ancora vuota perché la fotocamera è aperta).</summary>
    public CameraSweepResult Sweep(Func<string, long?> byteLength, Action<string> delete, Func<string, bool>? isActive = null)
    {
        ArgumentNullException.ThrowIfNull(byteLength);
        ArgumentNullException.ThrowIfNull(delete);
        lock (_gate)
        {
            var pending = Read();
            if (pending.Count == 0) return default;
            var retry = new List<string>();
            int deleted = 0, kept = 0;
            foreach (var uri in pending)
            {
                if (isActive?.Invoke(uri) == true) { retry.Add(uri); continue; }
                long? length;
                try { length = byteLength(uri); }
#pragma warning disable CA1031 // un URI che non si legge vale vuoto: va cancellato, non deve fermare gli altri
                catch (Exception) { length = null; }
#pragma warning restore CA1031
                if (length is > 0) { kept++; continue; }
                try
                {
                    delete(uri);
                    deleted++;
                }
#pragma warning disable CA1031 // cancellazione negata (permesso revocato, provider assente): si riprova al prossimo avvio
                catch (Exception) { retry.Add(uri); }
#pragma warning restore CA1031
            }
            Write(retry);
            return new CameraSweepResult(deleted, kept);
        }
    }

    /// <summary>Cancella i file temporanei <c>cam-*</c> rimasti in TempDirectory (scatti copiati e mai importati).</summary>
    public int SweepTempFiles()
    {
        if (!Directory.Exists(_tempDirectory)) return 0;
        var n = 0;
        foreach (var file in Directory.EnumerateFiles(_tempDirectory, TempPrefix + "*"))
        {
            SecureWipe.DeleteFile(file);
            if (!File.Exists(file)) n++;
        }
        return n;
    }

    /// <summary>Un percorso nuovo per la copia dello scatto, dentro TempDirectory (mai la temp di sistema).</summary>
    public string NewTempPath() => Path.Combine(_tempDirectory, $"{TempPrefix}{Guid.NewGuid():N}.jpg");

    private List<string> Read()
    {
        try
        {
            if (!File.Exists(_path)) return [];
            var doc = JsonSerializer.Deserialize<PendingFile>(File.ReadAllText(_path));
            return doc?.Uris?.Where(u => !string.IsNullOrEmpty(u)).ToList() ?? [];
        }
        catch (JsonException) { return []; }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    // Scrittura atomica: un file a metà (processo ucciso durante la scrittura) non deve perdere gli URI di prima.
    private void Write(List<string> uris)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(new PendingFile { Uris = uris }));
        File.Move(tmp, _path, overwrite: true);
    }

    private sealed class PendingFile
    {
        [System.Text.Json.Serialization.JsonPropertyName("uris")]
        public List<string>? Uris { get; set; }
    }
}

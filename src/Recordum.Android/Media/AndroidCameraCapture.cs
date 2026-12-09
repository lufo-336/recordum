using Recordum.Data.Backup;
using Recordum.Presentation.Services;
using Recordum.UI.Diagnostics;
using Recordum.UI.Phone;
using AndroidUri = global::Android.Net.Uri;

namespace Recordum.Android.Media;

/// <summary>Scatto con l'app fotocamera del dispositivo, senza il permesso <c>CAMERA</c> (onda 5, Task 5, Sonda 4). Si
/// crea prima una riga in <c>Pictures/Recordum</c> (MediaStore, **senza <c>IS_PENDING</c>**: con <c>IS_PENDING=1</c> la
/// fotocamera Samsung fallisce in silenzio), se ne salva l'URI in <see cref="PendingCameraCaptureStore"/> e si lancia
/// <c>ACTION_IMAGE_CAPTURE</c> con quell'URI come uscita. Scattata: si copia in TempDirectory per l'importazione e
/// l'originale resta nella Galleria. Annullata: la riga vuota si cancella subito. Processo ucciso a fotocamera aperta:
/// la riga resta nell'elenco e <see cref="SweepAtStartupAsync"/> la sistema all'avvio dopo.</summary>
public sealed class AndroidCameraCapture : ICameraCapture
{
    /// <summary>Il codice di <c>StartActivityForResult</c>; <c>MainActivity.OnActivityResult</c> lo consegna qui.</summary>
    public const int RequestCode = 1001;

    // Colonne di MediaStore.MediaColumns (minSdk 30): "relative_path" esiste da API 29.
    private const string ColumnDisplayName = "_display_name";
    private const string ColumnMimeType = "mime_type";
    private const string ColumnRelativePath = "relative_path";
    private const string AlbumPath = "Pictures/Recordum";

    private readonly global::Android.Content.Context _context;
    private readonly PendingCameraCaptureStore _store;
    private readonly Func<global::Android.App.Activity?> _activity;
    private readonly object _gate = new();
    private TaskCompletionSource<global::Android.App.Result>? _pending;
    private string? _activeUri;
    private Task? _startupSweep;

    public AndroidCameraCapture(global::Android.Content.Context context, PendingCameraCaptureStore store,
        Func<global::Android.App.Activity?> activity)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(activity);
        _context = context;
        _store = store;
        _activity = activity;
    }

    /// <summary>Vero se c'è un'app che risponde a <c>ACTION_IMAGE_CAPTURE</c> (visibile grazie a <c>&lt;queries&gt;</c>
    /// nel manifest).</summary>
    public bool IsAvailable
    {
        get
        {
            using var intent = new global::Android.Content.Intent(global::Android.Provider.MediaStore.ActionImageCapture);
            if (_context.PackageManager is not { } pm) return false;
            using var component = intent.ResolveActivity(pm);
            return component is not null;
        }
    }

    public async Task<CameraCaptureResult> CaptureAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (_activity() is not { } activity || !IsAvailable)
            return new CameraCaptureResult(CameraCaptureStatus.Unavailable);

        // La pulizia di avvio cancella le copie cam-* rimaste: deve finire prima che questo scatto ne crei una.
        if (Volatile.Read(ref _startupSweep) is { } sweep)
        {
            try { await sweep.ConfigureAwait(false); }
#pragma warning disable CA1031 // la pulizia ha già registrato il suo guasto: lo scatto va avanti
            catch (Exception) { }
#pragma warning restore CA1031
        }

        TaskCompletionSource<global::Android.App.Result> tcs;
        lock (_gate)
        {
            if (_pending is not null) return new CameraCaptureResult(CameraCaptureStatus.Failed, ErrorMessage: "busy");
            tcs = new TaskCompletionSource<global::Android.App.Result>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending = tcs;
        }

        string? uri = null;
        // Vero finché la riga può essere vuota: si spegne appena la foto ha byte, così nessun guasto dopo (copia, file
        // dell'elenco) può cancellare dalla Galleria una foto vera (review agy del Task 5).
        var deleteEmptyRow = false;
        string? temp = null;
        try
        {
            uri = InsertRow();
            if (uri is null) return new CameraCaptureResult(CameraCaptureStatus.Failed, ErrorMessage: "insert");
            deleteEmptyRow = true;
            lock (_gate) _activeUri = uri;
            // Prima di lanciare la fotocamera: se Android uccide Recordum mentre è aperta, l'avvio dopo ritrova la riga.
            _store.Add(uri);

            if (await LaunchAsync(activity, uri).ConfigureAwait(false) is { } launchError)
            {
                CrashLogger.Log("AndroidCameraCapture.Launch", launchError);
                return new CameraCaptureResult(CameraCaptureStatus.Unavailable);
            }

            global::Android.App.Result code;
            using (ct.Register(() => tcs.TrySetCanceled(ct)))
            {
                try { code = await tcs.Task.ConfigureAwait(false); }
                catch (OperationCanceledException)
                {
                    // La fotocamera è ancora aperta e può ancora scrivere: la riga resta nell'elenco per lo sweep.
                    deleteEmptyRow = false;
                    throw;
                }
            }

            if (code != global::Android.App.Result.Ok || ByteLength(uri) is not > 0)
                return new CameraCaptureResult(CameraCaptureStatus.Cancelled);
            deleteEmptyRow = false;   // c'è la foto: resta nella Galleria (decisione T8)

            temp = _store.NewTempPath();
            var copyTo = temp;
            await Task.Run(() => CopyTo(uri, copyTo), CancellationToken.None).ConfigureAwait(false);
            RemoveFromStoreQuietly(uri);
            var captured = temp;
            temp = null;   // passa al chiamante, che la importa e la cancella
            return new CameraCaptureResult(CameraCaptureStatus.Captured, captured);
        }
#pragma warning disable CA1031 // un guasto di Insert, del file dell'elenco o della copia diventa un esito, non un crash
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            CrashLogger.Log("AndroidCameraCapture.Capture", ex);
            if (uri is not null && !deleteEmptyRow) RemoveFromStoreQuietly(uri);
            return new CameraCaptureResult(CameraCaptureStatus.Failed, ErrorMessage: ex.GetType().Name);
        }
        finally
        {
            if (temp is not null) SecureWipe.DeleteFile(temp);
            // Annullata o fallita prima di avere la foto: la riga vuota non deve restare come tessera grigia.
            if (uri is not null && deleteEmptyRow) DeleteRowQuietly(uri);
            lock (_gate)
            {
                if (ReferenceEquals(_pending, tcs)) _pending = null;
                if (_activeUri == uri) _activeUri = null;
            }
        }
    }

    /// <summary>Consegna l'esito della fotocamera; false se il codice non è il suo. Senza uno scatto in attesa (activity
    /// ricreata, scatto annullato dal chiamante a fotocamera aperta) pulisce le righe rimaste vuote.</summary>
    public bool HandleActivityResult(int requestCode, global::Android.App.Result resultCode)
    {
        if (requestCode != RequestCode) return false;
        TaskCompletionSource<global::Android.App.Result>? tcs;
        lock (_gate) tcs = _pending;
        if (tcs is not null)
        {
            tcs.TrySetResult(resultCode);
            return true;
        }
        _ = Task.Run(() =>
        {
            try { SweepRows(); }
#pragma warning disable CA1031 // pulizia di riserva: un guasto non deve uscire
            catch (Exception ex) { CrashLogger.Log("AndroidCameraCapture.LateSweep", ex); }
#pragma warning restore CA1031
        });
        return true;
    }

    /// <summary>All'avvio, una volta per processo: righe rimaste vuote cancellate, righe con la foto lasciate nella
    /// Galleria, copie <c>cam-*</c> rimaste in TempDirectory cancellate. Uno scatto chiesto nel frattempo la aspetta.</summary>
    public Task<CameraSweepResult> SweepAtStartupAsync()
    {
        var task = new Task<CameraSweepResult>(() =>
        {
            var result = SweepRows();
            _store.SweepTempFiles();
            return result;
        });
        if (Interlocked.CompareExchange(ref _startupSweep, task, null) is not null)
            return Task.FromResult(default(CameraSweepResult));
        task.Start(TaskScheduler.Default);
        return task;
    }

    private CameraSweepResult SweepRows() =>
        _store.Sweep(ByteLength, DeleteRow, uri =>
        {
            lock (_gate) return uri == _activeUri;
        });

    private static async Task<Exception?> LaunchAsync(global::Android.App.Activity activity, string uri)
    {
        var launched = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            activity.RunOnUiThread(() =>
            {
                try
                {
                    using var parsed = AndroidUri.Parse(uri)!;
                    using var intent = new global::Android.Content.Intent(global::Android.Provider.MediaStore.ActionImageCapture);
                    intent.PutExtra(global::Android.Provider.MediaStore.ExtraOutput, parsed);
                    intent.AddFlags(global::Android.Content.ActivityFlags.GrantWriteUriPermission
                                    | global::Android.Content.ActivityFlags.GrantReadUriPermission);
                    activity.StartActivityForResult(intent, RequestCode);
                    launched.TrySetResult(null);
                }
#pragma warning disable CA1031 // ActivityNotFoundException e simili: la fotocamera non c'è, non è un guasto dell'app
                catch (Exception ex) { launched.TrySetResult(ex); }
#pragma warning restore CA1031
            });
        }
#pragma warning disable CA1031 // activity distrutta fra il controllo e il lancio
        catch (Exception ex) { return ex; }
#pragma warning restore CA1031
        return await launched.Task.ConfigureAwait(false);
    }

    private string? InsertRow()
    {
        using var values = new global::Android.Content.ContentValues();
        values.Put(ColumnDisplayName, $"Recordum_{Guid.NewGuid():N}.jpg");
        values.Put(ColumnMimeType, "image/jpeg");
        values.Put(ColumnRelativePath, AlbumPath);
        using var inserted = _context.ContentResolver!.Insert(
            global::Android.Provider.MediaStore.Images.Media.ExternalContentUri!, values);
        return inserted?.ToString();
    }

    /// <summary>I byte della riga; null se non si apre (riga sparita, permesso perso). Con una dimensione non nota
    /// (<c>StatSize</c> = -1) si prova a leggere un byte: una foto vera non va presa per vuota (review agy del Task 5).</summary>
    private long? ByteLength(string uri)
    {
        try
        {
            using var parsed = AndroidUri.Parse(uri)!;
            using (var fd = _context.ContentResolver!.OpenFileDescriptor(parsed, "r"))
            {
                if (fd is null) return null;
                if (fd.StatSize >= 0) return fd.StatSize;
            }
            using var input = _context.ContentResolver!.OpenInputStream(parsed);
            return input is not null && input.ReadByte() >= 0 ? 1 : 0;
        }
#pragma warning disable CA1031 // illeggibile vale vuoto
        catch (Exception) { return null; }
#pragma warning restore CA1031
    }

    private void CopyTo(string uri, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var parsed = AndroidUri.Parse(uri)!;
        using var input = _context.ContentResolver!.OpenInputStream(parsed)
                          ?? throw new IOException("Cannot open the captured photo.");
        using var output = File.Create(path);
        input.CopyTo(output);
    }

    private void DeleteRow(string uri)
    {
        using var parsed = AndroidUri.Parse(uri)!;
        _context.ContentResolver!.Delete(parsed, null, null);
    }

    private void DeleteRowQuietly(string uri)
    {
        try
        {
            DeleteRow(uri);
            _store.Remove(uri);
        }
#pragma warning disable CA1031 // resta nell'elenco: la riprova lo sweep del prossimo avvio
        catch (Exception ex) { CrashLogger.Log("AndroidCameraCapture.DeleteRow", ex); }
#pragma warning restore CA1031
    }

    // L'elenco serve solo allo sweep: se non si riesce a togliere l'URI, lo sweep dopo vedrà i byte e lo lascerà stare.
    private void RemoveFromStoreQuietly(string uri)
    {
        try { _store.Remove(uri); }
#pragma warning disable CA1031 // vedi sopra
        catch (Exception ex) { CrashLogger.Log("AndroidCameraCapture.StoreRemove", ex); }
#pragma warning restore CA1031
    }
}

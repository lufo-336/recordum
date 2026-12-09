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
/// la riga resta nell'elenco e <see cref="SweepPending"/> la sistema all'avvio dopo.</summary>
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
            return _context.PackageManager is { } pm && intent.ResolveActivity(pm) is not null;
        }
    }

    public async Task<CameraCaptureResult> CaptureAsync(CancellationToken ct = default)
    {
        if (_activity() is not { } activity || !IsAvailable)
            return new CameraCaptureResult(CameraCaptureStatus.Unavailable);

        TaskCompletionSource<global::Android.App.Result> tcs;
        lock (_gate)
        {
            if (_pending is not null) return new CameraCaptureResult(CameraCaptureStatus.Failed, ErrorMessage: "busy");
            tcs = new TaskCompletionSource<global::Android.App.Result>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending = tcs;
        }

        AndroidUri? uri = null;
        var keepForSweep = false;
        try
        {
            uri = InsertRow();
            if (uri is null) return new CameraCaptureResult(CameraCaptureStatus.Failed, ErrorMessage: "insert");
            // Prima di lanciare la fotocamera: se Android uccide Recordum mentre è aperta, l'avvio dopo ritrova la riga.
            _store.Add(uri.ToString()!);

            var intent = new global::Android.Content.Intent(global::Android.Provider.MediaStore.ActionImageCapture);
            intent.PutExtra(global::Android.Provider.MediaStore.ExtraOutput, uri);
            intent.AddFlags(global::Android.Content.ActivityFlags.GrantWriteUriPermission
                            | global::Android.Content.ActivityFlags.GrantReadUriPermission);
            var launched = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
            activity.RunOnUiThread(() =>
            {
                try
                {
                    activity.StartActivityForResult(intent, RequestCode);
                    launched.TrySetResult(null);
                }
#pragma warning disable CA1031 // ActivityNotFoundException e simili: la fotocamera non c'è, non è un guasto dell'app
                catch (Exception ex) { launched.TrySetResult(ex); }
#pragma warning restore CA1031
                finally { intent.Dispose(); }
            });
            if (await launched.Task.ConfigureAwait(false) is { } launchError)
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
                    // La fotocamera è ancora aperta e può ancora scrivere: la riga la sistema lo sweep.
                    keepForSweep = true;
                    throw;
                }
            }

            if (code != global::Android.App.Result.Ok || ByteLength(uri.ToString()!) is not > 0)
                return new CameraCaptureResult(CameraCaptureStatus.Cancelled);

            var temp = _store.NewTempPath();
            try
            {
                await Task.Run(() => CopyTo(uri, temp), CancellationToken.None).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // copia fallita: l'originale resta nella Galleria, l'utente lo sa dal messaggio
            catch (Exception ex)
#pragma warning restore CA1031
            {
                SecureWipe.DeleteFile(temp);
                CrashLogger.Log("AndroidCameraCapture.Copy", ex);
                _store.Remove(uri.ToString()!);
                uri = null;   // la foto c'è: non cancellarla nel finally
                return new CameraCaptureResult(CameraCaptureStatus.Failed, ErrorMessage: "copy");
            }
            _store.Remove(uri.ToString()!);
            uri = null;   // la foto resta nella Galleria (decisione T8)
            return new CameraCaptureResult(CameraCaptureStatus.Captured, temp);
        }
        finally
        {
            // Annullata o fallita prima di avere la foto: la riga vuota non deve restare come tessera grigia.
            if (uri is not null && !keepForSweep) DeleteRowQuietly(uri.ToString()!);
            lock (_gate)
            {
                if (ReferenceEquals(_pending, tcs)) _pending = null;
            }
        }
    }

    /// <summary>Consegna l'esito della fotocamera; false se il codice non è il suo. Senza uno scatto in attesa (processo
    /// ricreato a fotocamera aperta) non fa niente: la riga la sistema <see cref="SweepPending"/>.</summary>
    public bool HandleActivityResult(int requestCode, global::Android.App.Result resultCode)
    {
        if (requestCode != RequestCode) return false;
        TaskCompletionSource<global::Android.App.Result>? tcs;
        lock (_gate) tcs = _pending;
        tcs?.TrySetResult(resultCode);
        return true;
    }

    /// <summary>All'avvio: righe rimaste vuote cancellate, righe con la foto lasciate nella Galleria, copie <c>cam-*</c>
    /// rimaste in TempDirectory cancellate.</summary>
    public CameraSweepResult SweepPending()
    {
        var result = _store.Sweep(ByteLength, uri =>
        {
            using var parsed = AndroidUri.Parse(uri)!;
            _context.ContentResolver!.Delete(parsed, null, null);
        });
        _store.SweepTempFiles();
        return result;
    }

    private AndroidUri? InsertRow()
    {
        using var values = new global::Android.Content.ContentValues();
        values.Put(ColumnDisplayName, $"Recordum_{Guid.NewGuid():N}.jpg");
        values.Put(ColumnMimeType, "image/jpeg");
        values.Put(ColumnRelativePath, AlbumPath);
        return _context.ContentResolver!.Insert(global::Android.Provider.MediaStore.Images.Media.ExternalContentUri!, values);
    }

    /// <summary>I byte della riga; null se non si apre (riga sparita, permesso perso).</summary>
    private long? ByteLength(string uri)
    {
        try
        {
            using var parsed = AndroidUri.Parse(uri)!;
            using var fd = _context.ContentResolver!.OpenFileDescriptor(parsed, "r");
            return fd?.StatSize;
        }
#pragma warning disable CA1031 // illeggibile vale vuoto
        catch (Exception) { return null; }
#pragma warning restore CA1031
    }

    private void CopyTo(AndroidUri uri, string path)
    {
        using var input = _context.ContentResolver!.OpenInputStream(uri)
                          ?? throw new IOException("Cannot open the captured photo.");
        using var output = File.Create(path);
        input.CopyTo(output);
    }

    private void DeleteRowQuietly(string uri)
    {
        try
        {
            using var parsed = AndroidUri.Parse(uri)!;
            _context.ContentResolver!.Delete(parsed, null, null);
            _store.Remove(uri);
        }
#pragma warning disable CA1031 // resta nell'elenco: la riprova lo sweep del prossimo avvio
        catch (Exception ex) { CrashLogger.Log("AndroidCameraCapture.DeleteRow", ex); }
#pragma warning restore CA1031
    }
}

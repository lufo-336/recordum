using Recordum.Presentation.Services;

namespace Recordum.Presentation.Tests.Fixtures;

/// <summary>Fotocamera finta (onda 5, Task 6): <see cref="Next"/> è l'esito del prossimo scatto. Con
/// <see cref="CaptureToNewTempFile"/> crea davvero un file temporaneo, così il test vede se il chiamante lo cancella.</summary>
public sealed class FakeCameraCapture(bool isAvailable = true) : ICameraCapture
{
    public bool IsAvailable { get; } = isAvailable;

    public CameraCaptureResult Next { get; set; } = new(CameraCaptureStatus.Cancelled);

    public int Calls { get; private set; }

    /// <summary>Prepara uno scatto riuscito su un file vero in una cartella temporanea del test; torna il percorso.</summary>
    public string CaptureToNewTempFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "recordum-camera-tests");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"cam-{Guid.NewGuid():N}.jpg");
        File.WriteAllBytes(path, [0xFF, 0xD8, 0xFF, 0xD9]);
        Next = new CameraCaptureResult(CameraCaptureStatus.Captured, path);
        return path;
    }

    /// <summary>Se impostato, lo scatto resta "nella fotocamera" finché il test non completa il gate.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public async Task<CameraCaptureResult> CaptureAsync(CancellationToken ct = default)
    {
        Calls++;
        if (Gate is { } gate) await gate.Task.ConfigureAwait(true);
        return Next;
    }
}

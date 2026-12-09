namespace Recordum.Presentation.Services;

/// <summary>Come è andato uno scatto (onda 5, Task 5).</summary>
public enum CameraCaptureStatus { Captured, Cancelled, Unavailable, Failed }

/// <summary>Esito di <see cref="ICameraCapture.CaptureAsync"/>. Con <see cref="CameraCaptureStatus.Captured"/>
/// <see cref="TempFilePath"/> è una copia dello scatto in TempDirectory (mai un URI): il chiamante la importa con
/// <c>IPhotoImporter</c> e poi la cancella con <c>SecureWipe</c> in un <c>finally</c>. L'originale resta nella Galleria
/// (<c>Pictures/Recordum</c>).</summary>
public sealed record CameraCaptureResult(CameraCaptureStatus Status, string? TempFilePath = null, string? ErrorMessage = null);

/// <summary>Scatta una foto con l'app fotocamera del dispositivo, senza il permesso <c>CAMERA</c>. Telefono:
/// <c>AndroidCameraCapture</c> (MediaStore); computer: <c>NullCameraCapture</c> (<see cref="IsAvailable"/> falso).</summary>
public interface ICameraCapture
{
    bool IsAvailable { get; }

    Task<CameraCaptureResult> CaptureAsync(CancellationToken ct = default);
}

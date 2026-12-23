using Recordum.Presentation.Services;

namespace Recordum.UI.Services.Null;

/// <summary>Sul computer non c'è uno scatto diretto dalla fotocamera: <see cref="IsAvailable"/> è falso.</summary>
public sealed class NullCameraCapture : ICameraCapture
{
    public bool IsAvailable => false;

    public Task<CameraCaptureResult> CaptureAsync(CancellationToken ct = default) =>
        Task.FromResult(new CameraCaptureResult(CameraCaptureStatus.Unavailable));
}

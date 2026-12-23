using Recordum.Presentation.Services;
using Recordum.UI.Diagnostics;

namespace Recordum.Android.Services;

/// <summary>Appunti di sistema su Android tramite <c>ClipboardManager</c> e <c>ClipData.NewPlainText</c>,
/// eseguito sempre sul thread principale (<c>Looper.MainLooper</c>).</summary>
public sealed class AndroidClipboard(global::Android.Content.Context context) : IClipboard
{
    private readonly global::Android.Content.Context _context =
        context ?? throw new ArgumentNullException(nameof(context));

    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (global::Android.OS.Looper.MainLooper is not { } mainLooper)
            return;
        if (Equals(global::Android.OS.Looper.MyLooper(), mainLooper))
        {
            _ = TrySetTextCore(_context, text);
            return;
        }
        using var handler = new global::Android.OS.Handler(mainLooper);
        _ = handler.Post(() => _ = TrySetTextCore(_context, text));
    }

    /// <summary>Copia negli appunti anche prima della creazione del contenitore DI (schermata d'errore fatale
    /// in <c>PhoneStartupHost</c>).</summary>
    internal static Task<bool> TrySetTextAsync(global::Android.Content.Context context, string text)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(text);
        if (global::Android.OS.Looper.MainLooper is not { } mainLooper)
            return Task.FromResult(false);
        if (Equals(global::Android.OS.Looper.MyLooper(), mainLooper))
            return Task.FromResult(TrySetTextCore(context, text));

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new global::Android.OS.Handler(mainLooper);
        if (!handler.Post(() => tcs.TrySetResult(TrySetTextCore(context, text))))
            tcs.TrySetResult(false);
        return tcs.Task;
    }

    private static bool TrySetTextCore(global::Android.Content.Context context, string text)
    {
        try
        {
            if (context.GetSystemService(global::Android.Content.Context.ClipboardService)
                is not global::Android.Content.ClipboardManager manager)
                return false;
            using var clip = global::Android.Content.ClipData.NewPlainText("Recordum", text);
            if (clip is null) return false;
            manager.PrimaryClip = clip;
            return true;
        }
#pragma warning disable CA1031 // un guasto degli appunti di sistema non deve abbattere l'app o la schermata d'errore fatale
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("AndroidClipboard.SetText", ex);
            return false;
        }
    }
}

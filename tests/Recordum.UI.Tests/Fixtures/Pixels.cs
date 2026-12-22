using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Platform;

namespace Recordum.UI.Tests.Fixtures;

/// <summary>I colori davvero disegnati dentro un controllo: per ciò che si disegna a mano non c'è un albero da interrogare.</summary>
internal sealed class Pixels
{
    private readonly Dictionary<Color, int> _seen = [];

    /// <summary>Quanti pixel sono esattamente di questo colore (i bordi sfumati non contano).</summary>
    public int Count(Color color) => _seen.GetValueOrDefault(Color.FromRgb(color.R, color.G, color.B));

    public IReadOnlyDictionary<Color, int> Seen => _seen;

    public static Pixels Of(Window window, Control control)
    {
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Il backend headless non disegna.");
        using var buffer = frame.Lock();
        var origin = control.TranslatePoint(default, window) ?? default;
        var scale = window.RenderScaling;
        var pixels = new Pixels();
        var line = new byte[buffer.RowBytes];
        var bgra = buffer.Format == PixelFormat.Bgra8888;
        var (left, right) = ((int)(origin.X * scale), (int)((origin.X + control.Bounds.Width) * scale));
        for (var y = (int)(origin.Y * scale); y < Math.Min(buffer.Size.Height, (origin.Y + control.Bounds.Height) * scale); y++)
        {
            Marshal.Copy(buffer.Address + y * buffer.RowBytes, line, 0, line.Length);
            for (var x = Math.Max(0, left); x < Math.Min(buffer.Size.Width, right); x++)
            {
                var c = Color.FromRgb(line[x * 4 + (bgra ? 2 : 0)], line[x * 4 + 1], line[x * 4 + (bgra ? 0 : 2)]);
                pixels._seen[c] = pixels._seen.GetValueOrDefault(c) + 1;
            }
        }
        return pixels;
    }
}

using SkiaSharp;

namespace Recordum.Plugins.ExportEngine;

/// <summary>Le foto per il PDF, che non legge il verso scritto dalla fotocamera: un browser gira da sé la foto fatta in
/// piedi, una pagina no.</summary>
internal static class Pictures
{
    /// <summary>I byte da mettere in pagina, dritti; null se non è un'immagine che si apre (un file importato a metà): si
    /// scrive che manca, e il resto dell'export esce.</summary>
    public static byte[]? Upright(byte[] bytes)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null) return null;
        var origin = codec.EncodedOrigin;
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default) return bytes;

        using var source = SKBitmap.Decode(codec);
        if (source is null) return null;
        int w = source.Width, h = source.Height;
        var turned = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        using var upright = new SKBitmap(turned ? h : w, turned ? w : h);
        using (var canvas = new SKCanvas(upright))
        {
            canvas.SetMatrix(origin switch
            {
                SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
                SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
                SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
                SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
                _ => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),   // LeftBottom
            });
            canvas.DrawBitmap(source, 0, 0);
        }
        using var image = SKImage.FromBitmap(upright);
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 88);
        return jpeg.ToArray();
    }
}

using Recordum.Plugins.ExportEngine.Formatters;
using SkiaSharp;

namespace Recordum.Plugins.ExportEngine.Tests;

public sealed class PicturesTests
{
    /// <summary>Una foto larga 80 × 40, rossa a sinistra e blu a destra; con <paramref name="orientation"/> scrive il verso
    /// come fa una fotocamera, nei metadati e senza girare i pixel.</summary>
    private static byte[] Photo(byte? orientation = null)
    {
        using var bmp = new SKBitmap(80, 40);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Blue);
            using var red = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(0, 0, 40, 40, red);
        }
        using var image = SKImage.FromBitmap(bmp);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 95);
        var jpeg = data.ToArray();
        if (orientation is not { } o) return jpeg;
        byte[] exif = [0xFF, 0xE1, 0x00, 0x22, .. "Exif\0\0"u8, .. "MM\0*"u8, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, o, 0, 0, 0, 0, 0, 0];
        return [.. jpeg[..2], .. exif, .. jpeg[2..]];
    }

    [Fact]
    public void A_straight_photo_goes_in_as_it_is()
    {
        var photo = Photo();
        Assert.Same(photo, Pictures.Upright(photo));
    }

    [Fact]
    public void A_photo_taken_upright_stands_upright_on_the_page()
    {
        // Verso 6: il telefono in piedi. Un browser la gira da sé, il PDF la metteva coricata.
        using var turned = SKBitmap.Decode(Pictures.Upright(Photo(orientation: 6)));
        Assert.Equal((40, 80), (turned.Width, turned.Height));
        Assert.True(turned.GetPixel(20, 10) is { Red: > 200, Blue: < 60 }, "ciò che stava a sinistra sta in alto");
        Assert.True(turned.GetPixel(20, 70) is { Blue: > 200, Red: < 60 });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(700)]
    public void Half_a_photo_does_not_stop_the_export(int kept)
    {
        var cut = Photo()[..Math.Min(kept, Photo().Length)];
        var pdf = new PdfExportFormatter().Write(SampleModel.ReadBody(SampleModel.PhotoRef(), SampleModel.Photo(cut))).Document;
        Assert.Equal((byte)'%', pdf[0]);
    }

    /// <summary>L'inizio di un'immagine basta a riconoscerla, non a disegnarla: chi impagina non deve fermare l'intero diario per una
    /// foto arrivata a metà o rovinata nel mezzo, in nessun formato.</summary>
    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Webp)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    public void A_picture_cut_or_damaged_anywhere_does_not_stop_the_export(SKEncodedImageFormat format)
    {
        using var bmp = new SKBitmap(300, 200);
        var noise = new Random(7);
        for (var y = 0; y < bmp.Height; y++)
            for (var x = 0; x < bmp.Width; x++) bmp.SetPixel(x, y, new SKColor((uint)noise.Next() | 0xFF000000));
        using var image = SKImage.FromBitmap(bmp);
        using var data = image.Encode(format, 90);
        var whole = data.ToArray();
        var wrong = new List<string>();
        foreach (var share in new[] { 0.1, 0.3, 0.5, 0.7, 0.9, 0.99 })
        {
            var cut = whole[..(int)(whole.Length * share)];
            var damaged = whole.ToArray();
            for (var i = (int)(whole.Length * share); i < Math.Min(whole.Length, (int)(whole.Length * share) + 12); i++) damaged[i] ^= 0x5A;
            foreach (var (what, bytes) in new[] { ("tagliata", cut), ("guasta", damaged) })
                try
                {
                    Assert.Equal((byte)'%', new PdfExportFormatter().Write(SampleModel.ReadBody(SampleModel.PhotoRef(), SampleModel.Photo(bytes))).Document[0]);
                }
                catch (Exception ex) { wrong.Add($"{what} al {share:P0}: {ex.GetType().Name} {ex.Message.Split('\n')[0]}"); }
        }
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }
}

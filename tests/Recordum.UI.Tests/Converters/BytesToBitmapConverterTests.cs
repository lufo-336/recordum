using System.Globalization;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using FluentAssertions;
using Recordum.UI.Converters;
using Xunit;

namespace Recordum.UI.Tests.Converters;

/// <summary>Le miniature si decodificano a 160 px; il visore delle foto no: a tutto schermo una foto a 160 px è sgranata
/// (visto sul Galaxy il 2026-12-15). Il visore decodifica la foto intera, con un tetto alla larghezza per la memoria.</summary>
public class BytesToBitmapConverterTests
{
    private static byte[] Png(int width, int height)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
        using var stream = new MemoryStream();
        bitmap.Save(stream);
        return stream.ToArray();
    }

    private static Bitmap Convert(BytesToBitmapConverter converter, byte[] bytes) =>
        (Bitmap)converter.Convert(bytes, typeof(object), null, CultureInfo.InvariantCulture)!;

    [AvaloniaFact]
    public void Thumbnails_decode_at_160_pixels()
    {
        Convert(BytesToBitmapConverter.Instance, Png(1200, 900)).PixelSize.Width.Should().Be(160);
    }

    [AvaloniaFact]
    public void The_viewer_decodes_the_photo_at_full_size()
    {
        Convert(BytesToBitmapConverter.FullSize, Png(1200, 900)).PixelSize.Width.Should().Be(1200);
    }

    [AvaloniaFact]
    public void The_viewer_caps_very_wide_photos()
    {
        Convert(BytesToBitmapConverter.FullSize, Png(BytesToBitmapConverter.FullSizeMaxWidth + 400, 300))
            .PixelSize.Width.Should().Be(BytesToBitmapConverter.FullSizeMaxWidth);
    }

    [AvaloniaFact]
    public void Unreadable_bytes_give_null_in_both()
    {
        BytesToBitmapConverter.FullSize.Convert(new byte[] { 1, 2, 3 }, typeof(object), null, CultureInfo.InvariantCulture).Should().BeNull();
        BytesToBitmapConverter.Instance.Convert(null, typeof(object), null, CultureInfo.InvariantCulture).Should().BeNull();
    }
}

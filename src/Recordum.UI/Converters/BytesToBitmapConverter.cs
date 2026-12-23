using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace Recordum.UI.Converters;

/// <summary>I byte di una foto (dal database) in un <see cref="Bitmap"/>. <see cref="Instance"/> è per le miniature:
/// decodifica a 160 px di larghezza, così la miniatura non resta mai in memoria più grande di quanto si disegna.
/// <see cref="FullSize"/> è per il visore: la foto intera (l'import "consigliato" la porta già a 2048 px sul lato lungo),
/// con un tetto alla larghezza perché una foto conservata originale non riempia la memoria del telefono. Null o byte
/// illeggibili → null (la view mostra l'icona "foto non disponibile").</summary>
public sealed class BytesToBitmapConverter : IValueConverter
{
    public const int DecodeWidth = 160;

    /// <summary>Tetto del visore: più largo di qualunque schermo su cui gira l'app, ben sotto un originale da 50 MP.</summary>
    public const int FullSizeMaxWidth = 2560;

    public static readonly BytesToBitmapConverter Instance = new(fullSize: false);

    /// <summary>Per il visore delle foto: mai la miniatura allargata a tutto schermo (era sgranata, Galaxy 2026-12-15).</summary>
    public static readonly BytesToBitmapConverter FullSize = new(fullSize: true);

    private readonly bool _fullSize;

    private BytesToBitmapConverter(bool fullSize) => _fullSize = fullSize;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not byte[] { Length: > 0 } bytes) return null;
        try
        {
            using var stream = new MemoryStream(bytes);
            if (!_fullSize) return Bitmap.DecodeToWidth(stream, DecodeWidth);
            var bitmap = new Bitmap(stream);
            if (bitmap.PixelSize.Width <= FullSizeMaxWidth) return bitmap;
            bitmap.Dispose();
            stream.Position = 0;
            return Bitmap.DecodeToWidth(stream, FullSizeMaxWidth);
        }
#pragma warning disable CA1031 // una foto rotta non deve rompere la lista né il visore
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

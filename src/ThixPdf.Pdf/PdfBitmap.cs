using System.Runtime.InteropServices;
using SkiaSharp;

namespace ThixPdf.Pdf;

/// <summary>
/// A rendered page (or part of it): 32-bit BGRA, premultiplied alpha, rows top-down
/// (ready for an Avalonia WriteableBitmap with PixelFormat.Bgra8888 / AlphaFormat.Premul).
/// </summary>
public sealed class PdfBitmap
{
    public PdfBitmap(int width, int height, int stride, byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width <= 0 || height <= 0 || stride < width * 4 || pixels.Length < (long)stride * height)
        {
            throw new ArgumentException("Invalid bitmap dimensions.");
        }

        Width = width;
        Height = height;
        Stride = stride;
        Pixels = pixels;
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Bytes per row.</summary>
    public int Stride { get; }

    /// <summary>BGRA, premultiplied.</summary>
    public byte[] Pixels { get; }

    /// <summary>Returns the colour of one pixel (premultiplied values).</summary>
    public PdfColor GetPixel(int x, int y)
    {
        var offset = y * Stride + x * 4;
        return new PdfColor(Pixels[offset + 2], Pixels[offset + 1], Pixels[offset], Pixels[offset + 3]);
    }

    /// <summary>Encodes the bitmap as PNG.</summary>
    public byte[] EncodePng() => Encode(SKEncodedImageFormat.Png, 100);

    /// <summary>Encodes the bitmap as JPEG (transparent areas become black - render with an opaque background).</summary>
    public byte[] EncodeJpeg(int quality = 90) => Encode(SKEncodedImageFormat.Jpeg, Math.Clamp(quality, 1, 100));

    private byte[] Encode(SKEncodedImageFormat format, int quality)
    {
        var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var handle = GCHandle.Alloc(Pixels, GCHandleType.Pinned);
        try
        {
            using var pixmap = new SKPixmap(info, handle.AddrOfPinnedObject(), Stride);
            using var data = pixmap.Encode(format, quality)
                ?? throw new PdfException(T("Das Bild konnte nicht gespeichert werden.", "The image couldn’t be saved."));
            return data.ToArray();
        }
        finally
        {
            handle.Free();
        }
    }
}

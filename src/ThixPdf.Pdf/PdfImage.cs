using System.Buffers.Binary;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace ThixPdf.Pdf;

/// <summary>
/// An image to place into a PDF: either encoded bytes (PNG, JPEG, WebP, BMP, GIF … decoded with SkiaSharp) or raw BGRA pixels.
/// Plain RGB/grey JPEGs are embedded as they are (no re-compression).
/// </summary>
public sealed class PdfImage
{
    private readonly byte[]? _encoded;
    private readonly byte[]? _pixels;
    private readonly SKEncodedOrigin _origin;
    private DecodedImage? _decoded;

    private PdfImage(byte[] encoded, int width, int height, SKEncodedOrigin origin, bool isJpeg, double dpiX, double dpiY)
    {
        _encoded = encoded;
        _origin = origin;
        Width = width;
        Height = height;
        DpiX = dpiX;
        DpiY = dpiY;
        CanPassThroughJpeg = isJpeg && origin == SKEncodedOrigin.TopLeft && ImageHeaders.JpegComponentCount(encoded) is 1 or 3;
    }

    private PdfImage(byte[] pixels, int width, int height)
    {
        _pixels = pixels;
        Width = width;
        Height = height;
        DpiX = 96;
        DpiY = 96;
    }

    /// <summary>Width in pixels (after applying the EXIF orientation).</summary>
    public int Width { get; }

    /// <summary>Height in pixels (after applying the EXIF orientation).</summary>
    public int Height { get; }

    /// <summary>Horizontal resolution stored in the file (96 if unknown).</summary>
    public double DpiX { get; }

    /// <summary>Vertical resolution stored in the file (96 if unknown).</summary>
    public double DpiY { get; }

    internal bool CanPassThroughJpeg { get; }

    internal byte[]? EncodedData => _encoded;

    /// <summary>Creates an image from encoded bytes. Throws a <see cref="PdfException"/> if the data is no supported image.</summary>
    public static PdfImage FromEncoded(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var stream = new SKMemoryStream(data);
        using var codec = SKCodec.Create(stream) ?? throw new PdfException(T("Das Bild konnte nicht gelesen werden.", "The image couldn’t be read."));
        var width = codec.Info.Width;
        var height = codec.Info.Height;
        if (width <= 0 || height <= 0)
        {
            throw new PdfException(T("Das Bild konnte nicht gelesen werden.", "The image couldn’t be read."));
        }

        var origin = codec.EncodedOrigin;
        if (SwapsAxes(origin))
        {
            (width, height) = (height, width);
        }

        var (dpiX, dpiY) = ImageHeaders.ReadDpi(data);
        return new PdfImage(data, width, height, origin, codec.EncodedFormat == SKEncodedImageFormat.Jpeg, dpiX, dpiY);
    }

    /// <summary>Creates an image from BGRA pixels (rows top-down; stride 0 = width * 4).</summary>
    public static PdfImage FromBgra(int width, int height, byte[] pixels, int stride = 0, bool premultiplied = false)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        if (stride == 0)
        {
            stride = width * 4;
        }

        if (stride < width * 4 || pixels.Length < (long)stride * height)
        {
            throw new ArgumentException("The pixel buffer is too small.", nameof(pixels));
        }

        var copy = new byte[width * 4 * height];
        for (var y = 0; y < height; y++)
        {
            Buffer.BlockCopy(pixels, y * stride, copy, y * width * 4, width * 4);
        }

        if (premultiplied)
        {
            Unpremultiply(copy);
        }

        return new PdfImage(copy, width, height);
    }

    /// <summary>Decodes the pixels now (outside the PDFium lock) unless the JPEG data can be embedded as it is.</summary>
    internal void PrepareForEmbedding()
    {
        if (!CanPassThroughJpeg)
        {
            Decode();
        }
    }

    /// <summary>Decoded BGRA pixels, straight (non-premultiplied) alpha, orientation applied.</summary>
    internal DecodedImage Decode()
    {
        if (_decoded is not null)
        {
            return _decoded;
        }

        if (_pixels is not null)
        {
            _decoded = new DecodedImage(Width, Height, _pixels, HasTransparency(_pixels));
            return _decoded;
        }

        using var stream = new SKMemoryStream(_encoded!);
        using var codec = SKCodec.Create(stream) ?? throw new PdfException(T("Das Bild konnte nicht gelesen werden.", "The image couldn’t be read."));
        var sourceWidth = codec.Info.Width;
        var sourceHeight = codec.Info.Height;
        var info = new SKImageInfo(sourceWidth, sourceHeight, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        var raw = new byte[sourceWidth * 4 * sourceHeight];
        var handle = GCHandle.Alloc(raw, GCHandleType.Pinned);
        try
        {
            var result = codec.GetPixels(info, handle.AddrOfPinnedObject());
            if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput)
            {
                throw new PdfException(T("Das Bild konnte nicht gelesen werden.", "The image couldn’t be read."));
            }
        }
        finally
        {
            handle.Free();
        }

        var pixels = ApplyOrigin(raw, sourceWidth, sourceHeight, _origin);
        _decoded = new DecodedImage(Width, Height, pixels, HasTransparency(pixels));
        return _decoded;
    }

    private static bool SwapsAxes(SKEncodedOrigin origin)
    {
        return origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
    }

    /// <summary>Re-maps the pixels so that the image is upright (EXIF orientation).</summary>
    private static byte[] ApplyOrigin(byte[] source, int width, int height, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft)
        {
            return source;
        }

        var targetWidth = SwapsAxes(origin) ? height : width;
        var target = new byte[source.Length];
        var sourcePixels = MemoryMarshal.Cast<byte, uint>(source.AsSpan());
        var targetPixels = MemoryMarshal.Cast<byte, uint>(target.AsSpan());
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (tx, ty) = origin switch
                {
                    SKEncodedOrigin.TopRight => (width - 1 - x, y),
                    SKEncodedOrigin.BottomRight => (width - 1 - x, height - 1 - y),
                    SKEncodedOrigin.BottomLeft => (x, height - 1 - y),
                    SKEncodedOrigin.LeftTop => (y, x),
                    SKEncodedOrigin.RightTop => (height - 1 - y, x),
                    SKEncodedOrigin.RightBottom => (height - 1 - y, width - 1 - x),
                    SKEncodedOrigin.LeftBottom => (y, width - 1 - x),
                    _ => (x, y),
                };
                targetPixels[ty * targetWidth + tx] = sourcePixels[y * width + x];
            }
        }

        return target;
    }

    private static bool HasTransparency(byte[] bgra)
    {
        for (var i = 3; i < bgra.Length; i += 4)
        {
            if (bgra[i] != 255)
            {
                return true;
            }
        }

        return false;
    }

    private static void Unpremultiply(byte[] bgra)
    {
        for (var i = 0; i < bgra.Length; i += 4)
        {
            var alpha = bgra[i + 3];
            if (alpha is 0 or 255)
            {
                continue;
            }

            bgra[i] = (byte)Math.Min(255, bgra[i] * 255 / alpha);
            bgra[i + 1] = (byte)Math.Min(255, bgra[i + 1] * 255 / alpha);
            bgra[i + 2] = (byte)Math.Min(255, bgra[i + 2] * 255 / alpha);
        }
    }
}

/// <summary>Decoded image: BGRA, straight alpha, rows top-down, stride = width * 4.</summary>
internal sealed record DecodedImage(int Width, int Height, byte[] Pixels, bool HasAlpha);

/// <summary>Minimal header parsing for things SkiaSharp does not expose (resolution, JPEG component count).</summary>
internal static class ImageHeaders
{
    public static (double DpiX, double DpiY) ReadDpi(byte[] data)
    {
        try
        {
            if (data.Length > 20 && data[0] == 0xFF && data[1] == 0xD8)
            {
                return ReadJpegDpi(data) ?? (96, 96);
            }

            if (data.Length > 33 && data[0] == 0x89 && data[1] == (byte)'P' && data[2] == (byte)'N' && data[3] == (byte)'G')
            {
                return ReadPngDpi(data) ?? (96, 96);
            }
        }
        catch (Exception exception) when (exception is IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            // Malformed header: fall through to the default.
        }

        return (96, 96);
    }

    /// <summary>Number of colour components of a baseline/progressive JPEG (0 if unknown).</summary>
    public static int JpegComponentCount(byte[] data)
    {
        var position = 2;
        while (position + 9 < data.Length)
        {
            if (data[position] != 0xFF)
            {
                return 0;
            }

            var marker = data[position + 1];
            if (marker == 0xFF)
            {
                position++;
                continue;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(position + 2));
            var isStartOfFrame = marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;
            if (isStartOfFrame)
            {
                return data[position + 9];
            }

            if (marker == 0xDA)
            {
                return 0;
            }

            position += 2 + length;
        }

        return 0;
    }

    private static (double, double)? ReadJpegDpi(byte[] data)
    {
        var position = 2;
        while (position + 16 < data.Length && data[position] == 0xFF)
        {
            var marker = data[position + 1];
            var length = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(position + 2));
            if (marker == 0xE0 && data[position + 4] == (byte)'J' && data[position + 5] == (byte)'F' && data[position + 6] == (byte)'I' && data[position + 7] == (byte)'F')
            {
                var units = data[position + 11];
                var x = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(position + 12));
                var y = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(position + 14));
                return Plausible(units switch
                {
                    1 => (x, y),
                    2 => (x * 2.54, y * 2.54),
                    _ => (0, 0),
                });
            }

            if (marker == 0xDA)
            {
                break;
            }

            position += 2 + length;
        }

        return null;
    }

    private static (double, double)? ReadPngDpi(byte[] data)
    {
        var position = 8;
        while (position + 12 <= data.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position));
            var type = System.Text.Encoding.ASCII.GetString(data, position + 4, 4);
            if (type == "pHYs" && length >= 9)
            {
                var x = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position + 8));
                var y = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position + 12));
                var unit = data[position + 16];
                return unit == 1 ? Plausible((x * 0.0254, y * 0.0254)) : null;
            }

            if (type is "IDAT" or "IEND")
            {
                break;
            }

            position += 12 + length;
        }

        return null;
    }

    private static (double, double)? Plausible((double X, double Y) dpi)
    {
        return dpi.X is >= 10 and <= 4800 && dpi.Y is >= 10 and <= 4800 ? dpi : null;
    }
}

using System.Runtime.InteropServices;
using System.Text;

namespace ThixPdf.Pdf.Native;

/// <summary>Helpers for PDFium's "call once for the size, call again for the data" string getters.</summary>
internal static unsafe class NativeStrings
{
    /// <summary>A getter that writes UTF-16LE (with terminator) into a byte buffer and returns the needed size in bytes.</summary>
    public delegate CULong Utf16Getter(void* buffer, CULong length);

    /// <summary>A getter that writes a NUL-terminated byte string and returns the needed size in bytes.</summary>
    public delegate CULong ByteGetter(byte* buffer, CULong length);

    public static string ReadUtf16(Utf16Getter getter)
    {
        var size = (int)Math.Min(getter(null, new CULong(0)).Value, int.MaxValue);
        if (size <= 2)
        {
            return string.Empty;
        }

        var buffer = new byte[size];
        fixed (byte* pointer = buffer)
        {
            var written = (int)Math.Min(getter(pointer, new CULong((uint)size)).Value, (ulong)size);
            return DecodeUtf16(buffer.AsSpan(0, written));
        }
    }

    public static string ReadBytes(ByteGetter getter, Encoding encoding)
    {
        var size = (int)Math.Min(getter(null, new CULong(0)).Value, int.MaxValue);
        if (size <= 1)
        {
            return string.Empty;
        }

        var buffer = new byte[size];
        fixed (byte* pointer = buffer)
        {
            var written = (int)Math.Min(getter(pointer, new CULong((uint)size)).Value, (ulong)size);
            var span = buffer.AsSpan(0, written);
            var terminator = span.IndexOf((byte)0);
            if (terminator >= 0)
            {
                span = span[..terminator];
            }

            return encoding.GetString(span);
        }
    }

    public static string DecodeUtf16(ReadOnlySpan<byte> bytes)
    {
        var text = Encoding.Unicode.GetString(bytes);
        var terminator = text.IndexOf('\0');
        return terminator >= 0 ? text[..terminator] : text;
    }

    /// <summary>Allocates a NUL-terminated UTF-16 copy of <paramref name="text"/> in native memory.</summary>
    public static ushort* AllocUtf16(string text)
    {
        var pointer = (ushort*)NativeMemory.Alloc((nuint)(text.Length + 1), sizeof(ushort));
        for (var i = 0; i < text.Length; i++)
        {
            pointer[i] = text[i];
        }

        pointer[text.Length] = 0;
        return pointer;
    }
}

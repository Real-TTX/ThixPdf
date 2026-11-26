using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

/// <summary>FPDF_FILEWRITE / FPDF_FILEACCESS implementations over managed buffers.</summary>
internal static unsafe class NativeIo
{
    /// <summary>Saves a document into a byte array. Must be called under the PDFium lock.</summary>
    public static byte[]? SaveDocument(nint document, uint flags)
    {
        var output = new MemoryStream();
        var handle = GCHandle.Alloc(output);
        try
        {
            var writer = new FpdfFileWrite
            {
                Version = 1,
                WriteBlock = (nint)(delegate* unmanaged[Cdecl]<FpdfFileWrite*, void*, CULong, int>)&WriteBlock,
                Context = GCHandle.ToIntPtr(handle),
            };
            var ok = PdfiumNative.FPDF_SaveAsCopy(document, &writer, new CULong(flags)) != 0;
            return ok ? output.ToArray() : null;
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>Loads JPEG data into an image object without re-compressing it.</summary>
    public static bool LoadJpegInline(nint imageObject, byte[] jpeg)
    {
        var handle = GCHandle.Alloc(jpeg);
        try
        {
            var access = new FpdfFileAccess
            {
                FileLength = new CULong((uint)jpeg.Length),
                GetBlock = (nint)(delegate* unmanaged[Cdecl]<void*, CULong, byte*, CULong, int>)&GetBlock,
                Param = GCHandle.ToIntPtr(handle),
            };
            return PdfiumNative.FPDFImageObj_LoadJpegFileInline(null, 0, imageObject, &access) != 0;
        }
        finally
        {
            handle.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int WriteBlock(FpdfFileWrite* self, void* data, CULong size)
    {
        try
        {
            if (GCHandle.FromIntPtr(self->Context).Target is not MemoryStream output)
            {
                return 0;
            }

            var remaining = size.Value;
            var source = (byte*)data;
            while (remaining > 0)
            {
                var chunk = (int)Math.Min(remaining, int.MaxValue);
                output.Write(new ReadOnlySpan<byte>(source, chunk));
                source += chunk;
                remaining -= (nuint)chunk;
            }

            return 1;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int GetBlock(void* param, CULong position, byte* buffer, CULong size)
    {
        try
        {
            if (GCHandle.FromIntPtr((nint)param).Target is not byte[] data)
            {
                return 0;
            }

            var start = position.Value;
            var length = size.Value;
            if (start + length > (nuint)data.Length)
            {
                return 0;
            }

            new ReadOnlySpan<byte>(data, (int)start, (int)length).CopyTo(new Span<byte>(buffer, (int)length));
            return 1;
        }
        catch (Exception)
        {
            return 0;
        }
    }
}

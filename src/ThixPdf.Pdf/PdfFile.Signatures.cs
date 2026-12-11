using System.Formats.Asn1;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using ThixPdf.Pdf.Internal;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

public sealed unsafe partial class PdfFile
{
    /// <summary>
    /// The digital signatures of the document (read-only; empty signature fields are none). <see cref="PdfSignatureInfo.IsIntact"/> checks the
    /// cryptographic integrity of the signed byte range of the bytes the document was opened from.
    /// </summary>
    public IReadOnlyList<PdfSignatureInfo> GetSignatures()
    {
        using var scope = Enter();
        var count = PdfiumNative.FPDF_GetSignatureCount(_document);
        var result = new List<PdfSignatureInfo>();
        for (var i = 0; i < count; i++)
        {
            var signature = PdfiumNative.FPDF_GetSignatureObject(_document, i);
            if (signature == 0 || !HasSignatureContents(signature))
            {
                continue; // an empty signature field: nobody signed it yet
            }

            var reason = NativeStrings.ReadUtf16((buffer, length) => PdfiumNative.FPDFSignatureObj_GetReason(signature, buffer, length));
            var time = ReadAscii((buffer, length) => PdfiumNative.FPDFSignatureObj_GetTime(signature, buffer, length));
            var subFilter = ReadAscii((buffer, length) => PdfiumNative.FPDFSignatureObj_GetSubFilter(signature, buffer, length));
            var contents = ReadSignatureContents(signature);
            var byteRange = ReadByteRange(signature);
            var (signer, intact) = VerifySignature(contents, byteRange);
            var coversAll = byteRange.Length >= 4 && _data != null
                && (ulong)byteRange[^2] + (ulong)byteRange[^1] == _dataLength;
            result.Add(new PdfSignatureInfo
            {
                Index = i,
                Reason = NullIfEmpty(reason),
                Time = PdfDateFormat.Parse(time),
                SubFilter = NullIfEmpty(subFilter),
                SignerName = signer,
                IsIntact = intact,
                CoversWholeDocument = coversAll,
            });
        }

        return result;
    }

    /// <summary>True when a signature field carries a signature (its /Contents are not empty).</summary>
    private static bool HasSignatureContents(nint signature) => PdfiumNative.FPDFSignatureObj_GetContents(signature, null, new CULong(0)).Value > 0;

    private static byte[] ReadSignatureContents(nint signature)
    {
        var size = (int)Math.Min(PdfiumNative.FPDFSignatureObj_GetContents(signature, null, new CULong(0)).Value, int.MaxValue);
        if (size <= 0)
        {
            return [];
        }

        var buffer = new byte[size];
        fixed (byte* pointer = buffer)
        {
            PdfiumNative.FPDFSignatureObj_GetContents(signature, pointer, new CULong((uint)size));
        }

        return buffer;
    }

    private static int[] ReadByteRange(nint signature)
    {
        var count = (int)Math.Min(PdfiumNative.FPDFSignatureObj_GetByteRange(signature, null, new CULong(0)).Value, 64);
        if (count <= 0)
        {
            return [];
        }

        var buffer = new int[count];
        fixed (int* pointer = buffer)
        {
            PdfiumNative.FPDFSignatureObj_GetByteRange(signature, pointer, new CULong((uint)count));
        }

        return buffer;
    }

    /// <summary>Decodes the PKCS#7 data and checks it against the signed byte ranges of the loaded bytes.</summary>
    private (string? Signer, bool? Intact) VerifySignature(byte[] contents, int[] byteRange)
    {
        if (contents.Length == 0)
        {
            return (null, null);
        }

        byte[] der;
        try
        {
            // /Contents is padded with zeros; keep exactly the outer DER element.
            AsnDecoder.ReadEncodedValue(contents, AsnEncodingRules.BER, out _, out _, out var consumed);
            der = contents.AsSpan(0, consumed).ToArray();
        }
        catch (AsnContentException)
        {
            return (null, null);
        }

        string? signer = null;
        try
        {
            var probe = new SignedCms();
            probe.Decode(der);
            var certificate = probe.SignerInfos.Count > 0 ? probe.SignerInfos[0].Certificate : null;
            signer = certificate?.GetNameInfo(X509NameType.SimpleName, false);
        }
        catch (CryptographicException)
        {
            return (null, null);
        }

        var signedData = CollectSignedBytes(byteRange);
        if (signedData is null)
        {
            return (signer, null);
        }

        try
        {
            var cms = new SignedCms(new ContentInfo(signedData), detached: true);
            cms.Decode(der);
            cms.CheckSignature(verifySignatureOnly: true);
            return (signer, true);
        }
        catch (CryptographicException)
        {
            return (signer, false);
        }
    }

    private byte[]? CollectSignedBytes(int[] byteRange)
    {
        if (_data == null || byteRange.Length < 2 || byteRange.Length % 2 != 0)
        {
            return null;
        }

        var total = 0L;
        for (var i = 0; i < byteRange.Length; i += 2)
        {
            var start = (long)byteRange[i];
            var length = (long)byteRange[i + 1];
            if (start < 0 || length < 0 || start + length > (long)_dataLength)
            {
                return null;
            }

            total += length;
        }

        if (total > int.MaxValue)
        {
            return null;
        }

        var result = new byte[total];
        var offset = 0;
        for (var i = 0; i < byteRange.Length; i += 2)
        {
            var span = new ReadOnlySpan<byte>(_data + byteRange[i], byteRange[i + 1]);
            span.CopyTo(result.AsSpan(offset));
            offset += span.Length;
        }

        return result;
    }
}

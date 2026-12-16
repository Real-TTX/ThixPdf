using System.Runtime.InteropServices;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf.Internal;

/// <summary>
/// Reading and writing marked content of page objects (PDFium content marks). Objects that share one mark item and follow each other are written
/// inside one BDC … EMC, so the parameters of an element are stored once. Must be called under the PDFium lock.
/// </summary>
internal static unsafe class ContentMarks
{
    /// <summary>The tag of ThixPdf's elements: /ThixPdf &lt;&lt; /Id (…) /Kind (…) /Data (JSON) &gt;&gt; BDC.</summary>
    public const string ElementTag = "ThixPdf";

    public const string ArtifactTag = "Artifact";

    public const string IdKey = "Id";

    public const string KindKey = "Kind";

    public const string DataKey = "Data";

    public const string SubtypeKey = "Subtype";

    /// <summary>The first mark of <paramref name="pageObject"/> with the tag <paramref name="name"/>, or 0.</summary>
    public static nint Find(nint pageObject, string name)
    {
        var count = PdfiumNative.FPDFPageObj_CountMarks(pageObject);
        for (var i = 0; i < count; i++)
        {
            var mark = PdfiumNative.FPDFPageObj_GetMark(pageObject, new CULong((uint)i));
            if (mark != 0 && NameEquals(mark, name))
            {
                return mark;
            }
        }

        return 0;
    }

    /// <summary>The first mark named <paramref name="name"/> whose parameter <paramref name="key"/> is a string or a name, with that type; (0, 0) if none.</summary>
    public static (nint Mark, int Type) FindWithParameter(nint pageObject, string name, string key)
    {
        var count = PdfiumNative.FPDFPageObj_CountMarks(pageObject);
        for (var i = 0; i < count; i++)
        {
            var mark = PdfiumNative.FPDFPageObj_GetMark(pageObject, new CULong((uint)i));
            if (mark == 0 || !NameEquals(mark, name))
            {
                continue;
            }

            var type = ParamType(mark, key);
            if (type is PdfiumNative.ObjectTypeString or PdfiumNative.ObjectTypeName)
            {
                return (mark, type);
            }
        }

        return (0, 0);
    }

    /// <summary>A string parameter of a mark (null if it is missing or no string).</summary>
    public static string? ReadString(nint mark, string key)
    {
        CULong length;
        if (PdfiumNative.FPDFPageObjMark_GetParamStringValue(mark, key, null, new CULong(0), &length) == 0 || length.Value > int.MaxValue)
        {
            return null;
        }

        var size = (int)length.Value;
        if (size <= 2)
        {
            return string.Empty;
        }

        var buffer = new byte[size];
        fixed (byte* pointer = buffer)
        {
            if (PdfiumNative.FPDFPageObjMark_GetParamStringValue(mark, key, pointer, new CULong((uint)size), &length) == 0)
            {
                return null;
            }
        }

        return NativeStrings.DecodeUtf16(buffer);
    }

    /// <summary>The PDF object type of a parameter (<see cref="PdfiumNative.ObjectTypeString"/>, <see cref="PdfiumNative.ObjectTypeName"/> …).</summary>
    public static int ParamType(nint mark, string key) => PdfiumNative.FPDFPageObjMark_GetParamValueType(mark, key);

    /// <summary>Adds a new mark with string parameters (ASCII values) to the object; returns the mark.</summary>
    public static nint Add(nint document, nint pageObject, string name, params (string Key, string Value)[] parameters)
    {
        var mark = PdfiumNative.FPDFPageObj_AddMark(pageObject, name);
        if (mark == 0)
        {
            throw new PdfException(T("Der Inhalt konnte nicht gekennzeichnet werden.", "The content couldn’t be marked."));
        }

        foreach (var (key, value) in parameters)
        {
            if (PdfiumNative.FPDFPageObjMark_SetStringParam(document, pageObject, mark, key, value) == 0)
            {
                throw new PdfException(T("Der Inhalt konnte nicht gekennzeichnet werden.", "The content couldn’t be marked."));
            }
        }

        return mark;
    }

    /// <summary>Gives the object a mark another object already has (one BDC … EMC for consecutive objects).</summary>
    public static void Share(nint pageObject, nint mark)
    {
        if (PdfiumNative.FPDFPageObj_AddExistingMark(pageObject, mark) == 0)
        {
            throw new PdfException(T("Der Inhalt konnte nicht gekennzeichnet werden.", "The content couldn’t be marked."));
        }
    }

    /// <summary>Changes a string parameter of a mark (through one object that carries it).</summary>
    public static void SetString(nint document, nint pageObject, nint mark, string key, string value)
    {
        if (PdfiumNative.FPDFPageObjMark_SetStringParam(document, pageObject, mark, key, value) == 0)
        {
            throw new PdfException(T("Der Inhalt konnte nicht gekennzeichnet werden.", "The content couldn’t be marked."));
        }
    }

    private static bool NameEquals(nint mark, string name)
    {
        CULong length;
        if (PdfiumNative.FPDFPageObjMark_GetName(mark, null, new CULong(0), &length) == 0)
        {
            return false;
        }

        // UTF-16LE with terminator.
        if ((long)length.Value != (name.Length + 1) * 2L)
        {
            return false;
        }

        var buffer = stackalloc char[name.Length + 1];
        if (PdfiumNative.FPDFPageObjMark_GetName(mark, buffer, length, &length) == 0)
        {
            return false;
        }

        return new ReadOnlySpan<char>(buffer, name.Length).SequenceEqual(name);
    }
}

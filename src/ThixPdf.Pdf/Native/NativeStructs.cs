using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

// Structures mirrored from the PDFium public headers (layout must match exactly).

[StructLayout(LayoutKind.Sequential)]
internal struct FsRectF
{
    public float Left;
    public float Top;
    public float Right;
    public float Bottom;

    public FsRectF(float left, float top, float right, float bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct FsPointF
{
    public float X;
    public float Y;

    public FsPointF(float x, float y)
    {
        X = x;
        Y = y;
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct FsSizeF
{
    public float Width;
    public float Height;
}

[StructLayout(LayoutKind.Sequential)]
internal struct FsQuadPointsF
{
    public float X1;
    public float Y1;
    public float X2;
    public float Y2;
    public float X3;
    public float Y3;
    public float X4;
    public float Y4;
}

[StructLayout(LayoutKind.Sequential)]
internal struct FsMatrix
{
    public float A;
    public float B;
    public float C;
    public float D;
    public float E;
    public float F;

    public FsMatrix(float a, float b, float c, float d, float e, float f)
    {
        A = a;
        B = b;
        C = c;
        D = d;
        E = e;
        F = f;
    }
}

/// <summary>FPDF_LIBRARY_CONFIG (version 2).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct FpdfLibraryConfig
{
    public int Version;
    public byte** UserFontPaths;
    public void* Isolate;
    public uint V8EmbedderSlot;
}

/// <summary>FPDF_FILEWRITE followed by a private context slot (PDFium passes the struct pointer back to us).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FpdfFileWrite
{
    public int Version;
    public nint WriteBlock;
    public nint Context;
}

/// <summary>FPDF_FILEACCESS.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FpdfFileAccess
{
    public CULong FileLength;
    public nint GetBlock;
    public nint Param;
}

/// <summary>FPDF_SYSTEMTIME.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FpdfSystemTime
{
    public ushort Year;
    public ushort Month;
    public ushort DayOfWeek;
    public ushort Day;
    public ushort Hour;
    public ushort Minute;
    public ushort Second;
    public ushort Milliseconds;
}

/// <summary>FPDF_FORMFILLINFO (version 2). All members are function pointers except the noted ones.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FpdfFormFillInfo
{
    public int Version;
    public nint Release;
    public nint Invalidate;
    public nint OutputSelectedRect;
    public nint SetCursor;
    public nint SetTimer;
    public nint KillTimer;
    public nint GetLocalTime;
    public nint OnChange;
    public nint GetPage;
    public nint GetCurrentPage;
    public nint GetRotation;
    public nint ExecuteNamedAction;
    public nint SetTextFieldFocus;
    public nint DoUriAction;
    public nint DoGoToAction;
    public nint JsPlatform;          // IPDF_JSPLATFORM*, not a callback
    public int XfaDisabled;          // FPDF_BOOL, not a callback
    public nint DisplayCaret;
    public nint GetCurrentPageIndex;
    public nint SetCurrentPage;
    public nint GotoUrl;
    public nint GetPageViewRect;
    public nint PageEvent;
    public nint PopupMenu;
    public nint OpenFile;
    public nint EmailTo;
    public nint UploadTo;
    public nint GetPlatform;
    public nint GetLanguage;
    public nint DownloadFromUrl;
    public nint PostRequestUrl;
    public nint PutRequestUrl;
    public nint OnFocusChange;
    public nint DoUriActionWithKeyboardModifier;
}

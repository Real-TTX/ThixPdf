using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

/// <summary>
/// The FPDF_FORMFILLINFO callbacks. The engine has no UI inside PDFium, so almost all of them are no-ops;
/// FFI_GetPage hands out the cached page of the owning <see cref="PdfFile"/>.
/// </summary>
internal static unsafe class FormFillCallbacks
{
    private static readonly ConcurrentDictionary<nint, WeakReference<PdfFile>> Owners = new();

    /// <summary>Allocates a complete version-2 FPDF_FORMFILLINFO in native memory.</summary>
    public static FpdfFormFillInfo* Create(PdfFile owner)
    {
        var info = (FpdfFormFillInfo*)NativeMemory.AllocZeroed((nuint)sizeof(FpdfFormFillInfo));
        info->Version = 2;
        info->Release = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, void>)&Release;
        info->Invalidate = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, double, double, double, double, void>)&Invalidate;
        info->OutputSelectedRect = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, double, double, double, double, void>)&OutputSelectedRect;
        info->SetCursor = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, int, void>)&SetCursor;
        info->SetTimer = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, int, nint, int>)&SetTimer;
        info->KillTimer = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, int, void>)&KillTimer;
        info->GetLocalTime = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, FpdfSystemTime>)&GetLocalTime;
        info->OnChange = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, void>)&OnChange;
        info->GetPage = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, int, nint>)&GetPage;
        info->GetCurrentPage = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, nint>)&GetCurrentPage;
        info->GetRotation = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, int>)&GetRotation;
        info->ExecuteNamedAction = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, byte*, void>)&ExecuteNamedAction;
        info->SetTextFieldFocus = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, ushort*, CULong, int, void>)&SetTextFieldFocus;
        info->DoUriAction = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, byte*, void>)&DoUriAction;
        info->DoGoToAction = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, int, int, float*, int, void>)&DoGoToAction;
        info->JsPlatform = 0;
        info->XfaDisabled = 1;
        info->DisplayCaret = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, int, double, double, double, double, void>)&DisplayCaret;
        info->GetCurrentPageIndex = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, int>)&GetCurrentPageIndex;
        info->SetCurrentPage = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, int, void>)&SetCurrentPage;
        info->GotoUrl = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, ushort*, void>)&GotoUrl;
        info->GetPageViewRect = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, double*, double*, double*, double*, void>)&GetPageViewRect;
        info->PageEvent = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, int, CULong, void>)&PageEvent;
        info->PopupMenu = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, nint, int, float, float, int>)&PopupMenu;
        info->OpenFile = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, int, ushort*, byte*, nint>)&OpenFile;
        info->EmailTo = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, ushort*, ushort*, ushort*, ushort*, ushort*, void>)&EmailTo;
        info->UploadTo = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, int, ushort*, void>)&UploadTo;
        info->GetPlatform = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, void*, int, int>)&GetPlatform;
        info->GetLanguage = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, void*, int, int>)&GetLanguage;
        info->DownloadFromUrl = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, ushort*, nint>)&DownloadFromUrl;
        info->PostRequestUrl = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, ushort*, ushort*, ushort*, ushort*, ushort*, nint, int>)&PostRequestUrl;
        info->PutRequestUrl = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, ushort*, ushort*, ushort*, int>)&PutRequestUrl;
        info->OnFocusChange = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, nint, int, void>)&OnFocusChange;
        info->DoUriActionWithKeyboardModifier = (nint)(delegate* unmanaged[Cdecl]<FpdfFormFillInfo*, byte*, int, void>)&DoUriActionWithKeyboardModifier;
        Owners[(nint)info] = new WeakReference<PdfFile>(owner);
        return info;
    }

    public static void Free(FpdfFormFillInfo* info)
    {
        if (info == null)
        {
            return;
        }

        Owners.TryRemove((nint)info, out _);
        NativeMemory.Free(info);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Release(FpdfFormFillInfo* info)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Invalidate(FpdfFormFillInfo* info, nint page, double left, double top, double right, double bottom)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OutputSelectedRect(FpdfFormFillInfo* info, nint page, double left, double top, double right, double bottom)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void SetCursor(FpdfFormFillInfo* info, int cursorType)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int SetTimer(FpdfFormFillInfo* info, int elapse, nint timerFunction) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void KillTimer(FpdfFormFillInfo* info, int timerId)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static FpdfSystemTime GetLocalTime(FpdfFormFillInfo* info)
    {
        var now = DateTime.Now;
        return new FpdfSystemTime
        {
            Year = (ushort)now.Year,
            Month = (ushort)now.Month,
            DayOfWeek = (ushort)now.DayOfWeek,
            Day = (ushort)now.Day,
            Hour = (ushort)now.Hour,
            Minute = (ushort)now.Minute,
            Second = (ushort)now.Second,
            Milliseconds = (ushort)now.Millisecond,
        };
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnChange(FpdfFormFillInfo* info)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint GetPage(FpdfFormFillInfo* info, nint document, int pageIndex)
    {
        try
        {
            if (Owners.TryGetValue((nint)info, out var reference) && reference.TryGetTarget(out var owner))
            {
                return owner.GetPageForFormCallback(pageIndex);
            }
        }
        catch (Exception)
        {
            // Never let an exception cross the native boundary.
        }

        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint GetCurrentPage(FpdfFormFillInfo* info, nint document) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int GetRotation(FpdfFormFillInfo* info, nint page) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void ExecuteNamedAction(FpdfFormFillInfo* info, byte* namedAction)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void SetTextFieldFocus(FpdfFormFillInfo* info, ushort* value, CULong valueLength, int isFocus)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void DoUriAction(FpdfFormFillInfo* info, byte* uri)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void DoGoToAction(FpdfFormFillInfo* info, int pageIndex, int zoomMode, float* positions, int positionCount)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void DisplayCaret(FpdfFormFillInfo* info, nint page, int visible, double left, double top, double right, double bottom)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int GetCurrentPageIndex(FpdfFormFillInfo* info, nint document) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void SetCurrentPage(FpdfFormFillInfo* info, nint document, int pageIndex)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void GotoUrl(FpdfFormFillInfo* info, nint document, ushort* url)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void GetPageViewRect(FpdfFormFillInfo* info, nint page, double* left, double* top, double* right, double* bottom)
    {
        if (left != null)
        {
            *left = 0;
        }

        if (top != null)
        {
            *top = 0;
        }

        if (right != null)
        {
            *right = 0;
        }

        if (bottom != null)
        {
            *bottom = 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void PageEvent(FpdfFormFillInfo* info, int pageCount, CULong eventType)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int PopupMenu(FpdfFormFillInfo* info, nint page, nint widget, int menuFlag, float x, float y) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint OpenFile(FpdfFormFillInfo* info, int fileFlag, ushort* url, byte* mode) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void EmailTo(FpdfFormFillInfo* info, nint fileHandler, ushort* to, ushort* subject, ushort* cc, ushort* bcc, ushort* message)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void UploadTo(FpdfFormFillInfo* info, nint fileHandler, int fileFlag, ushort* uploadTo)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int GetPlatform(FpdfFormFillInfo* info, void* platform, int length) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int GetLanguage(FpdfFormFillInfo* info, void* language, int length) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint DownloadFromUrl(FpdfFormFillInfo* info, ushort* url) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int PostRequestUrl(FpdfFormFillInfo* info, ushort* url, ushort* data, ushort* contentType, ushort* encode, ushort* header, nint response) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int PutRequestUrl(FpdfFormFillInfo* info, ushort* url, ushort* data, ushort* encode) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnFocusChange(FpdfFormFillInfo* info, nint annotation, int pageIndex)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void DoUriActionWithKeyboardModifier(FpdfFormFillInfo* info, byte* uri, int modifiers)
    {
    }
}

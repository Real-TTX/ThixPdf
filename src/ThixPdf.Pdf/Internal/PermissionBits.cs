namespace ThixPdf.Pdf.Internal;

/// <summary>Maps the /P bits of the standard security handler (ISO 32000, table 22) to <see cref="PdfPermissions"/>.</summary>
internal static class PermissionBits
{
    private const uint Print = 1 << 2;
    private const uint Modify = 1 << 3;
    private const uint Copy = 1 << 4;
    private const uint Annotate = 1 << 5;
    private const uint FillForms = 1 << 8;
    private const uint Accessibility = 1 << 9;
    private const uint Assemble = 1 << 10;
    private const uint PrintHighQuality = 1 << 11;

    public static PdfPermissions FromPdf(uint bits)
    {
        var result = PdfPermissions.None;
        if ((bits & Print) != 0)
        {
            result |= PdfPermissions.Print;
        }

        if ((bits & PrintHighQuality) != 0)
        {
            result |= PdfPermissions.PrintHighQuality;
        }

        if ((bits & Modify) != 0)
        {
            result |= PdfPermissions.Modify;
        }

        if ((bits & Copy) != 0)
        {
            result |= PdfPermissions.CopyContent;
        }

        if ((bits & Annotate) != 0)
        {
            result |= PdfPermissions.Annotate;
        }

        if ((bits & FillForms) != 0)
        {
            result |= PdfPermissions.FillForms;
        }

        if ((bits & Accessibility) != 0)
        {
            result |= PdfPermissions.ExtractForAccessibility;
        }

        if ((bits & Assemble) != 0)
        {
            result |= PdfPermissions.Assemble;
        }

        return result;
    }
}

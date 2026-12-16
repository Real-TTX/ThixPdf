namespace ThixPdf.Pdf;

/// <summary>Base class of all engine errors. Messages are German and may be shown to the user.</summary>
public class PdfException : Exception
{
    public PdfException(string message)
        : base(message)
    {
    }

    public PdfException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>The document is password protected and no or a wrong password was given.</summary>
public sealed class PdfPasswordException : PdfException
{
    public static string PasswordRequiredMessage => T("Dieses PDF ist mit einem Kennwort geschützt.", "This PDF is protected with a password.");
    public static string WrongPasswordMessage => T("Das Kennwort ist falsch.", "The password is wrong.");

    public PdfPasswordException(bool isWrongPassword)
        : base(isWrongPassword ? WrongPasswordMessage : PasswordRequiredMessage)
    {
        IsWrongPassword = isWrongPassword;
    }

    /// <summary>True if a password was given but it is wrong; false if a password is required.</summary>
    public bool IsWrongPassword { get; }
}

/// <summary>The data is not a valid PDF or is damaged.</summary>
public sealed class PdfFormatException : PdfException
{
    public static string DefaultMessage => T("Die Datei ist kein gültiges PDF oder beschädigt.", "The file is not a valid PDF or is damaged.");

    public PdfFormatException()
        : base(DefaultMessage)
    {
    }

    public PdfFormatException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

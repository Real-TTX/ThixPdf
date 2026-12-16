using ThixPdf.Core.Models;

namespace ThixPdf.Core.Documents;

/// <summary>
/// The rules of a document password ("Mit Kennwort schützen", Schützen › Kennwort): the checks of a new password, the fields of their
/// errors and the texts. The PDF itself is encrypted by the engine (AES-256); the password lives in memory only.
/// </summary>
public static class DocumentPassword
{
    /// <summary>The field of the errors about the password (<see cref="BusinessException.Field"/>).</summary>
    public const string PasswordField = "Password";

    /// <summary>The field of the repeated password ("Kennwort bestätigen").</summary>
    public const string ConfirmationField = "PasswordConfirmation";

    /// <summary>The longest password (AES-256 of PDF 2.0 takes 127 bytes of UTF-8; a few more characters are refused in words).</summary>
    public const int MaxPasswordLength = 127;

    internal static string TooLongText => T("Das Kennwort darf höchstens 127 Zeichen lang sein.", "The password can be at most 127 characters long.");

    internal static string EmptyText => T("Bitte geben Sie ein Kennwort ein.", "Please enter a password.");

    internal static string MismatchText => T("Die Kennwörter stimmen nicht überein.", "The passwords don’t match.");

    /// <summary>
    /// Checks a new password: <paramref name="password"/> typed twice; empty removes the protection of a document that has one
    /// (<paramref name="hasPassword"/>), else it is refused. Returns the password to set, null = none.
    /// </summary>
    public static string? CheckNewPassword(string? password, string? confirmation, bool hasPassword)
    {
        password ??= "";
        confirmation ??= "";
        if (password.Length == 0 && confirmation.Length == 0)
        {
            return hasPassword ? null : throw new BusinessException(EmptyText, PasswordField);
        }

        CheckLength(password);
        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            throw new BusinessException(MismatchText, ConfirmationField);
        }

        return password;
    }

    /// <summary>Refuses a password longer than <see cref="MaxPasswordLength"/> (in UTF-8 bytes, as PDF counts it).</summary>
    public static void CheckLength(string password)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(password) > MaxPasswordLength)
        {
            throw new BusinessException(TooLongText, PasswordField);
        }
    }
}

/// <summary>
/// The file is protected with a password and was read without one: the UI asks for it (DocumentPasswordDialog) and reads again.
/// <see cref="FileName"/> is the name the person knows the file by ("Vertrag.pdf").
/// </summary>
public sealed class PasswordRequiredException(string fileName)
    : BusinessException(F("„{0}“ ist mit einem Kennwort geschützt.", "“{0}” is protected with a password.", fileName), DocumentPassword.PasswordField)
{
    public string FileName { get; } = fileName;
}

/// <summary>The password does not open the protected document. Nothing else is tried.</summary>
public sealed class WrongPasswordException() : BusinessException(Text, DocumentPassword.PasswordField)
{
    public static string Text => T("Das Kennwort ist falsch. Achten Sie auf Groß- und Kleinschreibung.", "The password is wrong. Check upper and lower case.");
}

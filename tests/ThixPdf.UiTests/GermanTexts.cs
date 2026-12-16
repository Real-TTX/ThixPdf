using System.Globalization;
using System.Runtime.CompilerServices;
using ThixPdf;

namespace ThixPdf.UiTests;

/// <summary>
/// The windows of the tests speak German, on a German computer and on the English runners of CI alike (MatDesign docs/LANGUAGES.md, section 6): the language is applied here and
/// again by DocumentApplication.Initialize when the test app starts, which would otherwise follow the system. <c>THIXPDF_TEST_SYSTEM_CULTURE=en-US</c> plays the UI language of an
/// English runner on any computer (the formats stay de-DE). LanguageTests switches on its own.
/// </summary>
internal static class GermanTexts
{
    [ModuleInitializer]
    internal static void Pin()
    {
        if (Environment.GetEnvironmentVariable("THIXPDF_TEST_SYSTEM_CULTURE") is { Length: > 0 } system)
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(system);
        }

        // the formats of the tests are German whatever the runner has (a German program on a US system writes 29.99: the tests compare 29,99)
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

        DocumentApplication.LanguageForTests = "de";
        DocumentApplication.ApplyLanguage("de");
    }
}

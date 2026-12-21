using System.Globalization;

namespace DockTray.Presentation.Localization;

public sealed partial class Texts
{
    /// <summary>Język z ustawień, a bez niego – język systemu (polski albo angielski).</summary>
    public static Texts For(string? language) =>
        (language ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) == "pl" ? Polish : English;

    public static string Format(string template, params ReadOnlySpan<object?> arguments) =>
        string.Format(CultureInfo.CurrentCulture, template, arguments);
}

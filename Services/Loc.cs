using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace NotyStream.Services;

/// <summary>
/// EN: A language the UI can be shown in. The name is written in the language itself.
/// ES: Un idioma en el que se puede mostrar la interfaz. El nombre va escrito en el propio idioma.
/// </summary>
public record LanguageOption(string Code, string NativeName);

/// <summary>
/// EN: Minimal localization. Each language is a flat JSON file (Resources\Lang\xx.json) embedded in the
///     executable. A missing key falls back to English and, as a last resort, to the key itself.
///     To add a language: add the JSON file and one entry to <see cref="Languages"/>.
/// ES: Localización mínima. Cada idioma es un JSON plano (Resources\Lang\xx.json) incrustado en el
///     ejecutable. Si falta una clave se usa el inglés y, en último caso, la propia clave.
///     Para añadir un idioma: el archivo JSON y una entrada en <see cref="Languages"/>.
/// </summary>
public static class Loc
{
    // EN: Preference value meaning "follow the Windows display language".
    // ES: Valor de preferencia que significa «seguir el idioma de Windows».
    public const string Auto = "auto";

    private const string FallbackLanguage = "en";

    public static IReadOnlyList<LanguageOption> Languages { get; } = new[]
    {
        new LanguageOption("en", "English"),
        new LanguageOption("es", "Español"),
    };

    private static Dictionary<string, string> _current = new();
    private static Dictionary<string, string> _fallback = new();
    private static CultureInfo _culture = CultureInfo.InvariantCulture;

    // EN: Language code currently in use ("en", "es", ...).
    // ES: Código del idioma en uso ("en", "es", ...).
    public static string Language { get; private set; } = FallbackLanguage;

    /// <summary>
    /// EN: Loads the language for a preference ("auto", "en", "es"). Call once at startup and again to switch.
    /// ES: Carga el idioma de una preferencia ("auto", "en", "es"). Se llama al arrancar y cada vez que se cambia.
    /// </summary>
    public static void SetLanguage(string? preference)
    {
        var code = Resolve(preference);

        _fallback = Load(FallbackLanguage);
        _current = code == FallbackLanguage ? _fallback : Load(code);
        Language = code;

        try
        {
            _culture = CultureInfo.GetCultureInfo(code);
        }
        catch (CultureNotFoundException)
        {
            _culture = CultureInfo.InvariantCulture;
        }
    }

    /// <summary>
    /// EN: Turns a preference into a supported language code.
    /// ES: Convierte una preferencia en un código de idioma soportado.
    /// </summary>
    public static string Resolve(string? preference)
    {
        if (!string.IsNullOrWhiteSpace(preference) && Languages.Any(l => l.Code == preference))
            return preference;

        // EN: "auto" or unknown: use the Windows display language when we support it.
        // ES: «auto» o desconocido: se usa el idioma de Windows si lo soportamos.
        var system = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Languages.Any(l => l.Code == system) ? system : FallbackLanguage;
    }

    /// <summary>
    /// EN: Translated text for a key.
    /// ES: Texto traducido de una clave.
    /// </summary>
    public static string T(string key)
    {
        if (_current.TryGetValue(key, out var text)) return text;
        if (_fallback.TryGetValue(key, out text)) return text;
        return key;
    }

    /// <summary>
    /// EN: Translated text with string.Format arguments ({0}, {1:D2}, ...), formatted for the current language.
    /// ES: Texto traducido con argumentos de string.Format ({0}, {1:D2}, ...), con el formato del idioma actual.
    /// </summary>
    public static string T(string key, params object?[] args) => string.Format(_culture, T(key), args);

    private static Dictionary<string, string> Load(string code)
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Lang.{code}.json");
            if (stream == null) return new Dictionary<string, string>();

            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
                   ?? new Dictionary<string, string>();
        }
        catch (Exception ex)
        {
            LogService.Error($"Could not load language '{code}'", ex);
            return new Dictionary<string, string>();
        }
    }
}

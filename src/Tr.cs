using System.Globalization;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>
/// Traduction des messages du serveur. La langue arrive de l'interface (en-tête X-Lang) et suit la requête
/// jusque dans les tâches lancées pour elle. Les textes sources sont en français ; {0}, {1}… sont remplacés après traduction.
/// </summary>
public static partial class Tr
{
    public static readonly string[] Supported = ["fr", "en", "de", "es", "pt", "it"];

    private static readonly AsyncLocal<string?> Current = new();

    private static readonly string SystemLang =
        Supported.Contains(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : "en";

    public static string Lang
    {
        get => Current.Value ?? SystemLang;
        set => Current.Value = Supported.Contains(value) ? value : SystemLang;
    }

    public static string T(string french)
    {
        var lang = Lang;
        if (lang == "fr" || !Texts.TryGetValue(french, out var translations)) return french;
        return translations[Array.IndexOf(Supported, lang) - 1];
    }

    public static string F(string french, params object?[] args) =>
        args.Length == 0 ? T(french) : string.Format(CultureInfo.CurrentCulture, args.OfType<int>().Any() ? Count(T(french), args.OfType<int>().First()) : T(french), args);

    /// <summary>« système(s) trouvé(s) » s'accorde avec le nombre, et « sistema/i » s'écrit « sistem((a|i)) ». Comme t() dans ui/i18n.js.</summary>
    private static string Count(string text, int n)
    {
        var one = Lang is "fr" or "pt" ? Math.Abs(n) < 2 : n == 1;
        text = Regex.Replace(text, @"\(\(([^|()]*)\|([^|()]*)\)\)", m => m.Groups[one ? 1 : 2].Value);
        return Regex.Replace(text, @"(?<=\p{L})\((\p{L}{1,3})\)", m => one ? "" : m.Groups[1].Value);
    }

    /// <summary>Langue de la boutique Steam pour les descriptions.</summary>
    public static string SteamLanguage => Lang switch
    {
        "fr" => "french", "de" => "german", "es" => "spanish", "pt" => "portuguese", "it" => "italian", _ => "english",
    };

    /// <summary>Mot ajouté à la recherche Wikipédia pour tomber sur l'article du jeu plutôt que sur un homonyme.</summary>
    public static string WikipediaHint(string lang) => lang switch
    {
        "fr" => "jeu vidéo", "de" => "Computerspiel", "es" => "videojuego", "pt" => "jogo eletrônico", "it" => "videogioco", _ => "video game",
    };
}

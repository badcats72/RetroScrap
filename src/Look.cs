using System.Reflection;

namespace RetroScrap;

/// <summary>
/// Apparence choisie dans les Paramètres : thème (sombre ou clair) et couleur. Les valeurs sont dans ui/style.css ;
/// elles sont écrites dans la page avant son envoi, pour qu'elle s'ouvre directement avec les bonnes couleurs.
/// </summary>
public static class Look
{
    public static readonly string[] Themes = ["dark", "light"];
    public static readonly string[] Accents = ["red", "orange", "green", "blue", "purple", "pink"];

    public static string Theme(AppSettings s) => Themes.Contains(s.Theme) ? s.Theme : Themes[0];
    public static string Accent(AppSettings s) => Accents.Contains(s.Accent) ? s.Accent : Accents[0];

    private static readonly Lazy<string> Index = new(() =>
    {
        using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("ui/index.html")!);
        return reader.ReadToEnd();
    });

    public static string Page(AppSettings s) =>
        Platform.Page(Index.Value).Replace("<html lang=\"fr\">", $"<html lang=\"fr\" data-theme=\"{Theme(s)}\" data-accent=\"{Accent(s)}\">");

    // Pour ce que l'application dessine elle-même autour de la page ; les mêmes couleurs que dans style.css (--bg et --accent).
    public static bool IsLight { get; private set; }
    public static (byte Red, byte Green, byte Blue) Background => IsLight ? ((byte)242, (byte)244, (byte)248) : ((byte)16, (byte)18, (byte)24);
    public static (byte Red, byte Green, byte Blue) AccentColor { get; private set; }

    /// <summary>Le thème ou la couleur viennent de changer.</summary>
    public static event Action? Changed;

    public static void Use(AppSettings s)
    {
        IsLight = Theme(s) == "light";
        AccentColor = Accent(s) switch
        {
            "orange" => (200, 87, 12), "green" => (24, 138, 74), "blue" => (47, 111, 224), "purple" => (138, 79, 224), "pink" => (214, 51, 132), _ => (229, 56, 59),
        };
        Changed?.Invoke();
    }
}

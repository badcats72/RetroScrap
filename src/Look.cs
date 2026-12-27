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

    /// <summary>Fond de la fenêtre pendant que la page se charge : le même que celui de la page (--bg).</summary>
    public static (byte Red, byte Green, byte Blue) Background { get; private set; } = (16, 18, 24);

    public static void Prepare(AppSettings s) { if (Theme(s) == "light") Background = (242, 244, 248); }
}

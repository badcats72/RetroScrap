namespace RetroScrap;

/// <summary>
/// Cocoon, un lanceur pour consoles Android : il ne lit pas de gamelist.xml. Ses images sont à côté des dossiers de jeux, dans
/// « downloaded_media/&lt;système&gt;/&lt;sorte&gt;/&lt;nom de la ROM&gt;.png » ; ses descriptions restent dans l'application.
/// </summary>
internal sealed class CocoonMedia
{
    private const string Root = "downloaded_media";
    private const string Prefix = "cocoon:";   // « cocoon:gba/logo/Tetris.png » : valeur donnée à l'interface à la place d'un chemin de gamelist

    private static readonly (string Role, string Folder)[] Kinds =
        [("thumbnail", "icon"), ("fanart", "hero"), ("marquee", "logo"), ("image", "screenshot_gameplay"),
            ("title", "screenshot_title")];   // pas montré dans RetroScrap, mais suit le jeu renommé ou supprimé

    // Dossier de jeux → nom du système dans Cocoon, quand ils diffèrent.
    private static readonly Dictionary<string, string> Platforms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["3ds"] = "n3ds", ["megadrive"] = "genesis", ["megadrivejp"] = "genesis", ["md"] = "genesis", ["famicom"] = "nes", ["sfc"] = "snes", ["snesna"] = "snes",
        ["gamecube"] = "gc", ["ps1"] = "psx", ["ds"] = "nds", ["vita"] = "psvita", ["megacd"] = "segacd", ["mark3"] = "mastersystem",
        ["pcengine"] = "tg16", ["pcenginecd"] = "tg-cd", ["saturnjp"] = "saturn", ["sega32xjp"] = "sega32x", ["sega32xna"] = "sega32x",
    };

    private readonly Dictionary<string, Dictionary<string, FsEntry>> _files = [];   // rôle → nom de la ROM → image
    private readonly string _platform;

    private CocoonMedia(string platform) => _platform = platform;

    private static string Platform(string system) => Platforms.GetValueOrDefault(system) ?? system.ToLowerInvariant();

    private static string FolderOf(string role) => Kinds.First(k => k.Role == role).Folder;

    private static string Stem(string file) => Path.GetFileNameWithoutExtension(RelPath.Name(file));

    /// <summary>Cette console utilise-t-elle Cocoon ? (ES-DE a le même dossier, mais rangé autrement.)</summary>
    public static bool Used(IConsoleFs fs)
    {
        if (!fs.Exists(Root)) return false;
        return fs.List(Root).Where(e => e.IsDir).Take(4)
            .Any(system => fs.List(RelPath.Join(Root, system.Name)).Any(e => e.IsDir && e.Name is "hero" or "icon" or "screenshot_gameplay"));
    }

    /// <summary>Images présentes pour un système, toutes sortes confondues.</summary>
    public static CocoonMedia Read(IConsoleFs fs, string system)
    {
        var media = new CocoonMedia(Platform(system));
        var home = RelPath.Join(Root, media._platform);
        var folders = fs.Exists(home) ? fs.List(home).Where(e => e.IsDir).Select(e => e.Name).ToHashSet() : [];
        var lists = Kinds.AsParallel().AsOrdered().WithDegreeOfParallelism(4)
            .Select(k => folders.Contains(k.Folder) ? fs.List(RelPath.Join(home, k.Folder)) : []).ToList();
        for (var i = 0; i < Kinds.Length; i++)
            media._files[Kinds[i].Role] = lists[i].Where(e => !e.IsDir && e.Size > 0 && !e.Name.StartsWith('.'))
                .GroupBy(e => Stem(e.Name), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.MaxBy(e => e.Modified), StringComparer.OrdinalIgnoreCase);
        return media;
    }

    private string? Value(string role, string game) =>
        _files.TryGetValue(role, out var known) && known.TryGetValue(Stem(game), out var file) ? $"{Prefix}{_platform}/{FolderOf(role)}/{file.Name}" : null;

    /// <summary>La même fiche, avec les images que Cocoon affiche.</summary>
    public GameInfo Apply(GameInfo game) =>
        game with { Images = ConsoleLibrary.Roles.ToDictionary(r => r.Role, r => Value(r.Role, game.Path)) };

    /// <summary>Chemin du fichier dans le dossier des ROMs, ou null si ce n'est pas une image de Cocoon.</summary>
    public static string? Resolve(string value) =>
        value.StartsWith(Prefix, StringComparison.Ordinal) ? RelPath.Join(Root, RelPath.Clean(value[Prefix.Length..])) : null;

    private static bool Handles(string role) => Kinds.Any(k => k.Role == role);

    /// <summary>Les vidéos ne sont pas gérées.</summary>
    public static bool Accepts(ConsoleLibrary.MediaFile file) => Handles(file.Role);

    /// <summary>
    /// Écrit une image. Celle qui existe garde son nom exact, extension comprise : Cocoon l'a noté dans sa base,
    /// et reconnaît le format au contenu (il écrit lui-même du PNG dans des « .jpg »).
    /// </summary>
    public string Write(IConsoleFs fs, string game, ConsoleLibrary.MediaFile file)
    {
        var value = Value(file.Role, game) ?? $"{Prefix}{_platform}/{FolderOf(file.Role)}/{Stem(game)}.{file.Ext}";
        fs.Write(Resolve(value)!, file.Data);
        return value;
    }

    public void Remove(IConsoleFs fs, string game, string role)
    {
        if (Handles(role) && Value(role, game) is { } value) fs.Delete(Resolve(value)!);
    }

    /// <summary>Toutes les images d'un jeu.</summary>
    public List<string> Of(string game) => Kinds.Select(k => Value(k.Role, game)).OfType<string>().ToList();

    /// <summary>Déplacements à faire pour que les images suivent un jeu renommé.</summary>
    public List<(string From, string To)> Moves(string game, string newGame) => Of(game).Select(Resolve).OfType<string>()
        .Select(from => (from, RelPath.Join(RelPath.Dir(from), Stem(newGame) + Path.GetExtension(from)))).ToList();
}

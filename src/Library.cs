using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace RetroScrap;

/// <param name="Frontend">« cocoon » si la console range ses images pour ce lanceur ; null : gamelist.xml.</param>
public sealed record SystemInfo(string Id, string Name, int Count, string? Libretro, bool NameOnly, string? Frontend = null);

public sealed record RenameResult(string Path, int Saves);

public sealed record GameInfo(string Path, string File, string Name, bool InGamelist, bool IsPort, bool Hidden, string Folder,
    Dictionary<string, string?> Images, string Desc, string ReleaseDate)
{
    /// <summary>Nom proposé pour la recherche : sans région ni version, sigles développés.</summary>
    public string Search => NameMatch.SearchTerm(Name);
}

/// <summary>Le fichier gamelist.xml d'un système : c'est lui qui associe les images aux jeux.</summary>
public sealed class Gamelist
{
    private readonly XDocument _doc;
    private readonly IConsoleFs _fs;
    private readonly string _file;
    private readonly string _backup;
    private readonly bool _existed;

    private Gamelist(IConsoleFs fs, string system, XDocument doc, bool existed)
    {
        _fs = fs;
        _doc = doc;
        _existed = existed;
        _file = RelPath.Join(system, "gamelist.xml");
        _backup = _file + ".retroscrap.bak";
    }

    public static Gamelist Load(IConsoleFs fs, string system)
    {
        var file = RelPath.Join(system, "gamelist.xml");
        if (!fs.Exists(file))
            return new Gamelist(fs, system, new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement("gameList")), false);
        try
        {
            using var stream = new MemoryStream(fs.Read(file));
            return new Gamelist(fs, system, XDocument.Load(stream), true);
        }
        catch (XmlException e)
        {
            throw new UserError("Le fichier gamelist.xml de « {0} » est illisible ({1}). Je n'y touche pas.", system, e.Message);
        }
    }

    public IEnumerable<XElement> Games => _doc.Root!.Elements("game");

    public static string Norm(string path)
    {
        path = path.Trim().Replace('\\', '/');
        return path.StartsWith("./") ? path[2..] : path;
    }

    // Tables de recherche par chemin : sans elles, afficher un système de 3 000 jeux relisait 3 000 fois la liste.
    private Dictionary<string, XElement>? _byPath;
    private Dictionary<string, XElement>? _byPathAnyCase;

    public XElement? Find(string rel)
    {
        if (_byPath is null || _byPathAnyCase is null)
        {
            _byPath = new(StringComparer.Ordinal);
            _byPathAnyCase = new(StringComparer.OrdinalIgnoreCase);
            foreach (var game in Games)
            {
                var path = Norm((string?)game.Element("path") ?? "");
                _byPath.TryAdd(path, game);
                _byPathAnyCase.TryAdd(path, game);
            }
        }
        return _byPath.GetValueOrDefault(rel) ?? _byPathAnyCase.GetValueOrDefault(rel);
    }

    public XElement Ensure(string rel, string name)
    {
        var game = Find(rel);
        if (game is not null) return game;
        game = new XElement("game", new XElement("path", "./" + rel), new XElement("name", name));
        _doc.Root!.Add(game);
        _byPath![rel] = game;
        _byPathAnyCase![rel] = game;
        return game;
    }

    public void Save()
    {
        // La toute première version reste conservée : c'est le filet de sécurité.
        if (_existed && !_fs.Exists(_backup)) _fs.Write(_backup, _fs.Read(_file));

        using var output = new MemoryStream();
        var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, IndentChars = "\t" };
        using (var writer = XmlWriter.Create(output, settings)) _doc.Save(writer);
        _fs.Write(_file, output.ToArray());
    }
}

public sealed partial class ConsoleLibrary(SettingsStore store, FsManager manager, MediaCache cache, SaveFinder saveFinder)
{
    public static readonly (string Role, string Suffix, string Folder)[] Roles =
        [("image", "image", "images"), ("marquee", "marquee", "images"), ("fanart", "fanart", "images"), ("thumbnail", "thumb", "images"), ("video", "video", "videos")];

    private static readonly HashSet<string> NotSystems = new(StringComparer.OrdinalIgnoreCase)
        { "bios", "bgm", "music", "saves", "savestates", "savefiles", "screenshots", "themes", "tools", "backups", "backup", "decorations", "splash", "cheats", "roms", "system", "shaders", "overlays", "kodi", "lost+found" };

    private static readonly HashSet<string> MediaDirs = new(StringComparer.OrdinalIgnoreCase)
        { "images", "videos", "video", "media", "manuals", "downloaded_images", "downloaded_videos", "snap", "snaps", "boxart", "marquees", "wheel", "wheels", "screenshots", "fanart", "titles" };

    // Dossiers qu'un émulateur (Azahar, Citra…) crée au milieu des jeux.
    private static readonly HashSet<string> EmulatorDirs = new(StringComparer.OrdinalIgnoreCase)
        { "nand", "sdmc", "sysdata", "states", "savestates", "shaders", "gpu_drivers", "cheats", "textures", "log", "logs", "config" };

    private static readonly HashSet<string> IgnoredExt = new(StringComparer.OrdinalIgnoreCase)
        { ".xml", ".txt", ".md", ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".mp4", ".mkv", ".avi", ".pdf", ".cfg", ".conf", ".ini", ".info", ".nfo", ".srm", ".sav", ".auto", ".bak", ".tmp", ".log", ".db", ".json", ".rstmp", ".rsold", ".sh", ".py", ".html", ".keep" };

    private static readonly HashSet<string> PortExt = new(StringComparer.OrdinalIgnoreCase) { ".sh", ".port", ".squashfs", ".pygame" };

    private static readonly HashSet<string> DiscTracks = new(StringComparer.OrdinalIgnoreCase) { ".bin", ".img", ".sub", ".raw", ".wav", ".iso" };

    // Les scripts utilitaires des ports sont dans leur dossier ou juste en dessous.
    private const int PortDepth = 4;

    private static bool IsPorts(string system) => system.Equals("ports", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Dossiers de ports qui ne contiennent jamais de jeux : PortMaster lui-même (ses libs et son lanceur interne),
    /// les dossiers cachés et ceux mis de côté par l'utilisateur (préfixe « _ »).
    /// </summary>
    internal static bool IsNotGameFolder(string folder) =>
        folder.StartsWith('.') || folder.StartsWith('_')
        || folder.Equals("PortMaster", StringComparison.OrdinalIgnoreCase)
        || folder.Equals("libs", StringComparison.OrdinalIgnoreCase);

    // Sur ces systèmes, l'émulateur reconnaît le jeu par le nom exact de son fichier (sf2.zip…) : seul le nom affiché change.
    private static readonly HashSet<string> NameOnlySystems = new(StringComparer.OrdinalIgnoreCase)
        { "mame", "mame2003", "mame2003plus", "mame2010", "mame2015", "fbneo", "fba", "arcade", "neogeo", "cps1", "cps2", "cps3",
          "naomi", "naomi2", "atomiswave", "daphne", "model2", "model3", "hikaru", "triforce" };

    private static bool IsNameOnly(string system) => NameOnlySystems.Contains(system.Split('/')[0]);

    private static bool IsGameFile(string system, string name)
    {
        if (name.StartsWith('.') || name.Equals("_info.txt", StringComparison.OrdinalIgnoreCase)) return false;
        // Copies de sauvegarde (gamelist.xml.avant-scrap, Jeu.sh.avant-correctifs, *.bak…) : jamais des jeux.
        if (name.StartsWith("gamelist.xml", StringComparison.OrdinalIgnoreCase) || BackupExt().IsMatch(Path.GetExtension(name))) return false;
        var ext = Path.GetExtension(name);
        if (IsPorts(system)) return PortExt.Contains(ext);
        // « .md » est une ROM Mega Drive, mais ailleurs c'est un fichier texte (README.md).
        if (ext.Equals(".md", StringComparison.OrdinalIgnoreCase))
            return MegaDriveSystems.Contains(system.Split('/')[0]) && !name.StartsWith("readme", StringComparison.OrdinalIgnoreCase);
        // Souvent l'installateur d'un émulateur, laissé à côté de ses jeux.
        if (ext.Equals(".apk", StringComparison.OrdinalIgnoreCase)) return system.StartsWith("android", StringComparison.OrdinalIgnoreCase);
        return ext.Length > 0 && !IgnoredExt.Contains(ext) && !StateExt().IsMatch(ext);
    }

    private static readonly HashSet<string> MegaDriveSystems = new(StringComparer.OrdinalIgnoreCase)
        { "megadrive", "genesis", "md", "megadrive-japan", "sega32x", "segacd", "megacd", "msu-md" };

    [GeneratedRegex(@"^\.state\d*$", RegexOptions.IgnoreCase)]
    private static partial Regex StateExt();

    [GeneratedRegex(@"^\.(bak|old|orig|backup|avant.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex BackupExt();

    // La recherche des scripts peut durer près d'une minute : elle n'est refaite qu'à l'actualisation.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<string>> _portScripts = new();

    // Lanceur de chaque console, revu à l'actualisation.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _cocoon = new();
    public bool UsesCocoon(string profileId) => _cocoon.GetOrAdd(profileId, _ => CocoonMedia.Used(manager.Get(profileId)));

    public List<SystemInfo> Systems(string profileId)
    {
        _portScripts.TryRemove(profileId, out _);
        _cocoon.TryRemove(profileId, out _);
        var fs = manager.Get(profileId);

        // Une seule demande pour tous les systèmes (« gba/jeu.gba »…), au lieu d'une par dossier : la console en a souvent 150.
        List<string> files;
        try { files = fs.FindFiles("", null, 2); }
        catch (UserError) { files = []; }
        if (files.Count == 0) files = ListEachSystem(fs);
        var frontend = UsesCocoon(profileId) ? "cocoon" : null;

        return files.Select(f => f.Split('/', 2)).Where(p => p.Length == 2 && !p[0].StartsWith('.') && !NotSystems.Contains(p[0]))
            .GroupBy(p => p[0], p => p[1])
            .Select(g => (Name: g.Key, Count: g.Count(name => IsGameFile(g.Key, name)),
                HasList: g.Any(name => name.Equals("gamelist.xml", StringComparison.OrdinalIgnoreCase))))
            .Where(s => s.Count > 0 || s.HasList)
            .Select(s => new SystemInfo(s.Name, s.Name, s.Count, LibretroSystems.ForFolder(s.Name), IsNameOnly(s.Name), frontend))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Même liste dossier par dossier, pour une console dont la commande « find » ne convient pas.</summary>
    private static List<string> ListEachSystem(IConsoleFs fs)
    {
        var files = new List<string>();
        foreach (var dir in fs.List("").Where(e => e.IsDir))
        {
            try { files.AddRange(fs.List(dir.Name).Where(e => !e.IsDir).Select(e => dir.Name + "/" + e.Name)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or Renci.SshNet.Common.SshException) { }
        }
        return files;
    }

    public List<GameInfo> Games(string profileId, string system)
    {
        system = RelPath.Clean(system);
        var fs = manager.Get(profileId);
        var list = Gamelist.Load(fs, system);
        var scanned = new HashSet<string>();
        var files = new List<string>();
        var isPorts = IsPorts(system);
        if (isPorts)
        {
            // EmulationStation affiche aussi les scripts des sous-dossiers : il faut les voir pour pouvoir les masquer.
            var scripts = _portScripts.GetOrAdd(profileId, _ => fs.FindFiles(system, PortExt, PortDepth)
                .Where(rel => !rel.Split('/').SkipLast(1).Any(IsNotGameFolder) && !RelPath.Name(rel).StartsWith('.'))
                .ToList());
            files.AddRange(scripts);
        }
        else
        {
            Walk(fs, system, "", 0, files, scanned);
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var games = new List<GameInfo>();
        foreach (var rel in files)
        {
            seen.Add(rel);
            games.Add(Describe(system, rel, list.Find(rel)));
        }

        // Entrées de la gamelist situées dans des dossiers non parcourus (jeux rangés en sous-dossiers).
        foreach (var entry in list.Games)
        {
            var rel = Gamelist.Norm((string?)entry.Element("path") ?? "");
            if (rel.Length == 0 || rel.StartsWith('/') || seen.Contains(rel)) continue;
            if (isPorts || scanned.Contains(RelPath.Dir(rel))) continue;   // fichier disparu : entrée périmée
            games.Add(Describe(system, rel, entry));
        }
        if (UsesCocoon(profileId)) games = games.Select(CocoonMedia.Read(fs, system).Apply).ToList();
        return games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void Walk(IConsoleFs fs, string system, string rel, int depth, List<string> files, HashSet<string> scanned)
    {
        scanned.Add(rel);
        var entries = fs.List(RelPath.Join(system, rel));
        var hasIndex = entries.Any(e => !e.IsDir && Path.GetExtension(e.Name).ToLowerInvariant() is ".cue" or ".gdi" or ".m3u");
        foreach (var entry in entries)
        {
            if (entry.IsDir)
            {
                if (!IsPorts(system) && depth < 1 && !entry.Name.StartsWith('.') && !MediaDirs.Contains(entry.Name) && !EmulatorDirs.Contains(entry.Name))
                    Walk(fs, system, RelPath.Join(rel, entry.Name), depth + 1, files, scanned);
                continue;
            }
            if (!IsGameFile(system, entry.Name)) continue;
            if (hasIndex && DiscTracks.Contains(Path.GetExtension(entry.Name))) continue;
            files.Add(RelPath.Join(rel, entry.Name));
        }
    }

    private static GameInfo Describe(string system, string rel, XElement? entry)
    {
        var file = RelPath.Name(rel);
        var name = (string?)entry?.Element("name");
        if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(file);
        var images = Roles.ToDictionary(r => r.Role, r =>
        {
            var value = ((string?)entry?.Element(r.Role))?.Trim();
            return string.IsNullOrEmpty(value) ? null : value;
        });
        var hidden = string.Equals(((string?)entry?.Element("hidden"))?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
        var desc = ((string?)entry?.Element("desc"))?.Trim() ?? "";
        var raw = ((string?)entry?.Element("releasedate"))?.Trim() ?? "";
        var date = raw.Length >= 8 && DateOnly.TryParseExact(raw[..8], "yyyyMMdd", out var d) ? d.ToString("yyyy-MM-dd") : "";
        return new GameInfo(rel, file, name, entry is not null, IsPorts(system) && rel.EndsWith(".sh", StringComparison.OrdinalIgnoreCase),
            hidden, RelPath.Dir(rel), images, desc, date);
    }

    /// <summary>Copie un fichier (ROM, script ou fichier d'un dossier de port) dans le dossier du système.</summary>
    public void Upload(string profileId, string system, string path, Stream data, Transfer job)
    {
        system = RelPath.Clean(system);
        var rel = RelPath.Clean(path);
        if (rel.Length == 0) throw new UserError("Nom de fichier manquant.");
        var fs = manager.Get(profileId);
        // Les ports contiennent des scripts et des programmes Linux : ils doivent rester exécutables.
        fs.Upload(RelPath.Join(system, rel), data, IsPorts(system), job);
        if (IsPorts(system)) _portScripts.TryRemove(profileId, out _);
    }

    // Le scrap automatique et l'utilisateur peuvent modifier la même gamelist en même temps : chacun son tour.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, object> _listGates = new();
    private object Gate(string profileId, string system) => _listGates.GetOrAdd(profileId + "|" + system.ToLowerInvariant(), _ => new object());

    /// <summary>Masque ou réaffiche des jeux sur la console : seule la gamelist change, jamais les fichiers.</summary>
    public int SetHidden(string profileId, string system, IEnumerable<string> games, bool hidden)
    {
        system = RelPath.Clean(system);
        lock (Gate(profileId, system)) return SetHiddenCore(profileId, system, games, hidden);
    }

    private int SetHiddenCore(string profileId, string system, IEnumerable<string> games, bool hidden)
    {
        var fs = manager.Get(profileId);
        var list = Gamelist.Load(fs, system);
        var count = 0;
        foreach (var game in games.Select(RelPath.Clean))
        {
            if (hidden)
            {
                list.Ensure(game, Path.GetFileNameWithoutExtension(RelPath.Name(game))).SetElementValue("hidden", "true");
                count++;
            }
            else if (list.Find(game)?.Element("hidden") is { } flag)
            {
                flag.Remove();
                count++;
            }
        }
        if (count > 0) list.Save();
        return count;
    }

    /// <summary>Convertit un chemin de gamelist en chemin relatif au dossier des ROMs.</summary>
    private string? ResolveImage(string profileId, string system, string path)
    {
        path = path.Trim().Replace('\\', '/');
        if (CocoonMedia.Resolve(path) is { } cocoon) return cocoon;
        if (path.StartsWith('/'))
        {
            var root = store.Profile(profileId).SshRoot.TrimEnd('/') + "/";
            return path.StartsWith(root) ? RelPath.Clean(path[root.Length..]) : null;
        }
        return path.StartsWith('~') ? null : RelPath.Clean(RelPath.Join(system, Gamelist.Norm(path)));
    }

    public byte[]? ReadImage(string profileId, string system, string path)
    {
        var rel = ResolveImage(profileId, RelPath.Clean(system), path);
        if (rel is null) return null;
        var fs = manager.Get(profileId);
        return fs.Exists(rel) ? fs.Read(rel) : null;
    }

    /// <summary>
    /// Image réduite pour les listes et l'écran du haut (Android). Sur une carte SD, elle est gardée en cache : lire et réduire
    /// deux douzaines de grandes images prend plusieurs secondes sur une console.
    /// </summary>
    public byte[]? ReadThumbnail(string profileId, string system, string path, int width)
    {
        if (ResolveImage(profileId, RelPath.Clean(system), path) is not { } rel) return null;
        var fs = manager.Get(profileId);
        if (fs is not LocalFs local) return fs.Exists(rel) ? ImageTool.Thumbnail(fs.Read(rel), width) : null;
        return local.Stamp(rel) is { } stamp ? cache.Reduced($"{stamp}|{width}", () => fs.Read(rel), width) : null;
    }

    private static string SafeBase(string rel) =>
        Regex.Replace(Path.GetFileNameWithoutExtension(rel), @"[\\/:*?""<>|]", "_");

    /// <summary>Média prêt à être écrit sur la console, au bon format et à la bonne taille.</summary>
    public sealed record MediaFile(string Role, byte[] Data, string Ext);

    /// <summary>
    /// Modification d'une fiche de jeu. Médias : nouvelle valeur par rôle, vide pour retirer. Description et date :
    /// null = inchangé, vide = retiré. <c>Before</c> : valeurs attendues ; un média changé entre-temps n'est pas écrasé.
    /// </summary>
    public sealed record EntryChange(string Game, IReadOnlyDictionary<string, string> Media, string? Desc = null, string? Date = null,
        IReadOnlyDictionary<string, string?>? Before = null);

    /// <summary>Télécharge un média choisi (s'il n'est pas déjà en cache) et le met au format de la console.</summary>
    public async Task<MediaFile> Prepare(string role, string key)
    {
        var raw = await cache.Get(key, full: true);
        // Un logo n'occupe qu'une partie de l'écran : plus large, il alourdit la carte et ralentit le menu pour rien.
        var width = store.Current.MaxImageWidth;
        if (role == "marquee" && width > LogoWidth) width = LogoWidth;
        if (role == "fanart") width = Math.Max(width, BannerWidth);
        var (data, ext) = role == "video" ? VideoTool.Check(raw) : ImageTool.Prepare(raw, width);
        return new MediaFile(role, data, ext);
    }

    private const int LogoWidth = 640;
    private const int BannerWidth = 1920;   // en fond d'écran, sur toute la largeur

    private static string OwnBase(string game, string role)
    {
        var (_, suffix, folder) = Roles.First(r => r.Role == role);
        return $"./{folder}/{SafeBase(game)}-{suffix}.";
    }

    /// <summary>Écrit les fichiers d'un jeu sur la console ; renvoie la valeur à mettre dans la gamelist pour chaque rôle.</summary>
    public Dictionary<string, string> WriteFiles(string profileId, string system, string game, IEnumerable<MediaFile> files)
    {
        system = RelPath.Clean(system);
        game = RelPath.Clean(game);
        var values = new Dictionary<string, string>();
        if (UsesCocoon(profileId))
        {
            var wanted = files.Where(CocoonMedia.Accepts).ToList();
            if (wanted.Count == 0) return values;
            var media = CocoonMedia.Read(manager.Get(profileId), system);
            foreach (var file in wanted) values[file.Role] = media.Write(manager.Get(profileId), game, file);
            return values;
        }
        foreach (var file in files)
        {
            var value = OwnBase(game, file.Role) + file.Ext;
            manager.Get(profileId).Write(RelPath.Join(system, RelPath.Clean(value)), file.Data);
            values[file.Role] = value;
        }
        return values;
    }

    /// <summary>Met à jour plusieurs fiches en une seule écriture de la gamelist ; renvoie les jeux tels qu'ils sont maintenant.</summary>
    public List<GameInfo> SaveEntries(string profileId, string system, IReadOnlyCollection<EntryChange> changes)
    {
        system = RelPath.Clean(system);
        var result = new List<GameInfo>();
        if (changes.Count == 0) return result;
        lock (Gate(profileId, system))
        {
            var fs = manager.Get(profileId);
            if (UsesCocoon(profileId))
            {
                // Les nouvelles images sont déjà à leur place ; il ne reste qu'à retirer celles dont on ne veut plus.
                foreach (var change in changes.Where(c => c.Media.Values.Any(v => v.Length == 0)))
                {
                    var before = CocoonMedia.Read(fs, system);
                    foreach (var (role, _) in change.Media.Where(m => m.Value.Length == 0)) before.Remove(fs, RelPath.Clean(change.Game), role);
                }
                var games = changes.Select(c => RelPath.Clean(c.Game)).ToHashSet();
                return Games(profileId, system).Where(g => games.Contains(g.Path)).ToList();
            }
            var list = Gamelist.Load(fs, system);
            var outdated = new List<(string? Old, string Own, string? Keep)>();
            foreach (var change in changes)
            {
                var game = RelPath.Clean(change.Game);
                // Scrap automatique : le jeu a pu être renommé ou supprimé depuis le début.
                if (change.Before is not null && list.Find(game) is null && !fs.Exists(RelPath.Join(system, game))) continue;

                var entry = list.Ensure(game, Path.GetFileNameWithoutExtension(RelPath.Name(game)));
                foreach (var (role, value) in change.Media)
                {
                    var old = ((string?)entry.Element(role))?.Trim();
                    if (change.Before is not null && (old ?? "") != (change.Before.GetValueOrDefault(role) ?? "")) continue;
                    if (value.Length == 0) entry.Element(role)?.Remove(); else entry.SetElementValue(role, value);
                    outdated.Add((old, OwnBase(game, role), value.Length == 0 ? null : value));
                }
                if (change.Desc is not null)
                {
                    // Les caractères de contrôle (copiés d'une page web) rendraient le fichier XML invalide.
                    var text = Regex.Replace(change.Desc.Trim().Replace("\r\n", "\n"), @"[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]", "");
                    if (text.Length == 0) entry.Element("desc")?.Remove(); else entry.SetElementValue("desc", text);
                }
                if (change.Date is not null)
                {
                    if (string.IsNullOrWhiteSpace(change.Date)) entry.Element("releasedate")?.Remove();
                    else if (DateOnly.TryParseExact(change.Date.Trim(), "yyyy-MM-dd", out var date))
                        entry.SetElementValue("releasedate", date.ToString("yyyyMMdd") + "T000000");
                    else throw new UserError("Date de sortie invalide.");
                }
                result.Add(Describe(system, game, entry));
            }
            list.Save();
            // Une fois la liste enregistrée seulement : une coupure ne laisse jamais un jeu pointer vers un fichier supprimé.
            foreach (var (old, own, keep) in outdated) DeleteOwn(fs, system, old, own, keep);
        }
        return result;
    }

    /// <summary>Enregistre les choix faits à la main pour un jeu ; renvoie le jeu à jour.</summary>
    public async Task<GameInfo> Apply(string profileId, string system, string gamePath, Dictionary<string, string?> selections, string? desc, string? releaseDate)
    {
        var known = selections.Where(s => Roles.Any(r => r.Role == s.Key)).ToList();
        var files = await Task.WhenAll(known.Where(s => !string.IsNullOrEmpty(s.Value)).Select(s => Prepare(s.Key, s.Value!)));
        var media = WriteFiles(profileId, system, gamePath, files);
        foreach (var (role, _) in known.Where(s => string.IsNullOrEmpty(s.Value))) media[role] = "";
        return SaveEntries(profileId, system, [new EntryChange(gamePath, media, desc, releaseDate)]).Single();
    }

    /// <summary>
    /// Rôles à compléter pour chaque jeu : ceux qui sont vides, et ceux dont le fichier a disparu de la carte
    /// (liste héritée d'un autre logiciel, images effacées…).
    /// </summary>
    public Dictionary<string, HashSet<string>> MissingMedia(string profileId, string system, IReadOnlyCollection<GameInfo> games, IReadOnlyCollection<string> roles)
    {
        system = RelPath.Clean(system);
        var fs = manager.Get(profileId);
        var folders = new Dictionary<string, HashSet<string>?>(StringComparer.OrdinalIgnoreCase);

        bool OnCard(string value)
        {
            string? rel;
            try { rel = ResolveImage(profileId, system, value); } catch (UserError) { return true; }
            if (rel is null) return true;   // rangé ailleurs que dans les ROMs : on ne peut pas savoir, on n'y touche pas
            var dir = RelPath.Dir(rel);
            if (!folders.TryGetValue(dir, out var names))
            {
                try { names = fs.List(dir).Where(e => !e.IsDir && e.Size > 0).Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); }
                catch (Exception e) when (e is UserError or IOException or Renci.SshNet.Common.SftpPathNotFoundException) { names = []; }
                folders[dir] = names;
            }
            return names!.Contains(RelPath.Name(rel));
        }

        return games.ToDictionary(g => g.Path, g => roles
            .Where(role => g.Images.GetValueOrDefault(role) is not { Length: > 0 } value || !OnCard(value))
            .ToHashSet());
    }

    private static void DeleteOwn(IConsoleFs fs, string system, string? old, string ownBase, string? keep)
    {
        // Seuls les fichiers créés selon la convention de l'application sont supprimés.
        if (old is null || old == keep || !old.StartsWith(ownBase, StringComparison.Ordinal)) return;
        var rel = RelPath.Join(system, RelPath.Clean(old));
        if (fs.Exists(rel)) fs.Delete(rel);
    }

    public RenameResult Rename(string profileId, string system, string gamePath, string newName)
    {
        system = RelPath.Clean(system);
        lock (Gate(profileId, system)) return RenameCore(profileId, system, gamePath, newName);
    }

    private RenameResult RenameCore(string profileId, string system, string gamePath, string newName)
    {
        var game = RelPath.Clean(gamePath);
        newName = newName.Trim();
        var fs = manager.Get(profileId);

        if (IsNameOnly(system))
        {
            if (newName.Length == 0 || Regex.IsMatch(newName, @"[\x00-\x1F]")) throw new UserError("Saisis un nom.");
            var names = Gamelist.Load(fs, system);
            names.Ensure(game, newName).SetElementValue("name", newName);
            names.Save();
            return new RenameResult(game, 0);
        }

        if (newName.Length == 0 || newName.StartsWith('.') || Regex.IsMatch(newName, @"[\\/:*?""<>|\x00-\x1F]") || newName.EndsWith('.'))
            throw new UserError("Ce nom contient des caractères interdits : \\ / : * ? \" < > |");

        var dir = RelPath.Dir(game);
        var oldFile = RelPath.Name(game);
        var newFile = newName + Path.GetExtension(oldFile);
        var newGame = RelPath.Join(dir, newFile);
        if (newGame == game) return new RenameResult(game, 0);

        var from = RelPath.Join(system, game);
        var to = RelPath.Join(system, newGame);
        var caseOnly = string.Equals(from, to, StringComparison.OrdinalIgnoreCase);
        if (!caseOnly && fs.Exists(to)) throw new UserError("Un fichier « {0} » existe déjà.", newFile);

        var list = Gamelist.Load(fs, system);
        var pictures = UsesCocoon(profileId) ? CocoonMedia.Read(fs, system).Moves(game, newGame) : [];
        fs.Move(from, to);
        var moved = new List<(string From, string To)> { (from, to) };
        try
        {
            foreach (var (a, b) in pictures)
            {
                if (!caseOnly && fs.Exists(b)) continue;
                fs.Move(a, b);
                moved.Add((a, b));
            }
            var entry = list.Find(game);
            if (entry is not null)
            {
                entry.SetElementValue("path", "./" + newGame);
                entry.SetElementValue("name", newName);
                MoveOwnImages(fs, system, entry, game, newGame, moved);
                list.Save();
            }
        }
        catch
        {
            foreach (var (a, b) in Enumerable.Reverse(moved)) fs.Move(b, a);
            throw;
        }

        if (IsPorts(system))
        {
            if (_portScripts.TryGetValue(profileId, out var cached))
                _portScripts[profileId] = cached.Select(rel => rel == game ? newGame : rel).ToList();
            UpdatePortManifests(fs, system, oldFile, newFile);
            return new RenameResult(newGame, 0);
        }

        // Le jeu est déjà renommé : un souci sur les sauvegardes ne doit pas l'annuler.
        try { return new RenameResult(newGame, saveFinder.Rename(profileId, system, game, newName)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Renci.SshNet.Common.SshException)
        {
            throw new UserError("Jeu renommé, mais ses sauvegardes n'ont pas pu suivre ({0}). Renomme-les à la main pour les garder.", e.Message);
        }
    }

    private static void MoveOwnImages(IConsoleFs fs, string system, XElement entry, string game, string newGame, List<(string, string)> moved)
    {
        foreach (var (role, suffix, folder) in Roles)
        {
            var current = ((string?)entry.Element(role))?.Trim();
            var prefix = $"./{folder}/{SafeBase(game)}-{suffix}.";
            if (current is null || !current.StartsWith(prefix, StringComparison.Ordinal)) continue;

            var target = $"./{folder}/{SafeBase(newGame)}-{suffix}.{current[prefix.Length..]}";
            var a = RelPath.Join(system, RelPath.Clean(current));
            var b = RelPath.Join(system, RelPath.Clean(target));
            if (!fs.Exists(a) || fs.Exists(b)) continue;
            fs.Move(a, b);
            moved.Add((a, b));
            entry.SetElementValue(role, target);
        }
    }

    /// <summary>PortMaster liste le .sh dans le port.json du jeu : on le tient à jour pour qu'il reste reconnu.</summary>
    private static void UpdatePortManifests(IConsoleFs fs, string system, string oldFile, string newFile)
    {
        foreach (var dir in fs.List(system).Where(e => e.IsDir))
        {
            var manifest = RelPath.Join(system, dir.Name, "port.json");
            if (!fs.Exists(manifest)) continue;
            try
            {
                if (JsonNode.Parse(Encoding.UTF8.GetString(fs.Read(manifest))) is not JsonObject root) continue;
                if (root["items"] is not JsonArray items) continue;
                var changed = false;
                for (var i = 0; i < items.Count; i++)
                {
                    if (items[i]?.GetValue<string>() != oldFile) continue;
                    items[i] = newFile;
                    changed = true;
                }
                if (changed) fs.Write(manifest, new UTF8Encoding(false).GetBytes(root.ToJsonString(new() { WriteIndented = true })));
            }
            catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException)
            {
                // Un port.json mal formé ne doit pas empêcher le renommage.
            }
        }
    }

    /// <summary>Ce que la suppression d'un jeu effacerait : chemins relatifs au dossier du système, sauf les sauvegardes.</summary>
    public sealed record DeletePlan(List<string> Files, List<string> Folders, List<string> Media, List<string> Saves);

    public DeletePlan PlanDelete(string profileId, string system, string game)
    {
        system = RelPath.Clean(system);
        game = RelPath.Clean(game);
        var fs = manager.Get(profileId);
        if (!fs.Exists(RelPath.Join(system, game))) throw new UserError("Ce jeu n'existe plus sur la console. Clique sur Actualiser.");

        var dir = RelPath.Dir(game);
        var files = new List<string> { game };
        var folders = new List<string>();
        if (IsPorts(system)) folders.AddRange(PortFolders(fs, system, RelPath.Name(game)));
        else files.AddRange(DiscFiles(fs, system, game));

        // Images et vidéo du jeu, sauf si un autre jeu de la liste s'en sert aussi.
        var media = new List<string>();
        var list = Gamelist.Load(fs, system);
        var entry = list.Find(game);
        if (entry is not null)
        {
            var others = list.Games.Where(g => g != entry)
                .SelectMany(g => Roles.Select(r => ((string?)g.Element(r.Role))?.Trim()))
                .Where(p => !string.IsNullOrEmpty(p)).Select(p => Gamelist.Norm(p!))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (role, _, _) in Roles)
            {
                var value = ((string?)entry.Element(role))?.Trim();
                if (string.IsNullOrEmpty(value) || value.StartsWith('/')) continue;
                string rel;
                try { rel = RelPath.Clean(Gamelist.Norm(value)); } catch (UserError) { continue; }
                if (!others.Contains(rel) && !media.Contains(rel) && fs.Exists(RelPath.Join(system, rel))) media.Add(rel);
            }
        }

        if (UsesCocoon(profileId))
        {
            // Une autre version du même jeu (« Tetris.zip » à côté de « Tetris.gb ») garderait les mêmes images.
            var stem = Path.GetFileNameWithoutExtension(game);
            if (!fs.List(RelPath.Join(system, dir)).Any(e => !e.IsDir && !files.Contains(RelPath.Join(dir, e.Name)) && IsGameFile(system, e.Name)
                    && Path.GetFileNameWithoutExtension(e.Name).Equals(stem, StringComparison.OrdinalIgnoreCase)))
                media.AddRange(CocoonMedia.Read(fs, system).Of(game));
        }

        var saves = IsPorts(system) || IsNameOnly(system) ? [] : saveFinder.OwnFiles(profileId, system, game);
        return new DeletePlan(files.Distinct().ToList(), folders, media, saves);
    }

    /// <summary>Supprime un jeu, ses fichiers associés et son entrée de gamelist. Définitif.</summary>
    public DeletePlan Delete(string profileId, string system, string game, bool withFolders, bool withSaves)
    {
        var plan = PlanDelete(profileId, system, game);
        system = RelPath.Clean(system);
        game = RelPath.Clean(game);
        var fs = manager.Get(profileId);

        lock (Gate(profileId, system))
        {
            var list = Gamelist.Load(fs, system);
            var entry = list.Find(game);
            if (entry is not null)
            {
                entry.Remove();
                list.Save();
            }
        }
        foreach (var rel in plan.Files.Concat(plan.Media)) fs.Delete(CocoonMedia.Resolve(rel) ?? RelPath.Join(system, rel));
        if (withFolders) foreach (var rel in plan.Folders) fs.DeleteDir(RelPath.Join(system, rel));
        if (withSaves)
        {
            var (card, _) = manager.GetSd(profileId);
            foreach (var save in plan.Saves) card.Delete(save);
        }
        var saves = withSaves ? plan.Saves : [];

        if (IsPorts(system) && _portScripts.TryGetValue(profileId, out var cached))
            _portScripts[profileId] = cached.Where(rel => rel != game).ToList();
        return plan with { Folders = withFolders ? plan.Folders : [], Saves = saves };
    }

    /// <summary>Pistes d'un jeu sur CD : fichiers cités par le .cue, le .gdi ou le .m3u.</summary>
    private static IEnumerable<string> DiscFiles(IConsoleFs fs, string system, string game)
    {
        var ext = Path.GetExtension(game).ToLowerInvariant();
        if (ext is not (".cue" or ".gdi" or ".m3u")) yield break;
        string text;
        try { text = Encoding.UTF8.GetString(fs.Read(RelPath.Join(system, game))); }
        catch (Exception e) when (e is IOException or Renci.SshNet.Common.SshException) { yield break; }

        var dir = RelPath.Dir(game);
        foreach (var raw in text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')))
        {
            string? name = ext switch
            {
                ".cue" => CueFile().Match(raw) is { Success: true } m ? m.Groups[1].Value : null,
                ".gdi" => GdiTrack().Match(raw) is { Success: true } m ? m.Groups[1].Value.Trim('"') : null,
                _ => raw,
            };
            if (string.IsNullOrEmpty(name)) continue;
            string rel;
            try { rel = RelPath.Clean(RelPath.Join(dir, name)); } catch (UserError) { continue; }
            if (rel != game && fs.Exists(RelPath.Join(system, rel)))
            {
                yield return rel;
                // Un .m3u cite souvent des .cue, qui citent eux-mêmes leurs pistes.
                if (ext == ".m3u") foreach (var sub in DiscFiles(fs, system, rel)) yield return sub;
            }
        }
    }

    [GeneratedRegex(@"^FILE\s+""?(.+?)""?\s+\S+$", RegexOptions.IgnoreCase)]
    private static partial Regex CueFile();

    [GeneratedRegex(@"^\d+\s+\d+\s+\d+\s+\d+\s+(""[^""]+""|\S+)")]
    private static partial Regex GdiTrack();

    /// <summary>
    /// Dossier(s) d'un port : d'après le port.json de PortMaster qui cite ce script, sinon d'après le script lui-même
    /// (« /ports/nom » ou GAMEDIR). Un dossier cité aussi par un autre port.json n'est jamais proposé.
    /// </summary>
    private static List<string> PortFolders(IConsoleFs fs, string system, string script)
    {
        var dirs = fs.List(system).Where(e => e.IsDir && !IsNotGameFolder(e.Name) && !MediaDirs.Contains(e.Name))
            .Select(e => e.Name).ToList();
        var result = new List<string>();
        var claimedByOthers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dir in dirs)
        {
            var manifest = RelPath.Join(system, dir, "port.json");
            if (!fs.Exists(manifest)) continue;
            try
            {
                if (JsonNode.Parse(Encoding.UTF8.GetString(fs.Read(manifest))) is not JsonObject root || root["items"] is not JsonArray items) continue;
                var names = items.Select(i => i?.GetValue<string>()?.TrimEnd('/')).Where(n => !string.IsNullOrEmpty(n)).ToList();
                var mine = names.Contains(script);
                foreach (var name in names.Where(n => !n!.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) && dirs.Contains(n!)))
                    (mine ? result : (ICollection<string>)claimedByOthers).Add(name!);
            }
            catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException) { }
        }

        if (result.Count == 0)
        {
            string text;
            try { text = Encoding.UTF8.GetString(fs.Read(RelPath.Join(system, script))); }
            catch (Exception e) when (e is IOException or Renci.SshNet.Common.SshException) { text = ""; }
            foreach (Match m in PortDirRef().Matches(text))
            {
                var name = m.Groups[1].Value;
                if (dirs.Contains(name) && !result.Contains(name)) result.Add(name);
            }
        }
        return result.Where(d => !claimedByOthers.Contains(d)).ToList();
    }

    [GeneratedRegex(@"ports/([A-Za-z0-9._+\-]+?)(?=[/""'\s]|$)", RegexOptions.Multiline)]
    private static partial Regex PortDirRef();

    /// <summary>
    /// Même recherche, pour lire les sauvegardes : on y accepte un dossier partagé (Half-Life 2 et ses épisodes) et toutes les
    /// façons de l'écrire dans le lanceur. Trop large pour une suppression, qui garde <see cref="PortFolders"/>.
    /// </summary>
    internal static List<string> PortSaveFolders(IConsoleFs fs, string system, string script)
    {
        var strict = PortFolders(fs, system, script);
        if (strict.Count > 0) return strict;
        var dirs = fs.List(system).Where(e => e.IsDir && !IsNotGameFolder(e.Name) && !MediaDirs.Contains(e.Name)).Select(e => e.Name).ToList();
        var text = Encoding.UTF8.GetString(fs.Read(RelPath.Join(system, script)));
        return PortDirRef().Matches(text).Concat(PortDirVariable().Matches(text))
            .Select(m => dirs.FirstOrDefault(d => d.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)))
            .OfType<string>().Distinct().ToList();
    }

    // GAMEDIR="$PORTDIR/halflife2"
    [GeneratedRegex(@"^\s*(?:export\s+)?\w+=[""']?[^""'\n#]*/([A-Za-z0-9._+\-]+)/?[""']?;?\s*(?:#.*)?$", RegexOptions.Multiline)]
    private static partial Regex PortDirVariable();

    /// <summary>Après un changement fait dans l'explorateur : la liste des ports sera relue.</summary>
    public void ForgetPortCache(string profileId) => _portScripts.TryRemove(profileId, out _);

    /// <summary>Dossier(s) d'un jeu, pour l'ouvrir dans l'explorateur : celui du port, sinon celui de la ROM.</summary>
    public List<string> GameFolders(string profileId, string system, string game)
    {
        system = RelPath.Clean(system);
        game = RelPath.Clean(game);
        var fs = manager.Get(profileId);
        var folders = IsPorts(system) ? PortFolders(fs, system, RelPath.Name(game)) : [];
        if (folders.Count == 0) folders.Add(RelPath.Dir(game));
        return folders.Select(f => RelPath.Join(system, f)).ToList();
    }

    public string Reload(string profileId)
    {
        var command = store.Profile(profileId).ReloadCommand;
        if (string.IsNullOrWhiteSpace(command))
            throw new UserError("Aucune commande de rechargement n'est définie pour cette console.");
        manager.Get(profileId).Exec(command);
        return Tr.T("Liste des jeux rechargée sur la console.");
    }
}

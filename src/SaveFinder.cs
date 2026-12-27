using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>Reconnaît les fichiers de sauvegarde d'après leur nom : « Jeu.srm », « Jeu.state1 », « Jeu_0.dss »…</summary>
public static partial class SaveFiles
{
    public const string Battery = "battery", Clock = "clock", State = "state", Copy = "copy";

    /// <summary>Nom découpé : jeu, fin du nom (« .state1.png ») et nature du fichier.</summary>
    public sealed record Part(string Stem, string Suffix, string Kind);

    [GeneratedRegex("""
        ^(?<stem>.+?)(?<suffix>
          (?<battery>\.[01]\.mcr|\.[a-d][12]\.bin|_\d\.mcd|\.(?:srm|sav|sa1|sram|eep|mpk|fla|sra|dsv|ldci|brm|bkr|bcr|bup|smpc|mcr|mcd|mc|ngf|nv|hi|fs|nvmem|eeprom))
        | (?<clock>\.rtc)
        | (?<state>\.state(?:\d{1,3}|\.auto)?(?:\.png)?|_\d{1,2}\.dss|\.ss\d|\.ml\d)
        )(?<copy>\.(?:bak|old|orig))?$
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex SaveName();

    public static Part? Split(string fileName)
    {
        var m = SaveName().Match(fileName);
        if (!m.Success || IsShared(fileName)) return null;
        var stem = m.Groups["stem"].Value;
        var kind = m.Groups["copy"].Success ? Copy : m.Groups["state"].Success ? State : m.Groups["clock"].Success ? Clock : Battery;
        return new Part(stem, fileName[stem.Length..], kind);
    }

    /// <summary>Même découpage, seulement si ce fichier appartient à la ROM nommée <paramref name="stem"/>.</summary>
    public static Part? Of(string fileName, string stem) =>
        fileName.StartsWith(stem, StringComparison.Ordinal) && Split(fileName) is { } part && part.Stem == stem ? part : null;

    /// <summary>Carte mémoire commune à tous les jeux d'un système (Dreamcast, PlayStation).</summary>
    public static bool IsShared(string fileName) => SharedCard().IsMatch(fileName);

    [GeneratedRegex(@"^(vmu_save_[a-d][12]\.bin|shared_card_\d\.mcd|pcsx-card\d\.mcd|mcd00\d\.(ps2|mcr|mcd))$", RegexOptions.IgnoreCase)]
    private static partial Regex SharedCard();

    /// <summary>Contenu brut identique d'un émulateur à l'autre : seule l'extension change.</summary>
    public static bool IsRaw(string suffix) => suffix.ToLowerInvariant() is ".srm" or ".sav" or ".sa1" or ".sram" or ".dsv" or ".mcr" or ".mcd" or ".mc" or ".0.mcr";

    /// <summary>Identifiants enregistrés par un port en ligne : jamais exportés, une sauvegarde se partage.</summary>
    public static bool IsSecret(string fileName) => Secret().IsMatch(fileName);

    [GeneratedRegex(@"^(?!.*\.(sav|save|srm)$).*(credential|passw|token|id_rsa|\.pem$|\.key$)", RegexOptions.IgnoreCase)]
    private static partial Regex Secret();

    public static bool IsJunk(string rel) => rel.Split('/').Any(p =>
        p.StartsWith("._", StringComparison.Ordinal) || p.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase)
        || p.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase) || p.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)
        || p.Equals(".DS_Store", StringComparison.OrdinalIgnoreCase) || p.Equals(".gitkeep", StringComparison.OrdinalIgnoreCase)
        || p.EndsWith(".rstmp", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".rsold", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Une sauvegarde trouvée sur la console. <c>Id</c> = chemin sur la carte ; <c>Kind</c> = battery, clock, state, psp, folder,
/// file, config, custom ou shared (carte mémoire commune à plusieurs jeux).
/// </summary>
public sealed record SaveItem(string Id, string Kind, string Name, string Folder, long Size, int Files, DateTime Modified)
{
    public string Title { get; init; } = "";       // nom lu dans la sauvegarde (PSP)
    public string Slot { get; init; } = "";        // état instantané : « auto », ou son numéro
    public string? Thumb { get; init; }            // image à afficher (chemin sur la carte)

    /// <summary>Une carte commune, un dossier de réglages ou un dossier choisi à la main ne se vident pas d'ici.</summary>
    public bool Deletable => Kind is not ("shared" or "config" or "custom");

    [JsonIgnore] public List<FsEntry> Content { get; init; } = [];
}

/// <summary>Tout ce qu'on sait des sauvegardes d'un jeu : ce qui existe, et où ranger ce qu'on importe.</summary>
public sealed class SaveScan
{
    public required IConsoleFs Fs { get; init; }
    public required string Roms { get; init; }
    public required string System { get; init; }
    public required string Game { get; init; }
    public required string Stem { get; init; }
    public bool IsPort { get; init; }

    public List<SaveItem> Items { get; } = [];

    /// <summary>Dossiers où l'émulateur lit la sauvegarde et les états instantanés.</summary>
    public string BatteryDir { get; set; } = "";
    public string StateDir { get; set; } = "";

    /// <summary>Extension utilisée par la console : pour ce jeu, sinon pour les autres jeux du système.</summary>
    public string? BatteryExt { get; set; }

    /// <summary>PSP : dossiers SAVEDATA et des états ; vides si la console n'en a pas encore.</summary>
    public string PspSaves { get; set; } = "";
    public string PspStates { get; set; } = "";
    public string? DiscId { get; set; }

    /// <summary>Port : ses dossiers sur la carte, et ceux où l'on peut importer.</summary>
    public List<string> PortFolders { get; } = [];
    public List<string> Targets { get; } = [];

    /// <summary>Dossier indiqué à la main par l'utilisateur.</summary>
    public string? Custom { get; set; }
}

/// <summary>Trouve les sauvegardes d'un jeu, quel que soit le système de la console.</summary>
public sealed partial class SaveFinder(SettingsStore store, FsManager manager)
{
    private static bool IsPorts(string system) => system.Equals("ports", StringComparison.OrdinalIgnoreCase);
    private static bool IsPsp(string system) => system.ToLowerInvariant() is "psp" or "pspminis" or "psp-minis";

    public SaveScan Scan(string profileId, string system, string game)
    {
        system = RelPath.Clean(system);
        game = RelPath.Clean(game);
        if (system.Length == 0 || game.Length == 0) throw new UserError("Choisis un fichier.");
        var (fs, roms) = manager.GetSd(profileId);
        var scan = new SaveScan
        {
            Fs = fs, Roms = roms, System = system, Game = game,
            Stem = Path.GetFileNameWithoutExtension(RelPath.Name(game)), IsPort = IsPorts(system),
        };

        if (CustomFolder(profileId, system, game) is { } custom && fs.Exists(custom))
        {
            scan.Custom = custom;
            scan.Targets.Add(custom);
        }
        if (scan.IsPort) ScanPort(scan);
        else
        {
            ScanEmulated(scan, store.Profile(profileId).Os);
            if (IsPsp(system)) ScanPsp(scan, profileId);
        }
        // Dossier commun à plusieurs jeux d'un émulateur : si des fichiers portent le nom de celui-ci, eux seuls sont à lui.
        if (scan.Custom is { } chosen && !scan.Items.Any(i => i.Id == chosen || (!scan.IsPort && i.Id.StartsWith(chosen + "/", StringComparison.Ordinal))))
        {
            var folder = Folder(chosen, "custom", fs.Tree([chosen], 8));
            if (folder.Files > 0) scan.Items.Insert(0, folder);
        }
        // Plusieurs dossiers possibles : on propose d'abord celui où le joueur a sauvegardé en dernier.
        var latest = scan.Targets.ToDictionary(t => t, t => t == scan.Custom ? DateTime.MaxValue
            : scan.Items.SelectMany(i => i.Content).Where(f => f.Name.StartsWith(t + "/", StringComparison.Ordinal)).Select(f => f.Modified).DefaultIfEmpty().Max());
        scan.Targets.Sort((a, b) => latest[b].CompareTo(latest[a]));
        return scan;
    }

    // --- Émulateurs : fichiers portant le nom de la ROM ---

    /// <summary>Android : dossiers où peuvent se trouver ceux des émulateurs, selon ce que partage l'application FTP.</summary>
    private static IEnumerable<string> AndroidHomes(string roms) => new[] { "", RelPath.Dir(roms), "storage/emulated/0" }.Distinct();

    /// <summary>RetroArch d'Android : un seul dossier pour tous les systèmes, souvent découpé par émulateur.</summary>
    private static bool IsCommon(string path) => ("/" + path).Contains("/RetroArch/", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// « Tetris.srm » est-il bien à la version de ce système ? Le dossier d'un autre émulateur peut en avoir un du même nom.
    /// On regarde si les sauvegardes voisines sont, elles aussi, celles de jeux de ce système ; sinon, si un autre système a un jeu du même nom.
    /// </summary>
    private static Func<FsEntry, bool> BelongsTo(IConsoleFs fs, string roms, string system, string romDir, string stem, List<FsEntry> entries)
    {
        var games = entries.Where(e => RelPath.Dir(e.Name) == romDir && SaveFiles.Split(RelPath.Name(e.Name)) is null)
            .Select(e => Path.GetFileNameWithoutExtension(RelPath.Name(e.Name))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var folders = entries.Where(e => IsCommon(e.Name)).Select(e => (Dir: RelPath.Dir(e.Name), SaveFiles.Split(RelPath.Name(e.Name))?.Stem)).Where(e => e.Stem is not null)
            .GroupBy(e => e.Dir).ToDictionary(g => g.Key, g => RelPath.Name(g.Key).ToLowerInvariant() is "saves" or "states"   // non découpé
                || RelPath.Name(g.Key).Equals(system, StringComparison.OrdinalIgnoreCase)
                || g.Count(e => games.Contains(e.Stem!)) * 2 >= g.Count());
        var twin = new Lazy<bool>(() => fs.Tree(fs.List(roms).Where(d => d.IsDir && !d.Name.Equals(system, StringComparison.OrdinalIgnoreCase)).Select(d => RelPath.Join(roms, d.Name)).ToList(), 1)
            .Any(f => SaveFiles.Split(RelPath.Name(f.Name)) is null && Path.GetFileNameWithoutExtension(RelPath.Name(f.Name)).Equals(stem, StringComparison.OrdinalIgnoreCase)));
        return e => !IsCommon(e.Name) || folders.GetValueOrDefault(RelPath.Dir(e.Name))
            || (SaveFiles.Of(RelPath.Name(e.Name), stem) is not null && !twin.Value);
    }

    private static List<string> SaveDirs(string roms, string system, string os)
    {
        var dir = RelPath.Join(roms, system);
        List<string> dirs =
        [
            "saves/" + system,                                  // Knulli, Batocera
            RelPath.Join(roms, "savestates", system),           // ROCKNIX, AmberELEC : états instantanés
            RelPath.Join(roms, "savefiles", system), RelPath.Join(roms, "saves", system),
            dir + "/backup", dir + "/savestates",               // DraStic (DS)
            dir + "/saves", dir + "/save", dir + "/states",
        ];
        if (system.ToLowerInvariant() is "psx" or "ps1" or "playstation")
            dirs.AddRange(["saves/duckstation", dir + "/duckstation/memcards"]);
        if (os == "android")
            foreach (var home in AndroidHomes(roms))
            {
                dirs.AddRange([RelPath.Join(home, "RetroArch/saves"), RelPath.Join(home, "RetroArch/states")]);
                if (system.Equals("nds", StringComparison.OrdinalIgnoreCase)) dirs.AddRange([RelPath.Join(home, "DraStic/backup"), RelPath.Join(home, "DraStic/savestates")]);
            }
        return dirs.Distinct().ToList();
    }

    /// <summary>Fichiers à côté de la ROM et dans les dossiers de sauvegardes du système, tous jeux confondus.</summary>
    private static List<FsEntry> Entries(IConsoleFs fs, string roms, string system, string romDir, string? custom, string os)
    {
        var beside = RelPath.Join(roms, system, romDir);
        var entries = fs.List(beside).Where(e => !e.IsDir).Select(e => e with { Name = RelPath.Join(beside, e.Name) }).ToList();
        var dirs = SaveDirs(roms, system, os);
        if (custom is not null) dirs.Add(custom);
        entries.AddRange(fs.Tree(dirs.Distinct().ToList(), 4));
        return entries.Where(e => !SaveFiles.IsJunk(e.Name)).DistinctBy(e => e.Name).ToList();
    }

    /// <summary>Fichiers qui doivent suivre la ROM quand on la renomme ou qu'on la supprime (copies .bak comprises).</summary>
    public List<string> OwnFiles(string profileId, string system, string game)
    {
        if (IsPorts(system)) return [];
        var (fs, roms) = manager.GetSd(profileId);
        var stem = Path.GetFileNameWithoutExtension(RelPath.Name(game));
        var entries = Entries(fs, roms, system, RelPath.Dir(game), CustomFolder(profileId, system, game), store.Profile(profileId).Os);
        var ours = BelongsTo(fs, roms, system, RelPath.Join(roms, system, RelPath.Dir(game)), stem, entries);
        return entries.Where(ours).Select(e => e.Name).Where(n => SaveFiles.Of(RelPath.Name(n), stem) is not null).ToList();
    }

    /// <summary>Renomme les sauvegardes d'un jeu comme sa ROM ; renvoie le nombre de fichiers renommés.</summary>
    public int Rename(string profileId, string system, string game, string newStem)
    {
        var (fs, _) = manager.GetSd(profileId);
        var oldStem = Path.GetFileNameWithoutExtension(RelPath.Name(game));
        var count = 0;
        foreach (var path in OwnFiles(profileId, system, game))
        {
            var target = RelPath.Join(RelPath.Dir(path), newStem + RelPath.Name(path)[oldStem.Length..]);
            if (!string.Equals(path, target, StringComparison.OrdinalIgnoreCase) && fs.Exists(target)) continue;
            fs.Move(path, target);
            count++;
        }
        return count;
    }

    private static void ScanEmulated(SaveScan s, string os)
    {
        var romDir = RelPath.Join(s.Roms, s.System, RelPath.Dir(s.Game));
        var entries = Entries(s.Fs, s.Roms, s.System, RelPath.Dir(s.Game), s.Custom, os);
        var ours = BelongsTo(s.Fs, s.Roms, s.System, romDir, s.Stem, entries);
        entries = entries.Where(ours).ToList();
        var parts = entries.Select(e => (File: e, Part: SaveFiles.Split(RelPath.Name(e.Name)))).Where(x => x.Part is not null).ToList();
        var mine = parts.Where(x => x.Part!.Stem == s.Stem).ToList();

        foreach (var (file, part) in mine.Where(x => x.Part!.Kind != SaveFiles.Copy && !IsPicture(x.Part)))
        {
            var picture = part!.Kind == SaveFiles.State
                ? mine.FirstOrDefault(x => IsPicture(x.Part) && x.File.Name.Equals(file.Name + ".png", StringComparison.OrdinalIgnoreCase)).File : default;
            List<FsEntry> content = picture.Name is null ? [file] : [file, picture];
            s.Items.Add(new SaveItem(file.Name, part.Kind, RelPath.Name(file.Name), RelPath.Dir(file.Name), file.Size, content.Count, file.Modified)
            {
                Slot = part.Kind == SaveFiles.State ? StateSlot(part.Suffix) : "",
                Thumb = picture.Name,
                Content = content,
            });
        }
        if (s.Items.All(i => i.Kind != SaveFiles.Battery))
            s.Items.AddRange(entries.Where(e => SaveFiles.IsShared(RelPath.Name(e.Name)) && e.Name.Length > 0 && !IsCommon(e.Name)).Select(e =>
                new SaveItem(e.Name, "shared", RelPath.Name(e.Name), RelPath.Dir(e.Name), e.Size, 1, e.Modified) { Content = [e] }));

        // Où ranger une sauvegarde importée : là où ce jeu en a déjà une, sinon comme les autres jeux, sinon selon le système.
        string? Where(string kind)
        {
            var known = parts.Where(x => x.Part!.Kind == kind && !IsPicture(x.Part)).ToList();
            return known.Where(x => x.Part!.Stem == s.Stem).OrderByDescending(x => x.File.Modified).Select(x => RelPath.Dir(x.File.Name)).FirstOrDefault()
                ?? known.GroupBy(x => RelPath.Dir(x.File.Name)).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        }
        // Android, aucun jeu de ce système n'a encore de sauvegarde : le dossier de RetroArch, s'il est là.
        string? Common(string kind) => os != "android" ? null
            : AndroidHomes(s.Roms).Select(h => RelPath.Join(h, "RetroArch", kind)).FirstOrDefault(s.Fs.Exists);
        var separate = os is "knulli" or "batocera" || (os is not ("rocknix" or "amberelec" or "darkos") && s.Fs.Exists("saves/" + s.System));
        s.BatteryDir = s.Custom ?? Where(SaveFiles.Battery) ?? Common("saves") ?? (separate ? "saves/" + s.System : romDir);
        s.StateDir = Where(SaveFiles.State) ?? Common("states")
            ?? (separate ? "saves/" + s.System : os is "rocknix" or "amberelec" ? RelPath.Join(s.Roms, "savestates", s.System) : s.BatteryDir);
        s.BatteryExt = s.Items.Where(i => i.Kind == SaveFiles.Battery).OrderByDescending(i => i.Modified)
                .Select(i => SaveFiles.Split(i.Name)!.Suffix).FirstOrDefault()
            ?? parts.Where(x => x.Part!.Kind == SaveFiles.Battery && RelPath.Dir(x.File.Name) == s.BatteryDir)
                .GroupBy(x => x.Part!.Suffix.ToLowerInvariant()).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
    }

    private static bool IsPicture(SaveFiles.Part? part) => part is { Kind: SaveFiles.State } && part.Suffix.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

    private static string StateSlot(string suffix)
    {
        if (suffix.Contains("auto", StringComparison.OrdinalIgnoreCase)) return "auto";
        var digits = string.Concat(suffix.Where(char.IsAsciiDigit));
        return digits.Length == 0 ? "0" : digits;
    }

    // --- PSP ---

    private readonly ConcurrentDictionary<string, string?> _discIds = new();

    [GeneratedRegex("psp|ppsspp", RegexOptions.IgnoreCase)]
    private static partial Regex PspFolder();

    private void ScanPsp(SaveScan s, string profileId)
    {
        var psp = RelPath.Join(s.Roms, s.System);
        string[] roots =
        [
            "saves/psp/PSP", "saves/ppsspp/PSP", "saves/psp/ppsspp/PSP",           // Knulli, Batocera
            psp + "/PSP", psp + "/ppsspp/PSP", RelPath.Join(s.Roms, "psp/PSP"),     // ROCKNIX, ArkOS
            RelPath.Join(s.Roms, "gamedata/ppsspp/PSP"), psp, ".config/ppsspp/PSP",
        ];
        // Sur Android, le dossier de PPSSPP est choisi par l'utilisateur, souvent à côté des jeux (« ROMs/SAVE PSP/PSP »).
        if (store.Profile(profileId).Os == "android")
            roots = [.. AndroidHomes(s.Roms).Select(h => RelPath.Join(h, "PSP")), .. roots,
                .. s.Fs.List(s.Roms).Where(d => d.IsDir && PspFolder().IsMatch(d.Name)).Select(d => RelPath.Join(s.Roms, d.Name, "PSP"))];
        roots = roots.Distinct().ToArray();
        var dirs = s.Fs.Tree(roots.Select(r => r + "/SAVEDATA").ToList(), 2).Where(f => !SaveFiles.IsJunk(f.Name))
            .GroupBy(f => RelPath.Dir(f.Name)).Where(g => RelPath.Name(g.Key) != "SAVEDATA").ToList();
        var states = s.Fs.Tree([.. roots.Select(r => r + "/PPSSPP_STATE"), RelPath.Join(s.Roms, "savestates", s.System, "ppsspp-sa")], 1);

        s.PspSaves = dirs.GroupBy(g => RelPath.Dir(g.Key)).OrderByDescending(g => g.Max(d => d.Max(f => f.Modified))).Select(g => g.Key).FirstOrDefault()
            ?? roots.Select(r => r + "/SAVEDATA").FirstOrDefault(s.Fs.Exists) ?? "";
        s.PspStates = states.OrderByDescending(f => f.Modified).Select(f => RelPath.Dir(f.Name)).FirstOrDefault()
            ?? (s.PspSaves.Length > 0 ? RelPath.Dir(s.PspSaves) + "/PPSSPP_STATE" : "");

        s.DiscId = _discIds.GetOrAdd($"{profileId}|{s.System}|{s.Game}", _ => PspFiles.DiscId((offset, count) => s.Fs.ReadPart(RelPath.Join(s.Roms, s.System, s.Game), offset, count)));

        Dictionary<string, string> Info(string dir)
        {
            var sfo = dirs.First(d => d.Key == dir).FirstOrDefault(f => RelPath.Name(f.Name).Equals("PARAM.SFO", StringComparison.OrdinalIgnoreCase));
            return sfo.Name is null ? [] : PspFiles.ReadSfo(s.Fs.Read(sfo.Name));
        }
        var mine = dirs.Where(d => s.DiscId is not null && RelPath.Name(d.Key).StartsWith(s.DiscId, StringComparison.OrdinalIgnoreCase)).ToList();
        // Image illisible (.chd), ou jeu qui range ses sauvegardes sous un autre identifiant : on compare les titres.
        if (mine.Count == 0)
            mine = dirs.Take(80).Where(d => Info(d.Key).GetValueOrDefault("TITLE") is { Length: > 0 } title && NameMatch.Score(s.Stem, title) >= NameMatch.Accept).ToList();

        foreach (var dir in mine)
        {
            var info = Info(dir.Key);
            var title = string.Join(" — ", new[] { info.GetValueOrDefault("TITLE"), info.GetValueOrDefault("SAVEDATA_TITLE") }
                .Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.ReplaceLineEndings(" ")).Distinct());
            var icon = dir.FirstOrDefault(f => RelPath.Name(f.Name).Equals("ICON0.PNG", StringComparison.OrdinalIgnoreCase)).Name;
            s.Items.Add(Folder(dir.Key, "psp", dir) with { Title = title, Thumb = icon });
        }
        if (s.DiscId is null) return;
        foreach (var state in states.Where(f => RelPath.Name(f.Name).StartsWith(s.DiscId, StringComparison.OrdinalIgnoreCase) && f.Name.EndsWith(".ppst", StringComparison.OrdinalIgnoreCase)))
        {
            var picture = states.FirstOrDefault(f => f.Name.Equals(state.Name[..^5] + ".jpg", StringComparison.OrdinalIgnoreCase));
            var slot = int.TryParse(state.Name[..^5].Split('_')[^1], out var n) ? (n + 1).ToString() : "";
            List<FsEntry> content = picture.Name is null ? [state] : [state, picture];
            s.Items.Add(new SaveItem(state.Name, SaveFiles.State, RelPath.Name(state.Name), RelPath.Dir(state.Name), state.Size, content.Count, state.Modified)
            { Slot = slot, Thumb = picture.Name, Content = content });
        }
    }

    private static SaveItem Folder(string path, string kind, IEnumerable<FsEntry> files)
    {
        var content = files.Where(f => !SaveFiles.IsJunk(f.Name) && (kind == "psp" || !SaveFiles.IsSecret(RelPath.Name(f.Name)))).ToList();
        return new SaveItem(path, kind, RelPath.Name(path), RelPath.Dir(path), content.Sum(f => f.Size), content.Count,
            content.Count == 0 ? default : content.Max(f => f.Modified)) { Content = content };
    }

    // --- Ports : chacun range ses sauvegardes à sa façon, dans son propre dossier ---

    [GeneratedRegex(@"^(save[sd]?|save[-_ ]?(data|games?|files?|slots?)([-_ ]home)?|saved[-_ ]?games?|userfiles|userdata|profiles|appdata|my games|user_data)$", RegexOptions.IgnoreCase)]
    private static partial Regex SaveDirName();

    /// <summary>Dossiers du jeu lui-même (textures, code source, outils) : un « save » n'y est jamais une partie.</summary>
    [GeneratedRegex(@"^(assets.*|res|resources|textures?|sounds?|audio|music|art|libs?(\..*)?|src|source|tools|licenses?|docs?|patch(es)?|box(86|64).*|runtime|scripts|addons|portmaster|seed)$|backup|\.bak$|\.old$|[._-](avant|before)", RegexOptions.IgnoreCase)]
    private static partial Regex NotSaveDir();

    [GeneratedRegex(@"\.(sav|save|srm|sgm|ess|omwsave|usr)$|^gta.*sf\d+\.b$|(^|[^a-z])saves?([^a-z].*)?\.(sb|dat|bin|json|db|sqlite|txt|ini)$", RegexOptions.IgnoreCase)]
    private static partial Regex SaveFileName();

    [GeneratedRegex(@"^(\.?conf(ig)?|\.local|user)$", RegexOptions.IgnoreCase)]
    private static partial Regex ConfigDirName();

    private static void ScanPort(SaveScan s)
    {
        var root = RelPath.Join(s.Roms, s.System);
        s.PortFolders.AddRange(ConsoleLibrary.PortSaveFolders(s.Fs, root, RelPath.Name(s.Game)).Select(f => RelPath.Join(root, f)));

        foreach (var folder in s.PortFolders)
        {
            // Un dossier de sauvegardes encore vide compte aussi : on peut déjà y importer une partie.
            var spots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var configs = new List<string>();
            foreach (var dir in s.Fs.FindDirs(folder, 8))
            {
                if (SpotOf(dir) is { Length: > 0 } spot) spots.Add(spot);
                else if (ConfigDirName().IsMatch(dir)) configs.Add(dir);
            }
            var files = s.Fs.FindFiles(folder, null, 9).Where(f => !SaveFiles.IsJunk(f)).ToList();
            var loose = files.Where(f => SaveFileName().IsMatch(RelPath.Name(f)) && !SaveFiles.IsSecret(RelPath.Name(f)) && SpotOf(RelPath.Dir(f)) is null).ToList();

            // « AppData/Local/NFS Underground 2/… » : les dossiers intermédiaires de Windows n'apprennent rien.
            foreach (var spot in spots.Select(p => Descend(p, files)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
                AddFolder(s, RelPath.Join(folder, spot), "folder");

            foreach (var group in loose.GroupBy(RelPath.Dir))
            {
                var dir = RelPath.Join(folder, group.Key);
                if (!s.Targets.Contains(dir)) s.Targets.Add(dir);
                var names = group.Select(RelPath.Name).ToHashSet();
                foreach (var file in s.Fs.List(dir).Where(e => !e.IsDir && names.Contains(e.Name)).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                {
                    var path = RelPath.Join(dir, file.Name);
                    s.Items.Add(new SaveItem(path, "file", file.Name, dir, file.Size, 1, file.Modified) { Content = [file with { Name = path }] });
                }
            }
            // Beaucoup de ports PortMaster gardent réglages et parties ensemble dans « conf ».
            if (spots.Count == 0 && loose.Count == 0)
                foreach (var config in configs.Order()) AddFolder(s, RelPath.Join(folder, config), "config");
        }
    }

    /// <summary>Premier dossier de sauvegardes sur ce chemin ; vide si le chemin passe par les données du jeu, null s'il n'y en a pas.</summary>
    private static string? SpotOf(string dir)
    {
        var parts = dir.Split('/');
        var at = Array.FindIndex(parts, p => SaveDirName().IsMatch(p) || NotSaveDir().IsMatch(p));
        return at < 0 ? null : NotSaveDir().IsMatch(parts[at]) ? "" : string.Join('/', parts[..(at + 1)]);
    }

    private static void AddFolder(SaveScan s, string path, string kind)
    {
        if (s.Items.Any(i => i.Id == path)) return;
        if (!s.Targets.Contains(path)) s.Targets.Add(path);
        var item = Folder(path, kind, s.Fs.Tree([path], 9));
        if (item.Files > 0) s.Items.Add(item);
    }

    private static string Descend(string spot, List<string> files)
    {
        if (!RelPath.Name(spot).Equals("AppData", StringComparison.OrdinalIgnoreCase)) return spot;
        while (true)
        {
            var below = files.Where(f => f.StartsWith(spot + "/", StringComparison.OrdinalIgnoreCase)).Select(f => f[(spot.Length + 1)..].Split('/')).ToList();
            var next = below.Select(p => p[0]).Distinct().ToList();
            if (next.Count != 1 || below.Any(p => p.Length < 3)) return spot;
            spot = RelPath.Join(spot, next[0]);
        }
    }

    // --- Dossier indiqué à la main ---

    private readonly object _gate = new();
    private readonly string _file = Path.Combine(AppPaths.DataDir, "save-folders.json");
    private Dictionary<string, string>? _custom;

    private static string Key(string profileId, string system, string game) => $"{profileId}|{system}|{game}";

    private Dictionary<string, string> LoadCustom()
    {
        if (_custom is not null) return _custom;
        try { _custom = File.Exists(_file) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_file)) : null; }
        catch (JsonException) { }
        return _custom ??= [];
    }

    private string? CustomFolder(string profileId, string system, string game)
    {
        lock (_gate) return LoadCustom().GetValueOrDefault(Key(profileId, system, game));
    }

    /// <summary>Retient le dossier de sauvegardes d'un jeu (null = l'oublier).</summary>
    public void SetCustom(string profileId, string system, string game, string? path)
    {
        var key = Key(profileId, RelPath.Clean(system), RelPath.Clean(game));
        if (path is not null)
        {
            path = RelPath.Clean(path);
            var (fs, roms) = manager.GetSd(profileId);
            var romsDepth = roms.Length == 0 ? 0 : 1;
            // La carte entière, « roms », « roms/gba » ou « bios » : trop large pour un seul jeu.
            var depth = path.Length == 0 ? 0 : path.Split('/').Length;
            var inRoms = roms.Length == 0 || path == roms || path.StartsWith(roms + "/", StringComparison.OrdinalIgnoreCase);
            if (depth < 2 || (inRoms && depth < romsDepth + 2))
                throw new UserError("Ce dossier contient bien plus que les sauvegardes de ce jeu. Choisis un dossier plus précis.");
            if (!fs.Exists(path)) throw new UserError("Dossier introuvable : {0}", path);
        }
        lock (_gate)
        {
            var map = LoadCustom();
            if (path is null) map.Remove(key); else map[key] = path;
            File.WriteAllText(_file, JsonSerializer.Serialize(map), new UTF8Encoding(false));
        }
    }

    /// <summary>Le jeu a changé de nom : son dossier choisi à la main le suit.</summary>
    public void GameRenamed(string profileId, string system, string game, string newGame)
    {
        lock (_gate)
        {
            var map = LoadCustom();
            if (!map.Remove(Key(profileId, system, game), out var path)) return;
            map[Key(profileId, system, newGame)] = path;
            File.WriteAllText(_file, JsonSerializer.Serialize(map), new UTF8Encoding(false));
        }
    }
}

using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>
/// Import et export des sauvegardes d'un jeu. Rien n'est jamais remplacé ni effacé sur la console sans qu'une copie
/// ait d'abord été gardée sur le PC.
/// </summary>
public sealed partial class SaveManager(SettingsStore store, SaveFinder finder)
{
    private const string ManifestName = "retroscrap.json";
    private const int BackupsKept = 10;

    /// <summary>Fiche jointe aux .zip : permet de remettre chaque fichier à sa place, même sous un autre nom de jeu.</summary>
    /// <param name="Files">Nom dans le zip → chemin sur la carte.</param>
    private sealed record Manifest(string App, int Format, string System, string Game, string Stem, Dictionary<string, string> Files);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public sealed record Backup(string Id, string Reason, DateTime Date, long Size, List<string> Files);

    // --- État ---

    public object Status(string profileId, string system, string game)
    {
        var s = finder.Scan(profileId, system, game);
        return new
        {
            items = s.Items.OrderBy(i => i.Kind switch { SaveFiles.Battery => 0, "psp" => 1, "custom" => 2, "folder" => 3, "file" => 4, SaveFiles.Clock => 5, SaveFiles.State => 6, _ => 7 })
                .ThenByDescending(i => i.Kind == SaveFiles.State ? i.Modified : default).ToList(),
            custom = s.Custom,
            isPort = s.IsPort,
            discId = s.DiscId,
            // Dossier ouvert en premier quand l'utilisateur doit montrer où sont les sauvegardes.
            start = s.PortFolders.FirstOrDefault() ?? RelPath.Join(s.Roms, s.System, RelPath.Dir(s.Game)),
            canImport = !s.IsPort || s.Targets.Count > 0,
            targets = s.Targets,
            running = IsRunning(profileId, s),
            backups = Backups(profileId, s.System, s.Game),
        };
    }

    [GeneratedRegex(@"^(retroarch.*|ra32.*|ppsspp.*|drastic|melonds.*|duckstation.*|flycast.*|mupen64plus.*|yabasanshiro.*|dolphin.*|aethersx2.*|pcsx.*|scummvm|openbor.*|advmame|mame.*|azahar.*|mgba.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex Emulator();

    /// <summary>Un jeu lancé réécrit sa sauvegarde en se fermant : ce qu'on importerait serait perdu.</summary>
    private bool IsRunning(string profileId, SaveScan s)
    {
        if (store.Profile(profileId).Mode != "ssh") return false;
        try
        {
            if (!s.IsPort) return s.Fs.Exec("cat /proc/[0-9]*/comm 2>/dev/null; true").Split('\n').Any(n => Emulator().IsMatch(n.Trim()));
            var dirs = s.Fs.Exec("readlink /proc/[0-9]*/cwd 2>/dev/null; true").Split('\n');
            return s.PortFolders.Any(f => dirs.Any(d => (d.Trim() + "/").Contains("/" + f + "/", StringComparison.Ordinal)));
        }
        catch (UserError) { return false; }   // commande absente de cette console : simple confort, on s'en passe
    }

    // --- Avancement (gros dossiers) ---

    private sealed record Step(string Phase, long Done, long Total, Transfer? Job = null);
    private volatile Step? _step;

    public object Progress()
    {
        var step = _step;
        return new
        {
            active = step is not null, phase = step?.Phase ?? "", done = (step?.Done ?? 0) + (step?.Job?.Done ?? 0), total = step?.Total ?? 0,
            idle = Math.Round(step?.Job?.Idle ?? 0),   // secondes sans réponse de la console
        };
    }

    // Une seule opération à la fois : deux imports mélangés n'auraient aucun sens.
    private readonly Lock _gate = new();

    // --- Export ---

    /// <summary>Fichiers prêts à être téléchargés par l'interface : jeton → fichier temporaire et nom proposé.</summary>
    private readonly ConcurrentDictionary<string, (string File, string Name)> _downloads = new();

    public object Export(string profileId, string system, string game, List<string> ids)
    {
        lock (_gate)
        {
            var s = finder.Scan(profileId, system, game);
            var items = Pick(s, ids);
            var token = Guid.NewGuid().ToString("N");
            var temp = Path.Combine(TempDir(), token + ".export");
            var files = items.SelectMany(i => i.Content).DistinctBy(f => f.Name).ToList();
            if (files.Count == 0) throw new UserError("Ce dossier est vide : il n'y a rien à exporter.");
            string name;
            try
            {
                if (items.Count == 1 && files.Count == 1 && items[0].Kind is not ("psp" or "folder" or "config" or "custom"))
                {
                    // Un seul fichier : tel quel, directement utilisable dans un émulateur sur PC.
                    name = RelPath.Name(files[0].Name);
                    var job = new Transfer();
                    _step = new Step("export", 0, files[0].Size, job);
                    using var output = File.Create(temp);
                    s.Fs.Download(files[0].Name, output, job);
                }
                else
                {
                    name = SafeName($"{s.Stem} - {Tr.T("sauvegardes")} {DateTime.Now:yyyy-MM-dd}") + ".zip";
                    WriteZip(s, files, temp, "export");
                }
            }
            catch { File.Delete(temp); throw; }
            finally { _step = null; }
            _downloads[token] = (temp, name);
            return new { token, name, size = new FileInfo(temp).Length };
        }
    }

    /// <summary>Le fichier temporaire est effacé dès qu'il a été envoyé.</summary>
    public (Stream Stream, string Name) Download(string token)
    {
        if (!_downloads.TryRemove(token, out var item)) throw new UserError("Ce fichier n'est plus disponible : relance l'export.");
        return (new FileStream(item.File, FileMode.Open, FileAccess.Read, FileShare.None, 1 << 16, FileOptions.DeleteOnClose), item.Name);
    }

    private static List<SaveItem> Pick(SaveScan s, List<string> ids)
    {
        // Seuls des éléments trouvés à l'instant sont acceptés, jamais un chemin quelconque.
        var items = s.Items.Where(i => ids.Contains(i.Id)).ToList();
        if (items.Count == 0 || items.Count != ids.Distinct().Count())
            throw new UserError("Ces sauvegardes ont changé sur la console. Ferme cette fenêtre et rouvre-la.");
        return items;
    }

    /// <summary>Nom d'un fichier dans le zip : lisible, et suffisant pour le remettre à la main sur une autre console.</summary>
    private static string EntryName(SaveScan s, string path)
    {
        if (s.Custom is not null && path.StartsWith(s.Custom + "/", StringComparison.Ordinal)) return RelPath.Join(RelPath.Name(s.Custom), path[(s.Custom.Length + 1)..]);
        var root = RelPath.Join(s.Roms, s.System) + "/";
        if (s.IsPort && path.StartsWith(root, StringComparison.Ordinal)) return path[root.Length..];
        if (s.PspSaves.Length > 0 && path.StartsWith(s.PspSaves + "/", StringComparison.Ordinal)) return "SAVEDATA/" + path[(s.PspSaves.Length + 1)..];
        return RelPath.Name(path);
    }

    private void WriteZip(SaveScan s, IReadOnlyCollection<FsEntry> files, string target, string phase)
    {
        var total = files.Sum(f => f.Size);
        long done = 0;
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var zip = ZipFile.Open(target, ZipArchiveMode.Create, Encoding.UTF8);
        foreach (var file in files)
        {
            var job = new Transfer();
            _step = new Step(phase, done, total, job);
            var name = EntryName(s, file.Name);
            if (names.ContainsKey(name)) name = file.Name;   // même nom à deux endroits de la carte
            names[name] = file.Name;
            var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
            if (file.Modified.Year is >= 1980 and < 2108) entry.LastWriteTime = file.Modified;
            using var stream = entry.Open();
            s.Fs.Download(file.Name, stream, job);
            done += file.Size;
        }
        using var writer = new StreamWriter(zip.CreateEntry(ManifestName).Open(), new UTF8Encoding(false));
        writer.Write(JsonSerializer.Serialize(new Manifest("RetroScrap", 1, s.System, s.Game, s.Stem, names), Json));
    }

    // --- Copies de sécurité ---

    private static string BackupDir(string profileId, string system, string game) =>
        Path.Combine(AppPaths.DataDir, "saves", SafeName(profileId), SafeName(system.Replace('/', '_')), SafeName(game.Replace('/', '_')));

    private static string SafeName(string name)
    {
        name = Regex.Replace(name, @"[\\/:*?""<>|\x00-\x1F]", "_").Trim().TrimEnd('.');
        return name.Length > 120 ? name[..120].TrimEnd() : name;
    }

    private void MakeBackup(string profileId, SaveScan s, IReadOnlyCollection<FsEntry> files, string reason)
    {
        if (files.Count == 0) return;
        var dir = Directory.CreateDirectory(BackupDir(profileId, s.System, s.Game)).FullName;
        var name = $"{DateTime.Now:yyyyMMdd-HHmmss}_{reason}";
        for (var i = 2; File.Exists(Path.Combine(dir, name + ".zip")); i++) name = $"{DateTime.Now:yyyyMMdd-HHmmss}-{i}_{reason}";
        var temp = Path.Combine(dir, name + ".tmp");
        try
        {
            WriteZip(s, files, temp, "backup");
            File.Move(temp, Path.Combine(dir, name + ".zip"));
        }
        catch { File.Delete(temp); throw; }
        foreach (var old in new DirectoryInfo(dir).GetFiles("*.zip").OrderByDescending(f => f.LastWriteTimeUtc).Skip(BackupsKept)) old.Delete();
    }

    private static List<Backup> Backups(string profileId, string system, string game)
    {
        var dir = new DirectoryInfo(BackupDir(profileId, system, game));
        var result = new List<Backup>();
        if (!dir.Exists) return result;
        foreach (var file in dir.GetFiles("*.zip").OrderByDescending(f => f.LastWriteTimeUtc))
        {
            var parts = Path.GetFileNameWithoutExtension(file.Name).Split('_');
            if (parts.Length != 2 || !DateTime.TryParseExact(parts[0][..Math.Min(15, parts[0].Length)], "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
            try
            {
                using var zip = ZipFile.OpenRead(file.FullName);
                result.Add(new Backup(Path.GetFileNameWithoutExtension(file.Name), parts[1], date, zip.Entries.Where(e => e.FullName != ManifestName).Sum(e => e.Length),
                    zip.Entries.Where(e => e.FullName != ManifestName).Select(e => e.FullName).Take(200).ToList()));
            }
            catch (InvalidDataException) { }   // copie abîmée : inutilisable, on ne la propose pas
        }
        return result;
    }

    /// <summary>Date du dernier import qui a remplacé une sauvegarde de ce jeu : un suspect quand il plante depuis.</summary>
    public static DateTime? LastImport(string profileId, string system, string game) =>
        Backups(profileId, system, game).FirstOrDefault(b => b.Reason == "import")?.Date;

    private static string BackupFile(string profileId, SaveScan s, string id)
    {
        var file = Path.Combine(BackupDir(profileId, s.System, s.Game), SafeName(id) + ".zip");
        return File.Exists(file) ? file : throw new UserError("Cette copie de sécurité n'existe plus.");
    }

    public object ExportBackup(string profileId, string system, string game, string id)
    {
        var s = finder.Scan(profileId, system, game);
        var token = Guid.NewGuid().ToString("N");
        var temp = Path.Combine(TempDir(), token + ".export");
        File.Copy(BackupFile(profileId, s, id), temp);
        var name = SafeName($"{s.Stem} - {Tr.T("sauvegardes")} {id.Split('_')[0]}") + ".zip";
        _downloads[token] = (temp, name);
        return new { token, name, size = new FileInfo(temp).Length };
    }

    /// <summary>Le jeu a changé de nom : ses copies de sécurité et son dossier choisi à la main le suivent.</summary>
    public void GameRenamed(string profileId, string system, string game, string newGame)
    {
        system = RelPath.Clean(system);
        game = RelPath.Clean(game);
        if (game == newGame) return;
        finder.GameRenamed(profileId, system, game, newGame);
        var (from, to) = (BackupDir(profileId, system, game), BackupDir(profileId, system, newGame));
        try { if (Directory.Exists(from) && !Directory.Exists(to)) Directory.Move(from, to); }
        catch (IOException e) { Log.Error("Copies de sécurité du jeu renommé", e); }
    }

    // --- Réception des fichiers à importer ---

    private static string TempDir() => Directory.CreateDirectory(Path.Combine(AppPaths.LocalDir, "saves-tmp")).FullName;

    /// <summary>Restes d'une session précédente (fenêtre fermée avant la fin d'un import).</summary>
    public static void CleanTemp()
    {
        try { Directory.Delete(TempDir(), true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static string StageDir(string stage) => Guid.TryParseExact(stage, "N", out _)
        ? Path.Combine(TempDir(), stage) : throw new UserError("Chemin refusé : {0}", stage);

    public void Stage(string stage, string path, Stream data)
    {
        var rel = RelPath.Clean(path);
        if (rel.Length == 0) throw new UserError("Nom de fichier manquant.");
        var target = Path.Combine(StageDir(stage), "in", rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using var file = File.Create(target);
        data.CopyTo(file, 1 << 20);
    }

    public void Discard(string stage)
    {
        _plans.TryRemove(stage, out _);
        try { if (Directory.Exists(StageDir(stage))) Directory.Delete(StageDir(stage), true); }
        catch (IOException) { }   // encore ouvert : effacé au prochain démarrage
    }

    private sealed record Incoming(string Rel, string Local, long Size)
    {
        public string Name => RelPath.Name(Rel);
    }

    private static (List<Incoming> Files, Manifest? Manifest) Staged(string stage)
    {
        var root = StageDir(stage);
        var input = Path.Combine(root, "in");
        if (!Directory.Exists(input)) throw new UserError("Aucun fichier à importer.");
        var given = Directory.GetFiles(input, "*", SearchOption.AllDirectories);
        if (given.FirstOrDefault(f => Path.GetExtension(f).ToLowerInvariant() is ".7z" or ".rar") is { } archive)
        {
            var unpacked = Path.Combine(root, "archive");
            if (given.Length > 1 || (!Directory.Exists(unpacked) && !Archive.Extract(archive, unpacked)))
            {
                try { Directory.Delete(unpacked, true); } catch (IOException) { }
                throw new UserError("« {0} » : décompresse d'abord cette archive (seul le format .zip est lu directement).", Path.GetFileName(archive));
            }
            input = unpacked;
            given = Directory.GetFiles(input, "*", SearchOption.AllDirectories);
        }

        if (given.Length > 1 && given.Any(f => Path.GetDirectoryName(f) == input && Path.GetExtension(f).Equals(".zip", StringComparison.OrdinalIgnoreCase)))
            throw new UserError("Importe une seule archive .zip à la fois, sans autre fichier.");
        if (given.Length == 1 && Path.GetExtension(given[0]).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            var output = Path.Combine(root, "zip");
            if (!Directory.Exists(output)) Unzip(given[0], output);
            input = output;
        }
        var manifestFile = Path.Combine(input, ManifestName);
        Manifest? manifest = null;
        if (File.Exists(manifestFile))
        {
            try { manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(manifestFile), Json); }
            catch (JsonException) { }
            if (manifest is not { App: "RetroScrap", Files: not null, Stem: not null }) manifest = null;
        }
        var files = Directory.GetFiles(input, "*", SearchOption.AllDirectories)
            .Select(f => new Incoming(Path.GetRelativePath(input, f).Replace(Path.DirectorySeparatorChar, '/'), f, new FileInfo(f).Length))
            .Where(f => f.Rel != ManifestName && !SaveFiles.IsJunk(f.Rel))
            .OrderBy(f => f.Rel, StringComparer.OrdinalIgnoreCase).ToList();
        if (files.Count == 0) throw new UserError("Aucun fichier à importer.");
        return (files, manifest);
    }

    private static void Unzip(string file, string output)
    {
        try
        {
            using var zip = ZipFile.OpenRead(file);
            if (zip.Entries.Count > 20_000 || zip.Entries.Sum(e => e.Length) > 4L << 30)
                throw new UserError("Cette archive est trop grosse pour être une sauvegarde.");
            foreach (var entry in zip.Entries.Where(e => !e.FullName.EndsWith('/') && !e.FullName.EndsWith('\\')))
            {
                // RelPath.Clean refuse « .. » et les chemins absolus : rien ne peut sortir du dossier temporaire.
                var target = Path.Combine(output, RelPath.Clean(entry.FullName).Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, true);
            }
        }
        catch (InvalidDataException)
        {
            throw new UserError("« {0} » est abîmé ou n'est pas une archive .zip.", Path.GetFileName(file));
        }
    }

    // --- Préparation d'un import : rien n'est écrit, l'utilisateur voit ce qui va se passer ---

    /// <summary>Une copie à faire. <c>Length</c> : début du fichier à garder (tout, sauf conversion).</summary>
    private sealed record Write(Incoming Source, string Target, long Length);

    private sealed record Plan(string Profile, string System, string Game, List<Write> Writes, List<string> ReplacedDirs, bool SetAsideAuto);

    private readonly ConcurrentDictionary<string, Plan> _plans = new();

    /// <summary><paramref name="flip"/> : l'autre sens des octets, pour une sauvegarde d'accessoire GBA que le jeu ne reconnaît pas.</summary>
    public object Prepare(string profileId, string system, string game, string stage, string? into, bool flip = false)
    {
        lock (_gate)
        {
            var (files, manifest) = Staged(stage);
            var s = finder.Scan(profileId, system, game);
            (files, var canFlip) = Converted(s, files, stage, flip);
            var warnings = new List<string>();
            var skipped = new List<string>();
            var replacedDirs = new List<string>();
            if (into is not null && !s.Targets.Contains(into)) into = null;

            List<Write> writes;
            // Dossier choisi à la main pour un émulateur : un « Jeu.sav » doit quand même prendre le nom de la ROM.
            var folderMode = s.IsPort || (s.Custom is not null && files.Any(f => SaveFiles.Split(f.Name) is null));
            if (!folderMode && files.Any(f => IsPspFile(f.Name))) writes = PlanPsp(s, files, warnings, skipped, replacedDirs);
            else if (folderMode) writes = PlanFolder(s, files, manifest, into ??= s.Targets.FirstOrDefault(), skipped);
            else writes = PlanEmulated(s, files, manifest, warnings, skipped);

            foreach (var file in writes.Select(w => w.Source).Where(f => IsWebPage(f.Local)))
                throw new UserError("« {0} » est une page web, pas une sauvegarde : le téléchargement a échoué. Télécharge à nouveau le fichier.", file.Name);

            var existing = Existing(s.Fs, writes.Select(w => w.Target));
            // Un port écrit pour Windows ne distingue pas les majuscules, la console si : on reprend le nom déjà en place.
            writes = writes.Select(w => existing.TryGetValue(w.Target, out var old) && old.Name != w.Target ? w with { Target = old.Name } : w).ToList();

            var auto = AutoStates(s, writes);
            _plans[stage] = new Plan(profileId, s.System, s.Game, writes, replacedDirs, auto.Count > 0);
            return new
            {
                lines = writes.Select(w =>
                {
                    var replaces = existing.TryGetValue(w.Target, out var old);
                    return new { source = w.Source.Rel, target = RelPath.Name(w.Target), folder = RelPath.Dir(w.Target), size = w.Length,
                        replaces, oldSize = old.Size, oldDate = old.Modified };
                }).ToList(),
                setAside = auto.Select(RelPath.Name).ToList(),
                warnings = warnings.Distinct().ToList(),
                skipped,
                targets = folderMode ? s.Targets : [],
                into,
                running = IsRunning(profileId, s),
                canFlip,
            };
        }
    }

    /// <summary>
    /// Fichiers d'accessoires téléchargés à la main (.duc, .xps, .gme…) : ils sont remplacés par la sauvegarde brute qu'ils contiennent.
    /// Les autres ne changent pas.
    /// </summary>
    private static (List<Incoming> Files, bool CanFlip) Converted(SaveScan s, List<Incoming> files, string stage, bool flip)
    {
        if (s.IsPort || SaveFormats.Family(s.System) is not { } family) return (files, false);
        var result = new List<Incoming>();
        var canFlip = false;
        foreach (var file in files)
        {
            var save = file.Size < 16 << 20 && IsAccessory(file.Local) ? SaveFormats.Read(family, file.Name, File.ReadAllBytes(file.Local)).FirstOrDefault() : null;
            if (save is null) { result.Add(file); continue; }
            var (converted, guessed) = SaveConvert.Finish(s, save, flip);
            canFlip |= guessed;
            var (path, data) = converted[0];
            var rel = RelPath.Join(RelPath.Dir(file.Rel), RelPath.Name(path));
            var local = Path.Combine(StageDir(stage), "converted", RelPath.Clean(rel).Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(local)!);
            File.WriteAllBytes(local, data);
            result.Add(new Incoming(rel, local, data.Length));
        }
        return (result, canFlip);
    }

    private static bool IsAccessory(string file)
    {
        using var stream = File.OpenRead(file);
        var head = new byte[32];
        return SaveFormats.IsAccessory(head.AsSpan(0, stream.ReadAtLeast(head, head.Length, false)));
    }

    /// <summary>Fichiers déjà présents aux emplacements visés, sans tenir compte des majuscules.</summary>
    private static Dictionary<string, FsEntry> Existing(IConsoleFs fs, IEnumerable<string> targets)
    {
        var result = new Dictionary<string, FsEntry>(StringComparer.OrdinalIgnoreCase);
        var wanted = targets.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in fs.Tree(wanted.Select(RelPath.Dir).Distinct().ToList(), 1))
            if (wanted.Contains(file.Name) && (!result.ContainsKey(file.Name) || targets.Contains(file.Name))) result[file.Name] = file;
        return result;
    }

    /// <summary>
    /// État instantané automatique : au lancement, la console le reprendrait et ignorerait la sauvegarde importée.
    /// </summary>
    private static List<string> AutoStates(SaveScan s, IEnumerable<Write> writes)
    {
        var targets = writes.Select(w => w.Target).ToList();
        if (!targets.Any(t => SaveFiles.Of(RelPath.Name(t), s.Stem) is { Kind: SaveFiles.Battery })) return [];
        return s.Items.Where(i => i is { Kind: SaveFiles.State, Slot: "auto" } && !targets.Contains(i.Id)).SelectMany(i => i.Content).Select(f => f.Name).ToList();
    }

    private static bool IsWebPage(string file)
    {
        using var stream = File.OpenRead(file);
        var head = new byte[64];
        var text = Encoding.ASCII.GetString(head, 0, stream.ReadAtLeast(head, head.Length, false)).TrimStart('?', '\uFFFD', ' ', '\r', '\n', '\t');
        return text.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase) || text.StartsWith("<html", StringComparison.OrdinalIgnoreCase);
    }

    private const int CardSize = 128 * 1024;

    private static List<Write> PlanEmulated(SaveScan s, List<Incoming> files, Manifest? manifest, List<string> warnings, List<string> skipped)
    {
        var known = files.Select(f => (File: f, Part: SaveFiles.Split(f.Name))).Where(x => x.Part is { Kind: not SaveFiles.Copy }).ToList();
        skipped.AddRange(files.Where(f => known.All(k => k.File != f)).Select(f => f.Rel));
        if (known.Count == 0 && files.Count == 1 && SaveFiles.IsShared(files[0].Name) && s.Items.FirstOrDefault(i => i.Kind == "shared" && i.Name.Equals(files[0].Name, StringComparison.OrdinalIgnoreCase)) is { } card)
        {
            warnings.Add(Tr.T("Cette carte mémoire est commune à tous les jeux de ce système : leurs sauvegardes seront toutes remplacées."));
            skipped.Clear();
            return [new Write(files[0], card.Id, files[0].Size)];
        }
        if (known.Count == 0)
            throw new UserError("Aucune sauvegarde reconnue. Formats acceptés : .srm, .sav, .state, .rtc, .dsv, .mcr… ou un .zip qui en contient.");

        // Une archive peut contenir les sauvegardes de plusieurs jeux : on ne prend que celles de celui-ci.
        var groups = known.GroupBy(k => k.Part!.Stem).ToList();
        var group = groups.FirstOrDefault(g => g.Key == s.Stem) ?? groups.FirstOrDefault(g => g.Key == manifest?.Stem);
        if (group is null && groups.Count == 1) group = groups[0];
        group ??= groups.Select(g => (Group: g, Score: NameMatch.Score(s.Stem, g.Key))).Where(x => x.Score >= NameMatch.Accept).OrderByDescending(x => x.Score).Select(x => x.Group).FirstOrDefault();
        if (group is null)
            throw new UserError("Ces fichiers viennent de plusieurs jeux ({0}). Choisis seulement ceux de « {1} ».", string.Join(", ", groups.Take(4).Select(g => g.Key)), s.Stem);
        skipped.AddRange(known.Where(k => k.Part!.Stem != group.Key).Select(k => k.File.Rel));

        var current = s.Items.Where(i => i.Kind == SaveFiles.Battery).OrderByDescending(i => i.Modified).FirstOrDefault();
        var writes = new List<Write>();
        foreach (var (file, part) in group)
        {
            if (file.Size == 0) { skipped.Add(file.Rel); continue; }
            var (suffix, length, dir) = (part!.Suffix, file.Size, s.BatteryDir);
            if (part.Kind == SaveFiles.State)
            {
                dir = s.StateDir;
                if (manifest is null) warnings.Add(Tr.T("Une sauvegarde instantanée ne s'ouvre qu'avec l'émulateur qui l'a créée."));
            }
            else if (part.Kind == SaveFiles.Battery)
            {
                suffix = ConsoleSuffix(s, part.Suffix);
                if (part.Suffix.Equals(".dsv", StringComparison.OrdinalIgnoreCase) && !suffix.Equals(".dsv", StringComparison.OrdinalIgnoreCase)) length = WithoutDesmumeFooter(file);
                if (s.System.ToLowerInvariant() is "psx" or "ps1" && SaveFiles.IsRaw(suffix) && length != CardSize)
                    warnings.Add(Tr.F("Une carte mémoire PlayStation fait 128 Ko, celle-ci fait {0} Ko : elle risque de ne pas fonctionner.", Kilobytes(length)));
                else if (current is not null && SaveFiles.Split(current.Name)!.Suffix.Equals(suffix, StringComparison.OrdinalIgnoreCase) && Math.Abs(current.Size - length) > 64)
                    warnings.Add(Tr.F("La sauvegarde importée fait {0} Ko, celle de la console {1} Ko : elle vient peut-être d'un autre jeu, d'une autre version ou d'un autre émulateur.", Kilobytes(length), Kilobytes(current.Size)));
                if (s.BatteryExt is { } usual && !suffix.Equals(usual, StringComparison.OrdinalIgnoreCase))
                    warnings.Add(Tr.F("Cette console utilise des sauvegardes {0} pour ce système : elle ignorera peut-être un fichier {1}.", usual, suffix));
            }
            writes.Add(new Write(file, RelPath.Join(dir, s.Stem + suffix), length));
        }
        if (writes.Count == 0) throw new UserError("Ces fichiers sont vides : il n'y a rien à importer.");

        // « Jeu.sav » et « Jeu.srm » visent le même fichier : celui qui a déjà la bonne extension l'emporte.
        return writes.GroupBy(w => w.Target, StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var best = g.OrderByDescending(w => w.Source.Name.EndsWith(RelPath.Name(w.Target)[s.Stem.Length..], StringComparison.OrdinalIgnoreCase)).First();
            skipped.AddRange(g.Where(w => w != best).Select(w => w.Source.Rel));
            return best;
        }).ToList();
    }

    private static string Kilobytes(long size) => (size / 1024.0).ToString(size % 1024 == 0 ? "0" : "0.#", CultureInfo.CurrentCulture);

    /// <summary>« .sav » d'un émulateur PC → extension attendue par la console.</summary>
    private static string ConsoleSuffix(SaveScan s, string suffix)
    {
        if (!SaveFiles.IsRaw(suffix)) return suffix;   // format propre à un émulateur : gardé tel quel
        if (s.BatteryExt is { } usual) return SaveFiles.IsRaw(usual) ? usual : suffix;
        return s.System.ToLowerInvariant() is "nds" or "ds" ? suffix : ".srm";
    }

    /// <summary>DeSmuME ajoute un texte à la fin de ses .dsv ; les autres émulateurs attendent la sauvegarde seule.</summary>
    private static long WithoutDesmumeFooter(Incoming file)
    {
        const int footer = 122;
        if (file.Size <= footer) return file.Size;
        using var stream = File.OpenRead(file.Local);
        stream.Seek(-footer, SeekOrigin.End);
        var tail = new byte[footer];
        stream.ReadExactly(tail);
        return tail.AsSpan().StartsWith("|<--Snip above here"u8) ? file.Size - footer : file.Size;
    }

    // --- PSP ---

    private static bool IsPspFile(string name) => name.Equals("PARAM.SFO", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".ppst", StringComparison.OrdinalIgnoreCase);

    private static List<Write> PlanPsp(SaveScan s, List<Incoming> files, List<string> warnings, List<string> skipped, List<string> replacedDirs)
    {
        if (s.PspSaves.Length == 0)
            throw new UserError("Cette console n'a pas encore de dossier de sauvegardes PSP. Lance un jeu PSP, sauvegarde une fois, puis réessaie.");
        var writes = new List<Write>();
        var used = new HashSet<Incoming>();
        foreach (var sfo in files.Where(f => f.Name.Equals("PARAM.SFO", StringComparison.OrdinalIgnoreCase)))
        {
            var dir = RelPath.Dir(sfo.Rel);
            var name = RelPath.Name(dir);
            // Fichiers choisis sans leur dossier : son nom est écrit dans PARAM.SFO.
            if (name.Length == 0) name = PspFiles.ReadSfo(File.ReadAllBytes(sfo.Local)).GetValueOrDefault("SAVEDATA_DIRECTORY") ?? "";
            if (name.Length == 0 || name.Contains("..") || name.IndexOfAny(['/', '\\', ':']) >= 0)
                throw new UserError("Choisis le dossier complet de la sauvegarde PSP (par exemple ULES00000), pas seulement ses fichiers.");
            if (s.DiscId is not null && !name.StartsWith(s.DiscId, StringComparison.OrdinalIgnoreCase))
                warnings.Add(Tr.F("« {0} » ne correspond pas à l'identifiant de ce jeu ({1}) : c'est peut-être la sauvegarde d'une autre région ou d'un autre jeu.", name, s.DiscId));
            replacedDirs.Add(RelPath.Join(s.PspSaves, name));
            foreach (var file in files.Where(f => RelPath.Dir(f.Rel) == dir && !f.Name.EndsWith(".ppst", StringComparison.OrdinalIgnoreCase)))
            {
                used.Add(file);
                writes.Add(new Write(file, RelPath.Join(s.PspSaves, name, file.Name), file.Size));
            }
        }
        foreach (var state in files.Where(f => f.Name.EndsWith(".ppst", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var file in files.Where(f => f == state || f.Name.Equals(state.Name[..^5] + ".jpg", StringComparison.OrdinalIgnoreCase)))
            {
                if (used.Add(file)) writes.Add(new Write(file, RelPath.Join(s.PspStates, file.Name), file.Size));
            }
        }
        skipped.AddRange(files.Where(f => !used.Contains(f)).Select(f => f.Rel));
        return writes;
    }

    // --- Ports et dossiers choisis à la main ---

    private static List<Write> PlanFolder(SaveScan s, List<Incoming> files, Manifest? manifest, string? into, List<string> skipped)
    {
        if (into is null) throw new UserError("RetroScrap ne sait pas où ce jeu range ses sauvegardes. Clique d'abord sur « Choisir le dossier ».") { Code = "need-folder" };
        var secret = files.Where(f => SaveFiles.IsSecret(f.Name)).ToList();
        skipped.AddRange(secret.Select(f => f.Rel));
        files = files.Except(secret).ToList();
        if (files.Count == 0) throw new UserError("Aucun fichier à importer.");

        var allowed = s.PortFolders.Concat(s.Targets).ToList();
        bool Allowed(string path) => allowed.Any(a => path.StartsWith(a + "/", StringComparison.OrdinalIgnoreCase));

        // Export de RetroScrap, ou dossier du port lui-même : chaque fichier retourne exactement à sa place.
        var ports = RelPath.Join(s.Roms, s.System);
        string? Exact(Incoming file)
        {
            var path = s.Custom is not null && file.Rel.StartsWith(RelPath.Name(s.Custom) + "/", StringComparison.OrdinalIgnoreCase)
                ? RelPath.Join(RelPath.Dir(s.Custom), file.Rel) : RelPath.Join(ports, file.Rel);
            return Allowed(path) ? path : null;
        }
        if (files.All(f => f.Rel.Contains('/') && Exact(f) is not null)) return files.Select(f => new Write(f, Exact(f)!, f.Size)).ToList();
        if (manifest is not null && manifest.System.Equals(s.System, StringComparison.OrdinalIgnoreCase) && files.All(f => manifest.Files.ContainsKey(f.Rel)))
            throw new UserError("Cette archive contient les sauvegardes de « {0} », pas celles de ce jeu.", manifest.Stem);

        // Dossier entier déposé (« Savegame ») : c'est celui de la console, pas un sous-dossier de plus.
        var top = files.Select(f => f.Rel.Split('/')[0]).Distinct().ToList();
        var strip = top.Count == 1 && files.All(f => f.Rel.Contains('/')) && top[0].Equals(RelPath.Name(into), StringComparison.OrdinalIgnoreCase);

        var present = s.Items.SelectMany(i => i.Content).Select(f => f.Name).ToList();
        return files.Select(f =>
        {
            var rel = strip ? f.Rel[(top[0].Length + 1)..] : f.Rel;
            var target = RelPath.Join(into, rel);
            // « player001.sav » déposé seul : s'il existe déjà à un seul endroit, c'est lui qu'on remplace.
            if (!present.Contains(target, StringComparer.OrdinalIgnoreCase)
                && present.Where(p => p.EndsWith("/" + rel, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: 1 } same) target = same[0];
            return new Write(f, target, f.Size);
        }).ToList();
    }

    // --- Exécution ---

    public object Import(string stage)
    {
        lock (_gate)
        {
            if (!_plans.TryGetValue(stage, out var plan)) throw new UserError("Cet import a expiré : choisis à nouveau tes fichiers.");
            var s = finder.Scan(plan.Profile, plan.System, plan.Game);
            var aside = plan.SetAsideAuto ? AutoStates(s, plan.Writes) : [];
            var result = Apply(plan.Profile, s, "import", aside, plan.ReplacedDirs,
                plan.Writes.Select(w => (w.Target, w.Length, (Func<Stream>)(() => new Portion(File.OpenRead(w.Source.Local), w.Length)))).ToList());
            Discard(stage);
            return result;
        }
    }

    public object Restore(string profileId, string system, string game, string id)
    {
        lock (_gate)
        {
            var s = finder.Scan(profileId, system, game);
            using var zip = ZipFile.OpenRead(BackupFile(profileId, s, id));
            using var reader = new StreamReader((zip.GetEntry(ManifestName) ?? throw new UserError("Cette copie de sécurité est abîmée.")).Open());
            var manifest = JsonSerializer.Deserialize<Manifest>(reader.ReadToEnd(), Json) ?? throw new UserError("Cette copie de sécurité est abîmée.");
            var writes = zip.Entries.Where(e => manifest.Files.ContainsKey(e.FullName))
                .Select(e => (Target: RelPath.Clean(manifest.Files[e.FullName]), e.Length, Open: (Func<Stream>)e.Open)).ToList();
            var aside = AutoStates(s, writes.Select(w => new Write(new Incoming("", "", 0), w.Target, 0)));
            var dirs = writes.Select(w => RelPath.Dir(w.Target)).Distinct().Where(d => s.PspSaves.Length > 0 && RelPath.Dir(d) == s.PspSaves).ToList();
            return Apply(profileId, s, "restore", aside, dirs, writes);
        }
    }

    /// <summary>Copie de sécurité, puis écriture, puis vérification. Une coupure laisse toujours l'ancienne version sur le PC.</summary>
    private object Apply(string profileId, SaveScan s, string reason, List<string> aside, List<string> replacedDirs, List<(string Target, long Length, Func<Stream> Open)> writes)
    {
        var fs = s.Fs;
        var targets = writes.Select(w => w.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        try
        {
            var replaced = Existing(fs, targets).Values.ToList();
            // Une sauvegarde PSP forme un tout : les fichiers de l'ancienne ne doivent pas rester mêlés à la nouvelle.
            var leftovers = replacedDirs.Count == 0 ? [] : fs.Tree(replacedDirs, 2).Where(f => !targets.Contains(f.Name)).ToList();
            var states = s.Items.SelectMany(i => i.Content).Where(f => aside.Contains(f.Name)).ToList();
            MakeBackup(profileId, s, [.. replaced, .. leftovers, .. states], reason);

            var total = writes.Sum(w => w.Length);
            long done = 0;
            var started = false;
            try
            {
                foreach (var (target, length, open) in writes)
                {
                    var job = new Transfer(length);
                    _step = new Step(reason, done, total, job);
                    using var source = open();
                    started = true;
                    fs.Upload(target, source, false, job);
                    done += length;
                }
                foreach (var path in leftovers.Select(f => f.Name).Concat(aside)) fs.Delete(path);

                var written = Existing(fs, targets);
                if (writes.FirstOrDefault(w => !written.TryGetValue(w.Target, out var f) || f.Size != w.Length) is { Target: not null } bad)
                    throw new IOException(Tr.F("« {0} » n'a pas la bonne taille sur la console", RelPath.Name(bad.Target)));
            }
            catch (Exception e) when (started)
            {
                Log.Error("Écriture d'une sauvegarde", e);
                throw new UserError(replaced.Count > 0
                    ? "L'écriture s'est arrêtée en cours de route ({0}). Ton ancienne sauvegarde est gardée sur ce PC, dans « Copies de sécurité »."
                    : "L'écriture s'est arrêtée en cours de route ({0}). Réessaie.", e.Message);
            }
            Flush(profileId, fs);
            return new { written = writes.Count, replaced = replaced.Count, backup = replaced.Count + leftovers.Count + states.Count > 0 };
        }
        finally { _step = null; }
    }

    public object Delete(string profileId, string system, string game, List<string> ids)
    {
        lock (_gate)
        {
            var s = finder.Scan(profileId, system, game);
            var items = Pick(s, ids);
            if (items.Any(i => !i.Deletable)) throw new UserError("Ce dossier ne contient pas que des sauvegardes : supprime ses fichiers un par un dans l'explorateur.");
            try
            {
                var files = items.SelectMany(i => i.Content).DistinctBy(f => f.Name).ToList();
                MakeBackup(profileId, s, files, "delete");
                foreach (var file in files) s.Fs.Delete(file.Name);
                // PSP : un dossier vide apparaîtrait comme une sauvegarde corrompue. Un port, lui, peut avoir besoin du sien.
                foreach (var item in items.Where(i => i.Kind == "psp")) s.Fs.DeleteDir(item.Id);
                Flush(profileId, s.Fs);
                return new { deleted = files.Count };
            }
            finally { _step = null; }
        }
    }

    /// <summary>Force l'écriture sur la carte : on éteint souvent la console juste après.</summary>
    private void Flush(string profileId, IConsoleFs fs)
    {
        if (store.Profile(profileId).Mode != "ssh") return;
        try { fs.Exec("sync"); } catch (UserError) { }
    }

    /// <summary>Début d'un flux (sauvegarde sans le texte ajouté par un émulateur).</summary>
    private sealed class Portion(Stream inner, long length) : Stream
    {
        private readonly long _length = length;
        private readonly long _origin = inner.CanSeek ? inner.Position : 0;
        private long _left = length;

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, (int)Math.Min(count, _left));
            _left -= read;
            return read;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }

        public override bool CanRead => true;
        public override bool CanSeek => inner.CanSeek;   // un envoi peut devoir repartir du début
        public override bool CanWrite => false;
        public override long Length => _length;
        public override long Position
        {
            get => _length - _left;
            set { inner.Position = _origin + value; _left = _length - value; }
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

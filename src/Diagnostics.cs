using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>
/// « Analyser » : cherche pourquoi un jeu ne se lance pas, dans les journaux de la console et dans les fichiers de jeux.
/// Ne fait que lire. Les systèmes ne gardent que le journal du dernier jeu lancé ; chaque port garde le sien dans son dossier.
/// </summary>
public sealed partial class Diagnostics(SettingsStore store, FsManager manager)
{
    /// <param name="Game">Chemin dans le système (celui de la liste des jeux), vide si inconnu.</param>
    /// <param name="Source">D'où vient le constat : « log » (journal d'un port), « launch » (dernier lancement) ou « file » (fichier du jeu).</param>
    public sealed record Finding(string Level, string Key, string System, string Game, string Name, string Title, string Text, string Advice, string Source, string File, DateTime? Date, List<string> Lines);

    private const int Tail = 60_000, MaxChecked = 3000;

    private sealed record Launch(string System, string Game, DateTime Date, string Text, bool Failed);

    private sealed record Ctx(string Id, IConsoleFs Fs, string Roms, bool Ssh, string Root);

    public object Check(string profileId, string? system, string? game)
    {
        var profile = store.Profile(profileId);
        var (fs, roms) = manager.GetSd(profileId);
        var c = new Ctx(profileId, fs, roms, profile.Mode == "ssh", profile.SshRoot.TrimEnd('/'));
        var single = !string.IsNullOrEmpty(system) && !string.IsNullOrEmpty(game);
        if (single) (system, game) = (RelPath.Clean(system!), RelPath.Clean(game!));

        var findings = new List<Finding>();
        var (launch, memory) = LastLaunch(c);
        if (launch is not null && (!single || (launch.System.Equals(system, StringComparison.OrdinalIgnoreCase) && launch.Game == game)))
        {
            var v = LogRules.Read(launch.Text, launch.Failed);
            if (memory && v.Level is not LogRules.Fine) v = LogRules.Read("Out of memory\nexit code 1") with { Lines = v.Lines };
            // Jeu recopié ou réparé depuis : l'échec raconté par ce journal est celui de l'ancien fichier.
            if (Rank(v.Level) < Rank(LogRules.Info) && ReplacedSince(c, launch))
                v = new Verdict(LogRules.Info, "stale", Tr.T("Fichier remplacé depuis"), Tr.T("Le dernier lancement a échoué, mais le fichier du jeu a été remplacé ensuite : ce journal ne compte plus."),
                    Tr.T("Lance le jeu sur la console, puis relance l'analyse."), v.Lines);
            findings.Add(new Finding(v.Level, v.Key, launch.System, launch.Game, Stem(launch.Game), v.Title, v.Text, v.Advice, "launch", "", launch.Date, v.Lines));
        }

        var isPort = single && IsPorts(system!);
        var ports = 0;
        if (!single || isPort) findings.AddRange(Ports(c, single ? game : null, out ports));
        var checkedFiles = 0;
        if (!isPort) findings.AddRange(Files(c, single ? system : null, single ? game : null, out checkedFiles));

        // Le même jeu vu deux fois : on garde la cause trouvée dans le fichier, avec l'extrait du journal comme preuve.
        foreach (var file in findings.Where(f => f is { Source: "file", Level: LogRules.Bad }).ToList())
            foreach (var log in findings.Where(f => f.Source == "launch" && f.System == file.System && f.Game == file.Game && f.Key is "disc" or "content" or "exit").ToList())
            {
                findings.Remove(log);
                var at = findings.IndexOf(file);
                if (at >= 0) findings[at] = file with { Date = log.Date, Lines = log.Lines };
            }
        foreach (var stale in findings.Where(f => f.Key == "stale" && findings.Any(x => x is { Source: "file", Level: LogRules.Bad } && x.System == f.System && x.Game == f.Game)).ToList()) findings.Remove(stale);
        // Un port lancé en dernier est dans les deux journaux : le plus parlant suffit.
        foreach (var twins in findings.Where(f => f.Source is "launch" or "log" && f.Game.Length > 0).GroupBy(f => (f.System.ToLowerInvariant(), f.Game)).Where(g => g.Count() > 1).ToList())
            foreach (var extra in twins.OrderBy(f => Rank(f.Level)).ThenBy(f => f.Source == "log" ? 0 : 1).Skip(1)) findings.Remove(extra);

        var import = single ? SaveManager.LastImport(profileId, system!, game!) : null;
        return new
        {
            findings = findings.OrderBy(f => Rank(f.Level)).ThenByDescending(f => f.Date ?? DateTime.MinValue).ToList(),
            last = launch is null ? null : new { system = launch.System, game = launch.Game, name = Stem(launch.Game), date = launch.Date },
            ports,
            files = checkedFiles,
            import,
            ssh = c.Ssh,
            os = profile.Os,
            version = AppInfo.Version,
        };
    }

    private static int Rank(string level) => level switch { LogRules.Bad => 0, LogRules.Maybe => 1, LogRules.Info => 2, _ => 3 };
    private static bool IsPorts(string system) => system.Equals("ports", StringComparison.OrdinalIgnoreCase);
    private static string Stem(string game) => Path.GetFileNameWithoutExtension(RelPath.Name(game));
    private static string Quote(string text) => "'" + text.Replace("'", "'\\''") + "'";

    // --- Dernier jeu lancé ---

    // Knulli et Batocera ; ROCKNIX ; AmberELEC. ArkOS n'en garde pas.
    private static readonly string[] SystemLogs = ["/userdata/system/logs/es_launch_stderr.log", "/userdata/system/logs/es_launch_stdout.log", "/var/log/exec.log", "/tmp/logs/exec.log"];

    private static (Launch? Launch, bool Memory) LastLaunch(Ctx c)
    {
        var logs = new List<(string Path, DateTime Date, string Text)>();
        var memory = false;
        if (c.Ssh)
        {
            // Début et fin de chaque journal en une seule commande ; le noyau dit s'il a tué un programme faute de mémoire.
            var output = c.Fs.Exec("for f in " + string.Join(' ', SystemLogs) + "; do [ -s $f ] || continue; n=$(wc -c < $f); echo; echo \"RS_LOG $(stat -c %Y $f) $f\"; "
                + $"if [ $n -gt {2 * Tail} ]; then head -c {Tail / 2} $f; echo; tail -c {Tail} $f; else cat $f; fi; done; echo; echo RS_KERNEL; "
                + "dmesg 2>/dev/null | grep -i -E 'out of memory: kill|oom_reaper' | tail -n 1; cut -d' ' -f1 /proc/uptime; date +%s; true");
            var kernel = output.LastIndexOf("RS_KERNEL", StringComparison.Ordinal);
            foreach (var part in output[..kernel].Split("\nRS_LOG ").Skip(1))
            {
                var head = part.Split('\n', 2);
                var bits = head[0].Trim().Split(' ', 2);
                if (bits.Length == 2 && long.TryParse(bits[0], out var time) && head.Length == 2) logs.Add((bits[1], DateTimeOffset.FromUnixTimeSeconds(time).LocalDateTime, head[1]));
            }
            memory = logs.Count > 0 && KilledRecently(output[kernel..], logs.Max(l => l.Date));
        }
        else
        {
            foreach (var path in new[] { "system/logs/es_launch_stderr.log", "system/logs/es_launch_stdout.log" })
            {
                if (!c.Fs.Exists(path)) continue;
                var entry = c.Fs.List(RelPath.Dir(path)).FirstOrDefault(e => e.Name == RelPath.Name(path));
                if (entry.Size > 0) logs.Add((path, entry.Modified, ReadEnd(c.Fs, path, entry.Size, 2 * Tail)));
            }
        }
        if (logs.Count == 0) return (null, false);

        var output2 = logs.FirstOrDefault(l => l.Path.EndsWith("stdout.log", StringComparison.Ordinal));
        var errors = logs.FirstOrDefault(l => l.Path.EndsWith("stderr.log", StringComparison.Ordinal));
        var single = logs.FirstOrDefault(l => l.Path.EndsWith("exec.log", StringComparison.Ordinal));
        string text;
        DateTime date;
        if (output2.Text is not null)
        {
            // Le lanceur de Batocera écrit des centaines de lignes de réglages : seules comptent celles du jeu et le code de sortie.
            var kept = output2.Text.Split('\n').Where(l => !LauncherNoise().IsMatch(l) || l.Contains("Exiting configgen", StringComparison.Ordinal));
            text = errors.Text + "\n" + string.Join('\n', kept);
            date = output2.Date;
        }
        else if (single.Text is not null) (text, date) = (single.Text, single.Date);
        else return (null, false);

        // Chemin du jeu tel que le lanceur l'a reçu.
        foreach (Match m in LaunchedGame().Matches(output2.Text ?? text).Reverse())
        {
            var path = m.Groups["path"].Value.Trim().Replace("\\'", "'");
            var cut = Regex.Match(path, @"/(?:roms2?|ROMS)/(?<system>[^/]+)/(?<game>.+)$");
            if (!cut.Success) continue;
            var failed = Regex.Match(text, @"Exiting configgen with status (-?\d+)", RegexOptions.RightToLeft) is { Success: true } e && e.Groups[1].Value is not ("0" or "-9" or "-15" or "137" or "143");
            return (new Launch(cut.Groups["system"].Value, cut.Groups["game"].Value, date, text, failed), memory);
        }
        return (null, false);
    }

    private static bool ReplacedSince(Ctx c, Launch launch)
    {
        if (IsPorts(launch.System)) return false;
        var path = RelPath.Join(c.Roms, launch.System, launch.Game);
        if (!c.Fs.Exists(path)) return false;
        var file = c.Fs.List(RelPath.Dir(path)).FirstOrDefault(e => e.Name == RelPath.Name(path));
        return file is { Name: not null, IsDir: false } && file.Modified > launch.Date.AddSeconds(5);
    }

    /// <summary>« [ 6088.66] Out of memory: Killed process… » : seulement si c'est arrivé pendant le dernier jeu.</summary>
    private static bool KilledRecently(string kernel, DateTime end)
    {
        var lines = kernel.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToList();
        if (lines.Count < 4 || Regex.Match(lines[1], @"^\[\s*(\d+)\.") is not { Success: true } m) return false;
        if (!double.TryParse(lines[^2], CultureInfo.InvariantCulture, out var uptime) || !long.TryParse(lines[^1], out var now)) return false;
        var at = DateTimeOffset.FromUnixTimeSeconds((long)(now - uptime + double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))).LocalDateTime;
        return at > end.AddSeconds(-60) && at < end.AddSeconds(30);
    }

    [GeneratedRegex(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d,\d+ (?:DEBUG|INFO|WARNING) \(")]
    private static partial Regex LauncherNoise();

    // Batocera : ['…', 'gameStop', 'psx', 'libretro', 'pcsx_rearmed', '/userdata/roms/psx/jeu.chd'] ; ROCKNIX : ROM NAME ; AmberELEC : Executing game
    [GeneratedRegex(@"'game(?:Start|Stop)', '[^']+', '[^']*', '[^']*', (?:'(?<path>/[^'\n]+)'|""(?<path>/[^""\n]+)"")|^ROM NAME: (?<path>/[^\n]+)$|^Executing game: (?<path>/[^\n]+)$", RegexOptions.Multiline)]
    private static partial Regex LaunchedGame();

    // --- Journaux des ports ---

    private static List<Finding> Ports(Ctx c, string? only, out int count)
    {
        count = 0;
        var root = RelPath.Join(c.Roms, "ports");
        if (!c.Fs.Exists(root)) return [];
        var folders = only is null ? [root] : ConsoleLibrary.PortSaveFolders(c.Fs, root, RelPath.Name(only)).Select(f => RelPath.Join(root, f)).ToList();
        if (folders.Count == 0) return [];

        // « /logs/x.log » : le nom du dossier du port, choisi par son auteur, ne compte pas.
        string InPort(string path)
        {
            var at = path.IndexOf('/', root.Length + 1);
            return at > 0 ? path[at..] : "";
        }
        var logs = c.Fs.Tree(folders, 3)
            .Where(f => f.Size > 0 && LogName().IsMatch(RelPath.Name(f.Name)) && !NotLog().IsMatch(InPort(f.Name)))
            .GroupBy(f => f.Name[(root.Length + 1)..].Split('/')[0])
            .Where(g => g.Any(f => f.Name.Length > root.Length + 1 + g.Key.Length) && !ConsoleLibrary.IsNotGameFolder(g.Key))      // ni fichiers posés à la racine, ni PortMaster
            // Les vieux journaux racontent une ancienne partie : seuls comptent ceux de la dernière.
            .Select(g => (Folder: g.Key, Files: g.Where(f => f.Modified > g.Max(x => x.Modified).AddMinutes(-5)).OrderBy(f => MainLog().IsMatch(f.Name) ? 0 : 1).ThenByDescending(f => f.Modified).Take(3).ToList()))
            .ToList();
        var texts = ReadEnds(c, logs.SelectMany(l => l.Files).ToList());
        Dictionary<string, string>? scripts = null;
        var result = new List<Finding>();
        foreach (var (folder, files) in logs)
        {
            Finding? worst = null;
            foreach (var file in files)
            {
                var text = texts.GetValueOrDefault(file.Name, "");
                var v = LogRules.Read(text);
                if (worst is not null && Rank(v.Level) >= Rank(worst.Level)) continue;
                var script = only ?? ScriptOf(folder, text, scripts ??= Scripts(c, root));
                worst = new Finding(v.Level, v.Key, "ports", script, script.Length > 0 ? Stem(script) : folder, v.Title, v.Text, v.Advice, "log", file.Name, file.Modified, v.Lines);
            }
            if (worst is null) continue;
            count++;
            result.Add(worst);
        }
        return result;
    }

    /// <summary>Début de chaque lanceur, pour savoir à quel jeu appartient un dossier.</summary>
    private static Dictionary<string, string> Scripts(Ctx c, string root)
    {
        var result = new Dictionary<string, string>();
        if (c.Ssh)
        {
            var output = c.Fs.Exec($"cd {Quote(c.Root + "/ports")} && for f in *.sh; do echo; echo \"RS_SH $f\"; head -c 6000 \"$f\"; done; true");
            foreach (var part in output.Split("\nRS_SH ").Skip(1))
                if (part.Split('\n', 2) is [var name, var text]) result[name.Trim()] = text;
        }
        else
            foreach (var file in c.Fs.List(root).Where(e => !e.IsDir && e.Name.EndsWith(".sh", StringComparison.OrdinalIgnoreCase)))
                result[file.Name] = Encoding.UTF8.GetString(c.Fs.ReadPart(RelPath.Join(root, file.Name), 0, 6000));
        return result;
    }

    private static string ScriptOf(string folder, string log, Dictionary<string, string> scripts)
    {
        // Le journal cite souvent son lanceur : utile quand un dossier sert à plusieurs jeux.
        if (Regex.Match(log, @"/ports/([^/\n:""]+\.sh)\b", RegexOptions.RightToLeft) is { Success: true } m && scripts.ContainsKey(m.Groups[1].Value)) return m.Groups[1].Value;
        var name = new Regex(@"[/""'=]" + Regex.Escape(folder) + @"(?=[/""'\s;]|$)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        return scripts.Where(s => name.IsMatch(s.Value)).Select(s => s.Key).OrderBy(s => s.Length).FirstOrDefault() ?? "";
    }

    /// <summary>Fin de plusieurs journaux. En SSH, une commande pour vingt fichiers : un par un, il fallait un quart de minute.</summary>
    private static Dictionary<string, string> ReadEnds(Ctx c, List<FsEntry> files)
    {
        if (!c.Ssh) return files.ToDictionary(f => f.Name, f => ReadEnd(c.Fs, f.Name, f.Size, Tail));
        var result = new Dictionary<string, string>();
        foreach (var batch in files.Chunk(20))
        {
            var root = c.Roms.Length > 0 ? c.Root[..^(c.Roms.Length + 1)] : c.Root;
            var output = c.Fs.Exec($"cd {Quote(root)} && for f in {string.Join(' ', batch.Select(f => Quote(f.Name)))}; do echo; echo RS_FILE; tail -c {Tail} \"$f\" 2>/dev/null; done; true");
            var parts = output.Split("\nRS_FILE\n");
            for (var i = 0; i < batch.Length && i + 1 < parts.Length; i++) result[batch[i].Name] = parts[i + 1];
        }
        return result;
    }

    private static string ReadEnd(IConsoleFs fs, string path, long size, int max)
    {
        var from = Math.Max(0, size - max);
        return Encoding.UTF8.GetString(fs.ReadPart(path, from, (int)Math.Min(size, max)));
    }

    [GeneratedRegex(@"(?:^|[._ -])(?:log|debug|stderr|crash|error)s?\.txt$|log\.txt$|\.log$|\.stderr$|^hs_err_pid|^output_log|^crash.*\.(?:txt|dmp)$", RegexOptions.IgnoreCase)]
    private static partial Regex LogName();

    // Anciennes parties, installation du port, notes de version, dossiers cachés et bibliothèques fournies avec le jeu.
    [GeneratedRegex(@"\.(?:prev|old|bak|1)\.|prev\.log|changelog|patchlog|extract|setup|install|backup|dialog|catalog|blog|/\.|/(?:libs?|libs?\.\w+|docs?|licenses?|cache|assets|images|videos)/", RegexOptions.IgnoreCase)]
    private static partial Regex NotLog();

    [GeneratedRegex(@"/log\.txt$", RegexOptions.IgnoreCase)]
    private static partial Regex MainLog();

    // --- Fichiers de jeux ---

    private static List<Finding> Files(Ctx c, string? system, string? game, out int count)
    {
        var games = Games(c, system, game);
        count = games.Count;
        var result = new List<Finding>();
        var readers = new Dictionary<string, Dictionary<string, bool>>();
        foreach (var (path, size, head) in games)
        {
            var rel = c.Roms.Length > 0 ? path[(c.Roms.Length + 1)..] : path;
            var slash = rel.IndexOf('/');
            if (slash < 0) continue;
            var (sys, name) = (rel[..slash], rel[(slash + 1)..]);
            if (IsPorts(sys)) continue;
            Finding Of(string level, string key, string title, string text, string advice) => new(level, key, sys, name, Stem(name), title, text, advice, "file", path, null, []);

            if (size == 0) { result.Add(Of(LogRules.Bad, "empty", Tr.T("Fichier vide"), Tr.T("Ce fichier de jeu fait 0 octet."), Tr.T("Recopie ce jeu sur la console."))); continue; }
            if (head.Length < 64 || !head.AsSpan(0, 8).SequenceEqual("MComprHD"u8)) continue;
            if (BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(12)) != 5) continue;
            var (map, meta) = (BinaryPrimitives.ReadUInt64BigEndian(head.AsSpan(40)), BinaryPrimitives.ReadUInt64BigEndian(head.AsSpan(48)));
            if (Math.Max(map, meta) >= (ulong)size)
            {
                result.Add(Of(LogRules.Bad, "cut", Tr.T("Fichier incomplet"), Tr.T("Il manque la fin de ce .chd : sa copie a sans doute été interrompue."), Tr.T("Recopie ce jeu sur la console.")));
                continue;
            }
            var codecs = Encoding.ASCII.GetString(head, 16, 16);
            var zstd = Enumerable.Range(0, 4).Select(i => codecs.Substring(i * 4, 4)).FirstOrDefault(k => k is "cdzs" or "zstd");
            if (zstd is null) continue;

            var family = Family(sys);
            if (!readers.TryGetValue(family ?? "", out var mine)) readers[family ?? ""] = mine = c.Ssh && family is not null ? ZstdReaders(c, family) : [];
            var (yes, no) = (mine.Where(r => r.Value).Select(r => r.Key).ToList(), mine.Where(r => !r.Value).Select(r => r.Key).ToList());
            if (yes.Count > 0 && no.Count == 0) continue;                 // tous ses émulateurs savent le lire
            var fix = Tr.F("Recompresse-le sur le PC avec l'outil gratuit chdman : {0}",
                $"chdman copy -i \"{Stem(name)}.chd\" -o \"{Stem(name)}-fixed.chd\" -c " + (zstd == "cdzs" ? "cdlz,cdzl,cdfl -hs 19584" : "lzma,zlib,huff,flac"));
            result.Add(yes.Count > 0
                ? Of(LogRules.Maybe, "zstd", Tr.T("Compression mal prise en charge"), Tr.F("Ce jeu est compressé en Zstandard : {0} sait le lire, mais pas {1}.", string.Join(", ", yes), string.Join(", ", no)),
                    Tr.F("Choisis {0} comme émulateur pour ce jeu.", yes[0]) + " " + fix)
                : no.Count > 0
                    ? Of(LogRules.Bad, "zstd", Tr.T("Compression non prise en charge"), Tr.T("Ce jeu est compressé en Zstandard, qu'aucun émulateur de ce système ne sait lire sur ta console. Il ne s'ouvrira pas, avec ou sans sauvegarde."), fix)
                    : Of(LogRules.Maybe, "zstd", Tr.T("Compression mal prise en charge"), Tr.T("Ce jeu est compressé en Zstandard, que beaucoup d'émulateurs ne savent pas lire."), Tr.T("S'il ne se lance pas :") + " " + fix));
        }
        if (game is not null) result.AddRange(MissingTracks(c, system!, game));
        return result;
    }

    /// <summary>Images de disque et fichiers vides, avec le début de chaque .chd.</summary>
    private static List<(string Path, long Size, byte[] Head)> Games(Ctx c, string? system, string? game)
    {
        var result = new List<(string, long, byte[])>();
        if (game is not null)
        {
            var path = RelPath.Join(c.Roms, system!, game);
            var entry = c.Fs.List(RelPath.Dir(path)).FirstOrDefault(e => e.Name == RelPath.Name(path));
            if (entry.Name is null || entry.IsDir) return result;
            result.Add((path, entry.Size, entry.Size > 0 ? c.Fs.ReadPart(path, 0, 64) : []));
            return result;
        }
        if (c.Ssh)
        {
            var output = c.Fs.Exec($"cd {Quote(c.Root)} && find -L . -maxdepth 4 -type f -iname '*.chd' 2>/dev/null | head -n {MaxChecked} | while read -r f; do echo \"$(stat -L -c %s \"$f\") $(head -c 64 \"$f\" | od -An -v -tx1 | tr -d ' \\n') $f\"; done; "
                + $"find -L . -mindepth 2 -maxdepth 4 -type f -size 0 2>/dev/null | head -n {MaxChecked} | while read -r f; do echo \"0 - $f\"; done; true");
            foreach (var line in output.Split('\n'))
            {
                var bits = line.Split(' ', 3);
                if (bits.Length != 3 || !long.TryParse(bits[0], out var size) || !bits[2].StartsWith("./", StringComparison.Ordinal)) continue;
                var rel = bits[2][2..];
                if (size == 0 && !IsGame(rel)) continue;
                try { result.Add((RelPath.Join(c.Roms, rel), size, bits[1] == "-" ? [] : Convert.FromHexString(bits[1]))); } catch (FormatException) { }
            }
            return result;
        }
        // Tous les dossiers d'un coup, et plusieurs fichiers à la fois : en FTP, chaque demande a son temps d'attente.
        var dirs = c.Fs.List(c.Roms).Where(e => e.IsDir && !IsPorts(e.Name)).Select(e => RelPath.Join(c.Roms, e.Name)).ToList();
        bool Chd(FsEntry f) => f.Name.EndsWith(".chd", StringComparison.OrdinalIgnoreCase);
        return c.Fs.Tree(dirs, 3)
            .Where(f => Chd(f) || (f.Size == 0 && IsGame(c.Roms.Length > 0 ? f.Name[(c.Roms.Length + 1)..] : f.Name))).Take(MaxChecked)
            .AsParallel().AsOrdered().WithDegreeOfParallelism(4)
            .Select(f => (f.Name, f.Size, Chd(f) && f.Size > 0 ? c.Fs.ReadPart(f.Name, 0, 64) : [])).ToList();
    }

    /// <summary>Un fichier vide n'est un problème que si c'est un jeu : les ports et les systèmes créent beaucoup de témoins vides.</summary>
    private static bool IsGame(string rel) => !IsPorts(rel.Split('/')[0]) && !rel.Split('/').Any(p => p.StartsWith('.')) && GameFile().IsMatch(rel);

    [GeneratedRegex(@"\.(?:zip|7z|chd|iso|cso|pbp|bin|cue|gb|gbc|gba|nds|3ds|nes|fds|sfc|smc|n64|z64|v64|md|gen|smd|sms|gg|pce|sg|32x|ngp|ngc|ws|wsc|a26|a78|lnx|gdi|cdi|m3u|rvz|wbfs|gcm)$", RegexOptions.IgnoreCase)]
    private static partial Regex GameFile();

    /// <summary>Un .cue ou un .m3u ne contient que des noms : sans les fichiers cités, le jeu ne démarre pas.</summary>
    private static IEnumerable<Finding> MissingTracks(Ctx c, string system, string game)
    {
        var ext = Path.GetExtension(game).ToLowerInvariant();
        if (ext is not (".cue" or ".m3u")) yield break;
        var path = RelPath.Join(c.Roms, system, game);
        var text = Encoding.UTF8.GetString(c.Fs.ReadPart(path, 0, 64_000));
        var there = c.Fs.List(RelPath.Dir(path)).Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var line in text.Split('\n').Select(l => l.Trim('\uFEFF', '\r', ' ')))
        {
            var name = ext == ".m3u" ? (line.StartsWith('#') ? "" : line.Split('|')[0]) : CueFile().Match(line).Groups[1].Value;
            if (name.Length == 0 || name.Contains('/') || name.Contains('\\') || there.Contains(name)) continue;
            yield return new Finding(LogRules.Bad, "track", system, game, Stem(game), Tr.T("Il manque un fichier du disque"), Tr.F("Ce jeu a besoin de « {0} », absent de son dossier.", name),
                Tr.T("Copie ce fichier à côté du jeu, avec exactement le même nom (majuscules comprises)."), "file", path, null, []);
            yield break;
        }
    }

    [GeneratedRegex(@"^FILE\s+""?(.+?)""?\s+\S+$", RegexOptions.IgnoreCase)]
    private static partial Regex CueFile();

    /// <summary>Émulateurs de chaque système à disques, d'après leur nom de fichier.</summary>
    private static string? Family(string system) => system.ToLowerInvariant() switch
    {
        "psx" or "ps1" or "playstation" => "pcsx_rearmed|swanstation|duckstation|psx",
        "segacd" or "megacd" => "genesis_?plus|picodrive",
        "saturn" => "yaba|kronos|saturn",
        "pcenginecd" or "tg16cd" or "pcecd" => "pce",
        "neogeocd" => "neocd",
        "3do" => "opera",
        "dreamcast" or "naomi" or "naomi2" or "atomiswave" => "flycast",
        "psp" => "ppsspp",
        _ => null,
    };

    /// <summary>
    /// Émulateurs de la console qui savent lire un .chd, avec ou sans Zstandard : la table des formats de libchdr laisse
    /// dans le programme le code de chacun (« cdlz » écrit à l'envers, « cdzs » ou « zstd » de même).
    /// </summary>
    private static Dictionary<string, bool> ZstdReaders(Ctx c, string family)
    {
        var output = c.Fs.Exec("ls /usr/lib/libretro/*_libretro.so /tmp/cores/*_libretro.so /home/ark/.config/retroarch/cores/*_libretro.so /storage/.config/retroarch/cores/*_libretro.so "
            + $"/usr/bin/duckstation* /usr/bin/flycast* /usr/bin/PPSSPP* /usr/bin/yabasanshiro* 2>/dev/null | grep -i -E '/[^/]*({family})[^/]*$' | while read -r f; do [ -f \"$f\" ] || continue; "
            + "grep -a -q -E 'zldc|amzl' \"$f\" || continue; if grep -a -q -E 'szdc|dtsz' \"$f\"; then echo \"+ $f\"; else echo \"- $f\"; fi; done; true");
        var result = new Dictionary<string, bool>();
        foreach (var line in output.Split('\n').Where(l => l.Length > 2)) result[RelPath.Name(line[2..].Trim()).Replace("_libretro.so", "")] = line[0] == '+';
        return result;
    }
}

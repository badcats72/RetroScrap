using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>Fichier d'une collection publique dont le nom correspond au jeu, pas encore téléchargé.</summary>
/// <param name="Game">Nom du jeu dans la collection.</param>
/// <param name="Full">La collection annonce une partie terminée à 100 %.</param>
/// <param name="Mixed">Archive de plusieurs jeux : à l'intérieur aussi, il faut choisir d'après le nom.</param>
/// <param name="Titled">Fiche dont le titre entier a déjà été vérifié (« 25.6.2023 Grand Theft Auto Advance ( Windows 11 M GBA) Saves »).</param>
public sealed record SaveOffer(string Source, string Page, string Game, string File, long Size, string Url, bool Full = false, bool Mixed = false, bool Titled = false)
{
    // Ce que la page en dit, quand elle le dit.
    public string Note { get; init; } = "";
    public string Author { get; init; } = "";
    public DateTime? Date { get; init; }
    public GameRegion Region { get; init; }
    public string Folder { get; init; } = "";
}

/// <summary>Deux dépôts GitHub et des fiches d'Archive.org.</summary>
public sealed partial class SaveSources(HttpClient http)
{
    public static string Dir { get; } = Directory.CreateDirectory(Path.Combine(AppPaths.LocalDir, "save-library")).FullName;

    private const int MaxFile = 3 << 20;
    private static readonly string[] Archives = [".zip", ".rar", ".7z"];

    /// <summary>Liste d'un site, une ligne par sauvegarde : relue une fois par semaine. Un peu ancienne, elle vaut mieux que rien.</summary>
    public static async Task<List<string>> Weekly(string name, Func<Task<List<string>>> fetch, CancellationToken stop)
    {
        var file = Path.Combine(Dir, name);
        if (File.Exists(file) && File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddDays(-7)) return [.. File.ReadAllLines(file)];
        try
        {
            var lines = await fetch();
            if (lines.Count == 0) throw new InvalidDataException(name + " : page changée");
            await File.WriteAllLinesAsync(file, lines, stop);
            return lines;
        }
        catch (Exception e) when (File.Exists(file) && !stop.IsCancellationRequested && e is HttpRequestException or JsonException or TaskCanceledException or InvalidDataException)
        {
            return [.. File.ReadAllLines(file)];
        }
    }

    // --- GitHub ---

    private sealed record Repo(string Name, string Branch, Func<string, string?> Family, bool Full);

    private static readonly Repo[] Repos =
    [
        new("MattKimura/Emulator-Saves", "main", path =>
        {
            var parts = path.Split('/');
            return parts.Length < 3 || !parts[0].StartsWith("100%", StringComparison.Ordinal) ? null : parts[1] switch
            {
                "GBA" => SaveFormats.Gba, "GBC" => SaveFormats.Gb, "SNES" => SaveFormats.Snes, "NES" => SaveFormats.Nes, "PSP" => SaveFormats.Psp,
                "PS1" => SaveFormats.Psx, "DS" or "DS_DeSmuME" => SaveFormats.Ds, "N64" or "N64_Retroarch" => SaveFormats.N64, _ => null,
            };
        }, true),
        new("madmodder123/retropie_saves", "master", path => path.Split('/')[0] switch
        {
            "gba" => SaveFormats.Gba, "gbc" => SaveFormats.Gb, "snes" => SaveFormats.Snes, "psx" => SaveFormats.Psx, "n64" => SaveFormats.N64, _ => null,
        }, false),
    ];

    public static IEnumerable<string> RepoNames => Repos.Select(r => r.Name);

    public async Task<List<SaveOffer>> GitHub(string repoName, string family, Func<string, bool> matches, CancellationToken stop)
    {
        var repo = Repos.First(r => r.Name == repoName);
        // GitHub limite les demandes sans compte : une seule par semaine et par dépôt.
        var lines = await Weekly(repo.Name.Replace('/', '_') + ".txt", async () =>
        {
            using var doc = await Json($"https://api.github.com/repos/{repo.Name}/git/trees/{repo.Branch}?recursive=1", stop);
            return doc.RootElement.GetProperty("tree").EnumerateArray().Where(f => f.TryGetProperty("size", out _))
                .Select(f => $"{f.GetProperty("size").GetInt64().ToString(CultureInfo.InvariantCulture)}\t{f.GetProperty("path").GetString()}").ToList();
        }, stop);
        var files = lines.Select(l => l.Split('\t', 2)).Where(l => l.Length == 2).Select(l => (Path: l[1], Size: long.Parse(l[0], CultureInfo.InvariantCulture)));
        return files.Where(f => f.Size is > 0 and <= MaxFile && repo.Family(f.Path) == family && matches(Path.GetFileNameWithoutExtension(f.Path)))
            .Select(f => new SaveOffer("GitHub · " + repo.Name.Split('/')[0], $"https://github.com/{repo.Name}/blob/{repo.Branch}/{Escape(f.Path)}",
                Path.GetFileNameWithoutExtension(f.Path), RelPath.Name(f.Path), f.Size, $"https://raw.githubusercontent.com/{repo.Name}/{repo.Branch}/{Escape(f.Path)}", repo.Full)).ToList();
    }

    private static string Escape(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    // --- Archive.org ---

    /// <summary>Collections « 100 % vérifiées », une fiche par console, et quelques autres où chaque fichier porte le nom de son jeu.</summary>
    private static string[] Collection(string family) => family switch
    {
        SaveFormats.Gba => ["gba-100-saves-verified"], SaveFormats.Gb => ["gbc-100-saves-verified", "gb-100-saves-verified"],
        SaveFormats.Nes => ["nes-100-saves-verified"], SaveFormats.Snes => ["snes-100-saves-verified"], SaveFormats.N64 => ["n64-100-saves-verified"],
        SaveFormats.MegaDrive => ["genesis-100-saves-verified"], SaveFormats.Psp => ["psp-100-saves-verified"],
        SaveFormats.Psx => ["ps1-100-saves-verified", PsxFolders], SaveFormats.Ds => ["nintendo-ds-saves-part-1"], _ => [],
    };

    /// <summary>Archive de plusieurs jeux GBA ; et fiche PlayStation où le dossier dit le jeu et l'avancement (« Ape Escape - 100% Completed »).</summary>
    private const string GbaBundle = "sonicbot_gba_savegames_100", PsxFolders = "001_20260405";

    [GeneratedRegex(@"^(?<game>.+?)\s*(?:\((?:EU|PAL|NTSC(?:-J)?|[^)]*PAL[^)]*)\)\s*)?(?:-\s+(?<note>.+?)|\((?<note>[^()]+)\))\s*(?:\(Dexdrive\))?$")]
    private static partial Regex FolderNote();

    public async Task<List<SaveOffer>> Collections(string family, Func<string, bool> matches, CancellationToken stop)
    {
        var offers = new List<SaveOffer>();
        foreach (var list in await Task.WhenAll(Collection(family).Select(id => Files(id, id, stop))))
            offers.AddRange(list.Select(o => o.Page.EndsWith(PsxFolders, StringComparison.Ordinal) && FolderNote().Match(o.Folder) is { Success: true } m
                    ? o with { Game = m.Groups["game"].Value, Note = m.Groups["note"].Value, Region = SaveFormats.RegionOf(o.Folder) }
                    : o with { Game = Path.GetFileNameWithoutExtension(o.File), Full = o.File.Contains("100%", StringComparison.Ordinal) })
                .Where(o => matches(o.Game)));
        if (family == SaveFormats.Gba) offers.AddRange((await Files(GbaBundle, "SONICBOT", stop)).Where(o => o.File.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)).Select(o => o with { Full = true, Mixed = true }));
        return offers;
    }

    // Mots qui trahissent une autre console dans le titre d'une fiche.
    private static readonly Dictionary<string, string[]> Platforms = new()
    {
        [SaveFormats.Gba] = ["gba", "advance"], [SaveFormats.Gb] = ["gb", "gbc", "gameboy"], [SaveFormats.Ds] = ["ds", "nds"], [SaveFormats.Psp] = ["psp"],
        [SaveFormats.Psx] = ["ps1", "psx", "playstation"], [SaveFormats.Snes] = ["snes"], [SaveFormats.Nes] = ["nes"], [SaveFormats.N64] = ["n64"],
        [SaveFormats.MegaDrive] = ["genesis", "megadrive"],
        [""] = ["ps2", "ps3", "ps4", "ps5", "xbox", "wii", "gamecube", "switch", "3ds", "vita", "pc", "steam", "dreamcast", "saturn"],
    };

    [GeneratedRegex(@"\b\d{1,2}[./-]\d{1,2}[./-]\d{2,4}\b|\bw(in|ind|n)dows\s*\d+\b", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();

    [GeneratedRegex(@"\b(save|sauvegarde|partida|spielstand)\w*\b|\bsavegames?\b|\bsav\b", RegexOptions.IgnoreCase)]
    private static partial Regex SaveWord();

    /// <summary>Fiches consacrées à ce jeu (« 25.6.2023 Grand Theft Auto Advance ( Windows 11 M GBA) Saves »).</summary>
    public async Task<List<SaveOffer>> Search(string family, string game, CancellationToken stop)
    {
        var words = new string(NameMatch.SearchTerm(game).Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Trim();
        if (words.Length < 3) return [];
        var query = $"title:({words}) AND title:(save OR saves OR savegame OR savegames OR savedata OR sav) AND NOT mediatype:(movies OR audio OR texts OR image)";
        using var doc = await Json($"https://archive.org/advancedsearch.php?q={Uri.EscapeDataString(query)}&fl[]=identifier&fl[]=title&rows=40&output=json", stop);
        if (!doc.RootElement.TryGetProperty("response", out var response)) return [];

        var items = new List<(string Id, string Title)>();
        foreach (var item in response.GetProperty("docs").EnumerateArray())
        {
            var (id, title) = (Text(item, "identifier"), Text(item, "title"));
            var bare = SaveWord().Replace(Noise().Replace(title, " "), " - ");
            var tokens = Regex.Replace(bare.ToLowerInvariant(), @"playstation\s*([2-5])", "ps$1").Replace("playstation portable", "psp").Split([' ', '(', ')', '[', ']', '-', ',', ':', '/', '_'], StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            // « Sonic the Hedgehog Genesis (GBA) » n'est pas un jeu Mega Drive ; « … GBA Save File 4 Wii U » reste une sauvegarde GBA.
            var others = Platforms.Where(p => p.Key != family && p.Value.Any(w => w != "advance" && tokens.Contains(w))).Select(p => p.Key).ToList();
            var fits = others.Count == 0 || (others is [""] && Platforms[family].Any(tokens.Contains));
            if (id.Length > 0 && fits && NameMatch.Contains(game, bare)) items.Add((id, title));
        }
        var lists = await Task.WhenAll(items.Take(5).Select(i => Files(i.Id, i.Title, stop)));
        return lists.SelectMany(l => l.Take(6)).Select(o => o with { Titled = true, Note = o.Game }).ToList();
    }

    private async Task<List<SaveOffer>> Files(string id, string title, CancellationToken stop)
    {
        using var doc = await Json($"https://archive.org/metadata/{Uri.EscapeDataString(id)}/files", stop);
        if (!doc.RootElement.TryGetProperty("result", out var files) || files.ValueKind != JsonValueKind.Array) return [];
        return files.EnumerateArray().Select(f => (Name: Text(f, "name"), Size: long.TryParse(Text(f, "size"), out var size) ? size : 0, Source: Text(f, "source")))
            .Where(f => f.Source == "original" && f.Size is > 0 and <= MaxFile
                && (Archives.Contains(Path.GetExtension(f.Name).ToLowerInvariant()) || f.Name.EndsWith(".gme", StringComparison.OrdinalIgnoreCase) || SaveFiles.Split(RelPath.Name(f.Name)) is { Kind: SaveFiles.Battery }))
            .Select(f => new SaveOffer("Archive.org", "https://archive.org/details/" + Uri.EscapeDataString(id), title, RelPath.Name(f.Name), f.Size,
                $"https://archive.org/download/{Uri.EscapeDataString(id)}/{Escape(f.Name)}") { Folder = RelPath.Name(RelPath.Dir(f.Name)) }).ToList();
    }

    // --- Téléchargement et lecture ---

    /// <summary>Télécharge un fichier proposé et le lit ; une archive .rar ou .7z passe par l'outil « tar » de Windows.</summary>
    public async Task<List<ReadSave>> Read(string family, SaveOffer offer, CancellationToken stop)
    {
        using var response = await http.GetAsync(offer.Url, HttpCompletionOption.ResponseHeadersRead, stop);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxFile) return [];
        var data = await response.Content.ReadAsByteArrayAsync(stop);
        // Certains sites ne donnent le nom du fichier qu'au bout du lien.
        var name = offer.File.Length > 0 ? offer.File : Uri.UnescapeDataString(response.RequestMessage!.RequestUri!.Segments[^1]);
        if (!data.AsSpan().StartsWith("Rar!"u8) && data is not [0x37, 0x7A, 0xBC, 0xAF, ..]) return SaveFormats.Read(family, name, data);

        var work = Directory.CreateDirectory(Path.Combine(Dir, "tmp-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var (archive, output) = (Path.Combine(work, "archive"), Path.Combine(work, "out"));
            await File.WriteAllBytesAsync(archive, data, stop);
            if (!Archive.Extract(archive, output)) return [];
            return SaveFormats.ReadAll(family, Directory.GetFiles(output, "*", SearchOption.AllDirectories).Take(400)
                .Select(f => (Path.GetRelativePath(output, f).Replace(Path.DirectorySeparatorChar, '/'), File.ReadAllBytes(f))).ToList());
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static string Text(JsonElement element, string name) => element.TryGetProperty(name, out var value) ? value.ToString() : "";

    private async Task<JsonDocument> Json(string url, CancellationToken stop)
    {
        using var response = await http.GetAsync(url, stop);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(stop));
    }
}

/// <summary>Archives .rar et .7z, lues par l'outil « tar » livré avec Windows 11 (celui de Windows 10 n'en ouvre qu'une partie).</summary>
public static class Archive
{
    public static bool Extract(string file, string output)
    {
        var tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
        if (!File.Exists(tar)) return false;
        Directory.CreateDirectory(output);
        try
        {
            // « tar » refuse de lui-même les chemins absolus et « .. ».
            var start = new System.Diagnostics.ProcessStartInfo(tar) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true };
            foreach (var arg in new[] { "-xf", file, "-C", output }) start.ArgumentList.Add(arg);
            using var process = System.Diagnostics.Process.Start(start)!;
            process.StandardInput.Close();   // archive avec mot de passe : ne pas attendre une réponse
            if (!process.WaitForExit(30_000)) { process.Kill(); process.WaitForExit(); return false; }
            var files = new DirectoryInfo(output).GetFiles("*", SearchOption.AllDirectories);
            foreach (var link in files.Where(f => f.LinkTarget is not null)) link.Delete();   // un raccourci pourrait viser un fichier du PC
            return process.ExitCode == 0 && files.Any(f => f.LinkTarget is null);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException) { return false; }
    }
}

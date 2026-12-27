using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>
/// Cherche le dossier des jeux d'une console dont on ne peut que lister les dossiers (FTP). Selon l'application, « / » est la
/// mémoire de la console, sa carte SD, ou un dossier qui contient les deux.
/// </summary>
internal static partial class RomFinder
{
    /// <param name="Os">« android » si la console en a les dossiers habituels, sinon « other ».</param>
    /// <param name="Roots">Dossiers possibles, le plus complet d'abord.</param>
    public sealed record Found(string Os, List<string> Roots);

    private const int MaxDepth = 5;

    [GeneratedRegex(@"^(roms?\d?|games?|jeux|retro.*|emu.*|storage|emulated|\d|sdcard.*|mmc|mnt|media.*|external.*|ext.?sd|[0-9a-f]{4}-[0-9a-f]{4}|downloads?|documents?|userdata|share)$", RegexOptions.IgnoreCase)]
    private static partial Regex Likely();

    [GeneratedRegex(@"^(\..*|android|dcim|pictures|movies|music|alarms|notifications|ringtones|podcasts|recordings|audiobooks|proc|sys|dev|lost\+found)$", RegexOptions.IgnoreCase)]
    private static partial Regex Useless();

    [GeneratedRegex(@"^roms?\d?$", RegexOptions.IgnoreCase)]
    private static partial Regex RomsName();

    // Systèmes sans jaquettes chez Libretro, mais courants sur les consoles Android.
    private static readonly HashSet<string> Others = new(StringComparer.OrdinalIgnoreCase)
        { "ports", "switch", "n3ds", "wiiu", "psvita", "ps3", "xbox", "xbox360", "steam", "android", "androidgames", "windows", "gc", "naomi2", "openbor", "easyrpg", "pico8" };

    private static bool IsSystem(string folder) => LibretroSystems.ForFolder(folder) is not null || Others.Contains(folder);

    public static Found Search(IConsoleFs fs)
    {
        var os = "other";
        var roots = new List<(string Path, int Systems)>();
        var level = new List<string> { "" };
        for (var depth = 0; depth < MaxDepth && level.Count > 0; depth++)
        {
            var listed = new ConcurrentDictionary<string, List<string>>();
            var folders = level;
            try
            {
                Parallel.ForEach(folders, new ParallelOptions { MaxDegreeOfParallelism = 4 }, dir =>
                {
                    try { listed[dir] = fs.List(dir).Where(e => e.IsDir).Select(e => e.Name).ToList(); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException && dir.Length > 0) { }   // dossier protégé : on passe
                });
            }
            catch (AggregateException e) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e.Flatten().InnerExceptions[0]); }

            level = [];
            foreach (var dir in folders)
            {
                if (!listed.TryGetValue(dir, out var children)) continue;
                var systems = children.Count(IsSystem);
                if (systems < 2 && children.Contains("Android")) os = "android";   // présent aussi sur les cartes SD ; « android » en minuscules est un système d'ES-DE
                if (systems >= 2 || RomsName().IsMatch(RelPath.Name(dir)) && children.Count > 0) roots.Add((dir, systems));
                else level.AddRange(children.Where(c => !Useless().IsMatch(c) && (depth == 0 || Likely().IsMatch(c))).Take(100).Select(c => RelPath.Join(dir, c)));
            }
        }
        if (os == "other" && roots.Any(r => r.Path.Contains("storage/emulated", StringComparison.OrdinalIgnoreCase))) os = "android";
        return new Found(os, roots.OrderByDescending(r => r.Systems).ThenBy(r => r.Path.Length).Select(r => "/" + r.Path).ToList());
    }
}

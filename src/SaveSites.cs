using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>Sauvegarde qu'un site ne laisse télécharger qu'à la main : RetroScrap montre seulement où elle est.</summary>
public sealed record SaveLink(string Site, string Page, string Title, string Note, DateTime Date);

/// <summary>
/// Sites tenus par des joueurs : Marc Robledo (ses parties, toutes terminées), Zophar's Domain, et GBAtemp, dont les règles
/// réservent le téléchargement aux visiteurs : ses pages sont proposées en lien.
/// </summary>
public sealed partial class SaveSites(HttpClient http)
{
    // --- Marc Robledo : une seule page, avec toutes les consoles ---

    private const string Robledo = "https://www.marcrobledo.com/savegames/";

    private static string? RobledoFamily(string path) => path switch
    {
        _ when path.StartsWith("gba/", StringComparison.Ordinal) => SaveFormats.Gba,
        _ when path.StartsWith("gb/", StringComparison.Ordinal) || path.StartsWith("gbc/", StringComparison.Ordinal) => SaveFormats.Gb,
        _ when path.StartsWith("nds/", StringComparison.Ordinal) => SaveFormats.Ds,
        _ when path.StartsWith("snes/", StringComparison.Ordinal) => SaveFormats.Snes,
        _ when path.StartsWith("n64/", StringComparison.Ordinal) => SaveFormats.N64,
        _ when path.StartsWith("other/nes/", StringComparison.Ordinal) => SaveFormats.Nes,
        _ when path.StartsWith("sega/smd/", StringComparison.Ordinal) => SaveFormats.MegaDrive,
        _ when path.StartsWith("sony/psx/", StringComparison.Ordinal) => SaveFormats.Psx,
        _ when path.StartsWith("sony/psp/", StringComparison.Ordinal) => SaveFormats.Psp,
        _ => null,
    };

    [GeneratedRegex("""<a href="(?<path>[\w/.-]+\.zip)"[^>]*>(?<title>.*?)</a>\s*<div class="desc">(?<desc>.*?)</div>(\s*<div class="more">(?<more>.*?)</div>)?""", RegexOptions.Singleline)]
    private static partial Regex RobledoRow();

    public async Task<List<SaveOffer>> MarcRobledo(string family, Func<string, bool> matches, CancellationToken stop)
    {
        var rows = await SaveSources.Weekly("marcrobledo.txt", async () => RobledoRow().Matches(await http.GetStringAsync(Robledo, stop))
            .Select(m => string.Join('\t', m.Groups["path"].Value, Plain(m.Groups["title"].Value.Replace("<sup>", " (").Replace("</sup>", ")")), Plain(m.Groups["desc"].Value), Plain(m.Groups["more"].Value))).ToList(), stop);
        return rows.Select(r => r.Split('\t')).Where(r => r.Length == 4 && RobledoFamily(r[0]) == family)
            // « Motocross Maniacs 2 / Crazy Bikers » : deux titres du même jeu.
            .Select(r => (Row: r, Game: r[1].Split(" / ").FirstOrDefault(matches))).Where(x => x.Game is not null)
            .Select(x => new SaveOffer("Marc Robledo", Robledo, x.Game!, RelPath.Name(x.Row[0]), 0, Robledo + x.Row[0], x.Row[2].Contains("100%", StringComparison.Ordinal))
            {
                Note = string.Join(" — ", x.Row[2..].Where(t => t.Length > 0)), Author = "Marc Robledo", Region = SaveFormats.RegionOf(x.Row[1]),
            }).ToList();
    }

    // --- Zophar's Domain : une liste par console, puis une page par jeu ---

    private const string Zophar = "https://www.zophar.net/";
    private const int MaxPages = 3, MaxPerPage = 12;

    /// <summary>Seules les listes de vraies sauvegardes : les autres contiennent des états d'émulateurs anciens.</summary>
    private static string? ZopharList(string family) => family switch
    {
        SaveFormats.Gba => "gba", SaveFormats.Gb => "gameboy", SaveFormats.Snes => "snes", SaveFormats.N64 => "n64", SaveFormats.Psx => "psx_mem", _ => null,
    };

    public static bool ZopharCovers(string family) => ZopharList(family) is not null;

    [GeneratedRegex("""<td align="left" style="width: 50%;">(?<note>.*?)</td>\s*<td align="left">by (?<author>.*?)</td>\s*<td[^>]*><a href="https://www\.zophar\.net/download_file/(?<id>\d+)">""", RegexOptions.Singleline)]
    private static partial Regex ZopharRow();

    public async Task<List<SaveOffer>> ZopharDomain(string family, Func<string, double> score, CancellationToken stop)
    {
        if (ZopharList(family) is not { } list) return [];
        var games = await SaveSources.Weekly($"zophar-{list}.txt", async () =>
            Regex.Matches(await http.GetStringAsync($"{Zophar}savestates/{list}.html", stop), $"""<a href="{Regex.Escape(Zophar)}savestates/{list}/(?<slug>[^"/]+)\.html">(?<title>[^<]+)<""")
                .Select(m => m.Groups["slug"].Value + "\t" + Plain(m.Groups["title"].Value)).Distinct().ToList(), stop);
        var wanted = games.Select(g => g.Split('\t')).Where(g => g.Length == 2).Select(g => (Slug: g[0], Title: g[1], Score: score(g[1])))
            .Where(g => g.Score >= NameMatch.Accept).OrderByDescending(g => g.Score).Take(MaxPages).ToList();
        var pages = await Task.WhenAll(wanted.Select(async g =>
        {
            var page = $"{Zophar}savestates/{list}/{g.Slug}.html";
            return ZopharRow().Matches(await http.GetStringAsync(page, stop)).Take(MaxPerPage).Select(m =>
            {
                var note = Plain(m.Groups["note"].Value);
                return new SaveOffer("Zophar’s Domain", page, g.Title, "", 0, $"{Zophar}download_file/{m.Groups["id"].Value}")
                    { Note = note, Author = Plain(m.Groups["author"].Value.Replace("()", "")), Region = Spoken(note) };
            }).ToList();
        }));
        return pages.SelectMany(p => p).ToList();
    }

    /// <summary>Région dite dans une phrase : « For europe version. All missions complete. »</summary>
    private static GameRegion Spoken(string note)
    {
        var region = SaveFormats.RegionOf(note);
        foreach (Match m in RegionWord().Matches(note))
            region |= m.Groups["eu"].Success ? GameRegion.Europe : m.Groups["us"].Success ? GameRegion.Usa : GameRegion.Japan;
        return region;
    }

    [GeneratedRegex(@"\b((?<eu>eur(o|ope|opean)?|pal)|(?<us>usa?|american?|ntsc)|(?<jp>japan(ese)?))\s+(version|rom|game|release)\b", RegexOptions.IgnoreCase)]
    private static partial Regex RegionWord();

    // --- GBAtemp : son règlement pour robots interdit de télécharger, pas de citer ses pages ---

    /// <summary>Titres relevés le 26/12/2026 : console, numéro de la page, date, titre, description.</summary>
    private static readonly Lazy<List<(string Family, SaveLink Link)>> Temp = new(() =>
    {
        using var stream = typeof(SaveSites).Assembly.GetManifestResourceStream("gbatemp.tsv")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r').Split('\t')).Where(l => l.Length == 5)
            .Select(l => (l[0], new SaveLink("GBAtemp", $"https://gbatemp.net/download/{l[1]}/", l[3], l[4], DateTime.ParseExact(l[2], "yyyy-MM-dd", CultureInfo.InvariantCulture)))).ToList();
    });

    public static List<SaveLink> Links(string family, List<string> names) =>
        Temp.Value.Where(t => t.Family == family && names.Any(n => NameMatch.IsSaveOf(n, t.Link.Title))).Select(t => t.Link).OrderByDescending(l => l.Date).ToList();

    [GeneratedRegex(@"<br\s*/?>|</li>|<ul>", RegexOptions.IgnoreCase)]
    private static partial Regex LineEnd();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Markup();

    [GeneratedRegex(@"\s*\n[\s*•-]*")]
    private static partial Regex Lines();

    /// <summary>Texte d'un morceau de page web, sur une ligne : « Pokédex complet · Tous les objets ».</summary>
    private static string Plain(string html)
    {
        var text = Markup().Replace(LineEnd().Replace(html.Replace("\r", "").Replace("\n", " "), "\n"), "").Replace('\t', ' ');
        return SaveFormats.Clean(Lines().Replace(WebUtility.HtmlDecode(text).Trim(), " · "));
    }
}

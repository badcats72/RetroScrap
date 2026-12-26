using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>Page trouvée ; <c>IsGame</c> : elle parle bien d'un jeu, et non d'une série, d'un film ou d'une liste d'homonymes.</summary>
public sealed record WikiPage(string Lang, string Title, string Extract, string Item, bool IsGame, string Date);

/// <summary>
/// Descriptions tirées de Wikipédia et dates de sortie tirées de Wikidata (sans compte).
/// Wikipédia n'accepte qu'une quinzaine de demandes par minute : elles passent une par une, regroupent plusieurs jeux
/// quand c'est possible, et attendent le délai indiqué quand la limite est atteinte.
/// </summary>
public sealed class WikipediaClient(HttpClient http)
{
    public const int NamesPerLookup = 20;

    private readonly SemaphoreSlim _turn = new(1);

    // Mots qui désignent un jeu, et ceux qui désignent une série entière, dans la courte description d'une page.
    private static (string Game, string[] Series) Vocabulary(string lang) => lang switch
    {
        "fr" => ("jeu", ["série", "franchise", "saga", "personnage", "film"]),
        "de" => ("spiel", ["reihe", "serie", "figur", "film"]),
        "es" => ("juego", ["serie", "saga", "franquicia", "personaje", "película"]),
        "pt" => ("jogo", ["série", "franquia", "personagem", "filme"]),
        "it" => ("gioco", ["serie", "saga", "personaggio", "film"]),
        _ => ("game", ["series", "franchise", "character", "film"]),
    };

    /* --- Recherche à la main --- */

    public async Task<List<InfoSuggestion>> Search(string query)
    {
        // Wikipédia dans la langue de l'interface, puis en anglais si rien n'est trouvé.
        var lang = Tr.Lang;
        var pages = await Pages(query, lang, default);
        if (pages.Count == 0 && lang != "en") pages = await Pages(query, "en", default);
        var dated = await WithDates(pages, default);
        return dated.OrderByDescending(p => p.IsGame)
            .Select(p => new InfoSuggestion(p.Lang == lang ? "wikipedia" : "wikipedia-en", p.Title, p.Extract, p.Date)).ToList();
    }

    /// <summary>Les trois premières pages pour une recherche, avec leur introduction, en une seule demande.</summary>
    private async Task<List<WikiPage>> Pages(string query, string lang, CancellationToken stop)
    {
        using var doc = await Get(Api(lang) + "&generator=search&gsrnamespace=0&gsrlimit=3&gsrsearch="
            + Uri.EscapeDataString($"{query} {Tr.WikipediaHint(lang)}"), stop);
        return doc is null ? [] : Read(doc, lang).OrderBy(p => p.Rank).Select(p => p.Page).ToList();
    }

    /* --- Scrap automatique --- */

    /// <summary>Meilleure page pour un jeu, seulement si elle correspond vraiment ; sinon null.</summary>
    public async Task<WikiPage?> Find(string name, string lang, CancellationToken stop)
    {
        var best = (await Pages(name, lang, stop)).Where(p => p.IsGame)
            .Select(p => (Page: p, Score: NameMatch.Score(name, p.Title)))
            .Where(x => x.Score >= NameMatch.Accept)
            .OrderByDescending(x => x.Score).Select(x => x.Page).FirstOrDefault();
        return best is null ? null : (await WithDates([best], stop)).Single();
    }

    /// <summary>
    /// Cherche jusqu'à 20 jeux d'un coup par le titre exact de leur page (« Nom » ou « Nom (jeu vidéo) »).
    /// Renvoie seulement ceux dont la page parle bien d'un jeu.
    /// </summary>
    public async Task<Dictionary<string, WikiPage>> Lookup(IReadOnlyCollection<string> names, string lang, CancellationToken stop)
    {
        // « Castlevania - Aria of Sorrow » s'écrit « Castlevania: Aria of Sorrow » sur Wikipédia ; « | » sépare les titres.
        var titles = names.Distinct().ToDictionary(n => n, n =>
        {
            var title = Regex.Replace(n.Replace('|', ' '), @"\s+-\s+", ": ").Trim();
            return new[] { $"{title} ({Tr.WikipediaHint(lang)})", title };
        });
        var aliases = new Dictionary<string, string>();
        var pages = new Dictionary<string, WikiPage>();
        var query = Api(lang) + "&redirects=1&titles=" + Uri.EscapeDataString(string.Join('|', titles.Values.SelectMany(t => t)));
        var next = "";
        for (var part = 0; part < 4; part++)   // au-delà de 20 introductions, la réponse arrive en plusieurs fois
        {
            using var doc = await Get(query + next, stop);
            if (doc is null || !doc.RootElement.TryGetProperty("query", out var q)) break;
            foreach (var kind in new[] { "normalized", "redirects" })
                if (q.TryGetProperty(kind, out var moves))
                    foreach (var move in moves.EnumerateArray()) aliases[move.GetProperty("from").GetString()!] = move.GetProperty("to").GetString()!;
            foreach (var (_, page) in Read(doc, lang)) pages[page.Title] = page;
            if (!doc.RootElement.TryGetProperty("continue", out var more)) break;
            next = string.Concat(more.EnumerateObject().Select(p => $"&{p.Name}={Uri.EscapeDataString(p.Value.ToString())}"));
        }

        string Final(string title)
        {
            for (var i = 0; i < 4 && aliases.TryGetValue(title, out var to); i++) title = to;
            return title;
        }

        var found = new Dictionary<string, WikiPage>();
        foreach (var (name, options) in titles)
            if (options.Select(o => pages.GetValueOrDefault(Final(o))).FirstOrDefault(p => p is { IsGame: true }) is { } page) found[name] = page;

        var dated = (await WithDates(found.Values.Distinct().ToList(), stop)).ToDictionary(p => p.Title);
        return found.ToDictionary(f => f.Key, f => dated[f.Value.Title]);
    }

    /* --- Lecture des réponses --- */

    private static string Api(string lang) => $"https://{lang}.wikipedia.org/w/api.php?action=query&format=json&formatversion=2"
        + "&prop=extracts|pageprops|description&exintro=1&explaintext=1&exlimit=20";

    private static IEnumerable<(int Rank, WikiPage Page)> Read(JsonDocument doc, string lang)
    {
        if (!doc.RootElement.TryGetProperty("query", out var query) || !query.TryGetProperty("pages", out var pages)) yield break;
        var (game, series) = Vocabulary(lang);
        foreach (var page in pages.EnumerateArray())
        {
            var extract = FirstParagraph(Text(page, "extract"));
            if (extract.Length == 0) continue;
            var props = page.TryGetProperty("pageprops", out var pp) ? pp : default;
            if (props.ValueKind == JsonValueKind.Object && props.TryGetProperty("disambiguation", out _)) continue;   // page d'homonymie

            var about = Text(page, "description").ToLowerInvariant();
            var isGame = about.Length > 0
                ? about.Contains(game) && !series.Any(about.Contains)
                : extract[..Math.Min(extract.Length, 250)].Contains(game, StringComparison.OrdinalIgnoreCase);
            yield return (page.TryGetProperty("index", out var rank) ? rank.GetInt32() : 99,
                new WikiPage(lang, Text(page, "title"), extract, props.ValueKind == JsonValueKind.Object ? Text(props, "wikibase_item") : "", isGame, ""));
        }
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    /// <summary>Premier paragraphe de l'introduction, complété par le suivant s'il est très court.</summary>
    private static string FirstParagraph(string text)
    {
        var parts = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return "";
        return parts[0].Length < 120 && parts.Length > 1 ? parts[0] + " " + parts[1] : parts[0];
    }

    /* --- Autres titres d'un jeu --- */

    /// <summary>
    /// Titres du même jeu dans d'autres langues et régions (« Harry Potter à l'école des sorciers », « … Philosopher's Stone »,
    /// « … Sorcerer's Stone »), d'après Wikidata. Vide si le jeu n'est pas reconnu avec certitude.
    /// </summary>
    public async Task<List<string>> GameTitles(string name, CancellationToken stop)
    {
        const string api = "https://www.wikidata.org/w/api.php?format=json&formatversion=2&action=";
        var words = string.Join(' ', NameMatch.Words(name));
        var ids = new List<string>();
        using (var doc = await Get(api + "query&list=search&srlimit=8&srsearch=" + Uri.EscapeDataString($"{words} haswbstatement:P31=Q7889"), stop))   // Q7889 : jeu vidéo
            if (doc is not null && doc.RootElement.TryGetProperty("query", out var query))
                ids.AddRange(query.GetProperty("search").EnumerateArray().Select(r => Text(r, "title")));
        // Wikidata ne connaît pas toutes les tournures : Wikipédia, elle, corrige les titres approximatifs.
        if (ids.Count == 0)
            foreach (var lang in new[] { Tr.Lang, "en" }.Distinct())
                ids.AddRange((await Pages(name, lang, stop)).Where(p => p.IsGame).Select(p => p.Item));
        ids = ids.Where(i => Regex.IsMatch(i, @"^Q\d+$")).Distinct().ToList();
        if (ids.Count == 0) return [];

        using var details = await Get(api + "wbgetentities&props=labels|aliases&languages=en|mul|fr|de|es|pt|it&ids=" + string.Join('|', ids), stop);
        if (details is null || !details.RootElement.TryGetProperty("entities", out var entities)) return [];
        var titles = new List<string>();
        foreach (var entity in entities.EnumerateObject())
        {
            var known = new List<string>();
            var main = new HashSet<string>();
            if (entity.Value.TryGetProperty("labels", out var labels) && labels.ValueKind == JsonValueKind.Object)
                known.AddRange(labels.EnumerateObject().Select(l => Text(l.Value, "value")));
            main.UnionWith(known.SelectMany(NameMatch.Words).Where(w => w.Length > 2));
            if (entity.Value.TryGetProperty("aliases", out var aliases) && aliases.ValueKind == JsonValueKind.Object)
                known.AddRange(aliases.EnumerateObject().SelectMany(l => l.Value.EnumerateArray().Select(a => Text(a, "value")))
                    .Where(a => NameMatch.Words(a).Any(main.Contains)));   // les surnoms sans aucun mot en commun n'aident pas
            if (!known.Any(k => NameMatch.Score(name, k) >= 0.8)) continue;
            // « GTA (GBA) » ou « Émeraude » tout court désigneraient aussi d'autres jeux.
            var sets = known.Select(k => (Title: k, Words: NameMatch.Words(NameMatch.Clean(k)).ToHashSet())).ToList();
            titles.AddRange(sets.Where(k => k.Words.Sum(w => w.Length) > 5 && !sets.Any(o => k.Words.IsProperSubsetOf(o.Words) && o.Words.Count - k.Words.Count > (k.Words.Count > 2 ? 1 : 0))).Select(k => k.Title));
        }
        return titles.Distinct().Take(40).ToList();
    }

    /* --- Dates de sortie --- */

    /// <summary>Date de publication la plus ancienne (propriété P577) ; jour 01 si seuls le mois ou l'année sont connus.</summary>
    private async Task<List<WikiPage>> WithDates(List<WikiPage> pages, CancellationToken stop)
    {
        var items = pages.Select(p => p.Item).Where(i => Regex.IsMatch(i, @"^Q\d+$")).Distinct().ToList();
        if (items.Count == 0) return pages;
        using var doc = await Get("https://www.wikidata.org/w/api.php?action=wbgetentities&format=json&props=claims&ids=" + string.Join('|', items), stop);
        if (doc is null || !doc.RootElement.TryGetProperty("entities", out var entities)) return pages;

        var dates = new Dictionary<string, string>();
        foreach (var entity in entities.EnumerateObject())
        {
            if (!entity.Value.TryGetProperty("claims", out var claims) || claims.ValueKind != JsonValueKind.Object
                || !claims.TryGetProperty("P577", out var list)) continue;
            var known = new List<string>();
            foreach (var claim in list.EnumerateArray())
            {
                if (!claim.GetProperty("mainsnak").TryGetProperty("datavalue", out var value)) continue;
                var precision = value.GetProperty("value").GetProperty("precision").GetInt32();
                var m = Regex.Match(value.GetProperty("value").GetProperty("time").GetString() ?? "", @"^\+(\d{4})-(\d{2})-(\d{2})");
                if (!m.Success || precision < 9) continue;
                var month = precision >= 10 && m.Groups[2].Value != "00" ? m.Groups[2].Value : "01";
                var day = precision >= 11 && m.Groups[3].Value != "00" ? m.Groups[3].Value : "01";
                known.Add($"{m.Groups[1].Value}-{month}-{day}");
            }
            if (known.Count > 0) dates[entity.Name] = known.Min(StringComparer.Ordinal)!;
        }
        return pages.Select(p => p with { Date = dates.GetValueOrDefault(p.Item, "") }).ToList();
    }

    /* --- Demandes --- */

    private async Task<JsonDocument?> Get(string url, CancellationToken stop)
    {
        await _turn.WaitAsync(stop);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                using var response = await http.GetAsync(url, stop);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    if (attempt == 3) throw new UserError("Wikipédia limite les demandes pour le moment. Réessaie dans quelques minutes.");
                    var wait = response.Headers.RetryAfter?.Delta?.TotalSeconds ?? 10 * (attempt + 1);
                    await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(wait + 1, 1, 65)), stop);
                    continue;
                }
                if (!response.IsSuccessStatusCode) return null;
                return JsonDocument.Parse(await response.Content.ReadAsStringAsync(stop));
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException && !stop.IsCancellationRequested)
        {
            throw new UserError("Wikipédia ne répond pas pour le moment.");
        }
        finally { _turn.Release(); }
    }
}

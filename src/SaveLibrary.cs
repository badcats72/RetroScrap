using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>
/// Cherche une sauvegarde publiée par d'autres joueurs, même quand le jeu n'y porte pas le même nom (région, langue, ponctuation),
/// et la confie à l'import habituel : aperçu, copie de sécurité, puis écriture. Rien n'est fourni avec RetroScrap.
/// </summary>
public sealed partial class SaveLibrary(HttpClient http, SaveFinder finder, SaveManager saves, WikipediaClient wikipedia)
{
    private readonly GameFaqsArchive _gamefaqs = new(http);
    private readonly SaveSources _sources = new(http);
    private readonly SaveSites _sites = new(http);

    private const int MaxInspected = 24, MaxResults = 150;

    /// <summary>Accord entre la sauvegarde et la ROM : même identifiant, même région, inconnu, ou autre version.</summary>
    private enum Fit { Other, Unknown, Region, Same }

    /// <summary>Où en est la partie, d'après sa description. <c>Percent</c> : le nombre annoncé, sinon 0.</summary>
    private enum Stage { Unknown, Unlocked, Percent, Done, Full }

    private sealed record Found(string Id, string Source, string Page, string Game, string File, double Score, Stage Stage, int Percent, Fit Fit, int Rank, ReadSave Save)
    {
        public string Note { get; init; } = "";
        public string Author { get; init; } = "";
        public DateTime? Date { get; init; }
    }

    private readonly object _lock = new();
    private Dictionary<string, Found> _found = [];

    // --- Recherche ---

    public async Task<object> Find(string profileId, string system, string game, string? title, string? typed)
    {
        if (SaveFormats.Family(system) is not { } family) return new { supported = false };
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(55));
        var stop = limit.Token;

        var rom = Task.Run(() => Rom(profileId, system, game, family));
        var file = Path.GetFileNameWithoutExtension(RelPath.Name(game));
        var own = OwnNames(typed is { Length: > 0 } ? [typed] : [file, title ?? ""]);
        if (own.Count == 0) return new { supported = true, names = own, results = Array.Empty<object>(), links = Array.Empty<object>(), down = Array.Empty<string>(), left = 0 };
        var down = new List<string>();

        // Les listes se chargent pendant qu'on cherche les autres titres du jeu (français, anglais…).
        // Wikidata fait parfois patienter une minute : on se passe alors des autres titres.
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
        patience.CancelAfter(DateTime.UtcNow < _titlesBusy ? 2000 : 9000);
        var titles = Guard("Wikidata", () => Titles(own[0], patience.Token), []);
        var faqs = GameFaqsArchive.Covers(family) ? Guard("GameFAQs", () => _gamefaqs.Entries(family, stop), []) : Task.FromResult(new List<GameFaqsArchive.Entry>());
        var search = Guard("Archive.org", () => _sources.Search(family, own[0], stop), []);
        var names = own.Concat(own.Select(NameMatch.EnglishPokemon).OfType<string>()).Concat(await titles).DistinctBy(n => string.Concat(NameMatch.Words(NameMatch.Clean(n)))).ToList();
        // Un titre alternatif doit correspondre presque mot pour mot : « Mario 64 » n'est pas « Mario Kart 64 ».
        double Score(string candidate) => Math.Max(own.Max(n => NameMatch.Score(n, candidate)),
            names.Skip(own.Count).Select(n => NameMatch.Score(n, candidate)).Where(s => s >= 0.8).DefaultIfEmpty().Max());
        bool Matches(string candidate) => Score(candidate) >= NameMatch.Accept;

        var lists = SaveSources.RepoNames.Select(r => Guard("GitHub", () => _sources.GitHub(r, family, Matches, stop), []))
            .Append(Guard("Archive.org", () => _sources.Collections(family, Matches, stop), [])).Append(search)
            .Append(Guard("Marc Robledo", () => _sites.MarcRobledo(family, Matches, stop), []))
            .Append(Guard("Zophar’s Domain", () => _sites.ZopharDomain(family, Score, stop), [])).ToList();
        // Le titre anglais, s'il est vraiment différent, mérite sa propre recherche.
        if (names.Skip(own.Count).FirstOrDefault(n => own.All(o => NameMatch.Score(o, n) < NameMatch.Accept)) is { } other)
            lists.Add(Guard("Archive.org", () => _sources.Search(family, other, stop), []));

        var entries = (await faqs).GroupBy(e => e.Folder).Select(g => (Score: Score(g.First().Game), Files: g.ToList())).Where(g => g.Score >= NameMatch.Accept).ToList();
        var offers = (await Task.WhenAll(lists)).SelectMany(l => l).DistinctBy(o => o.Url).ToList();
        // Quand le bon jeu est là, ses voisins ne servent à rien.
        var best = entries.Select(g => g.Score).Concat(offers.Where(o => !o.Mixed).Select(o => Score(o.Game))).DefaultIfEmpty().Max() - 0.12;
        entries = entries.Where(g => g.Score > best).ToList();
        var chosen = entries.SelectMany(g => g.Files).ToList();
        var reading = Guard("GameFAQs", () => _gamefaqs.Read(chosen, stop), ([], 0));
        var describing = chosen.Count == 0 ? Task.FromResult(new Dictionary<int, GameFaqsArchive.Card>()) : Guard(null, () => _gamefaqs.Describe(family, chosen, stop), []);

        offers = offers.Where(o => o.Mixed || o.Titled || Score(o.Game) > best).OrderByDescending(o => Progress(o.Note, o.Full).Stage).ThenByDescending(o => Score(o.Game)).Take(MaxInspected).ToList();
        using var lanes = new SemaphoreSlim(6);   // ces sites sont tenus par des bénévoles
        var opened = await Task.WhenAll(offers.Select(async o =>
        {
            await lanes.WaitAsync(stop);
            try { return (Offer: o, Saves: await Guard(o.Source, () => _sources.Read(family, o, stop), [])); }
            finally { lanes.Release(); }
        }));

        var (code, region) = await rom;
        var results = new List<Found>();
        void Add(string source, string page, string gameName, string fileName, bool full, int rank, ReadSave save, string said, string author, DateTime? date, GameRegion where)
        {
            if (save.Region == GameRegion.None) save = save with { Region = where };
            if (family == SaveFormats.N64 && save.Code.Length > 0 && code.Length == 4)
            {
                // Une carte de manette N64 mêle plusieurs jeux : sans partie du jeu voulu, elle ne sert à rien.
                var own = save.Code.Split(' ').Where(c => c[1..3] == code[1..3]).OrderByDescending(c => c[3] == code[3]).FirstOrDefault();
                if (own is null) return;
                save = save with { Code = own[1..] == code[1..] ? code : own, Region = SaveFormats.RegionOfCode(family, own) };
            }
            // La description de la page est plus soignée que celle du fichier, souvent coupée ; les deux se complètent parfois.
            var note = said.Length == 0 || save.Note.Contains(said, StringComparison.OrdinalIgnoreCase) ? save.Note
                : family == SaveFormats.Psp && save.Note.Length > 0 && !said.Contains(save.Note, StringComparison.OrdinalIgnoreCase) ? said + " — " + save.Note : said;   // PSP : un dossier par emplacement
            var (stage, percent) = Progress(said + "\n" + save.Note + "\n" + fileName, full);
            results.Add(new Found(Guid.NewGuid().ToString("N"), source, page, gameName, fileName, Math.Max(Score(gameName), Score(save.Name)), stage, percent, Compare(save, code, region), rank, save)
                { Note = note, Author = author, Date = date });
        }

        foreach (var (offer, list) in opened)
        {
            // Une archive peut contenir plusieurs jeux : si certains fichiers portent le bon nom, on ne garde qu'eux.
            var named = list.Where(s => Matches(Path.GetFileNameWithoutExtension(s.Name))).ToList();
            foreach (var save in offer.Mixed || named.Count > 0 ? named : list)
                Add(offer.Source, offer.Page, offer.Mixed ? Path.GetFileNameWithoutExtension(save.Name) : offer.Game, save.Name, offer.Full,
                    save.Name.EndsWith(".srm", StringComparison.OrdinalIgnoreCase) ? 1 : 0, save,   // N64 : .srm sert à plus de consoles que .eep ou .mpk
                    offer.Titled && save.Note.Length > 0 ? "" : offer.Note, offer.Author, offer.Date, offer.Region);
        }
        var (files, left) = await reading;
        var cards = await describing;
        foreach (var (entry, data) in files)
        {
            var card = cards.GetValueOrDefault(entry.Number);
            foreach (var save in SaveFormats.Read(family, entry.Name, data))
                Add("GameFAQs", GameFaqsArchive.PageOf(entry), Roman().Replace(CultureInfo.InvariantCulture.TextInfo.ToTitleCase(entry.Game), m => m.Value.ToUpperInvariant()), entry.Name, false,
                    entry.Number, save, card?.Note ?? "", card?.Author ?? "", card?.Date, card?.Region ?? GameRegion.None);
        }

        // La même partie est souvent publiée à plusieurs endroits : la mieux décrite est gardée.
        var ordered = results.GroupBy(f => Fingerprint(family, f.Save)).Select(g => g.OrderByDescending(f => f.Stage).ThenByDescending(f => f.Note.Length).First())
            .OrderByDescending(f => f.Fit).ThenByDescending(f => f.Stage).ThenByDescending(f => f.Percent).ThenByDescending(f => f.Note.Length > 0)
            .ThenByDescending(f => f.Score).ThenBy(f => f.Save.Dump).ThenByDescending(f => f.Rank).Take(MaxResults).ToList();
        lock (_lock) _found = ordered.ToDictionary(f => f.Id);
        // Un jeu à mots de passe n'aura jamais de sauvegarde : autant le dire, plutôt que « rien trouvé ».
        var links = SaveSites.Links(family, names);
        var none = ordered.Count == 0 && links.Count == 0 && await Task.Run(() => KeepsNothing(profileId, system, game, family));
        return new
        {
            supported = true,
            names,
            left,
            down = down.Distinct().ToList(),
            region = Regions(region),
            none,
            links = links.Select(l => (Link: l, Progress: Progress(l.Title + "\n" + l.Note, false)))
                .OrderByDescending(l => l.Progress.Stage).ThenByDescending(l => l.Progress.Percent).ThenByDescending(l => l.Link.Date)
                .Select(l => new { site = l.Link.Site, page = l.Link.Page, title = l.Link.Title, note = l.Link.Note, date = l.Link.Date, stage = Name(l.Progress.Stage), percent = l.Progress.Percent, region = Regions(SaveFormats.RegionOf(l.Link.Title + " " + l.Link.Note)) }).ToList(),
            results = ordered.Select(f => new
            {
                id = f.Id, source = f.Source, page = f.Page, game = f.Game, file = f.File, note = f.Note, author = f.Author, date = f.Date, stage = Name(f.Stage), percent = f.Percent,
                region = Regions(f.Save.Region), fit = f.Fit.ToString().ToLowerInvariant(), size = f.Save.Size, files = f.Save.Files.Count,
            }).ToList(),
        };

        // Une source en panne ne prive pas des autres : elle est seulement signalée.
        async Task<T> Guard<T>(string? source, Func<Task<T>> work, T fallback)
        {
            try { return await work(); }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidDataException or KeyNotFoundException or InvalidOperationException or UserError)
            {
                if (source is not null)
                {
                    Log.Info($"Recherche de sauvegardes, {source} : {e.Message}");
                    lock (down) down.Add(source);
                }
                return fallback;
            }
        }
    }

    private static readonly string TitlesFile = Path.Combine(SaveSources.Dir, "titles.json");
    private Dictionary<string, List<string>>? _titles;
    private DateTime _titlesBusy;

    /// <summary>Autres titres du jeu, gardés sur le PC : Wikidata limite le nombre de demandes.</summary>
    private async Task<List<string>> Titles(string name, CancellationToken stop)
    {
        lock (_lock)
        {
            try { _titles ??= File.Exists(TitlesFile) ? JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(TitlesFile)) : null; }
            catch (Exception e) when (e is JsonException or IOException) { }
            _titles ??= [];
            if (_titles.TryGetValue(name, out var known)) return known;
        }
        List<string> titles;
        try { titles = await wikipedia.GameTitles(name, stop); }
        catch (OperationCanceledException)
        {
            _titlesBusy = DateTime.UtcNow.AddMinutes(1);   // débordé : la recherche suivante n'attendra pas autant
            throw;
        }
        lock (_lock)
        {
            _titles[name] = titles;
            try { File.WriteAllText(TitlesFile, JsonSerializer.Serialize(_titles.Where(t => t.Value.Count > 0).ToDictionary(t => t.Key, t => t.Value))); }
            catch (IOException) { }   // simple confort
        }
        return titles;
    }

    // --- Avancement, d'après ce qu'en dit le joueur (presque toujours en anglais) ---

    [GeneratedRegex(@"(?<doubt>\b(?:not|almost|nearly|isn'?t|to|until|before|for|obtain)\s+(?:quite\s+|a\s+|get\s+|reach\s+)?)?(?<!\d[.,]?)(?<number>\d{1,3})(?:[.,]\d+)?\s?%(?!\s*(?:legit|real|working|safe|clean|original|tested|authentic|sure))", RegexOptions.IgnoreCase)]
    private static partial Regex PercentText();

    [GeneratedRegex(@"\b(everything|fully|totally|perfect(ly)?)\s+(\w+\s+){0,3}(complete[d]?|done|unlocked|collected|cleared|maxed|save|file|game)\b|\bperfect (save|file|game)\b|\bcomplete save\b|\ball unlock(ed)?\b", RegexOptions.IgnoreCase)]
    private static partial Regex FullText();

    [GeneratedRegex("""
        (?<!\b(?:not|almost|nearly|mostly|half|never|before|un)[\s-]*)\b(?:
          (?:game|story|quest|career|campaign|adventure|story\s+mode)\s+(?:\w+\s+){0,2}(?:completed?|beat(?:en)?|finished|cleared|done)
        | (?:completed?|beat(?:en|ing)?|finished|cleared)\s+(?:the\s+|main\s+|whole\s+|entire\s+)*(?:game|story|quest|career|campaign|adventure)
        | all\s+(?:\w+\s+){0,2}(?:missions?|levels?|stages?|worlds?|cups?|cases|episodes|chapters)\s+(?:\w+\s+)?(?:completed?|beat(?:en)?|finished|cleared|done)
        | (?:final|last)\s+boss\s+(?:\w+\s+)?(?:beaten|defeated) | (?:beat|beaten|defeated|killed)\s+(?:the\s+)?(?:final|last)\s+boss | game\s+end
        )\b
        | (?:^|[.,:;(\n-]\s*)(?:completed?|finished|beaten)\s*(?:[.,;)!\n-]|$)
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex DoneText();

    [GeneratedRegex(@"\b(all|every)\s+([\w'&-]+[\s,]+){0,5}(unlocked|available|open(ed)?|obtained|collected|bought|owned)\b|\bunlocked?\s+(all|every)|\ball (cars|characters|weapons|tracks|items|levels|cups|fighters)\b|\bnot all\b.{0,30}\bunlocked\b", RegexOptions.IgnoreCase)]
    private static partial Regex UnlockedText();

    private static (Stage Stage, int Percent) Progress(string text, bool full)
    {
        if (full) return (Stage.Full, 100);
        var best = 0;
        foreach (Match m in PercentText().Matches(text))
            if (int.Parse(m.Groups["number"].Value, CultureInfo.InvariantCulture) is > 0 and <= 250 and var number && !(m.Groups["doubt"].Success && number >= 100)) best = Math.Max(best, number);
        if (best >= 100) return (Stage.Full, best);
        if (best == 0 && FullText().IsMatch(text)) return (Stage.Full, 100);
        if (best > 0) return (Stage.Percent, best);
        return DoneText().IsMatch(text) ? (Stage.Done, 0) : UnlockedText().IsMatch(text) ? (Stage.Unlocked, 0) : (Stage.Unknown, 0);
    }

    private static string? Name(Stage stage) => stage == Stage.Unknown ? null : stage.ToString().ToLowerInvariant();

    private bool KeepsNothing(string profileId, string system, string game, string family)
    {
        try { return SaveConvert.KeepsSaves(finder.Scan(profileId, system, game), family) == false; }
        catch (Exception e) when (e is UserError or IOException) { return false; }
    }

    [GeneratedRegex(@"\b(I{2,3}|I?[VX]|VI{1,3})\b", RegexOptions.IgnoreCase)]
    private static partial Regex Roman();

    private static string Fingerprint(string family, ReadSave save)
    {
        if (family == SaveFormats.N64) return Convert.ToHexString(SHA256.HashData(SaveFormats.FinishN64(save.Files[0].Path, save.Files[0].Data, ".srm").Data));
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (path, data) in save.Files.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            if (save.Files.Count > 1) hash.AppendData(Encoding.UTF8.GetBytes(path));
            hash.AppendData(data);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static string[] Regions(GameRegion region) =>
        [.. new[] { (GameRegion.Usa, "us"), (GameRegion.Europe, "eu"), (GameRegion.Japan, "jp") }.Where(r => region.HasFlag(r.Item1)).Select(r => r.Item2)];

    /// <summary>Noms à essayer : celui du fichier, celui affiché, et sans le numéro que certaines listes mettent devant (« 0434 - »).</summary>
    private static List<string> OwnNames(string[] names) => names
        .SelectMany(n => new[] { n, NumberFirst().Replace(n, "") })
        .Select(n => NameMatch.SearchTerm(n)).Where(n => NameMatch.Words(n).Count > 0)
        .DistinctBy(n => string.Concat(NameMatch.Words(n))).ToList();

    [GeneratedRegex(@"^\s*x?\d{3,4}\s*-\s+")]
    private static partial Regex NumberFirst();

    // --- Version de la ROM : une sauvegarde américaine ne marche pas toujours avec un jeu européen ---

    private (string Code, GameRegion Region) Rom(string profileId, string system, string game, string family)
    {
        var named = SaveFormats.RegionOf(RelPath.Name(game));
        try
        {
            var scan = finder.Scan(profileId, system, game);
            var code = family switch
            {
                SaveFormats.Psp => scan.DiscId ?? "",
                SaveFormats.Gba => HeaderCode(scan, 0xAC),
                SaveFormats.Ds => HeaderCode(scan, 0x0C),
                SaveFormats.N64 => HeaderCode(scan, 0x3B),
                _ => "",
            };
            var region = SaveFormats.RegionOfCode(family, code);
            return (code, region == GameRegion.None ? named : region);
        }
        catch (Exception e) when (e is UserError or IOException) { return ("", named); }
    }

    private static string HeaderCode(SaveScan scan, int offset)
    {
        var head = SaveConvert.Head(scan, 512);
        if (head.Length < offset + 4) return "";
        // N64 : les octets d'une ROM .v64 ou .n64 sont échangés par 2 ou par 4 ; le tout premier (80) le révèle.
        var swap = offset != 0x3B ? 0 : head[0] switch { 0x37 => 1, 0x40 => 3, _ => 0 };
        var code = string.Concat(Enumerable.Range(offset, 4).Select(i => (char)head[i ^ swap]));
        return code.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9') ? code : "";
    }

    private static Fit Compare(ReadSave save, string code, GameRegion region)
    {
        if (save.Code.Length > 0 && save.Code == code) return Fit.Same;
        if (save.Region == GameRegion.None || region == GameRegion.None) return Fit.Unknown;
        return (save.Region & region) != 0 ? Fit.Region : Fit.Other;
    }

    // --- Choix d'une sauvegarde : elle rejoint l'import habituel ---

    /// <summary>
    /// Prépare l'import d'une sauvegarde trouvée. <paramref name="flip"/> : l'autre sens des octets, quand le jeu ne la reconnaît pas ;
    /// <c>canFlip</c> dit que ce sens a été deviné.
    /// </summary>
    public object Take(string profileId, string system, string game, string id, bool flip)
    {
        Found? found;
        lock (_lock) found = _found.GetValueOrDefault(id);
        if (found is null) throw new UserError("Cette recherche a expiré : relance-la.");

        var (files, guessed) = SaveConvert.Finish(finder.Scan(profileId, system, game), found.Save, flip, Emulated());
        var stage = Guid.NewGuid().ToString("N");
        foreach (var (path, data) in files) saves.Stage(stage, path, new MemoryStream(data));
        try
        {
            return new { stage, canFlip = guessed, plan = saves.Prepare(profileId, system, game, stage, null) };
        }
        catch
        {
            saves.Discard(stage);
            throw;
        }
    }

    private byte[]? Emulated()
    {
        lock (_lock) return _found.Values.Where(f => !f.Save.Dump && Path.GetExtension(f.File).ToLowerInvariant() is ".sav" or ".srm").Select(f => f.Save.Files[0].Data).FirstOrDefault(d => d.Length is 512 or 8192);
    }
}

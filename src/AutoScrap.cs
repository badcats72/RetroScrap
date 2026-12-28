using System.Collections.Concurrent;

namespace RetroScrap;

/// <summary>Demande de scrap automatique. Style : screenshot, title, boxart ou artwork ; IconStyle, de même, pour l'icône de Cocoon.</summary>
public sealed record AutoReq(string Profile, List<string> Systems, bool Image, bool Logo, bool Video, bool Desc, string? Style, bool Fallback,
    bool? Icon = null, bool? Banner = null, string? IconStyle = null, bool? IconFallback = null);

/// <summary>Résultat pour un jeu : ce qui a été ajouté, ce qui reste introuvable, et la fiche à jour.</summary>
public sealed record AutoResult(int Index, string System, string Game, string Name, List<string> Added, List<string> Missing, string? Thumb, string? Error, GameInfo? Updated);

/// <summary>
/// Complète tout seul les jeux auxquels il manque une image, un logo, une vidéo ou une description.
/// Ne remplace jamais ce qui existe déjà. Un seul scrap à la fois ; il continue si la fenêtre est fermée.
/// </summary>
public sealed class AutoScraper(ConsoleLibrary library, MediaCache cache, ResultCache results, VideoLibrary videos,
    SettingsStore store, SteamGridClient sgdb, SteamClient steam, LibretroClient libretro, ArchiveClient archive, WikipediaClient wikipedia)
{
    // Accès pour les classes internes (Finder et Batch).
    private readonly ConsoleLibrary _library = library;
    private readonly ResultCache _results = results;
    private readonly SettingsStore _store = store;
    private readonly SteamGridClient _sgdb = sgdb;
    private readonly SteamClient _steam = steam;
    private readonly LibretroClient _libretro = libretro;

    private const int Workers = 4;          // jeux traités en parallèle
    private const int BatchSize = 10;       // jeux enregistrés ensemble dans la gamelist
    private static readonly TimeSpan BatchDelay = TimeSpan.FromSeconds(20);

    // Types d'images par préférence : (source, type, rôle du candidat). La première trouvée gagne.
    private static readonly Dictionary<string, (string Source, string Kind, string Role)[]> Styles = new()
    {
        ["screenshot"] = [("libretro", "Capture", "image"), ("steam", "Capture", "image")],
        ["title"] = [("libretro", "Écran titre", "image")],
        ["boxart"] = [("libretro", "Jaquette", "thumbnail"), ("steam", "Jaquette", "thumbnail"), ("sgdb", "Grille", "thumbnail")],
        ["artwork"] = [("sgdb", "Grille", "image"), ("steam", "Bannière", "image"), ("sgdb", "Hero", "image"), ("steam", "Hero", "image")],
    };

    private static readonly Dictionary<string, string[]> Fallbacks = new()
    {
        ["screenshot"] = ["title", "artwork", "boxart"],
        ["title"] = ["screenshot", "artwork", "boxart"],
        ["boxart"] = ["artwork", "title", "screenshot"],
        ["artwork"] = ["screenshot", "title", "boxart"],
    };

    // Ces mots annoncent autre chose qu'une présentation du jeu.
    private static readonly string[] UnwantedVideos =
        ["review", "walkthrough", "longplay", "speedrun", "tas", "music", "ost", "soundtrack", "glitch", "glitches", "hack", "parody", "podcast", "unboxing",
            "reaction", "episode", "tutorial", "cheats", "boss", "bosses", "challenge", "any", "record", "fan", "fanmade", "mod", "remix", "cover", "ending", "credits", "part"];

    private static readonly string[] TrailerWords = ["trailer", "teaser", "promo", "commercial", "ad", "intro", "opening", "gameplay", "annonce", "publicite", "tv", "spot"];

    // Au moins un de ces mots doit figurer sur la fiche : beaucoup de jeux portent le nom d'un film ou d'une chanson.
    private static readonly string[] GameWords =
        ["game", "games", "gaming", "gameplay", "videogame", "videogames", "gamevideos", "gametrailers", "jeu", "jeux", "playstation", "ps1", "psx", "ps2", "psp",
            "nintendo", "gameboy", "gba", "gbc", "nes", "snes", "n64", "gamecube", "wii", "nds", "sega", "genesis", "megadrive", "dreamcast", "saturn", "xbox", "arcade", "amiga", "e3"];

    private sealed record Work(string System, string? Libretro, bool UseSteam, GameInfo Game, HashSet<string> Wanted);

    private sealed class Job
    {
        public required AutoReq Request { get; init; }
        public required CancellationTokenSource Stop { get; init; }
        public DateTime Started { get; } = DateTime.UtcNow;
        public DateTime RunStarted { get; set; } = DateTime.UtcNow;
        public DateTime? Ended { get; set; }
        public string Phase { get; set; } = "list";      // list, run, info, done, stopped, failed
        public string Error { get; set; } = "";
        public int Total;
        public int InfoTotal, InfoDone;                  // descriptions restant à chercher après les images
        public List<AutoResult> Results { get; } = [];   // dans l'ordre d'arrivée ; un jeu peut revenir avec sa description
        public Dictionary<(string, string), AutoResult> Last { get; } = [];
        public ConcurrentDictionary<string, WikiPage> Wiki { get; } = new();
        public ConcurrentDictionary<string, byte> Current { get; } = new();
        public ConcurrentDictionary<string, byte> Notices { get; } = new();
    }

    private readonly object _gate = new();
    private Job? _job;

    private static bool Active(Job? job) => job is { Phase: "list" or "run" or "info" };

    /// <summary>Un scrap automatique est en cours.</summary>
    public bool Running { get { lock (_gate) return Active(_job); } }

    public object Status(int since)
    {
        lock (_gate)
        {
            if (_job is not { } job) return new { phase = "idle" };
            return new
            {
                phase = job.Phase,
                stopping = Active(job) && job.Stop.IsCancellationRequested,
                profile = job.Request.Profile,
                error = job.Error,
                total = job.Total,
                done = job.Last.Count,
                infoTotal = job.InfoTotal,
                infoDone = Math.Min(job.InfoDone, job.InfoTotal),
                complete = job.Last.Values.Count(r => r.Missing.Count == 0 && r.Error is null),
                partial = job.Last.Values.Count(r => r.Added.Count > 0 && r.Missing.Count > 0),
                empty = job.Last.Values.Count(r => r.Added.Count == 0),
                current = job.Current.Keys.Order().ToList(),
                notices = job.Notices.Keys.Order().ToList(),
                seconds = ((job.Ended ?? DateTime.UtcNow) - job.RunStarted).TotalSeconds,
                results = job.Results.Skip(Math.Max(0, since)).ToList(),
            };
        }
    }

    public object Start(AutoReq request)
    {
        if (request.Systems is not { Count: > 0 }) throw new UserError("Choisis au moins un système.");
        if (!request.Image && !request.Logo && !request.Video && !request.Desc && request.Icon != true && request.Banner != true) throw new UserError("Choisis au moins un élément à récupérer.");
        if (request.Video) VideoTool.Require();
        Job job;
        lock (_gate)
        {
            if (Active(_job)) throw new UserError("Un scrap automatique est déjà en cours.");
            _job = job = new Job { Request = request, Stop = new CancellationTokenSource() };
        }
        _ = Task.Run(() => Run(job));   // la langue de la demande suit la tâche
        return Status(0);
    }

    public object StopNow()
    {
        lock (_gate) if (Active(_job)) _job!.Stop.Cancel();
        return Status(int.MaxValue);
    }

    /// <summary>Fermeture de l'application : arrête le scrap et laisse le temps d'enregistrer les jeux en attente.</summary>
    public void Shutdown()
    {
        StopNow();
        for (var i = 0; i < 80; i++)
        {
            lock (_gate) if (!Active(_job)) return;
            Thread.Sleep(100);
        }
    }

    /* --- Déroulement --- */

    private async Task Run(Job job)
    {
        try
        {
            var works = await Task.Run(() => List(job));
            lock (_gate) { job.Total = works.Count; job.Phase = "run"; job.RunStarted = DateTime.UtcNow; }

            using var fatal = CancellationTokenSource.CreateLinkedTokenSource(job.Stop.Token);
            var batch = new Batch(this, job);
            using var videoSlots = new SemaphoreSlim(2);   // ffmpeg télécharge et compresse : deux à la fois suffisent
            Exception? broken = null;
            var lookup = LookupInfo(job, works, fatal.Token);
            try
            {
                await Parallel.ForEachAsync(works, new ParallelOptions { MaxDegreeOfParallelism = Workers, CancellationToken = fatal.Token }, async (work, stop) =>
                {
                    job.Current.TryAdd(work.Game.Name, 0);
                    try { await Handle(work, job, batch, videoSlots, stop); }
                    catch (Exception e) when (ConnectionLost(e))
                    {
                        // Console éteinte ou carte retirée : inutile de continuer avec les jeux suivants.
                        Interlocked.CompareExchange(ref broken, e, null);
                        await fatal.CancelAsync();
                    }
                    finally { job.Current.TryRemove(work.Game.Name, out _); }
                });
                batch.Flush();
                await lookup;
                await CompleteInfo(job, works, batch, fatal.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (ConnectionLost(e)) { broken ??= e; }

            try { batch.Flush(); }
            catch (Exception e) when (broken is not null || ConnectionLost(e)) { broken ??= e; }

            lock (_gate)
            {
                job.Phase = broken is not null ? "failed" : job.Stop.IsCancellationRequested ? "stopped" : "done";
                if (broken is not null)
                    job.Error = broken is UserError ? broken.Message : Tr.T("La connexion avec la console a été perdue. Vérifie qu'elle est allumée et en Wi-Fi, puis réessaie.");
            }
        }
        catch (Exception e)
        {
            if (e is not UserError) Log.Error("Scrap automatique", e);
            lock (_gate)
            {
                job.Phase = "failed";
                job.Error = e is UserError ? e.Message
                    : ConnectionLost(e) ? Tr.T("La connexion avec la console a été perdue. Vérifie qu'elle est allumée et en Wi-Fi, puis réessaie.")
                    : WebApi.Friendly(e)?.Message ?? Tr.F("Erreur inattendue : {0} — {1}", e.GetType().Name, e.Message);
            }
        }
        finally { lock (_gate) job.Ended = DateTime.UtcNow; }
    }

    private static bool ConnectionLost(Exception e) => e is Renci.SshNet.Common.SshConnectionException
        or Renci.SshNet.Common.SshOperationTimeoutException or System.Net.Sockets.SocketException or DirectoryNotFoundException
        or UserError { Code: "unreachable" or "connection-lost" };

    /// <summary>Jeux incomplets des systèmes choisis (ni les jeux masqués, ni les scripts utilitaires des ports).</summary>
    private List<Work> List(Job job)
    {
        var request = job.Request;
        var roles = new List<string>();
        if (request.Image) roles.Add("image");
        if (request.Logo) roles.Add("marquee");
        if (request.Video) roles.Add("video");
        var cocoon = _library.UsesCocoon(request.Profile);
        if (cocoon)
        {
            roles.Remove("video");
            if (request.Icon == true) roles.Add("thumbnail");
            if (request.Banner == true) roles.Add("fanart");
        }

        var works = new List<Work>();
        foreach (var system in request.Systems.Distinct())
        {
            job.Stop.Token.ThrowIfCancellationRequested();
            job.Current.TryAdd(system, 0);
            try
            {
                var isPorts = system.Equals("ports", StringComparison.OrdinalIgnoreCase);
                var games = _library.Games(request.Profile, system).Where(g => !g.Hidden && !(isPorts && g.Folder.Length > 0)).ToList();
                var missing = _library.MissingMedia(request.Profile, system, games, roles);
                var folder = LibretroSystems.ForFolder(system);
                // Steam ne connaît que les jeux PC : sur une console rétro, « Doom » y désignerait le jeu de 2016.
                var useSteam = folder is null || folder is "DOS" or "ScummVM";
                foreach (var game in games)
                {
                    var wanted = missing[game.Path];
                    if (request.Desc && !cocoon && game.Desc.Length == 0) wanted.Add("desc");
                    if (wanted.Count > 0) works.Add(new Work(system, folder, useSteam, game, wanted));
                }
            }
            finally { job.Current.TryRemove(system, out _); }
        }
        return works;
    }

    /// <summary>Modifications en attente, enregistrées par lots pour ne pas réécrire la gamelist à chaque jeu.</summary>
    private sealed class Batch(AutoScraper owner, Job job)
    {
        private readonly object _lock = new();
        private readonly List<(Work Work, ConsoleLibrary.EntryChange Change, AutoResult Result)> _waiting = [];
        private DateTime _last = DateTime.UtcNow;

        public void Add(Work work, ConsoleLibrary.EntryChange? change, AutoResult result)
        {
            if (change is null) { owner.Publish(job, result); return; }
            lock (_lock)
            {
                _waiting.Add((work, change, result));
                if (_waiting.Count >= BatchSize || DateTime.UtcNow - _last > BatchDelay) FlushLocked();
            }
        }

        public void Flush() { lock (_lock) FlushLocked(); }

        private void FlushLocked()
        {
            // Une fiche déjà en attente peut être suivie de sa description : elles sont enregistrées dans l'ordre.
            foreach (var group in _waiting.GroupBy(w => w.Work.System).ToList())
            {
                var updated = owner._library.SaveEntries(job.Request.Profile, group.Key, group.Select(w => w.Change).ToList())
                    .GroupBy(g => g.Path).ToDictionary(g => g.Key, g => g.Last());
                foreach (var item in group)
                {
                    owner.Publish(job, item.Result with { Updated = updated.GetValueOrDefault(item.Work.Game.Path) });
                    _waiting.Remove(item);
                }
            }
            _last = DateTime.UtcNow;
        }
    }

    private void Publish(Job job, AutoResult result)
    {
        lock (_gate)
        {
            result = result with { Index = job.Results.Count };
            job.Results.Add(result);
            job.Last[(result.System, result.Game)] = result;
        }
    }

    /* --- Descriptions (Wikipédia) --- */

    /// <summary>
    /// Pendant que les images arrivent, cherche les descriptions par paquets de 20 jeux. Wikipédia limite les demandes :
    /// ce travail à part ne ralentit jamais les images.
    /// </summary>
    private async Task LookupInfo(Job job, List<Work> works, CancellationToken stop)
    {
        // Les jeux PC ont d'abord leur description Steam ; ceux qui n'y sont pas passent dans la dernière étape.
        var names = works.Where(w => w.Wanted.Contains("desc") && !w.UseSteam).Select(w => w.Game.Search).Distinct().ToList();
        await LookupNames(job, names, Tr.Lang, stop);
    }

    private async Task LookupNames(Job job, List<string> names, string lang, CancellationToken stop)
    {
        foreach (var chunk in names.Where(n => !job.Wiki.ContainsKey(n)).Chunk(WikipediaClient.NamesPerLookup))
        {
            try
            {
                foreach (var (name, page) in await wikipedia.Lookup(chunk, lang, stop)) job.Wiki[name] = page;
            }
            catch (OperationCanceledException) { return; }
            catch (UserError e) { job.Notices.TryAdd(e.Message, 0); return; }
            catch (Exception e) { Log.Error("Descriptions Wikipédia", e); }
        }
    }

    /// <summary>Dernière étape : descriptions trouvées trop tard pour partir avec les images, puis une recherche jeu par jeu.</summary>
    private async Task CompleteInfo(Job job, List<Work> works, Batch batch, CancellationToken stop)
    {
        List<(Work Work, AutoResult Result)> waiting;
        lock (_gate)
        {
            waiting = works.Select(w => (w, job.Last.GetValueOrDefault((w.System, w.Game.Path))))
                .Where(x => x.Item2 is { } r && r.Missing.Contains("desc")).Select(x => (x.w, x.Item2!)).ToList();
            if (waiting.Count == 0) return;
            job.Phase = "info";
            job.InfoTotal = waiting.Count;
        }

        void Apply()
        {
            foreach (var item in waiting.ToList())
            {
                if (!job.Wiki.TryGetValue(item.Work.Game.Search, out var page)) continue;
                AddInfo(item.Work, item.Result, page, batch);
                waiting.Remove(item);
                Interlocked.Increment(ref job.InfoDone);
            }
            batch.Flush();
        }

        Apply();
        await LookupNames(job, waiting.Select(w => w.Work.Game.Search).Distinct().ToList(), Tr.Lang, stop);
        Apply();
        foreach (var item in waiting.ToList())
        {
            stop.ThrowIfCancellationRequested();
            job.Current.TryAdd(item.Work.Game.Name, 0);
            try
            {
                if (await wikipedia.Find(item.Work.Game.Search, Tr.Lang, stop) is { } page)
                {
                    AddInfo(item.Work, item.Result, page, batch);
                    waiting.Remove(item);
                }
                Interlocked.Increment(ref job.InfoDone);
            }
            catch (UserError e) { job.Notices.TryAdd(e.Message, 0); break; }
            finally { job.Current.TryRemove(item.Work.Game.Name, out _); }
        }
        // Mieux vaut une description en anglais que rien.
        if (Tr.Lang != "en")
        {
            await LookupNames(job, waiting.Select(w => w.Work.Game.Search).Distinct().ToList(), "en", stop);
            Apply();
        }
        batch.Flush();
    }

    private static void AddInfo(Work work, AutoResult result, WikiPage page, Batch batch)
    {
        var date = work.Game.ReleaseDate.Length > 0 ? null : Text(page.Date);   // une date déjà saisie est gardée
        batch.Add(work, new ConsoleLibrary.EntryChange(work.Game.Path, new Dictionary<string, string>(), page.Extract, date, new Dictionary<string, string?>()),
            result with { Added = [.. result.Added, "desc"], Missing = result.Missing.Where(m => m != "desc").ToList() });
    }

    /* --- Un jeu --- */

    /// <summary>Résultats des sites pour un jeu, demandés seulement si on en a besoin et une seule fois.</summary>
    private sealed class Finder(AutoScraper owner, Job job, Work work)
    {
        public string Name { get; } = work.Game.Search;
        private readonly string _stem = Path.GetFileNameWithoutExtension(work.Game.File);
        private readonly Dictionary<string, Task<List<Candidate>>> _media = new();
        private Task<SearchHit?>? _steam, _sgdb;

        /// <summary>Images d'un type pour ce jeu. Libretro a une liste par type : seules celles qui servent sont demandées.</summary>
        public async Task<List<Candidate>> From(string source, string? kind = null)
        {
            var list = await (source switch
            {
                "libretro" => kind is null ? Task.FromResult(new List<Candidate>()) : Once(source + kind, () => FromLibretro(kind)),
                "steam" => Once(source, FromSteam),
                _ => Once(source, FromSgdb),
            });
            return kind is null ? list : list.Where(c => c.Kind == kind).ToList();
        }

        private Task<List<Candidate>> Once(string source, Func<Task<List<Candidate>>> load)
        {
            if (!_media.TryGetValue(source, out var task)) _media[source] = task = Quietly(load, []);
            return task;
        }

        /// <summary>Une source en panne ne doit pas arrêter les autres : son message est montré une fois dans le bilan.</summary>
        public async Task<T> Quietly<T>(Func<Task<T>> load, T otherwise)
        {
            try { return await load(); }
            catch (UserError e) { job.Notices.TryAdd(e.Message, 0); return otherwise; }
        }

        private Task<string?>? _title;

        private async Task<List<Candidate>> FromLibretro(string kind)
        {
            if (work.Libretro is null) return [];
            try
            {
                _title ??= owner._libretro.Identify(work.Libretro, _stem, Name);
                return await _title is { } id ? await owner._libretro.Media(id, _stem, [kind]) : [];
            }
            catch (UserError)
            {
                job.Notices.TryAdd(Tr.T("La liste des images rétro (Libretro) est indisponible pour le moment : certains jeux peuvent ne pas être trouvés. Relance le scrap dans une heure pour les compléter."), 0);
                return owner._libretro.Guess(work.Libretro, _stem, [kind]);
            }
        }

        public Task<SearchHit?> Steam() => _steam ??= !work.UseSteam ? Task.FromResult<SearchHit?>(null)
            : Quietly(async () => Best(await owner._results.Get($"search|steam||{Name}|{Tr.Lang}", () => owner._steam.Search(Name))), null);

        private Task<SearchHit?> Sgdb() => _sgdb ??= owner._store.Current.SgdbKeyEnc.Length == 0 ? Task.FromResult<SearchHit?>(null)
            : Quietly(async () => Best(await owner._results.Get($"search|sgdb||{Name}|{Tr.Lang}", () => owner._sgdb.Search(Name))), null);

        private async Task<List<Candidate>> FromSteam() =>
            await Steam() is { } hit ? await owner._results.Get($"media|steam|{hit.Id}|{Tr.Lang}|raw", () => owner._steam.Media(hit.Id)) : [];

        private async Task<List<Candidate>> FromSgdb() =>
            await Sgdb() is { } hit ? await owner._results.Get($"media|sgdb|{hit.Id}|auto", () => owner._sgdb.Media(hit.Id, "grids", "heroes", "logos")) : [];

        private SearchHit? Best(List<SearchHit> hits) => hits
            .Select(h => (Hit: h, Score: NameMatch.Score(Name, h.Name)))
            .Where(x => x.Score >= NameMatch.Accept)
            .OrderByDescending(x => x.Score)   // à égalité, l'ordre du site est gardé
            .Select(x => x.Hit)
            .FirstOrDefault();
    }

    private async Task Handle(Work work, Job job, Batch batch, SemaphoreSlim videoSlots, CancellationToken stop)
    {
        var finder = new Finder(this, job, work);
        var files = new List<ConsoleLibrary.MediaFile>();
        string? desc = null, date = null, thumb = null, error = null;
        try
        {
            if (work.Wanted.Contains("image") && await FindImage(finder, job.Request, stop) is { } image) { files.Add(image.File); thumb = image.Key; }
            stop.ThrowIfCancellationRequested();
            if (work.Wanted.Contains("marquee") && await FindLogo(finder, work, stop) is { } logo) { files.Add(logo.File); thumb ??= logo.Key; }
            stop.ThrowIfCancellationRequested();
            if (work.Wanted.Contains("thumbnail") && await FindIcon(finder, job.Request, stop) is { } icon) { files.Add(icon.File); thumb = icon.Key; }
            stop.ThrowIfCancellationRequested();
            if (work.Wanted.Contains("fanart") && await FindBanner(finder, stop) is { } banner) { files.Add(banner.File); thumb ??= banner.Key; }
            stop.ThrowIfCancellationRequested();
            if (work.Wanted.Contains("desc")) (desc, date) = await FindInfo(finder, job);
            stop.ThrowIfCancellationRequested();
            if (work.Wanted.Contains("video"))
            {
                await videoSlots.WaitAsync(stop);
                try { if (await FindVideo(finder, job, stop) is { } video) files.Add(video); }
                finally { videoSlots.Release(); }
            }
        }
        // À l'arrêt demandé, ce qui est déjà trouvé pour ce jeu est tout de même enregistré.
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { if (files.Count == 0 && desc is null) throw; }
        catch (Exception e) when (!ConnectionLost(e))
        {
            Log.Error("Scrap automatique : " + work.Game.Path, e);
            error = e.Message;
        }

        var values = files.Count > 0 ? _library.WriteFiles(job.Request.Profile, work.System, work.Game.Path, files) : [];
        var added = values.Keys.ToList();
        if (desc is not null) added.Add("desc");
        if (work.Game.ReleaseDate.Length > 0) date = null;   // une date déjà saisie est gardée
        var change = added.Count == 0 ? null
            : new ConsoleLibrary.EntryChange(work.Game.Path, values, desc, date, values.Keys.ToDictionary(r => r, r => work.Game.Images.GetValueOrDefault(r)));
        batch.Add(work, change, new AutoResult(0, work.System, work.Game.Path, work.Game.Name, added,
            work.Wanted.Except(added).ToList(), thumb, error, null));
    }

    /// <summary>Télécharge le premier candidat utilisable ; les liens morts sont passés.</summary>
    private async Task<(ConsoleLibrary.MediaFile File, string Key)?> FirstUsable(string role, IEnumerable<Candidate> candidates, int minWidth, CancellationToken stop)
    {
        foreach (var candidate in candidates.Take(4))
        {
            stop.ThrowIfCancellationRequested();
            try
            {
                if (ImageTool.Size(await cache.Get(candidate.Key, full: true)).Width < minWidth) continue;
                return (await _library.Prepare(role, candidate.Key), candidate.Key);
            }
            catch (UserError) { }
        }
        return null;
    }

    private async Task<(ConsoleLibrary.MediaFile File, string Key)?> FindImage(Finder finder, AutoReq request, CancellationToken stop)
    {
        var style = request.Style is { } s && Styles.ContainsKey(s) ? s : "screenshot";
        var order = request.Fallback ? Fallbacks[style].Prepend(style) : [style];
        foreach (var (source, kind, role) in order.SelectMany(o => Styles[o]))
        {
            var candidates = (await finder.From(source, kind)).Where(c => c.Role == role);
            if (await FirstUsable("image", candidates, 100, stop) is { } found) return found;
        }
        return null;
    }

    /// <summary>Icône de Cocoon, affichée dans un carré. Une illustration n'est donc prise que carrée ; à défaut, la pochette va mieux que le reste.</summary>
    private async Task<(ConsoleLibrary.MediaFile File, string Key)?> FindIcon(Finder finder, AutoReq request, CancellationToken stop)
    {
        var style = request.IconStyle is { } s && Styles.ContainsKey(s) ? s : "artwork";
        string[] order = request.IconFallback == false ? [style] : [.. new[] { style, "boxart", "artwork", "title", "screenshot" }.Distinct()];
        foreach (var wanted in order)
        {
            if (wanted == "artwork")
            {
                var squares = (await finder.From("sgdb", "Grille")).Where(c => c.Width > 0 && c.Width == c.Height);
                if (await FirstUsable("thumbnail", squares, 200, stop) is { } square) return square;
                continue;
            }
            foreach (var (source, kind, role) in Styles[wanted])
                if (await FirstUsable("thumbnail", (await finder.From(source, kind)).Where(c => c.Role == role), 100, stop) is { } found) return found;
        }
        return null;
    }

    private async Task<(ConsoleLibrary.MediaFile File, string Key)?> FindBanner(Finder finder, CancellationToken stop)
    {
        foreach (var (source, kind) in new[] { ("sgdb", "Hero"), ("steam", "Hero"), ("steam", "Bannière") })
            if (await FirstUsable("fanart", await finder.From(source, kind), 400, stop) is { } found) return found;
        return null;
    }

    private async Task<(ConsoleLibrary.MediaFile File, string Key)?> FindLogo(Finder finder, Work work, CancellationToken stop)
    {
        // Rétro : les logos de Libretro correspondent au bon épisode ; jeux PC : SteamGridDB est bien plus fourni.
        foreach (var source in work.Libretro is null ? new[] { "sgdb", "steam" } : ["libretro", "sgdb", "steam"])
        {
            var candidates = (await finder.From(source, "Logo")).Where(c => c.Role == "marquee");
            if (await FirstUsable("marquee", candidates, 60, stop) is { } found) return found;
        }
        return null;
    }

    /// <summary>Description Steam, ou celle de Wikipédia si elle est déjà arrivée ; sinon elle suivra dans la dernière étape.</summary>
    private async Task<(string? Desc, string? Date)> FindInfo(Finder finder, Job job)
    {
        if (await finder.Steam() is { } hit && await finder.Quietly(() => _steam.Info(hit.Id), null) is { } info && Text(info.Desc) is { } text)
            return (text, Text(info.Date));
        return job.Wiki.TryGetValue(finder.Name, out var page) ? (page.Extract, Text(page.Date)) : (null, null);
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private async Task<ConsoleLibrary.MediaFile?> FindVideo(Finder finder, Job job, CancellationToken stop)
    {
        // 1. Un extrait déjà préparé pour ce jeu (peut-être sur une autre console).
        var ready = videos.Find(finder.Name).FirstOrDefault(v => NameMatch.Score(finder.Name, v.Detail) >= 0.8);
        if (ready is not null) return await _library.Prepare("video", ready.Key);

        // 2. La bande-annonce Steam, 3. une vidéo courte d'Archive.org dont le titre contient bien tout le nom.
        var trailers = (await finder.From("steam")).Where(c => c.Role == "video").Take(1);
        foreach (var source in trailers)
            if (await Clip(source, finder.Name, 5, stop) is { } clip) return clip;

        var found = await finder.Quietly(() => _results.Get("auto-archive|" + finder.Name, () => archive.Videos(finder.Name, doc => IsPresentation(doc, finder.Name))), []);
        foreach (var source in found.Take(2))
            if (await Clip(source, finder.Name, LongerThan(source, 45) ? 8 : 0, stop) is { } clip) return clip;
        return null;
    }

    /// <summary>
    /// Personne ne relit : hors des collections officielles, il faut une bande-annonce, et d'un jeu vidéo.
    /// Mieux vaut pas de vidéo qu'une vidéo sans rapport.
    /// </summary>
    private static bool IsPresentation(ArchiveClient.Doc doc, string game)
    {
        var own = NameMatch.Words(game);
        var words = NameMatch.Words(doc.Title);
        if (!NameMatch.Contains(game, doc.Title) || words.Any(w => UnwantedVideos.Contains(w) && !own.Contains(w))) return false;
        return doc.Official
            || (words.Any(TrailerWords.Contains) && words.Concat(NameMatch.Words(doc.Context)).Any(w => GameWords.Contains(w) && !own.Contains(w)));
    }

    /// <summary>Les vidéos assez longues commencent souvent par des logos : on les passe.</summary>
    private static bool LongerThan(Candidate video, int seconds) =>
        TimeSpan.TryParseExact(video.Length, @"m\:ss", null, out var length) && length.TotalSeconds > seconds;

    private async Task<ConsoleLibrary.MediaFile?> Clip(Candidate source, string game, double start, CancellationToken stop)
    {
        try
        {
            var video = await VideoTool.Make(cache.Source(source.Key), start, VideoTool.MaxSeconds, cropBars: true, stop);
            var key = cache.AddPreparedVideo(video.Data);
            videos.Add(key, game, source.Title);
            return new ConsoleLibrary.MediaFile("video", video.Data, "mp4");
        }
        catch (UserError) { return null; }   // détail déjà noté dans le journal par VideoTool
    }
}

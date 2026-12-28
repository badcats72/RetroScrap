using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Reflection;

namespace RetroScrap;

public sealed record SearchReq(string Source, string Query, string? System);
public sealed record FilePathsReq(string Profile, List<string> Paths);
public sealed record FileTextReq(string Profile, string Path, string Text);
public sealed record FileNameReq(string Profile, string Path, string Name);
public sealed record SavesReq(string Profile, string System, string Game, List<string>? Ids, string? Id, string? Path);
public sealed record SaveTakeReq(string Profile, string System, string Game, string Id, bool? Flip);
public sealed record SaveImportReq(string Profile, string System, string Game, string Stage, string? Into, bool? Flip);
public sealed record DeleteReq(string Profile, string System, string Game, bool? Folders, bool? Saves);
public sealed record UploadCheckReq(string Profile, string System, List<string> Paths);
public sealed record HideReq(string Profile, string System, List<string> Games, bool Hidden);
public sealed record UrlReq(string Url);
public sealed record VideoReq(string Key, double Start, double Duration, bool? CropBars, string? Game, string? SourceTitle);
public sealed record QueryReq(string Query);
public sealed record ApplyReq(string Profile, string System, string Game, Dictionary<string, string?> Selections, string? Desc, string? ReleaseDate);
public sealed record RenameReq(string Profile, string System, string Game, string NewName);
public sealed record SettingsIn(string? SgdbKey, int MaxImageWidth, bool? CheckUpdates);
public sealed record LookIn(string Theme, string Accent);
public sealed record ProfileIn(string? Id, string Name, string Os, string Mode, string Host, int Port, string User, string? Password, string SshRoot, string LocalRoot, string ReloadCommand, string? KeyFile, string? Shape);

internal static class WebApi
{
    private static int _writing;

    // Dossiers de jeux dont le nom diffère de celui du logo (surtout ceux des consoles Android).
    private static readonly Dictionary<string, string> LogoNames = new()
    {
        ["n3ds"] = "3ds", ["ds"] = "nds", ["gamecube"] = "gc", ["switch2"] = "switch", ["ps1"] = "psx", ["vita"] = "psvita",
        ["x360"] = "xbox360", ["sg1000"] = "sg-1000", ["md"] = "megadrive", ["mark3"] = "mastersystem", ["snesna"] = "snes",
    };

    /// <summary>Demandes en cours qui modifient une console ou les réglages.</summary>
    public static int Writing => Volatile.Read(ref _writing);

    // Envois qui ne modifient rien sur la console : on peut les abandonner à la fermeture.
    private static readonly string[] Harmless =
    [
        "/api/search", "/api/google", "/api/connect", "/api/test", "/api/log", "/api/ffmpeg", "/api/video", "/api/custom", "/api/profiles",
        "/api/scan", "/api/setup", "/api/webview", "/api/update", "/api/look", "/api/upload/check", "/api/files/check", "/api/delete/preview", "/api/saves/plan", "/api/saves/take", "/api/saves/export", "/api/saves/stage", "/api/saves/discard",
    ];

    private static bool Writes(HttpRequest request) => !HttpMethods.IsGet(request.Method)
        && !Harmless.Any(h => request.Path.Value!.StartsWith(h, StringComparison.OrdinalIgnoreCase));

    /// <summary>Message clair pour les erreurs courantes d'accès à la console (Wi-Fi coupé, fichier absent, droits…).</summary>
    internal static UserError? Friendly(Exception e) => e switch
    {
        Renci.SshNet.Common.SftpPathNotFoundException or FileNotFoundException or DirectoryNotFoundException
            => new UserError("Fichier ou dossier introuvable. Il a peut-être été déplacé : clique sur Actualiser."),
        Renci.SshNet.Common.SftpPermissionDeniedException or UnauthorizedAccessException
            => new UserError("Accès refusé à ce fichier (droits insuffisants, ou carte SD protégée en écriture)."),
        Renci.SshNet.Common.SshConnectionException or Renci.SshNet.Common.SshOperationTimeoutException or SocketException
            => new UserError("La connexion avec la console a été perdue. Vérifie qu'elle est allumée et en Wi-Fi, puis réessaie.") { Code = "connection-lost" },
        IOException io when io.HResult == unchecked((int)0x80070070)
            => new UserError("Plus assez de place sur le disque."),
        IOException io
            => new UserError("Erreur de lecture ou d'écriture : {0}", io.Message),
        _ => null,
    };

    /// <summary>Envoi d'un fichier sans limite de taille, copié au fil de l'eau (SSH.NET lit le flux de façon synchrone).</summary>
    private static void Unlimited(HttpContext ctx)
    {
        var size = ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (size is { IsReadOnly: false }) size.MaxRequestBodySize = null;
        var body = ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpBodyControlFeature>();
        if (body is not null) body.AllowSynchronousIO = true;
    }

    /// <summary>Envois suivis par l'interface (l'identifiant est choisi par elle). Un envoi abandonné y reste, pour être repris.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Transfer> Transfers = new();

    private static async Task<IResult> ReceiveFile(HttpContext ctx, string? transfer, long? offset, Action<Stream, Transfer> send)
    {
        Unlimited(ctx);   // les ROMs de PS2 ou de GameCube dépassent souvent 4 Go
        var start = offset ?? 0;
        Transfer? before = null;
        if (start > 0 && (transfer is null || !Transfers.TryGetValue(transfer, out before) || start < 0 || before.Done < start))
            throw new UserError("Impossible de reprendre cet envoi : il doit repartir du début.") { Code = "restart" };
        var job = new Transfer(ctx.Request.ContentLength + start, ctx.RequestAborted, start) 
        {
            Keep = transfer is not null, Boot = before?.Boot, Safe = start,
            Patience = TimeSpan.FromMinutes(30),   // un ISO de 4 Go mérite d'attendre ; l'interface permet d'annuler
        };
        if (transfer is not null) Transfers[transfer] = job;
        try
        {
            await Task.Run(() => send(ctx.Request.Body, job));
            if (transfer is not null) Transfers.TryRemove(transfer, out _);
            return Results.NoContent();
        }
        catch (Exception e)
        {
            // Si le navigateur est encore en train d'envoyer, il peut manquer notre réponse : il relira l'erreur ici.
            job.Failure = e as UserError ?? Friendly(e) ?? new UserError("Erreur inattendue : {0} — {1}", e.GetType().Name, e.Message);
            job.End();
            throw;
        }
    }

    /// <summary>
    /// Le port de la page : toujours le même s'il est libre, car l'interface range ses préférences par adresse
    /// (langue, systèmes masqués, type d'image…) et les oublierait à chaque ouverture.
    /// </summary>
    public static int FreePort()
    {
        foreach (var port in (int[])[47613, 47614, 47615, 0])
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            try
            {
                listener.Start();
                return ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            catch (SocketException) { }
            finally { listener.Stop(); }
        }
        throw new InvalidOperationException("Aucun port libre");
    }

    public static WebApplication Build(int port, string token)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(IPAddress.Loopback, port);
            k.Limits.MaxRequestBodySize = 2L * 1024 * 1024 * 1024;   // vidéos fournies par l'utilisateur
        });

        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("RetroScrap", "1.0"));
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(Platform.UserAgent));

        var store = new SettingsStore();
        Look.Use(store.Current);
        var manager = new FsManager(store);
        var cache = new MediaCache(http);
        var sgdb = new SteamGridClient(http, store, cache);
        var steam = new SteamClient(http, cache);
        var libretro = new LibretroClient(http, cache);
        var wikipedia = new WikipediaClient(http);
        var archive = new ArchiveClient(http, cache);
        var videoLibrary = new VideoLibrary();
        _ = Task.Run(cache.Trim);   // remet le cache sous ses limites au démarrage
        var saveFinder = new SaveFinder(store, manager);
        var saves = new SaveManager(store, saveFinder);
        SaveManager.CleanTemp();
        var saveLibrary = new SaveLibrary(http, saveFinder, saves, wikipedia);
        var library = new ConsoleLibrary(store, manager, cache, saveFinder);
        var results = new ResultCache();
        var auto = new AutoScraper(library, cache, results, videoLibrary, store, sgdb, steam, libretro, archive, wikipedia);
        var explorer = new FileExplorer(manager, library);
        var setup = new ConsoleSetup(store, manager);
        var diagnostics = new Diagnostics(store, manager);

        var app = builder.Build();
        app.Lifetime.ApplicationStopping.Register(auto.Shutdown);   // fenêtre fermée pendant un scrap : on enregistre ce qui est prêt

        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Query["t"] == token)
            {
                ctx.Response.Cookies.Append("rs", token, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict });
                ctx.Response.Redirect("/");
                return;
            }
            if (ctx.Request.Cookies["rs"] != token)
            {
                ctx.Response.StatusCode = 401;
                return;
            }
            Tr.Lang = ctx.Request.Headers["X-Lang"].ToString();
            // Un fichier venu d'une console ou d'un site ne doit jamais s'exécuter comme une page de l'application.
            ctx.Response.Headers.XContentTypeOptions = "nosniff";
            ctx.Response.Headers.ContentSecurityPolicy = ctx.Request.Path.Value is "/" or "/stage"
                ? "default-src 'self'; img-src 'self' https: data: blob:; media-src 'self' https: blob:; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'"
                : "sandbox";
            var writes = Writes(ctx.Request);
            if (writes) Interlocked.Increment(ref _writing);
            try
            {
                await next();
            }
            catch (Exception e) when (!ctx.Response.HasStarted)
            {
                var known = e as UserError ?? Friendly(e);
                if (ctx.RequestAborted.IsCancellationRequested) return;   // annulé dans l'interface : plus personne n'attend de réponse
                if (known is null) Log.Error(ctx.Request.Method + " " + ctx.Request.Path, e);
                ctx.Response.StatusCode = known is null ? 500 : 400;
                var message = known?.Message ?? Tr.F("Erreur inattendue : {0} — {1}", e.GetType().Name, e.Message);
                await ctx.Response.WriteAsJsonAsync(new { error = message, code = known?.Code });
            }
            catch (Exception e)
            {
                // Réponse déjà commencée (téléchargement interrompu…) : on ne peut plus rien envoyer, on garde une trace.
                if (e is not (OperationCanceledException or IOException)) Log.Error(ctx.Request.Method + " " + ctx.Request.Path, e);
            }
            finally { if (writes) Interlocked.Decrement(ref _writing); }
        });

        foreach (var (route, file, mime) in new[]
        {
            ("/app.js", "app.js", "text/javascript; charset=utf-8"),
            ("/setup.js", "setup.js", "text/javascript; charset=utf-8"),
            ("/shapes.js", "shapes.js", "text/javascript; charset=utf-8"),
            ("/look.js", "look.js", "text/javascript; charset=utf-8"),
            ("/auto.js", "auto.js", "text/javascript; charset=utf-8"),
            ("/saves.js", "saves.js", "text/javascript; charset=utf-8"),
            ("/diag.js", "diag.js", "text/javascript; charset=utf-8"),
            ("/space.js", "space.js", "text/javascript; charset=utf-8"),
            ("/update.js", "update.js", "text/javascript; charset=utf-8"),
            ("/i18n.js", "i18n.js", "text/javascript; charset=utf-8"),
            ("/style.css", "style.css", "text/css; charset=utf-8"),
            ("/logo.png", "logo.png", "image/png"),
            ("/icon.png", "icon.png", "image/png"),
        })
        {
            app.MapGet(route, () => Results.Stream(
                Assembly.GetExecutingAssembly().GetManifestResourceStream("ui/" + file)!, mime));
        }

        app.MapGet("/", () => Results.Text(Look.Page(store.Current), "text/html; charset=utf-8"));

        object State()
        {
            var s = store.Current;
            return new
            {
                settings = new
                {
                    hasSgdbKey = s.SgdbKeyEnc.Length > 0,
                    s.MaxImageWidth,
                    s.CheckUpdates,
                },
                version = AppInfo.Version,
                platform = Platform.Id,
                logPath = Log.FilePath,
                profiles = s.Profiles.Select(p => new
                {
                    p.Id, p.Name, p.Os, p.Mode, p.Host, p.Port, p.User, p.SshRoot, p.LocalRoot, p.ReloadCommand, p.KeyFile, p.Model, p.Shape,
                    hasPassword = p.PasswordEnc.Length > 0,
                }),
                libretroSystems = LibretroSystems.Names,
                osPresets = OsPresets.All,
            };
        }

        // Icônes de systèmes (thème XMB de jovemlcxx, CC BY-NC-SA 4.0) ; icône générique si le système est inconnu.
        app.MapGet("/sys/{name}", (HttpContext ctx, string name) =>
        {
            var asm = Assembly.GetExecutingAssembly();
            name = name.ToLowerInvariant();
            // « Switch 2 » sans logo à elle prend celui de « switch ».
            var stream = new[] { LogoNames.GetValueOrDefault(name) ?? name, name.Split(' ', '-', '_')[0], "_default" }
                .Select(id => asm.GetManifestResourceStream($"ui/sys-{id}.webp")).First(s => s is not null)!;
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.Stream(stream, "image/webp");
        });

        app.MapGet("/api/state", () => State());

        // ffmpeg (extraits vidéo) : état, et installation à la demande depuis gyan.dev.
        app.MapGet("/api/ffmpeg", () => Ffmpeg.Status());

        app.MapPost("/api/ffmpeg/install", () => { Ffmpeg.StartInstall(http); return Ffmpeg.Status(); });
        app.MapPost("/api/ffmpeg/recheck", () => { Ffmpeg.Refresh(); return Ffmpeg.Status(); });

        Platform.MapRoutes(app, http);

        // Mises à jour de RetroScrap
        app.MapGet("/api/update", () => { var status = Updater.Status(); Updater.JustUpdated = false; return status; });
        app.MapPost("/api/update/check", () => Updater.Check(http));
        app.MapPost("/api/update/download", () => { Updater.StartDownload(http); return Updater.Status(); });
        app.MapPost("/api/update/restart", async () => { await Task.Run(() => Updater.Restart(busy: Writing > 0 || auto.Running)); return Updater.Status(); });

        // Montre le journal, pour joindre le fichier à un signalement.
        app.MapPost("/api/log/open", () =>
        {
            Platform.ShowFile(Log.FilePath);
            return Results.NoContent();
        });

        app.MapGet("/api/log/file", () => Results.Text(File.Exists(Log.FilePath) ? File.ReadAllText(Log.FilePath) : ""));

        app.MapPost("/api/settings", (SettingsIn input) =>
        {
            var s = store.Current;
            s.MaxImageWidth = Math.Clamp(input.MaxImageWidth, 0, 4096);
            s.CheckUpdates = input.CheckUpdates ?? s.CheckUpdates;
            if (input.SgdbKey is { Length: > 0 }) s.SgdbKeyEnc = SettingsStore.Protect(input.SgdbKey.Trim());
            store.Save();
            return State();
        });

        app.MapPost("/api/look", (LookIn input) =>
        {
            if (!Look.Themes.Contains(input.Theme) || !Look.Accents.Contains(input.Accent)) return Results.BadRequest();
            store.Current.Theme = input.Theme;
            store.Current.Accent = input.Accent;
            store.Save();
            Look.Use(store.Current);
            return Results.NoContent();
        });

        app.MapPost("/api/profiles", (ProfileIn input) =>
        {
            var profile = store.Current.Profiles.FirstOrDefault(p => p.Id == input.Id);
            if (profile is null)
            {
                profile = new Profile();
                store.Current.Profiles.Add(profile);
            }
            if (profile.Host != input.Host.Trim() && !NetworkScan.SeenAt(input.Host.Trim(), input.Port, profile.HostFingerprint)) profile.HostFingerprint = "";
            profile.Name = input.Name.Trim();
            profile.Os = input.Os;
            profile.Mode = input.Mode is "local" or "ftp" ? input.Mode : "ssh";
            profile.Host = input.Host.Trim();
            profile.Port = input.Port is > 0 and < 65536 ? input.Port : profile.Mode == "ftp" ? 21 : 22;
            profile.User = input.User.Trim();
            profile.SshRoot = input.SshRoot.Trim();
            profile.LocalRoot = input.LocalRoot.Trim();
            profile.ReloadCommand = input.ReloadCommand.Trim();
            profile.KeyFile = (input.KeyFile ?? "").Trim().Trim('"');
            if (Profile.Shapes.Contains(input.Shape)) profile.Shape = input.Shape!;
            if (input.Password is { Length: > 0 }) profile.PasswordEnc = SettingsStore.Protect(input.Password);
            store.Save();
            manager.Forget(profile.Id);
            return State();
        });

        app.MapDelete("/api/profiles/{id}", (string id) =>
        {
            manager.Forget(id);
            store.Current.Profiles.RemoveAll(p => p.Id == id);
            store.Save();
            return State();
        });

        app.MapGet("/api/presets/{os}", (string os) => (object)new { root = OsPresets.Root(os), reload = OsPresets.Reload(os), user = OsPresets.User(os) });

        // Reconnaît le système de la console (et le dossier des jeux) une fois l'IP et l'identifiant saisis.
        app.MapPost("/api/profiles/{id}/detect", (string id) =>
        {
            var profile = store.Profile(id);
            if (profile.Mode == "local") throw new UserError("La détection automatique se fait en Wi-Fi.");
            if (profile.Mode == "ftp")
            {
                var found = setup.DescribeFtp(profile);
                (profile.Os, profile.SshRoot, profile.ReloadCommand) = (found.Os, found.Roots[0], "");
                store.Save();
                manager.Forget(id);
                return (object)new { message = Tr.F("Dossier des jeux trouvé : {0}.", found.Roots[0]), state = State() };
            }
            var output = setup.Describe(profile);
            var (preset, root) = OsPresets.Detect(output, profile.Os);
            profile.Os = preset.Id;
            profile.SshRoot = root;
            profile.ReloadCommand = preset.Reload;
            profile.Model = OsPresets.Model(output);
            store.Save();
            manager.Forget(id);
            return (object)new { message = Tr.F("Système détecté : {0} (jeux dans {1}).", preset.Name, root), state = State() };
        });

        // Après une réinstallation, la console change d'empreinte : l'utilisateur confirme qu'il faut accepter la nouvelle.
        app.MapPost("/api/profiles/{id}/trust", (string id) =>
        {
            store.Profile(id).HostFingerprint = "";
            store.Save();
            manager.Forget(id);
            return Results.NoContent();
        });

        // Ajout guidé : reconnaître la console choisie, puis l'enregistrer sous un nom.
        app.MapPost("/api/setup/identify", (IdentifyIn input) => setup.Identify(input));
        app.MapPost("/api/setup/add", (AddConsoleIn input) =>
        {
            var (id, note) = setup.Add(input);
            return (object)new { id, note, state = State() };
        });
        app.MapPost("/api/profiles/{id}/key", (string id) => (object)new { message = setup.InstallKey(id), state = State() });

        app.MapPost("/api/scan", (CancellationToken cancel) => new NetworkScan(store).Run(cancel));

        app.MapGet("/api/drives", () => Platform.GameFolders());

        app.MapPost("/api/test/sgdb", async () => (object)new { message = await sgdb.Test() });

        app.MapPost("/api/connect/{id}", (string id) =>
        {
            manager.Forget(id);
            var count = library.Systems(id).Count;
            return (object)new { message = Tr.F("Connexion réussie : {0} système(s) trouvé(s).", count) };
        });

        app.MapGet("/api/storage", (string profile) =>
        {
            var fs = manager.Get(profile);
            var space = fs.Space();
            Battery? battery = null;
            try { battery = fs.Battery(); }
            catch (Exception e) when (e is not OperationCanceledException) { Log.Error("Batterie de la console", e); }   // la place libre reste bonne
            return (object)new { free = space?.Free ?? 0, total = space?.Total ?? 0, battery };
        });
        app.MapGet("/api/systems", (string profile) => library.Systems(profile));
        app.MapGet("/api/games", (string profile, string system) => library.Games(profile, system));
        app.MapGet("/api/systems/size", (string profile, string system, CancellationToken cancel) => (object)new { size = manager.Get(profile).Size(RelPath.Clean(system), cancel) });

        // w : largeur suffisante pour une vignette (listes de l'application Android).
        app.MapGet("/api/console-image", (HttpContext ctx, string profile, string system, string path, int? w) =>
        {
            var data = w is > 0 ? library.ReadThumbnail(profile, system, path, w.Value) : library.ReadImage(profile, system, path);
            if (data is null) return Results.NotFound();
            // L'adresse change après chaque modification (paramètre v) : l'image peut être gardée par l'interface.
            ctx.Response.Headers.CacheControl = "private, max-age=3600";
            return Results.Bytes(data, ImageTool.Mime(data), enableRangeProcessing: true);
        });

        app.MapPost("/api/search", async (SearchReq req) =>
        {
            if (string.IsNullOrWhiteSpace(req.Query)) throw new UserError("Saisis un nom de jeu.");
            var query = req.Query.Trim();
            var hits = await results.Get($"search|{req.Source}|{req.System}|{query}|{Tr.Lang}", () => req.Source switch
            {
                "sgdb" => sgdb.Search(query),
                "steam" => steam.Search(query),
                "libretro" => libretro.Search(query, req.System),
                _ => throw new UserError("Source inconnue."),
            });
            // Les noms les plus proches d'abord ; à égalité, l'ordre du site est gardé.
            return hits.Select(hit => hit with { Score = NameMatch.Score(query, hit.Name) }).OrderByDescending(hit => hit.Score).ToList();
        });

        app.MapGet("/api/media", async (string source, string id) => await results.Get($"media|{source}|{id}|{Tr.Lang}", async () => await cache.WithSizes(source switch
        {
            "sgdb" => await sgdb.Media(id),
            "steam" => await steam.Media(id),
            "libretro" => await libretro.Media(id),
            _ => throw new UserError("Source inconnue."),
        })));

        // --- Scrap automatique ---
        app.MapGet("/api/auto", (int? since) => auto.Status(since ?? 0));
        app.MapPost("/api/auto/start", (AutoReq req) => auto.Start(req));
        app.MapPost("/api/auto/stop", () => auto.StopNow());

        app.MapPost("/api/custom-url", async (UrlReq req) => (object)new { key = await cache.AddUrl(req.Url) });

        app.MapPost("/api/custom-video", async (HttpRequest req) =>
            (object)new { key = await cache.AddVideoSource(req.Body, 2L * 1024 * 1024 * 1024) });

        app.MapGet("/api/videos/archive", async (string query) => await results.Get("archive|" + query.Trim(), () => archive.Videos(query)));
        app.MapGet("/api/videos/library", (string query) => videoLibrary.Find(query));

        app.MapGet("/api/cache", () => cache.Usage());
        app.MapPost("/api/cache/clear", () =>
        {
            cache.Clear();
            videoLibrary.Clear();
            results.Clear();
            libretro.ClearIndexes();
            return cache.Usage();
        });

        app.MapPost("/api/video/prepare", async (VideoReq req) =>
        {
            VideoTool.Require();
            var video = await VideoTool.Make(cache.Source(req.Key), req.Start, req.Duration, req.CropBars ?? true);
            var key = cache.AddPreparedVideo(video.Data);
            videoLibrary.Add(key, req.Game ?? "", req.SourceTitle ?? "");
            return (object)new { key, size = video.Data.Length, crop = video.Crop };
        });

        app.MapPost("/api/custom-file", async (HttpRequest req) =>
        {
            const int limit = 30 * 1024 * 1024;
            using var body = new MemoryStream();
            await req.Body.CopyToAsync(body);
            if (body.Length > limit) throw new UserError("Cette image est trop lourde (30 Mo maximum).");
            return (object)new { key = cache.AddLocal(body.ToArray()) };
        });

        app.MapPost("/api/google", (QueryReq req) =>
        {
            Platform.OpenLink("https://www.google.com/search?tbm=isch&q=" + Uri.EscapeDataString(req.Query));
            return Results.NoContent();
        });

        app.MapGet("/api/proxy", async (HttpContext ctx, string key, int? full) =>
        {
            var data = await cache.Get(key, full == 1);
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.Bytes(data, ImageTool.Mime(data), enableRangeProcessing: true);
        });

        app.MapPost("/api/apply", async (ApplyReq req) =>
            (object)new { game = await library.Apply(req.Profile, req.System, req.Game, req.Selections ?? [], req.Desc, req.ReleaseDate) });

        app.MapGet("/api/info/steam", async (string id) => await steam.Info(id));
        app.MapGet("/api/info/wiki", async (string query) => await results.Get($"wiki|{query.Trim()}|{Tr.Lang}", () => wikipedia.Search(query)));

        app.MapPost("/api/rename", (RenameReq req) =>
        {
            var renamed = library.Rename(req.Profile, req.System, req.Game, req.NewName);
            saves.GameRenamed(req.Profile, req.System, req.Game, renamed.Path);
            return renamed;
        });

        app.MapPost("/api/hide", (HideReq req) =>
            (object)new { changed = library.SetHidden(req.Profile, req.System, req.Games, req.Hidden) });

        // --- Explorateur de fichiers ---
        app.MapGet("/api/files/info", (string profile) => explorer.Info(profile));
        app.MapGet("/api/files/list", (string profile, string? path) => explorer.List(profile, path ?? ""));
        app.MapGet("/api/files/text", (string profile, string path) => (object)new { text = explorer.ReadText(profile, path) });
        app.MapPost("/api/files/text", (FileTextReq req) => { explorer.WriteText(req.Profile, req.Path, req.Text); return Results.NoContent(); });
        app.MapPost("/api/files/check", (FilePathsReq req) => UploadCheck.Run(manager.GetSd(req.Profile).Fs, "", req.Paths));
        app.MapPost("/api/files/mkdir", (FileNameReq req) => { explorer.CreateDir(req.Profile, req.Path, req.Name); return Results.NoContent(); });
        app.MapPost("/api/files/rename", (FileNameReq req) => (object)new { path = explorer.Rename(req.Profile, req.Path, req.Name) });
        app.MapPost("/api/files/delete", (FilePathsReq req) => (object)new { deleted = explorer.Delete(req.Profile, req.Paths ?? []) });
        app.MapGet("/api/game-folders", (string profile, string system, string game) => library.GameFolders(profile, system, game));

        app.MapGet("/api/files/raw", async (HttpContext ctx, string profile, string path, int? download) =>
        {
            var name = RelPath.Name(RelPath.Clean(path));
            if (!new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider().TryGetContentType(name, out var mime))
                mime = "application/octet-stream";
            ctx.Response.ContentType = mime;
            if (download == 1)
                ctx.Response.Headers.ContentDisposition = new System.Net.Mime.ContentDisposition { FileName = name, DispositionType = "attachment" }.ToString();
            var body = ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpBodyControlFeature>();
            if (body is not null) body.AllowSynchronousIO = true;
            // Taille annoncée : le navigateur affiche la progression, et sait si le fichier est arrivé en entier.
            var job = new Transfer(cancel: ctx.RequestAborted) { Opened = size => ctx.Response.ContentLength = size };
            await Task.Run(() => explorer.Download(profile, path, ctx.Response.Body, job));
        });

        app.MapPost("/api/files/upload", (HttpContext ctx, string profile, string path, string? transfer, long? offset) =>
            ReceiveFile(ctx, transfer, offset, (data, job) => explorer.Upload(profile, path, data, job)));

        // --- Envois en cours ---
        app.MapGet("/api/transfers", (string ids) => ids.Split(',').Where(Transfers.ContainsKey).ToDictionary(id => id, id =>
        {
            var job = Transfers[id];
            return (object)new { done = job.Done, idle = Math.Round(job.Idle), resumes = job.Resumes, error = job.Failure?.Message, code = job.Failure?.Code };
        }));
        app.MapPost("/api/transfers/discard", async (string id) =>
        {
            if (Transfers.TryRemove(id, out var job) && job.Discard is { } discard) await Task.Run(discard);
            return Results.NoContent();
        });

        // --- Sauvegardes ---
        app.MapGet("/api/saves", (string profile, string system, string game) => saves.Status(profile, system, game));
        app.MapGet("/api/saves/progress", () => saves.Progress());
        app.MapPost("/api/saves/folder", (SavesReq req) => { saveFinder.SetCustom(req.Profile, req.System, req.Game, req.Path); return Results.NoContent(); });
        app.MapPost("/api/saves/export", (SavesReq req) => saves.Export(req.Profile, req.System, req.Game, req.Ids ?? []));
        app.MapPost("/api/saves/delete", (SavesReq req) => saves.Delete(req.Profile, req.System, req.Game, req.Ids ?? []));
        app.MapPost("/api/saves/restore", (SavesReq req) => saves.Restore(req.Profile, req.System, req.Game, req.Id ?? ""));
        app.MapPost("/api/saves/export-backup", (SavesReq req) => saves.ExportBackup(req.Profile, req.System, req.Game, req.Id ?? ""));
        app.MapGet("/api/saves/download", (string token) =>
        {
            var (stream, name) = saves.Download(token);
            return Results.File(stream, "application/octet-stream", name);
        });
        app.MapPost("/api/saves/stage", async (HttpContext ctx, string stage, string path) =>
        {
            Unlimited(ctx);
            await Task.Run(() => saves.Stage(stage, path, ctx.Request.Body));
            return Results.NoContent();
        });
        app.MapGet("/api/saves/find", (string profile, string system, string game, string? title, string? name) => saveLibrary.Find(profile, system, game, title, name));
        app.MapPost("/api/saves/take", (SaveTakeReq req) => saveLibrary.Take(req.Profile, req.System, req.Game, req.Id, req.Flip ?? false));
        app.MapPost("/api/saves/plan", (SaveImportReq req) => saves.Prepare(req.Profile, req.System, req.Game, req.Stage, req.Into, req.Flip ?? false));
        app.MapPost("/api/saves/import", (string stage) => saves.Import(stage));
        app.MapPost("/api/saves/discard", (string stage) => { saves.Discard(stage); return Results.NoContent(); });

        app.MapGet("/api/diag", (string profile, string? system, string? game) => diagnostics.Check(profile, system, game));

        app.MapPost("/api/delete/preview", (DeleteReq req) => library.PlanDelete(req.Profile, req.System, req.Game));
        app.MapPost("/api/delete", (DeleteReq req) =>
            library.Delete(req.Profile, req.System, req.Game, req.Folders ?? false, req.Saves ?? false));

        app.MapPost("/api/upload/check", (UploadCheckReq req) => UploadCheck.Run(manager.Get(req.Profile), req.System, req.Paths));

        app.MapPost("/api/upload", (HttpContext ctx, string profile, string system, string path, string? transfer, long? offset) =>
            ReceiveFile(ctx, transfer, offset, (data, job) => library.Upload(profile, system, path, data, job)));

        app.MapPost("/api/reload/{id}", (string id) => (object)new { message = library.Reload(id) });

        return app;
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;

namespace RetroScrap;

public sealed record SearchReq(string Source, string Query, string? System);
public sealed record FilePathsReq(string Profile, List<string> Paths);
public sealed record FileTextReq(string Profile, string Path, string Text);
public sealed record FileNameReq(string Profile, string Path, string Name);
public sealed record DeleteReq(string Profile, string System, string Game, bool? Folders, bool? Saves);
public sealed record UploadCheckReq(string Profile, string System, List<string> Paths);
public sealed record HideReq(string Profile, string System, List<string> Games, bool Hidden);
public sealed record UrlReq(string Url);
public sealed record VideoReq(string Key, double Start, double Duration, bool? CropBars, string? Game, string? SourceTitle);
public sealed record QueryReq(string Query);
public sealed record ApplyReq(string Profile, string System, string Game, Dictionary<string, string?> Selections, string? Desc, string? ReleaseDate);
public sealed record RenameReq(string Profile, string System, string Game, string NewName);
public sealed record SettingsIn(string? SgdbKey, int MaxImageWidth);
public sealed record ProfileIn(string? Id, string Name, string Os, string Mode, string Host, int Port, string User, string? Password, string SshRoot, string LocalRoot, string ReloadCommand, string? KeyFile);

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var serveOnly = args.Contains("--serve");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Log.Error("Plantage", ex); };
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("Tâche en arrière-plan", e.Exception); e.SetObserved(); };

        // Une seule fenêtre à la fois : deux copies se disputeraient les réglages et le cache.
        using var single = new Mutex(true, serveOnly ? "RetroScrap-serve-" + Arg(args, "--port") : "RetroScrap-single-instance", out var first);
        if (!first)
        {
            MessageBox.Show(Tr.T("RetroScrap est déjà ouvert."), "RetroScrap", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        Log.Info($"Démarrage de RetroScrap {AppInfo.Version}");
        var token = Arg(args, "--token") ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var port = int.TryParse(Arg(args, "--port"), out var p) ? p : FreePort();

        var web = WebApi.Build(port, token);
        web.StartAsync().GetAwaiter().GetResult();
        var url = $"http://127.0.0.1:{port}/?t={token}";

        if (serveOnly)
        {
            web.WaitForShutdownAsync().GetAwaiter().GetResult();
            return 0;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.ThreadException += (_, e) =>
        {
            Log.Error("Fenêtre", e.Exception);
            MessageBox.Show(Tr.F("Une erreur est survenue : {0}\n\nDétails dans {1}", e.Exception.Message, Log.FilePath), "RetroScrap",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        Application.Run(new MainWindow(url));
        web.StopAsync().GetAwaiter().GetResult();
        return 0;
    }

    private static string? Arg(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}

internal sealed class MainWindow : Form
{
    public MainWindow(string url)
    {
        Text = "RetroScrap";
        Width = 1400;
        Height = 900;
        MinimumSize = new Size(1040, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(16, 18, 24);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (ArgumentException) { }

        var view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
        view.CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = AppPaths.WebViewDir };
        Controls.Add(view);

        Load += async (_, _) =>
        {
            try
            {
                await view.EnsureCoreWebView2Async();
                view.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                // Les liens vers l'extérieur (gyan.dev, SteamGridDB…) s'ouvrent dans le navigateur habituel.
                view.CoreWebView2.NewWindowRequested += (_, e) =>
                {
                    e.Handled = true;
                    if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var target) && target.Scheme is "http" or "https" && !target.IsLoopback)
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true });
                };
                view.CoreWebView2.Navigate(url);
            }
            catch (Exception e) when (e is WebView2RuntimeNotFoundException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                Log.Error("WebView2", e);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
                MessageBox.Show(this, Tr.T("L'affichage intégré n'a pas pu démarrer : RetroScrap s'ouvre dans ton navigateur. Laisse cette fenêtre ouverte pendant l'utilisation."), "RetroScrap");
            }
        };
    }
}

internal static class WebApi
{
    /// <summary>Message clair pour les erreurs courantes d'accès à la console (Wi-Fi coupé, fichier absent, droits…).</summary>
    private static UserError? Friendly(Exception e) => e switch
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
    public static WebApplication Build(int port, string token)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(IPAddress.Loopback, port);
            k.Limits.MaxRequestBodySize = 2L * 1024 * 1024 * 1024;   // vidéos fournies par l'utilisateur
        });

        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("RetroScrap", "1.0"));
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(application de bureau)"));

        var store = new SettingsStore();
        var manager = new FsManager(store);
        var cache = new MediaCache(http);
        var sgdb = new SteamGridClient(http, store, cache);
        var steam = new SteamClient(http, cache);
        var libretro = new LibretroClient(http, cache);
        var wikipedia = new WikipediaClient(http);
        var archive = new ArchiveClient(http, cache);
        var videoLibrary = new VideoLibrary();
        _ = Task.Run(cache.Trim);   // remet le cache sous ses limites au démarrage
        var library = new ConsoleLibrary(store, manager, cache);
        var results = new ResultCache();
        var auto = new AutoScraper(library, cache, results, videoLibrary, store, sgdb, steam, libretro, archive, wikipedia);
        var explorer = new FileExplorer(manager, library);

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
            try
            {
                await next();
            }
            catch (Exception e) when (!ctx.Response.HasStarted)
            {
                var known = e as UserError ?? Friendly(e);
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
        });

        foreach (var (route, file, mime) in new[]
        {
            ("/", "index.html", "text/html; charset=utf-8"),
            ("/app.js", "app.js", "text/javascript; charset=utf-8"),
            ("/auto.js", "auto.js", "text/javascript; charset=utf-8"),
            ("/i18n.js", "i18n.js", "text/javascript; charset=utf-8"),
            ("/style.css", "style.css", "text/css; charset=utf-8"),
            ("/logo.png", "logo.png", "image/png"),
            ("/icon.png", "icon.png", "image/png"),
        })
        {
            app.MapGet(route, () => Results.Stream(
                Assembly.GetExecutingAssembly().GetManifestResourceStream("ui/" + file)!, mime));
        }

        object State()
        {
            var s = store.Current;
            return new
            {
                settings = new
                {
                    hasSgdbKey = s.SgdbKeyEnc.Length > 0,
                    s.MaxImageWidth,
                },
                version = AppInfo.Version,
                logPath = Log.FilePath,
                profiles = s.Profiles.Select(p => new
                {
                    p.Id, p.Name, p.Os, p.Mode, p.Host, p.Port, p.User, p.SshRoot, p.LocalRoot, p.ReloadCommand, p.KeyFile,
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
            var stream = asm.GetManifestResourceStream($"ui/sys-{name.ToLowerInvariant()}.png") ?? asm.GetManifestResourceStream("ui/sys-_default.png")!;
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.Stream(stream, "image/png");
        });

        app.MapGet("/api/state", () => State());

        // ffmpeg (extraits vidéo) : état, et installation à la demande depuis gyan.dev.
        app.MapGet("/api/ffmpeg", () => Ffmpeg.Status());
        app.MapPost("/api/ffmpeg/install", () => { Ffmpeg.StartInstall(http); return Ffmpeg.Status(); });
        app.MapPost("/api/ffmpeg/recheck", () => { Ffmpeg.Refresh(); return Ffmpeg.Status(); });

        // Ouvre le dossier du journal dans l'Explorateur, pour joindre le fichier à un signalement.
        app.MapPost("/api/log/open", () =>
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{Log.FilePath}\"") { UseShellExecute = true });
            return Results.NoContent();
        });

        app.MapPost("/api/settings", (SettingsIn input) =>
        {
            var s = store.Current;
            s.MaxImageWidth = Math.Clamp(input.MaxImageWidth, 0, 4096);
            if (input.SgdbKey is { Length: > 0 }) s.SgdbKeyEnc = SettingsStore.Protect(input.SgdbKey.Trim());
            store.Save();
            return State();
        });

        app.MapPost("/api/profiles", (ProfileIn input) =>
        {
            var profile = store.Current.Profiles.FirstOrDefault(p => p.Id == input.Id);
            if (profile is null)
            {
                profile = new Profile();
                store.Current.Profiles.Add(profile);
            }
            if (profile.Host != input.Host.Trim()) profile.HostFingerprint = "";
            profile.Name = input.Name.Trim();
            profile.Os = input.Os;
            profile.Mode = input.Mode == "local" ? "local" : "ssh";
            profile.Host = input.Host.Trim();
            profile.Port = input.Port is > 0 and < 65536 ? input.Port : 22;
            profile.User = input.User.Trim();
            profile.SshRoot = input.SshRoot.Trim();
            profile.LocalRoot = input.LocalRoot.Trim();
            profile.ReloadCommand = input.ReloadCommand.Trim();
            profile.KeyFile = (input.KeyFile ?? "").Trim().Trim('"');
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

        app.MapGet("/api/presets/{os}", (string os) => new { root = OsPresets.Root(os), reload = OsPresets.Reload(os), user = OsPresets.User(os) });

        // Reconnaît le système de la console (et le dossier des jeux) une fois l'IP et l'identifiant saisis.
        app.MapPost("/api/profiles/{id}/detect", (string id) =>
        {
            var profile = store.Profile(id);
            if (profile.Mode != "ssh") throw new UserError("La détection automatique se fait en Wi-Fi (SSH).");
            manager.Forget(id);
            var output = manager.Get(id).Exec(OsPresets.DetectScript);
            var (preset, root) = OsPresets.Detect(output, profile.Os);
            profile.Os = preset.Id;
            profile.SshRoot = root;
            profile.ReloadCommand = preset.Reload;
            store.Save();
            manager.Forget(id);
            return new { message = Tr.F("Système détecté : {0} (jeux dans {1}).", preset.Name, root), state = State() };
        });

        // Après une réinstallation, la console change d'empreinte : l'utilisateur confirme qu'il faut accepter la nouvelle.
        app.MapPost("/api/profiles/{id}/trust", (string id) =>
        {
            store.Profile(id).HostFingerprint = "";
            store.Save();
            manager.Forget(id);
            return Results.NoContent();
        });

        app.MapGet("/api/drives", () => DriveInfo.GetDrives()
            .Where(d => d.IsReady && d.DriveType is DriveType.Removable or DriveType.Fixed)
            .Select(d => d.RootDirectory.FullName)
            .Select(root => Directory.Exists(Path.Combine(root, "roms")) ? Path.Combine(root, "roms")
                : Directory.Exists(Path.Combine(root, "ports")) ? root : null)
            .Where(path => path is not null));

        app.MapPost("/api/test/sgdb", async () => new { message = await sgdb.Test() });

        app.MapPost("/api/connect/{id}", (string id) =>
        {
            manager.Forget(id);
            var count = library.Systems(id).Count;
            return new { message = Tr.F("Connexion réussie : {0} système(s) trouvé(s).", count) };
        });

        app.MapGet("/api/systems", (string profile) => library.Systems(profile));
        app.MapGet("/api/games", (string profile, string system) => library.Games(profile, system));

        app.MapGet("/api/console-image", (HttpContext ctx, string profile, string system, string path) =>
        {
            var data = library.ReadImage(profile, system, path);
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

        app.MapPost("/api/custom-url", async (UrlReq req) => new { key = await cache.AddUrl(req.Url) });

        app.MapPost("/api/custom-video", async (HttpRequest req) =>
            new { key = await cache.AddVideoSource(req.Body, 2L * 1024 * 1024 * 1024) });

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
            return new { key, size = video.Data.Length, crop = video.Crop };
        });

        app.MapPost("/api/custom-file", async (HttpRequest req) =>
        {
            const int limit = 30 * 1024 * 1024;
            using var body = new MemoryStream();
            await req.Body.CopyToAsync(body);
            if (body.Length > limit) throw new UserError("Cette image est trop lourde (30 Mo maximum).");
            return new { key = cache.AddLocal(body.ToArray()) };
        });

        app.MapPost("/api/google", (QueryReq req) =>
        {
            var url = "https://www.google.com/search?tbm=isch&q=" + Uri.EscapeDataString(req.Query);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            return Results.NoContent();
        });

        app.MapGet("/api/proxy", async (HttpContext ctx, string key, int? full) =>
        {
            var data = await cache.Get(key, full == 1);
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.Bytes(data, ImageTool.Mime(data), enableRangeProcessing: true);
        });

        app.MapPost("/api/apply", async (ApplyReq req) =>
            new { game = await library.Apply(req.Profile, req.System, req.Game, req.Selections ?? [], req.Desc, req.ReleaseDate) });

        app.MapGet("/api/info/steam", async (string id) => await steam.Info(id));
        app.MapGet("/api/info/wiki", async (string query) => await results.Get($"wiki|{query.Trim()}|{Tr.Lang}", () => wikipedia.Search(query)));

        app.MapPost("/api/rename", (RenameReq req) =>
            library.Rename(req.Profile, req.System, req.Game, req.NewName));

        app.MapPost("/api/hide", (HideReq req) =>
            new { changed = library.SetHidden(req.Profile, req.System, req.Games, req.Hidden) });

        // --- Explorateur de fichiers ---
        app.MapGet("/api/files/info", (string profile) => explorer.Info(profile));
        app.MapGet("/api/files/list", (string profile, string? path) => explorer.List(profile, path ?? ""));
        app.MapGet("/api/files/text", (string profile, string path) => new { text = explorer.ReadText(profile, path) });
        app.MapPost("/api/files/text", (FileTextReq req) => { explorer.WriteText(req.Profile, req.Path, req.Text); return Results.NoContent(); });
        app.MapPost("/api/files/check", (FilePathsReq req) => new { existing = explorer.Existing(req.Profile, req.Paths ?? []) });
        app.MapPost("/api/files/mkdir", (FileNameReq req) => { explorer.CreateDir(req.Profile, req.Path, req.Name); return Results.NoContent(); });
        app.MapPost("/api/files/rename", (FileNameReq req) => new { path = explorer.Rename(req.Profile, req.Path, req.Name) });
        app.MapPost("/api/files/delete", (FilePathsReq req) => new { deleted = explorer.Delete(req.Profile, req.Paths ?? []) });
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
            if (body is not null) body.AllowSynchronousIO = true;   // SSH.NET écrit le flux de façon synchrone
            await Task.Run(() => explorer.Download(profile, path, ctx.Response.Body));
        });

        app.MapPost("/api/files/upload", async (HttpContext ctx, string profile, string path) =>
        {
            var size = ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (size is { IsReadOnly: false }) size.MaxRequestBodySize = null;
            var body = ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpBodyControlFeature>();
            if (body is not null) body.AllowSynchronousIO = true;
            await Task.Run(() => explorer.Upload(profile, path, ctx.Request.Body));
            return Results.NoContent();
        });

        app.MapPost("/api/delete/preview", (DeleteReq req) => library.PlanDelete(req.Profile, req.System, req.Game));
        app.MapPost("/api/delete", (DeleteReq req) =>
            library.Delete(req.Profile, req.System, req.Game, req.Folders ?? false, req.Saves ?? false));

        app.MapPost("/api/upload/check", (UploadCheckReq req) =>
            new { existing = library.ExistingFiles(req.Profile, req.System, req.Paths ?? []) });

        app.MapPost("/api/upload", async (HttpContext ctx, string profile, string system, string path) =>
        {
            // Les ROMs de PS2 ou de GameCube dépassent souvent 4 Go : pas de limite pour cet envoi.
            var size = ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (size is { IsReadOnly: false }) size.MaxRequestBodySize = null;
            var body = ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpBodyControlFeature>();
            if (body is not null) body.AllowSynchronousIO = true;   // SSH.NET lit le flux de façon synchrone
            await Task.Run(() => library.Upload(profile, system, path, ctx.Request.Body));
            return Results.NoContent();
        });

        app.MapPost("/api/reload/{id}", (string id) => new { message = library.Reload(id) });

        return app;
    }
}

using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace RetroScrap;

/// <summary>
/// Mises à jour de RetroScrap, depuis les versions publiées sur GitHub : recherche, téléchargement et vérification.
/// Windows et Android ont chacun leurs numéros, sur la même page : « v1.2.3 » pour l'un, « android-v1.2.3 » pour l'autre. Aucun ne voit
/// les versions de l'autre. Ce qui leur est propre (étiquettes, remplacement) est dans src/Windows/Updater.cs et android/Updater.cs.
/// </summary>
public static partial class Updater
{
    private const string Repository = "https://github.com/badcats72/RetroScrap";

#if UPDATE_TEST
    // Version de test seulement (jamais publiée) : une fausse page de versions sur le PC de développement.
    private static readonly string Feed = Environment.GetEnvironmentVariable("RETROSCRAP_UPDATE_FEED") ?? "http://127.0.0.1:5949/choisi/latest";
    private static readonly string Files = new Uri(new Uri(Feed), "/").ToString();
#else
    private const string Feed = "https://api.github.com/repos/badcats72/RetroScrap/" + FeedPath;
    private const string Files = Repository + "/releases/download/";
#endif

    private sealed record Release(string Version, string Page, string Url, long Size, string Sha256);

    private static readonly object Gate = new();
    private static readonly string Dir = Path.Combine(AppPaths.LocalDir, "update");
    private static readonly string NewFile = Path.Combine(Dir, AssetName);
    private static Release? _latest;
    private static bool _checked;
    private static Ffmpeg.InstallState _state = new("idle", 0, 0, "");

    /// <summary>Vrai au premier affichage qui suit une mise à jour.</summary>
    public static bool JustUpdated { get; set; }

    private static bool Newer(Release? release) =>
        release is not null && Version.TryParse(release.Version, out var latest) && Version.TryParse(AppInfo.Version, out var current) && latest > current;

    public static object Status()
    {
        lock (Gate)
        {
            var available = Newer(_latest);
            return new
            {
                current = AppInfo.Version, latest = _latest?.Version, available, known = _checked, size = _latest?.Size ?? 0,
                automatic = available && _latest!.Sha256.Length == 64 && CanReplace, allowed = Allowed,
                justUpdated = JustUpdated, page = _latest?.Page ?? HomePage, step = _state.Step, done = _state.Done, total = _state.Total, error = _state.Error,
            };
        }
    }

    // --- Recherche ---

    public static async Task<object> Check(HttpClient http)
    {
        lock (Gate) { if (_state.Step is "download" or "verify" or "ready" or "restart") return Status(); }
        Release? found = null;
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var response = await http.GetAsync(Feed, limit.Token);
            if (response.StatusCode != HttpStatusCode.NotFound)   // 404 : aucune version publiée
            {
                response.EnsureSuccessStatusCode();
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(limit.Token));
                found = Read(json.RootElement);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Info($"Recherche de mise à jour impossible : {e.Message}");
            throw new UserError("Impossible de vérifier les mises à jour. Vérifie la connexion Internet, puis réessaie plus tard.");
        }
        lock (Gate)
        {
            _latest = found;
            _checked = true;
            _state = new Ffmpeg.InstallState("idle", 0, 0, "");
        }
        return Status();
    }

    /// <summary>La plus récente des versions reçues (une seule, ou une liste) qui concernent ce système.</summary>
    private static Release? Read(JsonElement answer)
    {
        JsonElement[] releases = answer.ValueKind == JsonValueKind.Array ? [.. answer.EnumerateArray()] : [answer];
        return releases.Select(ReadOne).OfType<Release>().MaxBy(r => Version.Parse(r.Version));
    }

    /// <summary>Null si cette version ne concerne pas ce système : autre étiquette, ou pas de fichier pour lui.</summary>
    private static Release? ReadOne(JsonElement release)
    {
        var tag = release.GetProperty("tag_name").GetString()!;
        if (!tag.StartsWith(TagPrefix, StringComparison.Ordinal) || !Version.TryParse(tag[TagPrefix.Length..], out _)) return null;
        if (release.TryGetProperty("prerelease", out var early) && early.ValueKind == JsonValueKind.True) return null;
        var version = tag[TagPrefix.Length..];
        var page = $"{Repository}/releases/tag/{tag}";
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != AssetName) continue;
            var url = asset.GetProperty("browser_download_url").GetString() ?? "";
            var digest = asset.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString()! : "";
            var sha = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..] : "";
            // Seulement un fichier du dépôt de RetroScrap, dont l'empreinte est connue ; sinon on renvoie vers la page.
            return url.StartsWith(Files, StringComparison.Ordinal) && sha.Length == 64
                ? new Release(version, page, url, asset.GetProperty("size").GetInt64(), sha) : new Release(version, page, "", 0, "");
        }
        return null;
    }

    // --- Téléchargement ---

    /// <summary>Télécharge et vérifie la nouvelle version en arrière-plan ; l'avancement se lit avec <see cref="Status"/>.</summary>
    public static void StartDownload(HttpClient http)
    {
        Release release;
        lock (Gate)
        {
            if (_state.Step is "download" or "verify" or "ready" or "restart") return;
            if (!Newer(_latest)) throw new UserError("RetroScrap est déjà à jour.");
            release = _latest!;
            _state = new Ffmpeg.InstallState("download", 0, release.Size, "");
        }
        _ = Task.Run(async () =>
        {
            try
            {
                await Download(http, release);
                Set("ready");
            }
            catch (Exception e)
            {
                Log.Error("Mise à jour", e);
                Set("failed", error: e is UserError ? e.Message : Tr.F("Erreur inattendue : {0} — {1}", e.GetType().Name, e.Message));
                DeleteDownload();
            }
        });
    }

    private static void Set(string step, long done = 0, long total = 0, string error = "")
    {
        lock (Gate) _state = new Ffmpeg.InstallState(step, done, total, error);
    }

    private static async Task Download(HttpClient http, Release release)
    {
        Directory.CreateDirectory(Dir);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long done = 0;
        try
        {
            using var stalled = new CancellationTokenSource(TimeSpan.FromSeconds(60));   // repart à chaque morceau reçu
            using var response = await http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, stalled.Token);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(stalled.Token);
            await using var file = File.Create(NewFile);
            var buffer = new byte[1 << 16];
            int read;
            while ((read = await Receive(source, buffer, stalled.Token)) > 0)
            {
                stalled.CancelAfter(TimeSpan.FromSeconds(60));
                await file.WriteAsync(buffer.AsMemory(0, read));
                hash.AppendData(buffer, 0, read);
                done += read;
                if (done > release.Size) break;
                Set("download", done, release.Size);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            throw new UserError("Le téléchargement de la mise à jour s'est interrompu. Réessaie.");
        }

        Set("verify");
        if (done != release.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new UserError("Le fichier téléchargé est abîmé (empreinte différente). Réessaie.");
        Accept(NewFile);
    }

    /// <summary>Lecture depuis Internet : une coupure n'est pas confondue avec un problème de disque.</summary>
    private static async Task<int> Receive(Stream source, byte[] buffer, CancellationToken cancel)
    {
        try { return await source.ReadAsync(buffer, cancel); }
        catch (IOException e) { throw new HttpRequestException(e.Message, e); }
    }

    // --- Remplacement ---

    /// <summary>Passe la main à la version téléchargée. Si elle ne prend pas sa place, rien ne change.</summary>
    public static void Restart(bool busy)
    {
        if (busy) throw new UserError("Un transfert ou un scrap automatique est en cours. Attends qu'il se termine, puis réessaie.");
        string expected;
        lock (Gate)
        {
            if (_state.Step != "ready" || !CanReplace) throw new UserError("La mise à jour n'est pas encore téléchargée.");
            expected = _latest!.Sha256;
            _state = _state with { Step = "restart" };
        }

        // Le fichier a pu changer depuis le téléchargement (antivirus, nettoyage) : le système afficherait une erreur obscure.
        if (!Intact(expected))
        {
            DeleteDownload();
            var damaged = new UserError("Le fichier téléchargé est abîmé (empreinte différente). Réessaie.");
            Set("failed", error: damaged.Message);
            throw damaged;
        }
        Replace();
    }

    private static bool Intact(string sha256)
    {
        try
        {
            using var file = File.OpenRead(NewFile);
            return Convert.ToHexString(SHA256.HashData(file)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool DeleteDownload()
    {
        try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

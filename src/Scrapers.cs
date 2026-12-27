using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>Jeu trouvé par une source ; <c>Score</c> : ressemblance du nom avec la recherche, de 0 à 1.</summary>
public sealed record SearchHit(string Source, string Id, string Name, string Detail, double Score = 0);

public sealed record Candidate(string Key, string Source, string Kind, string Role, int Width, int Height, string Detail)
{
    /// <summary>Vidéos : titre, durée (« 1:05 ») et adresse lisible directement par le navigateur pour l'aperçu.</summary>
    public string Title { get; init; } = "";
    public string Length { get; init; } = "";
    public string Preview { get; init; } = "";

    /// <summary>Vidéos : vient d'une collection de publicités et bandes-annonces de jeux, donc fiable sans relecture.</summary>
    [JsonIgnore] public bool Official { get; init; }

}

/// <summary>Description et date de sortie proposées pour un jeu (date au format aaaa-mm-jj, ou vide).</summary>
public sealed record InfoSuggestion(string Source, string Title, string Desc, string Date);

public static class ImageTool
{
    public static string? Sniff(byte[] b)
    {
        if (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "png";
        if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "jpg";
        if (b.Length > 12 && Encoding.ASCII.GetString(b, 0, 4) == "RIFF" && Encoding.ASCII.GetString(b, 8, 4) == "WEBP") return "webp";
        if (b.Length > 6 && Encoding.ASCII.GetString(b, 0, 3) == "GIF") return "gif";
        if (b.Length > 12 && Encoding.ASCII.GetString(b, 4, 4) == "ftyp") return "mp4";
        return null;
    }

    public static string Mime(byte[] b) => Sniff(b) switch
    {
        "png" => "image/png",
        "jpg" => "image/jpeg",
        "webp" => "image/webp",
        "gif" => "image/gif",
        "mp4" => "video/mp4",
        _ => "application/octet-stream",
    };

    public static (int Width, int Height) Size(byte[] data)
    {
        try
        {
            using var picture = new Picture(data);
            return (picture.Width, picture.Height);
        }
        catch (ArgumentException)
        {
            return (0, 0);
        }
    }

    /// <summary>Image réduite pour une liste ; rendue telle quelle si elle est déjà petite ou ne se lit pas.</summary>
    public static byte[] Thumbnail(byte[] data, int width)
    {
        if (Sniff(data) is not ("png" or "jpg")) return data;
        try
        {
            using var source = new Picture(data);
            return source.Width <= width ? data : source.Resize(width, Math.Max(1, (int)Math.Round(source.Height * (double)width / source.Width)));
        }
        catch (ArgumentException)
        {
            return data;
        }
    }

    /// <summary>Réduit les grandes images pour économiser la carte SD, en gardant la transparence.</summary>
    public static (byte[] Data, string Ext) Prepare(byte[] data, int maxWidth)
    {
        var format = Sniff(data);
        if (format is not ("png" or "jpg"))
            throw new UserError("Format d'image non pris en charge par la console : {0}", format ?? "?");

        using var source = new Picture(data);
        var tooWide = maxWidth > 0 && source.Width > maxWidth;
        var heavyOpaquePng = format == "png" && !source.HasAlpha && data.Length > 400_000;
        if (!tooWide && !heavyOpaquePng) return (data, format);

        var width = tooWide ? maxWidth : source.Width;
        var height = Math.Max(1, (int)Math.Round(source.Height * (double)width / source.Width));
        return (source.Resize(width, height), source.HasAlpha ? "png" : "jpg");
    }
}

/// <summary>
/// Garde une demi-heure les réponses des sites (recherches, listes d'images) : revenir sur un jeu est immédiat,
/// et le scrap automatique ne redemande pas ce qui vient d'être affiché.
/// </summary>
public sealed class ResultCache
{
    private static readonly TimeSpan Life = TimeSpan.FromMinutes(30);
    private readonly ConcurrentDictionary<string, (DateTime Until, Task Value)> _items = new();

    public async Task<T> Get<T>(string key, Func<Task<T>> load)
    {
        if (_items.TryGetValue(key, out var known) && known.Until > DateTime.UtcNow && !known.Value.IsFaulted && !known.Value.IsCanceled)
            return await (Task<T>)known.Value;
        if (_items.Count > 2000) _items.Clear();
        var task = load();
        _items[key] = (DateTime.UtcNow + Life, task);
        try
        {
            var value = await task;
            if (value is null) _items.TryRemove(key, out _);
            return value;
        }
        catch { _items.TryRemove(key, out _); throw; }   // un échec n'est jamais retenu
    }

    public void Clear() => _items.Clear();
}

/// <summary>Télécharge et met en cache les images proposées.</summary>
public sealed class MediaCache(HttpClient http)
{
    private sealed record Item(string FullUrl, string ThumbUrl);

    private readonly ConcurrentDictionary<string, Item> _items = new();
    private readonly SemaphoreSlim _gate = new(6);

    // Deux réserves séparées, chacune limitée : les fichiers les moins récemment utilisés partent en premier.
    public const long ImageLimit = 1L << 30;
    public const long VideoLimit = 1L << 30;
    public static string VideoDir { get; } = Directory.CreateDirectory(Path.Combine(AppPaths.CacheDir, "videos")).FullName;
    private readonly object _trimGate = new();
    private int _writesSinceTrim;

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..32].ToLowerInvariant();

    private static string CacheFile(string key, bool full) => Path.Combine(AppPaths.CacheDir, key + (full ? ".full" : ".thumb"));

    public static string VideoFile(string key) => Path.Combine(VideoDir, key + ".mp4");

    /// <summary>Fichier déjà en cache pour cette clé : image (complète ou aperçu) ou vidéo préparée.</summary>
    private static string? Existing(string key, bool full)
    {
        foreach (var path in new[] { CacheFile(key, full), VideoFile(key) })
            if (File.Exists(path)) return path;
        return null;
    }

    private static void Touch(string path)
    {
        try { File.SetLastAccessTimeUtc(path, DateTime.UtcNow); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Image de la console réduite à cette largeur, gardée d'une fois sur l'autre. La clé change quand le fichier change.</summary>
    public byte[] Reduced(string key, Func<byte[]> read, int width)
    {
        var path = Path.Combine(AppPaths.CacheDir, Hash(Encoding.UTF8.GetBytes(key)) + ".small");
        try
        {
            if (File.Exists(path))
            {
                Touch(path);
                return File.ReadAllBytes(path);
            }
        }
        catch (IOException) { }   // cache vidé au même moment : on relit l'original
        var original = read();
        var reduced = ImageTool.Thumbnail(original, width);
        if (ReferenceEquals(reduced, original)) return original;   // déjà petite : rien à gagner
        try
        {
            // Écrite à part puis renommée : deux demandes en même temps ne se gênent pas.
            var part = path + "." + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(part, reduced);
            File.Move(part, path, true);
            AfterWrite();
        }
        catch (IOException) { }
        return reduced;
    }

    private void AfterWrite()
    {
        if (Interlocked.Increment(ref _writesSinceTrim) % 20 == 1) _ = Task.Run(Trim);
    }

    /// <summary>Ramène chaque réserve sous sa limite en supprimant d'abord ce qui n'a pas servi depuis longtemps.</summary>
    public void Trim()
    {
        lock (_trimGate)
        {
            foreach (var (dir, limit) in new[] { (AppPaths.CacheDir, ImageLimit), (VideoDir, VideoLimit) })
            {
                var files = new DirectoryInfo(dir).GetFiles().Where(f => f.Name != VideoLibrary.FileName)
                    .OrderBy(f => f.LastAccessTimeUtc).ToList();
                var total = files.Sum(f => f.Length);
                foreach (var file in files)
                {
                    if (total <= limit) break;
                    var size = file.Length;   // à lire avant : un fichier supprimé n'a plus de taille
                    try { file.Delete(); total -= size; } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
        }
    }

    public object Usage()
    {
        static long Size(string dir) => new DirectoryInfo(dir).GetFiles().Sum(f => f.Length);
        return new { images = Size(AppPaths.CacheDir), videos = Size(VideoDir), imageLimit = ImageLimit, videoLimit = VideoLimit };
    }

    public void Clear()
    {
        lock (_trimGate)
        {
            foreach (var dir in new[] { AppPaths.CacheDir, VideoDir })
                foreach (var file in new DirectoryInfo(dir).GetFiles())
                    try { file.Delete(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            _items.Clear();
        }
    }

    public string Register(string fullUrl, string thumbUrl)
    {
        var key = Hash(Encoding.UTF8.GetBytes(fullUrl));
        _items[key] = new Item(fullUrl, thumbUrl);
        return key;
    }

    /// <summary>Ajoute une image fournie par l'utilisateur (fichier ou presse-papiers).</summary>
    public string AddLocal(byte[] data)
    {
        if (ImageTool.Sniff(data) is not ("png" or "jpg"))
            throw new UserError("Seules les images PNG et JPEG sont utilisables sur la console.");
        var key = Hash(data);
        File.WriteAllBytes(CacheFile(key, true), data);
        File.WriteAllBytes(CacheFile(key, false), data);
        _items[key] = new Item("", "");
        return key;
    }

    /// <summary>Range une vidéo déjà préparée (MP4) pour l'aperçu puis l'envoi sur la console.</summary>
    public string AddPreparedVideo(byte[] data)
    {
        var key = Hash(data);
        File.WriteAllBytes(VideoFile(key), data);   // un seul fichier : l'aperçu lit la même vidéo
        _items[key] = new Item("", "");
        AfterWrite();
        return key;
    }

    /// <summary>Enregistre une vidéo source fournie par l'utilisateur ; seul ffmpeg la lira.</summary>
    public async Task<string> AddVideoSource(Stream body, long limit)
    {
        var key = Guid.NewGuid().ToString("N");
        var path = Path.Combine(VideoDir, key + ".source");
        await using (var file = File.Create(path))
        {
            var buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await body.ReadAsync(buffer)) > 0)
            {
                total += read;
                if (total > limit)
                {
                    file.Close();
                    File.Delete(path);
                    throw new UserError("Cette vidéo est trop lourde (2 Go maximum).");
                }
                await file.WriteAsync(buffer.AsMemory(0, read));
            }
        }
        _items[key] = new Item(path, "");
        AfterWrite();
        return key;
    }

    /// <summary>Adresse ou fichier d'origine d'une vidéo, à donner à ffmpeg.</summary>
    public string Source(string key) =>
        _items.TryGetValue(key, out var item) && item.FullUrl.Length > 0
            ? item.FullUrl
            : throw new UserError("Vidéo expirée : relance la recherche ou rechoisis le fichier.");

    /// <summary>Ajoute une image à partir d'une adresse collée par l'utilisateur.</summary>
    public async Task<string> AddUrl(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new UserError("Cette adresse n'est pas valide. Elle doit commencer par http:// ou https://.");
        var key = Register(uri.AbsoluteUri, uri.AbsoluteUri);
        if (ImageTool.Sniff(await Get(key, true)) is not ("png" or "jpg"))
            throw new UserError("Cette image n'est ni en PNG ni en JPEG : la console ne pourrait pas l'afficher.");
        return key;
    }

    public async Task<byte[]> Get(string key, bool full)
    {
        if (Existing(key, full) is { } cached)
        {
            Touch(cached);
            return await File.ReadAllBytesAsync(cached);
        }
        if (!_items.TryGetValue(key, out var item) || item.FullUrl.Length == 0)
            throw new UserError("Image expirée : relance la recherche.");

        await _gate.WaitAsync();
        try
        {
            var data = await Download(full ? item.FullUrl : item.ThumbUrl);
            await File.WriteAllBytesAsync(CacheFile(key, full), data);
            AfterWrite();
            return data;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Complète le format des images de la case Image. Les captures d'un même jeu ont toutes le même format :
    /// une seule est téléchargée par type et par source, au lieu de toutes.
    /// </summary>
    public async Task<List<Candidate>> WithSizes(List<Candidate> list)
    {
        static bool Unknown(Candidate c) => c.Width == 0 && c.Role == "image";

        async Task<((string, string) Group, int Width, int Height)> Measure(IGrouping<(string, string), Candidate> group)
        {
            // La première peut manquer sur le site : on essaie jusqu'à trois images avant de renoncer.
            foreach (var candidate in group.Take(3))
            {
                try
                {
                    var (width, height) = ImageTool.Size(await Get(candidate.Key, false));
                    if (width > 0) return (group.Key, width, height);
                }
                catch (UserError) { }
            }
            return (group.Key, 0, 0);
        }

        var measured = await Task.WhenAll(list.Where(Unknown).GroupBy(c => (c.Source, c.Kind)).Select(Measure));
        var sizes = measured.ToDictionary(m => m.Group, m => (m.Width, m.Height));
        var result = new List<Candidate>();
        foreach (var candidate in list)
        {
            if (!Unknown(candidate)) { result.Add(candidate); continue; }
            var (width, height) = sizes[(candidate.Source, candidate.Kind)];
            if (width > 0) result.Add(candidate with { Width = width, Height = height });   // sinon : introuvable, on l'écarte
        }
        return result;
    }

    /// <summary>Télécharge une image ; celles de Libretro passent par leur miroir GitHub quand leur serveur ne répond pas.</summary>
    private async Task<byte[]> Download(string url)
    {
        if (LibretroClient.MirrorOf(url) is not { } mirror) return await Fetch(url);
        if (LibretroClient.MainServerDown)
        {
            try { return await Fetch(mirror); }
            catch (UserError) { return await Fetch(url); }
        }
        try { return await Fetch(url); }
        catch (UserError)
        {
            var data = await Fetch(mirror);
            LibretroClient.NoteMainServerFailure();
            return data;
        }
    }

    private async Task<byte[]> Fetch(string url)
    {
        for (var attempt = 0; ; attempt++)
        {
            HttpResponseMessage response;
            try { response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                if (attempt < 2) { await Task.Delay(800); continue; }
                throw new UserError("Le serveur d'images ne répond pas.");
            }
            using (response)
            {
                if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable && attempt < 2)
                {
                    await Task.Delay(1500 * (attempt + 1));
                    continue;
                }
                // Une image de jeu ne dépasse pas quelques Mo : au-delà, ce n'est pas une image (ou elle est démesurée).
                if (response.Content.Headers.ContentLength > 40_000_000)
                    throw new UserError("Cette image est trop lourde (30 Mo maximum).");
                var data = await response.Content.ReadAsByteArrayAsync();
                if (!response.IsSuccessStatusCode || ImageTool.Sniff(data) is null)
                    throw new UserError("Image indisponible sur le serveur.");
                return data;
            }
        }
    }
}

public sealed class SteamGridClient(HttpClient http, SettingsStore store, MediaCache cache)
{
    private const string Api = "https://www.steamgriddb.com/api/v2/";

    // Les grilles existent en paysage et en portrait : la case dépend de leurs dimensions.
    private const string GridRole = "grid";

    private async Task<JsonElement> Call(string path)
    {
        var key = SettingsStore.Unprotect(store.Current.SgdbKeyEnc);
        if (key.Length == 0) throw new UserError("Renseigne ta clé API SteamGridDB dans les Paramètres.");

        using var request = new HttpRequestMessage(HttpMethod.Get, Api + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        string text;
        HttpStatusCode status;
        try
        {
            using var response = await http.SendAsync(request);
            status = response.StatusCode;
            text = await response.Content.ReadAsStringAsync();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new UserError("SteamGridDB ne répond pas pour le moment.");
        }
        if (status == HttpStatusCode.Unauthorized) throw new UserError("Clé API SteamGridDB refusée.");
        if (status == HttpStatusCode.NotFound) return default;
        try
        {
            return JsonDocument.Parse(text).RootElement.GetProperty("data");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException)
        {
            throw new UserError("Réponse SteamGridDB inattendue ({0}).", (int)status);
        }
    }

    public async Task<string> Test()
    {
        await Call("search/autocomplete/" + Uri.EscapeDataString("doom"));
        return Tr.T("Clé API acceptée.");
    }

    public async Task<List<SearchHit>> Search(string query)
    {
        var data = await Call("search/autocomplete/" + Uri.EscapeDataString(query));
        var hits = new List<SearchHit>();
        if (data.ValueKind != JsonValueKind.Array) return hits;
        foreach (var game in data.EnumerateArray())
        {
            var year = game.TryGetProperty("release_date", out var d) && d.ValueKind == JsonValueKind.Number
                ? DateTimeOffset.FromUnixTimeSeconds(d.GetInt64()).Year.ToString()
                : "";
            hits.Add(new SearchHit("sgdb", game.GetProperty("id").ToString(), game.GetProperty("name").GetString() ?? "", year));
        }
        return hits;
    }

    /// <summary>Tous les types d'images d'un jeu, ou seulement ceux demandés (heroes, logos, grids, icons).</summary>
    public async Task<List<Candidate>> Media(string gameId, params string[] only)
    {
        // Les logos et icônes n'existent pas en JPEG : l'API refuse ce format pour eux.
        const string pictures = "?mimes=image/png,image/jpeg&types=static&nsfw=false";
        const string transparent = "?mimes=image/png&types=static&nsfw=false";
        var id = Uri.EscapeDataString(gameId);
        var errors = new ConcurrentBag<string>();

        async Task<List<Candidate>> Safe(string path, string kind, string role)
        {
            try { return await Fetch(path, kind, role); }
            catch (UserError e) { errors.Add(e.Message); return []; }
        }

        (string Type, string Filter, string Kind, string Role)[] types =
        [
            ("heroes", pictures, "Hero", "image"),
            ("logos", transparent, "Logo", "marquee"),
            ("grids", pictures, "Grille", GridRole),
            ("icons", transparent, "Icône", "thumbnail"),
        ];
        var results = await Task.WhenAll(types
            .Where(x => only.Length == 0 || only.Contains(x.Type))
            .Select(x => Safe($"{x.Type}/game/{id}{x.Filter}", x.Kind, x.Role)));
        if (errors.Count == results.Length) throw new UserError(errors.First());
        return results.SelectMany(r => r).ToList();
    }

    private async Task<List<Candidate>> Fetch(string path, string kind, string role)
    {
        var list = new List<Candidate>();
        var data = await Call(path);
        if (data.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in data.EnumerateArray())
        {
            var url = item.GetProperty("url").GetString() ?? "";
            var thumb = item.TryGetProperty("thumb", out var t) ? t.GetString() ?? url : url;
            if (url.Length == 0) continue;
            var width = item.TryGetProperty("width", out var w) ? w.GetInt32() : 0;
            var height = item.TryGetProperty("height", out var h) ? h.GetInt32() : 0;
            var finalRole = role != GridRole ? role : width >= height ? "image" : "thumbnail";
            list.Add(new Candidate(cache.Register(url, thumb), "sgdb", kind, finalRole, width, height,
                item.TryGetProperty("style", out var s) ? s.GetString() ?? "" : ""));
        }
        return list;
    }
}

/// <summary>Catalogue public de Steam, sans compte : très utile pour les ports de jeux PC.</summary>
public sealed class SteamClient(HttpClient http, MediaCache cache)
{
    private const string Cdn = "https://cdn.cloudflare.steamstatic.com/steam/apps/";

    public async Task<List<SearchHit>> Search(string query)
    {
        using var doc = await Get($"https://store.steampowered.com/api/storesearch/?cc=FR&l={Tr.SteamLanguage}&term=" + Uri.EscapeDataString(query));
        var hits = new List<SearchHit>();
        if (doc?.RootElement.TryGetProperty("items", out var items) != true) return hits;
        foreach (var item in items.EnumerateArray())
        {
            if (item.GetProperty("type").GetString() != "app") continue;
            hits.Add(new SearchHit("steam", item.GetProperty("id").ToString(), item.GetProperty("name").GetString() ?? "", "Steam"));
        }
        return hits;
    }

    public async Task<List<Candidate>> Media(string appId)
    {
        if (!appId.All(char.IsAsciiDigit)) throw new UserError("Jeu Steam inconnu.");
        Candidate Asset(string file, string thumb, string kind, string role) =>
            new(cache.Register(Cdn + appId + "/" + file, Cdn + appId + "/" + thumb), "steam", kind, role, 0, 0, "");

        var list = new List<Candidate>
        {
            Asset("library_hero.jpg", "library_hero.jpg", "Hero", "image"),
            Asset("logo.png", "logo.png", "Logo", "marquee"),
            Asset("library_600x900.jpg", "library_600x900.jpg", "Jaquette", "thumbnail"),
            Asset("header.jpg", "header.jpg", "Bannière", "image"),
        };

        var doc = await Details(appId, "l=" + Tr.SteamLanguage);
        if (doc is null
            || !doc.RootElement.TryGetProperty(appId, out var entry)
            || !entry.TryGetProperty("data", out var data))
        {
            return list;
        }

        if (data.TryGetProperty("screenshots", out var shots))
        {
            foreach (var shot in shots.EnumerateArray().Take(12))
            {
                var full = shot.GetProperty("path_full").GetString() ?? "";
                var thumb = shot.GetProperty("path_thumbnail").GetString() ?? full;
                if (full.Length > 0) list.Add(new Candidate(cache.Register(full, thumb), "steam", "Capture", "image", 0, 0, ""));
            }
        }

        // Bandes-annonces : flux HLS récents, ou MP4 pour les plus anciennes fiches.
        if (data.TryGetProperty("movies", out var movies))
        {
            foreach (var movie in movies.EnumerateArray().Take(4))
            {
                var stream = movie.TryGetProperty("hls_h264", out var hls) ? hls.GetString() ?? "" : "";
                if (stream.Length == 0 && movie.TryGetProperty("mp4", out var mp4) && mp4.ValueKind == JsonValueKind.Object)
                    stream = (mp4.TryGetProperty("480", out var low) ? low : mp4.GetProperty("max")).GetString() ?? "";
                var thumb = movie.TryGetProperty("thumbnail", out var t) ? t.GetString() ?? "" : "";
                var name = movie.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                // Les flux HLS de Steam ne se lisent pas dans l'aperçu : seul un MP4 direct y a droit.
                if (stream.Length > 0)
                    list.Add(new Candidate(cache.Register(stream, thumb), "steam", "Bande-annonce", "video", 0, 0, name)
                    { Title = name, Preview = stream.Contains(".m3u8") ? "" : stream });
            }
        }
        return list;
    }

    public async Task<InfoSuggestion?> Info(string appId)
    {
        if (!appId.All(char.IsAsciiDigit)) throw new UserError("Jeu Steam inconnu.");
        // Description dans la langue de l'interface ; date en anglais, la seule qui se lit de façon fiable.
        var french = Details(appId, "l=" + Tr.SteamLanguage);
        var english = Details(appId, "l=english&filters=release_date");
        var fr = await french;
        var en = await english;

        if (fr is null || !fr.RootElement.TryGetProperty(appId, out var entry) || !entry.TryGetProperty("data", out var data)) return null;
        var title = data.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        var desc = data.TryGetProperty("short_description", out var d) ? WebUtility.HtmlDecode(d.GetString() ?? "").Trim() : "";

        var date = "";
        if (en is not null
            && en.RootElement.TryGetProperty(appId, out var enEntry)
            && enEntry.TryGetProperty("data", out var enData)
            && enData.TryGetProperty("release_date", out var release)
            && release.TryGetProperty("date", out var raw)
            && DateTime.TryParseExact(raw.GetString(), ["d MMM, yyyy", "MMM d, yyyy", "d MMMM, yyyy", "MMMM d, yyyy"],
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            date = parsed.ToString("yyyy-MM-dd");
        }
        return new InfoSuggestion("steam", title, desc, date);
    }

    // La fiche d'un jeu sert aux images, aux vidéos et à la description : une seule demande suffit.
    private readonly ResultCache _details = new();

    private Task<JsonDocument?> Details(string appId, string options) =>
        _details.Get(appId + "|" + options, () => Get($"https://store.steampowered.com/api/appdetails?{options}&appids={appId}"));

    private async Task<JsonDocument?> Get(string url)
    {
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                using var response = await http.GetAsync(url);
                // Steam limite le nombre de demandes (environ 200 en 5 minutes) : on patiente un peu avant de renoncer.
                if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < 3)
                {
                    await Task.Delay(TimeSpan.FromSeconds(3 * (attempt + 1)));
                    continue;
                }
                if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new UserError("Steam limite les demandes pour le moment. Réessaie dans quelques minutes.");
                if (!response.IsSuccessStatusCode) return null;
                return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new UserError("Steam ne répond pas pour le moment.");
        }
    }
}

/// <summary>Vidéos de l'Internet Archive (archive.org), bibliothèque publique qui autorise le téléchargement.</summary>
public sealed class ArchiveClient(HttpClient http, MediaCache cache)
{
    // Du plus léger au plus lourd : ffmpeg n'en lit que le passage choisi.
    private static readonly string[] Formats = ["h.264 IA", "h.264", "MPEG4", "512Kb MPEG4", "h.264 HD"];

    // Le but : des bandes-annonces et extraits courts, pas des parties entières.
    private const double MaxSeconds = 4 * 60;

    private static readonly string[] TrailerWords = ["trailer", "teaser", "bande annonce", "bande-annonce", "promo", "intro", "opening"];

    // Publicités télé et bandes-annonces de presse, rangées par l'Internet Archive : environ 6 000 jeux.
    private static readonly string[] OfficialCollections = ["videogamecommercials", "videogameprev"];

    /// <summary>Fiche trouvée ; <c>Official</c> si elle vient d'une de ces collections, <c>Context</c> : auteur, collections, mots-clés.</summary>
    public sealed record Doc(string Id, string Title, bool Official, string Context);

    /// <summary>Vidéos courtes d'un jeu. Avec <paramref name="keep"/>, seules les fiches retenues sont ouvertes : bien plus rapide.</summary>
    public async Task<List<Candidate>> Videos(string query, Func<Doc, bool>? keep = null)
    {
        var words = new string(query.Select(ch => char.IsLetterOrDigit(ch) ? ch : ' ').ToArray()).Trim();
        if (words.Length == 0) return [];

        // D'abord les collections officielles, puis les titres qui parlent de bande-annonce, puis le reste.
        var full = new string(NameMatch.SearchTerm(query).Select(ch => char.IsLetterOrDigit(ch) ? ch : ' ').ToArray()).Trim();
        var official = Search($"title:({(full.Length > 0 ? full : words)}) AND mediatype:movies AND collection:({string.Join(" OR ", OfficialCollections)})", 10);
        var trailers = Search($"title:({words}) AND mediatype:movies AND (title:trailer OR title:teaser OR title:promo OR title:annonce OR title:intro)", 15);
        var others = Search($"title:({words}) AND mediatype:movies", 20);
        var docs = (await official).Concat(await trailers).Concat(await others).DistinctBy(d => d.Id)
            .Where(d => keep is null || keep(d))
            .OrderBy(d => d.Official && d.Title.Contains("(Jp)", StringComparison.OrdinalIgnoreCase))   // les pubs japonaises en dernier
            .Take(keep is null ? 30 : 5).ToList();

        var lists = await Task.WhenAll(docs.Select(Files));
        return lists.SelectMany(l => l)
            .OrderByDescending(c => c.Official && NameMatch.Contains(query, c.Title))
            .ThenByDescending(c => TrailerWords.Any(w => c.Title.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .Take(30)
            .ToList();
    }

    private async Task<List<Doc>> Search(string query, int rows)
    {
        using var found = await Get($"https://archive.org/advancedsearch.php?q={Uri.EscapeDataString(query)}&fl[]=identifier&fl[]=title&fl[]=collection&fl[]=subject&fl[]=creator&rows={rows}&output=json");
        if (found is null || !found.RootElement.TryGetProperty("response", out var response)) return [];
        // Un champ est un texte seul ou une liste, selon les fiches.
        static string Field(JsonElement doc, string name) => doc.TryGetProperty(name, out var value) ? value.ToString() : "";
        return response.GetProperty("docs").EnumerateArray()
            .Select(d => new Doc(Field(d, "identifier"), Field(d, "title"),
                OfficialCollections.Any(Field(d, "collection").Contains),
                $"{Field(d, "collection")} {Field(d, "subject")} {Field(d, "creator")}"))
            .Where(d => d.Id.Length > 0)
            .ToList();
    }

    private async Task<List<Candidate>> Files(Doc doc)
    {
        var (id, title) = (doc.Id, doc.Title);
        try
        {
            using var meta = await Get("https://archive.org/metadata/" + Uri.EscapeDataString(id));
            if (meta is null || !meta.RootElement.TryGetProperty("files", out var files)) return [];

            var videos = files.EnumerateArray()
                .Select(f => (
                    Name: f.GetProperty("name").GetString() ?? "",
                    Format: f.TryGetProperty("format", out var fm) ? fm.GetString() ?? "" : "",
                    Group: f.TryGetProperty("original", out var o) ? o.GetString() ?? "" : f.GetProperty("name").GetString() ?? "",
                    Length: f.TryGetProperty("length", out var l) ? l.ToString() : ""))
                .Where(f => Array.IndexOf(Formats, f.Format) >= 0 && Seconds(f.Length) is >= 5 and <= MaxSeconds)
                .GroupBy(f => f.Group)
                .Select(g => g.OrderBy(f => Array.IndexOf(Formats, f.Format)).First())
                .Take(3);

            var thumb = "https://archive.org/services/img/" + Uri.EscapeDataString(id);
            return videos.Select(v =>
            {
                var url = $"https://archive.org/download/{Uri.EscapeDataString(id)}/{string.Join('/', v.Name.Split('/').Select(Uri.EscapeDataString))}";
                var length = Duration(Seconds(v.Length));
                return new Candidate(cache.Register(url, thumb), "archive", "Vidéo", "video", 0, 0, $"{title} · {length}")
                { Title = title, Length = length, Preview = url, Official = doc.Official };
            }).ToList();
        }
        catch (UserError)
        {
            return [];   // une fiche illisible ne doit pas priver des autres résultats
        }
    }

    /// <summary>Durée en secondes, que l'archive l'écrive « 123.4 » ou « 02:03 ».</summary>
    private static double Seconds(string length)
    {
        if (double.TryParse(length, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)) return seconds;
        var parts = length.Split(':');
        if (parts.Length is 2 or 3 && parts.All(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
            return parts.Aggregate(0.0, (total, p) => total * 60 + double.Parse(p, CultureInfo.InvariantCulture));
        return 0;
    }

    private static string Duration(double seconds) => TimeSpan.FromSeconds(seconds).ToString(@"m\:ss");

    private async Task<JsonDocument?> Get(string url)
    {
        try
        {
            using var response = await http.GetAsync(url);
            if (!response.IsSuccessStatusCode) return null;
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new UserError("Archive.org ne répond pas pour le moment.");
        }
    }
}


/// <summary>
/// Bibliothèque publique de vignettes de RetroArch, classée par système. Quand son serveur ne répond pas,
/// les mêmes fichiers sont pris dans le dépôt GitHub officiel (libretro-thumbnails).
/// </summary>
public sealed partial class LibretroClient(HttpClient http, MediaCache cache)
{
    private const string Root = "https://thumbnails.libretro.com/";
    private const string MirrorRoot = "https://raw.githubusercontent.com/libretro-thumbnails/";
    private const string MirrorApi = "https://api.github.com/repos/libretro-thumbnails/";

    private static readonly (string Folder, string Kind, string Role)[] Kinds =
    [
        ("Named_Titles", "Écran titre", "image"),
        ("Named_Logos", "Logo", "marquee"),
        ("Named_Snaps", "Capture", "image"),
        ("Named_Boxarts", "Jaquette", "thumbnail"),
    ];

    private sealed record Entry(string Base, string Detail, string File, HashSet<string> Tokens);

    private readonly ConcurrentDictionary<string, Lazy<Task<List<Entry>>>> _indexes = new();

    /* --- Miroir --- */

    private static long _downUntil;   // date (Ticks) jusqu'à laquelle le serveur principal est considéré en panne

    public static bool MainServerDown => DateTime.UtcNow.Ticks < Interlocked.Read(ref _downUntil);
    public static void NoteMainServerFailure() => Interlocked.Exchange(ref _downUntil, DateTime.UtcNow.AddMinutes(30).Ticks);

    /// <summary>« Nintendo - Game Boy » s'appelle « Nintendo_-_Game_Boy » sur GitHub.</summary>
    private static string Repository(string system) => system.Replace(' ', '_');

    /// <summary>Adresse de la même image sur GitHub, ou null si l'adresse n'est pas une vignette Libretro.</summary>
    public static string? MirrorOf(string url)
    {
        if (!url.StartsWith(Root, StringComparison.Ordinal)) return null;
        var cut = url.IndexOf('/', Root.Length);
        if (cut < 0) return null;
        return MirrorRoot + Uri.EscapeDataString(Repository(Uri.UnescapeDataString(url[Root.Length..cut]))) + "/master" + url[cut..];
    }

    /* --- Listes de fichiers, gardées deux semaines sur le disque --- */

    private static readonly TimeSpan IndexLife = TimeSpan.FromDays(14);
    private static string IndexDir { get; } = Path.Combine(AppPaths.LocalDir, "libretro");
    private static string IndexFile(string id) => Path.Combine(IndexDir, id.Replace('/', '~') + ".txt");

    /// <summary>Oublie les listes gardées (bouton « Vider le cache »).</summary>
    public void ClearIndexes()
    {
        _indexes.Clear();

        try { if (Directory.Exists(IndexDir)) Directory.Delete(IndexDir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [GeneratedRegex(@"href=""([^""?/][^""]*\.png)""", RegexOptions.IgnoreCase)]
    private static partial Regex PngLink();

    private Task<List<Entry>> Index(string system, string folder)
    {
        var id = system + "/" + folder;
        return _indexes.GetOrAdd(id, _ => new Lazy<Task<List<Entry>>>(() => Load(system, folder, id))).Value;
    }

    private async Task<List<Entry>> Load(string system, string folder, string id)
    {
        try
        {
            var file = new FileInfo(IndexFile(id));
            var saved = file.Exists ? await File.ReadAllLinesAsync(file.FullName) : [];
            var names = saved;
            if (saved.Length == 0 || file.LastWriteTimeUtc < DateTime.UtcNow - IndexLife)
            {
                try { names = await FromMainServer(system, folder) ?? await FromMirror(system, folder); }
                catch (UserError) when (saved.Length > 0) { names = saved; }   // mieux vaut une liste un peu ancienne que rien
                if (names.Length > 0 && !ReferenceEquals(names, saved))
                {
                    Directory.CreateDirectory(IndexDir);
                    await File.WriteAllLinesAsync(file.FullName, names);
                }
            }
            return names.Select(name =>
            {
                var stem = Path.GetFileNameWithoutExtension(name);
                var cut = stem.IndexOf(" (", StringComparison.Ordinal);
                var title = cut > 0 ? stem[..cut] : stem;
                return new Entry(title, cut > 0 ? stem[(cut + 1)..] : "", name, NameMatch.Words(title).ToHashSet());
            }).ToList();
        }
        catch
        {
            _indexes.TryRemove(id, out _);
            throw;
        }
    }

    /// <summary>Liste du serveur Libretro ; null s'il ne répond pas ou n'a pas (ou plus) ce dossier.</summary>
    private async Task<string[]?> FromMainServer(string system, string folder)
    {
        if (MainServerDown) return null;
        try
        {
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var response = await http.GetAsync($"{Root}{Uri.EscapeDataString(system)}/{folder}/", wait.Token);
            if (!response.IsSuccessStatusCode) return null;
            var html = await response.Content.ReadAsStringAsync(wait.Token);
            var names = PngLink().Matches(html).Select(m => Uri.UnescapeDataString(WebUtility.HtmlDecode(m.Groups[1].Value))).ToArray();
            return names.Length > 0 ? names : null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return null; }
    }

    /// <summary>
    /// Même liste, lue sur GitHub ; vide si ce système ou ce dossier n'existe pas. GitHub accepte 60 listes par heure :
    /// une seule demande par dossier, et la liste est ensuite gardée deux semaines.
    /// </summary>
    private async Task<string[]> FromMirror(string system, string folder)
    {
        try
        {
            using var response = await http.GetAsync($"{MirrorApi}{Uri.EscapeDataString(Repository(system))}/git/trees/master:{folder}");
            if (response.StatusCode == HttpStatusCode.NotFound) return [];
            if (!response.IsSuccessStatusCode) throw new UserError("La bibliothèque Libretro ne répond pas pour le moment.");
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            NoteMainServerFailure();   // le dossier existe bien : c'est donc le serveur principal qui a un problème
            // Mode 120000 : lien vers une autre image de la liste, que GitHub ne suit pas.
            return doc.RootElement.GetProperty("tree").EnumerateArray()
                .Where(e => e.GetProperty("mode").GetString() != "120000")
                .Select(e => e.GetProperty("path").GetString() ?? "")
                .Where(p => p.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            Log.Error("Liste Libretro sur GitHub", e);
            throw new UserError("La bibliothèque Libretro ne répond pas pour le moment.");
        }
    }

    /* --- Recherche --- */

    /// <summary>Titres connus d'un système : ceux des jaquettes, ou des captures s'il n'y en a pas.</summary>
    private async Task<List<Entry>> Titles(string system)
    {
        var index = await Index(system, "Named_Boxarts");
        return index.Count > 0 ? index : await Index(system, "Named_Snaps");
    }

    public async Task<List<SearchHit>> Search(string query, string? system)
    {
        if (string.IsNullOrEmpty(system)) return [];
        var wanted = NameMatch.Words(query);
        if (wanted.Count == 0) return [];

        return (await Titles(system))
            .GroupBy(e => e.Base)
            .Select(g =>
            {
                var tokens = g.First().Tokens;
                var matched = wanted.Count(tokens.Contains);
                return (Title: g.Key, Matched: matched, Extra: tokens.Count - matched);
            })
            .Where(x => (double)x.Matched / wanted.Count >= 0.6)
            .OrderByDescending(x => x.Matched)
            .ThenBy(x => x.Extra)
            .Take(30)
            .Select(x => new SearchHit("libretro", system + "|" + x.Title, x.Title, "Libretro"))
            .ToList();
    }

    /// <summary>
    /// Jeu correspondant sans hésitation à une ROM : d'abord par le nom exact du fichier (les deux suivent la
    /// convention No-Intro), sinon par le titre le plus proche. Null si rien n'est assez ressemblant.
    /// </summary>
    public async Task<string?> Identify(string system, string fileStem, string name)
    {
        var entries = await Titles(system);
        var exact = FileName(fileStem);
        var same = entries.FirstOrDefault(e => string.Equals(Path.GetFileNameWithoutExtension(e.File), exact, StringComparison.OrdinalIgnoreCase));
        if (same is not null) return system + "|" + same.Base;

        var best = entries.Select(e => e.Base).Distinct()
            .Select(title => (Title: title, Score: Math.Max(NameMatch.Score(name, title), NameMatch.Score(fileStem, title))))
            .OrderByDescending(x => x.Score).ThenBy(x => x.Title.Length)
            .FirstOrDefault();
        return best.Score >= NameMatch.Accept ? system + "|" + best.Title : null;
    }

    /// <summary>Les caractères interdits dans un nom de fichier sont remplacés par « _ » dans la bibliothèque.</summary>
    private static string FileName(string stem) => string.Concat(stem.Select(c => "&*/:`<>?\\|\"".Contains(c) ? '_' : c));

    private Candidate Image(string system, (string Folder, string Kind, string Role) kind, string file, string detail)
    {
        var url = $"{Root}{Uri.EscapeDataString(system)}/{kind.Folder}/{Uri.EscapeDataString(file)}";
        return new Candidate(cache.Register(url, url), "libretro", kind.Kind, kind.Role, 0, 0, detail);
    }

    /// <summary>
    /// Sans liste disponible : la bibliothèque nomme ses images comme les ROMs, on tente donc le nom exact du fichier,
    /// puis sans la révision ni les langues. Les adresses qui n'existent pas sont écartées au téléchargement.
    /// </summary>
    public List<Candidate> Guess(string system, string fileStem, IReadOnlyCollection<string> kinds)
    {
        var lighter = Regex.Replace(fileStem, @"\s*\((Rev|v\d|En|Fr|Beta|Unl|Alt)[^)]*\)", "", RegexOptions.IgnoreCase).Trim();
        var names = new[] { fileStem, lighter }.Select(FileName).Distinct().ToList();
        return Kinds.Where(k => kinds.Contains(k.Kind)).SelectMany(k => names.Select(n => Image(system, k, n + ".png", ""))).ToList();
    }

    /// <summary>
    /// Images d'un jeu, de tous les types ou seulement de ceux demandés. Avec le nom de la ROM, sa propre région passe en premier.
    /// </summary>
    public async Task<List<Candidate>> Media(string id, string? fileStem = null, IReadOnlyCollection<string>? only = null)
    {
        var split = id.IndexOf('|');
        if (split <= 0) throw new UserError("Jeu Libretro inconnu.");
        var system = id[..split];
        var title = id[(split + 1)..];
        var lists = await Task.WhenAll(Kinds.Where(k => only is null || only.Contains(k.Kind)).Select(async kind =>
        {
            var entries = (await Index(system, kind.Folder)).Where(e => e.Base == title);
            if (fileStem is not null) entries = entries.OrderByDescending(e => Closeness(e.Detail, fileStem));
            return entries.Take(6).Select(entry => Image(system, kind, entry.File, entry.Detail));
        }));
        return lists.SelectMany(l => l).ToList();
    }

    private static int Closeness(string detail, string fileStem)
    {
        if (detail.Length > 0 && fileStem.Contains(detail, StringComparison.OrdinalIgnoreCase)) return 100;
        var regions = new[] { "USA", "Europe", "World", "France", "Japan" };
        var shared = regions.Count(r => detail.Contains(r, StringComparison.OrdinalIgnoreCase) && fileStem.Contains(r, StringComparison.OrdinalIgnoreCase));
        return shared * 10 - Array.FindIndex(regions, r => detail.Contains(r, StringComparison.OrdinalIgnoreCase)) - detail.Count(c => c == '(');
    }
}

public static class LibretroSystems
{
    private static readonly Dictionary<string, string> Map = Build(new()
    {
        ["Nintendo - Game Boy"] = ["gb"],
        ["Nintendo - Game Boy Color"] = ["gbc"],
        ["Nintendo - Game Boy Advance"] = ["gba"],
        ["Nintendo - GameCube"] = ["gc", "gamecube"],
        ["Nintendo - Nintendo 3DS"] = ["3ds", "n3ds"],
        ["Nintendo - Wii U"] = ["wiiu"],
        ["Microsoft - Xbox"] = ["xbox"],
        ["Microsoft - Xbox 360"] = ["xbox360", "x360"],
        ["Sony - PlayStation 3"] = ["ps3"],
        ["Sony - PlayStation Vita"] = ["psvita", "vita"],
        ["Nintendo - Nintendo 64"] = ["n64"],
        ["Nintendo - Nintendo 64DD"] = ["n64dd"],
        ["Nintendo - Nintendo DS"] = ["nds"],
        ["Nintendo - Nintendo Entertainment System"] = ["nes", "famicom"],
        ["Nintendo - Family Computer Disk System"] = ["fds"],
        ["Nintendo - Pokemon Mini"] = ["pokemini"],
        ["Nintendo - Satellaview"] = ["satellaview"],
        ["Nintendo - Sufami Turbo"] = ["sufami"],
        ["Nintendo - Super Nintendo Entertainment System"] = ["snes", "sfc", "snes-msu1", "snesmsu1"],
        ["Nintendo - Virtual Boy"] = ["virtualboy", "vb"],
        ["Nintendo - Wii"] = ["wii"],
        ["Sega - 32X"] = ["sega32x", "32x"],
        ["Sega - Dreamcast"] = ["dreamcast", "dc"],
        ["Sega - Game Gear"] = ["gamegear", "gg"],
        ["Sega - Master System - Mark III"] = ["mastersystem", "sms"],
        ["Sega - Mega-CD - Sega CD"] = ["segacd", "megacd"],
        ["Sega - Mega Drive - Genesis"] = ["megadrive", "genesis"],
        ["Sega - Naomi"] = ["naomi"],
        ["Sega - SG-1000"] = ["sg-1000", "sg1000"],
        ["Sega - Saturn"] = ["saturn"],
        ["Sony - PlayStation"] = ["psx", "ps1", "playstation"],
        ["Sony - PlayStation 2"] = ["ps2"],
        ["Sony - PlayStation Portable"] = ["psp"],
        ["NEC - PC Engine - TurboGrafx 16"] = ["pcengine", "tg16"],
        ["NEC - PC Engine CD - TurboGrafx-CD"] = ["pcenginecd", "tg16cd"],
        ["NEC - PC Engine SuperGrafx"] = ["supergrafx", "sgfx"],
        ["NEC - PC-FX"] = ["pcfx"],
        ["SNK - Neo Geo"] = ["neogeo"],
        ["SNK - Neo Geo CD"] = ["neogeocd"],
        ["SNK - Neo Geo Pocket"] = ["ngp"],
        ["SNK - Neo Geo Pocket Color"] = ["ngpc"],
        ["FBNeo - Arcade Games"] = ["fbneo", "fba", "arcade", "cps1", "cps2", "cps3"],
        ["MAME"] = ["mame", "mame2003", "mame2010"],
        ["Atomiswave"] = ["atomiswave"],
        ["Bandai - WonderSwan"] = ["wonderswan", "wswan"],
        ["Bandai - WonderSwan Color"] = ["wonderswancolor", "wswanc"],
        ["Atari - 2600"] = ["atari2600"],
        ["Atari - 5200"] = ["atari5200"],
        ["Atari - 7800"] = ["atari7800"],
        ["Atari - Jaguar"] = ["atarijaguar", "jaguar"],
        ["Atari - Lynx"] = ["atarilynx", "lynx"],
        ["Atari - ST"] = ["atarist"],
        ["Commodore - 64"] = ["c64"],
        ["Commodore - Amiga"] = ["amiga", "amiga500"],
        ["Amstrad - CPC"] = ["amstradcpc", "cpc"],
        ["Microsoft - MSX"] = ["msx", "msx1"],
        ["Microsoft - MSX2"] = ["msx2"],
        ["Sinclair - ZX Spectrum"] = ["zxspectrum", "zx"],
        ["Sinclair - ZX 81"] = ["zx81"],
        ["Sharp - X68000"] = ["x68000"],
        ["GCE - Vectrex"] = ["vectrex"],
        ["Coleco - ColecoVision"] = ["colecovision", "coleco"],
        ["Mattel - Intellivision"] = ["intellivision"],
        ["The 3DO Company - 3DO"] = ["3do"],
        ["ScummVM"] = ["scummvm"],
        ["DOS"] = ["dos", "pc"],
        ["TIC-80"] = ["tic80"],
        ["Handheld Electronic Game"] = ["gameandwatch", "gw"],
    });

    public static IEnumerable<string> Names => Map.Values.Distinct().OrderBy(n => n);

    private static Dictionary<string, string> Build(Dictionary<string, string[]> source) =>
        source.SelectMany(kv => kv.Value.Select(f => (Folder: f, System: kv.Key)))
            .ToDictionary(x => x.Folder, x => x.System);

    public static string? ForFolder(string folder) => Map.GetValueOrDefault(folder.ToLowerInvariant());
}

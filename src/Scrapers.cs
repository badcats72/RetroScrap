using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RetroScrap;

public sealed record SearchHit(string Source, string Id, string Name, string Detail);

public sealed record Candidate(string Key, string Source, string Kind, string Role, int Width, int Height, string Detail)
{
    /// <summary>Vidéos : titre, durée (« 1:05 ») et adresse lisible directement par le navigateur pour l'aperçu.</summary>
    public string Title { get; init; } = "";
    public string Length { get; init; } = "";
    public string Preview { get; init; } = "";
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
            using var input = new MemoryStream(data);
            using var picture = Image.FromStream(input, false, false);
            return (picture.Width, picture.Height);
        }
        catch (ArgumentException)
        {
            return (0, 0);
        }
    }

    /// <summary>Réduit les grandes images pour économiser la carte SD, en gardant la transparence.</summary>
    public static (byte[] Data, string Ext) Prepare(byte[] data, int maxWidth)
    {
        var format = Sniff(data);
        if (format is not ("png" or "jpg"))
            throw new UserError("Format d'image non pris en charge par la console : {0}", format ?? "?");

        using var input = new MemoryStream(data);
        using var source = new Bitmap(input);
        var hasAlpha = Image.IsAlphaPixelFormat(source.PixelFormat);
        var tooWide = maxWidth > 0 && source.Width > maxWidth;
        var heavyOpaquePng = format == "png" && !hasAlpha && data.Length > 400_000;
        if (!tooWide && !heavyOpaquePng) return (data, format);

        var width = tooWide ? maxWidth : source.Width;
        var height = Math.Max(1, (int)Math.Round(source.Height * (double)width / source.Width));
        using var target = new Bitmap(width, height, hasAlpha ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(target))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.DrawImage(source, 0, 0, width, height);
        }

        using var output = new MemoryStream();
        if (hasAlpha)
        {
            target.Save(output, ImageFormat.Png);
            return (output.ToArray(), "png");
        }
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var quality = new EncoderParameters(1);
        quality.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
        target.Save(output, codec, quality);
        return (output.ToArray(), "jpg");
    }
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

    /// <summary>Complète le format des images de la case Image et écarte celles qui n'existent pas.</summary>
    public async Task<List<Candidate>> WithSizes(List<Candidate> list)
    {
        var measured = await Task.WhenAll(list.Select(async candidate =>
        {
            if (candidate.Width > 0 || candidate.Role != "image") return candidate;
            try
            {
                var (width, height) = ImageTool.Size(await Get(candidate.Key, false));
                return candidate with { Width = width, Height = height };
            }
            catch (UserError)
            {
                return null;
            }
        }));
        return measured.OfType<Candidate>().ToList();
    }

    private async Task<byte[]> Download(string url)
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

    public async Task<List<Candidate>> Media(string gameId)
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

        var results = await Task.WhenAll(
            Safe($"heroes/game/{id}{pictures}", "Hero", "image"),
            Safe($"logos/game/{id}{transparent}", "Logo", "marquee"),
            Safe($"grids/game/{id}{pictures}", "Grille", GridRole),
            Safe($"icons/game/{id}{transparent}", "Icône", "thumbnail"));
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

        using var doc = await Get($"https://store.steampowered.com/api/appdetails?l={Tr.SteamLanguage}&appids={appId}");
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
        var french = Get($"https://store.steampowered.com/api/appdetails?l={Tr.SteamLanguage}&appids={appId}");
        var english = Get($"https://store.steampowered.com/api/appdetails?l=english&filters=release_date&appids={appId}");
        using var fr = await french;
        using var en = await english;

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

    public async Task<List<Candidate>> Videos(string query)
    {
        var words = new string(query.Select(ch => char.IsLetterOrDigit(ch) ? ch : ' ').ToArray()).Trim();
        if (words.Length == 0) return [];

        // D'abord les titres qui parlent de bande-annonce, puis le reste.
        var trailers = Search($"title:({words}) AND mediatype:movies AND (title:trailer OR title:teaser OR title:promo OR title:annonce OR title:intro)", 15);
        var others = Search($"title:({words}) AND mediatype:movies", 20);
        var docs = (await trailers).Concat(await others).DistinctBy(d => d.Id).Take(25).ToList();

        var lists = await Task.WhenAll(docs.Select(d => Files(d.Id, d.Title)));
        return lists.SelectMany(l => l)
            .OrderByDescending(c => TrailerWords.Any(w => c.Title.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .Take(30)
            .ToList();
    }

    private async Task<List<(string Id, string Title)>> Search(string query, int rows)
    {
        using var found = await Get($"https://archive.org/advancedsearch.php?q={Uri.EscapeDataString(query)}&fl[]=identifier&fl[]=title&rows={rows}&output=json");
        if (found is null || !found.RootElement.TryGetProperty("response", out var response)) return [];
        return response.GetProperty("docs").EnumerateArray()
            .Select(d => (Id: d.GetProperty("identifier").GetString() ?? "", Title: d.TryGetProperty("title", out var t) ? t.ToString() : ""))
            .Where(d => d.Id.Length > 0)
            .ToList();
    }

    private async Task<List<Candidate>> Files(string id, string title)
    {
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
                { Title = title, Length = length, Preview = url };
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

/// <summary>Descriptions tirées de Wikipédia et dates de sortie tirées de Wikidata (sans compte).</summary>
public sealed class WikipediaClient(HttpClient http)
{
    public async Task<List<InfoSuggestion>> Search(string query)
    {
        // Wikipédia dans la langue de l'interface, puis en anglais si rien n'est trouvé.
        var lang = Tr.Lang;
        var results = await Search(query, lang, Tr.WikipediaHint(lang));
        return results.Count > 0 || lang == "en" ? results : await Search(query, "en", Tr.WikipediaHint("en"));
    }

    private async Task<List<InfoSuggestion>> Search(string query, string lang, string hint)
    {
        using var found = await Get($"https://{lang}.wikipedia.org/w/api.php?action=query&list=search&format=json&srnamespace=0&srlimit=3&srsearch="
            + Uri.EscapeDataString($"{query} {hint}"));
        if (found is null || !found.RootElement.TryGetProperty("query", out var q)) return [];

        var titles = q.GetProperty("search").EnumerateArray().Select(s => s.GetProperty("title").GetString() ?? "").ToList();
        var pages = await Task.WhenAll(titles.Select(t => Summary(lang, t)));
        return pages.OfType<InfoSuggestion>().ToList();
    }

    private async Task<InfoSuggestion?> Summary(string lang, string title)
    {
        using var page = await Get($"https://{lang}.wikipedia.org/api/rest_v1/page/summary/" + Uri.EscapeDataString(title.Replace(' ', '_')));
        if (page is null) return null;
        var root = page.RootElement;
        if (root.TryGetProperty("type", out var type) && type.GetString() != "standard") return null;
        var extract = root.TryGetProperty("extract", out var e) ? e.GetString() ?? "" : "";
        if (extract.Length == 0) return null;
        var item = root.TryGetProperty("wikibase_item", out var w) ? w.GetString() ?? "" : "";
        var source = lang == Tr.Lang ? "wikipedia" : "wikipedia-en";
        return new InfoSuggestion(source, root.GetProperty("title").GetString() ?? title, extract.Trim(), await ReleaseDate(item));
    }

    /// <summary>Date de publication la plus ancienne (propriété P577) ; jour 01 si seuls le mois ou l'année sont connus.</summary>
    private async Task<string> ReleaseDate(string item)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(item, @"^Q\d+$")) return "";
        using var claims = await Get($"https://www.wikidata.org/w/api.php?action=wbgetclaims&format=json&property=P577&entity={item}");
        if (claims is null || !claims.RootElement.TryGetProperty("claims", out var all) || !all.TryGetProperty("P577", out var list)) return "";

        var dates = new List<string>();
        foreach (var claim in list.EnumerateArray())
        {
            if (!claim.GetProperty("mainsnak").TryGetProperty("datavalue", out var value)) continue;
            var time = value.GetProperty("value").GetProperty("time").GetString() ?? "";
            var precision = value.GetProperty("value").GetProperty("precision").GetInt32();
            var m = System.Text.RegularExpressions.Regex.Match(time, @"^\+(\d{4})-(\d{2})-(\d{2})");
            if (!m.Success || precision < 9) continue;
            var month = precision >= 10 && m.Groups[2].Value != "00" ? m.Groups[2].Value : "01";
            var day = precision >= 11 && m.Groups[3].Value != "00" ? m.Groups[3].Value : "01";
            dates.Add($"{m.Groups[1].Value}-{month}-{day}");
        }
        return dates.Order(StringComparer.Ordinal).FirstOrDefault() ?? "";
    }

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
            throw new UserError("Wikipédia ne répond pas pour le moment.");
        }
    }
}

/// <summary>Bibliothèque publique de vignettes de RetroArch, classée par système.</summary>
public sealed partial class LibretroClient(HttpClient http, MediaCache cache)
{
    private const string Root = "https://thumbnails.libretro.com/";
    private static readonly (string Folder, string Kind, string Role)[] Kinds =
    [
        ("Named_Titles", "Écran titre", "image"),
        ("Named_Logos", "Logo", "marquee"),
        ("Named_Snaps", "Capture", "image"),
        ("Named_Boxarts", "Jaquette", "thumbnail"),
    ];

    private sealed record Entry(string Base, string Detail, string Href, string[] Tokens);

    private readonly ConcurrentDictionary<string, Lazy<Task<List<Entry>>>> _indexes = new();

    [GeneratedRegex(@"href=""([^""?/][^""]*\.png)""", RegexOptions.IgnoreCase)]
    private static partial Regex PngLink();

    private Task<List<Entry>> Index(string system, string folder)
    {
        var id = system + "/" + folder;
        return _indexes.GetOrAdd(id, _ => new Lazy<Task<List<Entry>>>(() => Load(id))).Value;
    }

    private async Task<List<Entry>> Load(string id)
    {
        try
        {
            var url = Root + string.Join('/', id.Split('/').Select(Uri.EscapeDataString)) + "/";
            using var response = await http.GetAsync(url);
            if (!response.IsSuccessStatusCode) return [];
            var html = await response.Content.ReadAsStringAsync();
            return PngLink().Matches(html).Select(m =>
            {
                var href = WebUtility.HtmlDecode(m.Groups[1].Value);
                var name = Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(href));
                var cut = name.IndexOf(" (", StringComparison.Ordinal);
                var title = cut > 0 ? name[..cut] : name;
                return new Entry(title, cut > 0 ? name[(cut + 1)..] : "", href, Tokens(title));
            }).ToList();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            _indexes.TryRemove(id, out _);
            throw new UserError("La bibliothèque Libretro ne répond pas pour le moment.");
        }
    }

    private static string[] Tokens(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var plain = new StringBuilder();
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            plain.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }
        return plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    public async Task<List<SearchHit>> Search(string query, string? system)
    {
        if (string.IsNullOrEmpty(system)) return [];
        var wanted = Tokens(query);
        if (wanted.Length == 0) return [];

        var index = await Index(system, "Named_Boxarts");
        if (index.Count == 0) index = await Index(system, "Named_Snaps");

        return index
            .GroupBy(e => e.Base)
            .Select(g =>
            {
                var tokens = g.First().Tokens;
                var matched = wanted.Count(w => tokens.Contains(w));
                return (Title: g.Key, Matched: matched, Extra: tokens.Length - matched);
            })
            .Where(x => (double)x.Matched / wanted.Length >= 0.6)
            .OrderByDescending(x => x.Matched)
            .ThenBy(x => x.Extra)
            .Take(30)
            .Select(x => new SearchHit("libretro", system + "|" + x.Title, x.Title, "Libretro"))
            .ToList();
    }

    public async Task<List<Candidate>> Media(string id)
    {
        var split = id.IndexOf('|');
        if (split <= 0) throw new UserError("Jeu Libretro inconnu.");
        var system = id[..split];
        var title = id[(split + 1)..];
        var list = new List<Candidate>();
        foreach (var (folder, kind, role) in Kinds)
        {
            var escaped = Uri.EscapeDataString(system) + "/" + folder + "/";
            foreach (var entry in (await Index(system, folder)).Where(e => e.Base == title).Take(6))
            {
                var url = Root + escaped + entry.Href;
                list.Add(new Candidate(cache.Register(url, url), "libretro", kind, role, 0, 0, entry.Detail));
            }
        }
        return list;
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
        ["Nintendo - Nintendo 3DS"] = ["3ds"],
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

using Android.Content;
using Android.Media;
using Application = Android.App.Application;
using Environment = Android.OS.Environment;

namespace RetroScrap;

/// <summary>
/// Fichiers enregistrés dans le dossier Téléchargements de l'appareil. Une page web ne sait pas le faire dans une application Android :
/// l'application demande donc elle-même le fichier à son serveur interne, et la page suit l'avancement avec <see cref="News"/>.
/// </summary>
internal static class Downloads
{
    // Seules ces adresses donnent un fichier à enregistrer.
    private static readonly string[] Sources = ["/api/files/raw?", "/api/saves/download?", "/api/log/file"];

    private static readonly HttpClient Http = new(new SocketsHttpHandler { UseCookies = false, UseProxy = false }) { Timeout = Timeout.InfiniteTimeSpan };
    private static readonly Dictionary<int, Download> All = [];
    private static int _last;

    private sealed class Download(string name)
    {
        public string Name { get; set; } = name;
        public string State { get; set; } = "running";
        public long Received { get; set; }
        public long Total { get; set; }
        public CancellationTokenSource Stop { get; } = new();
    }

    public static void Start(string address, string name)
    {
        if (!Sources.Any(address.StartsWith)) throw new UserError("Cette action n'est pas disponible sur Android.");
        // Une carte Linux accepte dans les noms des caractères que la mémoire d'Android refuse.
        name = string.Concat(Path.GetFileName(name).Select(c => c < ' ' || "\"*:<>?|\\".Contains(c) ? '_' : c)).Trim();
        var download = new Download(name.Length > 0 ? name : "RetroScrap");
        lock (All) All[++_last] = download;
        _ = Task.Run(() => Run(download, address));
    }

    private static async Task Run(Download download, string address)
    {
        string? part = null;
        var state = "failed";
        try
        {
#pragma warning disable CA1422 // toujours le bon dossier, et une application peut y écrire sans autorisation
            var folder = Environment.GetExternalStoragePublicDirectory(Environment.DirectoryDownloads)!.AbsolutePath;
#pragma warning restore CA1422
            Directory.CreateDirectory(folder);
            using var request = new HttpRequestMessage(HttpMethod.Get, Server.Url.TrimEnd('/') + address);
            request.Headers.Add("Cookie", "rs=" + Server.Token);
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, download.Stop.Token);
            response.EnsureSuccessStatusCode();
            download.Total = response.Content.Headers.ContentLength ?? 0;

            // Un nom provisoire : un fichier coupé en route ne doit pas passer pour un fichier complet.
            part = Path.Combine(folder, $"{download.Name}.{Guid.NewGuid():N}.part");
            await using (var input = await response.Content.ReadAsStreamAsync(download.Stop.Token))
            await using (var output = File.Create(part))
            {
                var buffer = new byte[1 << 17];
                for (int read; (read = await input.ReadAsync(buffer, download.Stop.Token)) > 0; download.Received += read)
                    await output.WriteAsync(buffer.AsMemory(0, read), download.Stop.Token);
            }

            var target = Free(folder, download.Name);
            File.Move(part, target);
            part = null;
            download.Name = Path.GetFileName(target);
            MediaScannerConnection.ScanFile(Application.Context, [target], null, null);   // visible aussitôt dans l'application Fichiers
            state = "done";
        }
        catch (OperationCanceledException) when (download.Stop.IsCancellationRequested) { state = "cancelled"; }
        catch (Exception e) { Log.Error("Téléchargement", e); }
        if (part is not null) try { File.Delete(part); } catch (IOException) { }
        download.State = state;
    }

    /// <summary>« jeu.zip », ou « jeu (1).zip » si le premier existe déjà.</summary>
    private static string Free(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        for (var i = 1; File.Exists(path) || Directory.Exists(path); i++)
            path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        return path;
    }

    /// <summary>Où en est chaque téléchargement. Ceux qui sont finis ne sont annoncés qu'une fois.</summary>
    public static object News()
    {
        lock (All)
        {
            var news = All.Select(d => (Id: d.Key, d.Value.State, d.Value.Name, d.Value.Received, d.Value.Total)).ToList();
            foreach (var done in news.Where(d => d.State != "running")) All.Remove(done.Id);
            return news.Select(d => (object)new { id = d.Id, name = d.Name, state = d.State, received = d.Received, total = d.Total }).ToList();
        }
    }

    public static void Cancel(int id) { lock (All) if (All.TryGetValue(id, out var download)) download.Stop.Cancel(); }

    public static void Show()
    {
        try { Platform.Start(new Intent(Android.App.DownloadManager.ActionViewDownloads)); }
        catch (ActivityNotFoundException) { throw new UserError("Ouvre le dossier « Download » avec l'application Fichiers de ton appareil."); }
    }
}

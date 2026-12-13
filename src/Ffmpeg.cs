using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

namespace RetroScrap;

/// <summary>
/// Trouve ffmpeg (nécessaire pour les extraits vidéo) et sait l'installer à la demande.
/// RetroScrap ne le fournit pas : on télécharge la version officielle « essentials » de gyan.dev,
/// dont l'empreinte SHA-256 est vérifiée, puis seul ffmpeg.exe est gardé dans %LOCALAPPDATA%\RetroScrap\tools.
/// </summary>
public static class Ffmpeg
{
    public const string DownloadUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";
    public const string HashUrl = DownloadUrl + ".sha256";
    public const string HomePage = "https://www.gyan.dev/ffmpeg/builds/";

    public static string InstallDir { get; } = Path.Combine(AppPaths.LocalDir, "tools");

    private static readonly object Gate = new();
    private static string? _path;
    private static bool _searched;
    private static InstallState _state = new("idle", 0, 0, "");

    public sealed record InstallState(string Step, long Done, long Total, string Error);

    /// <summary>Chemin de ffmpeg.exe, ou null s'il n'est nulle part.</summary>
    public static string? Location
    {
        get
        {
            lock (Gate)
            {
                if (!_searched || (_path is not null && !File.Exists(_path))) { _path = Locate(); _searched = true; }
                return _path;
            }
        }
    }

    public static void Refresh() { lock (Gate) _searched = false; }

    private static string? Locate()
    {
        var places = new List<string>();
        // 1. À côté de l'application (et dans publish\tools pendant le développement).
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var level = 0; dir is not null && level < 6; level++, dir = dir.Parent)
        {
            places.Add(Path.Combine(dir.FullName, "tools", "ffmpeg.exe"));
            places.Add(Path.Combine(dir.FullName, "publish", "tools", "ffmpeg.exe"));
        }
        // 2. Installé par RetroScrap.
        places.Add(Path.Combine(InstallDir, "ffmpeg.exe"));
        // 3. Déjà présent sur le PC (winget, Chocolatey, Scoop, installation à la main…).
        // Le PATH du registre est relu : une installation faite pendant que RetroScrap est ouvert (winget…) est vue sans redémarrer.
        var path = string.Join(';',
            Environment.GetEnvironmentVariable("PATH") ?? "",
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) ?? "",
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine) ?? "",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links"));
        foreach (var entry in Environment.ExpandEnvironmentVariables(path).Split(';', StringSplitOptions.RemoveEmptyEntries).Distinct())
        {
            try { places.Add(Path.Combine(entry.Trim().Trim('"'), "ffmpeg.exe")); } catch (ArgumentException) { }
        }
        return places.FirstOrDefault(File.Exists);
    }

    public static object Status()
    {
        var path = Location;
        InstallState state;
        lock (Gate) state = _state;
        return new
        {
            found = path is not null,
            path,
            version = path is null ? null : Version(path),
            install = state,
            homePage = HomePage,
        };
    }

    private static string? _versionFor;
    private static string? _version;

    private static string? Version(string path)
    {
        lock (Gate) { if (_versionFor == path) return _version; }
        string? version = null;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path, "-version")
            { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            var line = process?.StandardOutput.ReadLine() ?? "";
            process?.WaitForExit(5000);
            // « ffmpeg version 9.1-essentials_build-www.gyan.dev Copyright… »
            var parts = line.Split(' ');
            version = parts.Length > 2 && parts[0] == "ffmpeg" ? parts[2].Split('-')[0] : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        lock (Gate) { _versionFor = path; _version = version; }
        return version;
    }

    /// <summary>Lance l'installation en arrière-plan ; l'avancement se lit avec <see cref="Status"/>.</summary>
    public static void StartInstall(HttpClient http)
    {
        lock (Gate)
        {
            if (_state.Step is "download" or "verify" or "extract") return;
            _state = new InstallState("download", 0, 0, "");
        }
        _ = Task.Run(async () =>
        {
            try
            {
                await Install(http);
                Refresh();
                lock (Gate) _state = new InstallState("done", 0, 0, "");
            }
            catch (Exception e)
            {
                Log.Error("Installation de ffmpeg", e);
                var message = e is UserError ? e.Message : Tr.F("Erreur inattendue : {0} — {1}", e.GetType().Name, e.Message);
                lock (Gate) _state = new InstallState("failed", 0, 0, message);
            }
        });
    }

    private static void SetState(string step, long done, long total)
    {
        lock (Gate) _state = new InstallState(step, done, total, "");
    }

    private static async Task Install(HttpClient http)
    {
        Directory.CreateDirectory(InstallDir);
        var zip = Path.Combine(InstallDir, "ffmpeg-download.zip");
        try
        {
            string expected;
            try { expected = (await http.GetStringAsync(HashUrl)).Trim().Split(' ', '\n')[0].ToLowerInvariant(); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                throw new UserError("Impossible de joindre gyan.dev pour télécharger ffmpeg. Vérifie la connexion Internet, ou installe ffmpeg toi-même.");
            }
            if (expected.Length != 64 || !expected.All(Uri.IsHexDigit))
                throw new UserError("Réponse inattendue de gyan.dev. Installe ffmpeg toi-même.");

            // Téléchargement en flux : le fichier fait environ 120 Mo.
            using (var request = new HttpRequestMessage(HttpMethod.Get, DownloadUrl))
            using (var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(20)))
            {
                HttpResponseMessage response;
                try { response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel.Token); }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
                {
                    throw new UserError("Impossible de joindre gyan.dev pour télécharger ffmpeg. Vérifie la connexion Internet, ou installe ffmpeg toi-même.");
                }
                using (response)
                {
                    if (!response.IsSuccessStatusCode)
                        throw new UserError("gyan.dev a refusé le téléchargement ({0}). Réessaie plus tard, ou installe ffmpeg toi-même.", (int)response.StatusCode);
                    var total = response.Content.Headers.ContentLength ?? 0;
                    await using var source = await response.Content.ReadAsStreamAsync(cancel.Token);
                    await using var file = File.Create(zip);
                    var buffer = new byte[1 << 16];
                    long done = 0;
                    int read;
                    try
                    {
                        while ((read = await source.ReadAsync(buffer, cancel.Token)) > 0)
                        {
                            await file.WriteAsync(buffer.AsMemory(0, read), cancel.Token);
                            done += read;
                            SetState("download", done, total);
                        }
                    }
                    catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
                    {
                        throw new UserError("Le téléchargement de ffmpeg s'est interrompu. Réessaie.");
                    }
                }
            }

            SetState("verify", 0, 0);
            string actual;
            await using (var file = File.OpenRead(zip)) actual = Convert.ToHexString(await SHA256.HashDataAsync(file)).ToLowerInvariant();
            if (actual != expected) throw new UserError("Le fichier téléchargé est abîmé (empreinte différente). Réessaie.");

            SetState("extract", 0, 0);
            using (var archive = ZipFile.OpenRead(zip))
            {
                var entry = archive.Entries.FirstOrDefault(e => e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                    ?? throw new UserError("ffmpeg.exe est absent de l'archive téléchargée. Installe ffmpeg toi-même.");
                var target = Path.Combine(InstallDir, "ffmpeg.exe");
                var tmp = target + ".tmp";
                entry.ExtractToFile(tmp, true);
                File.Move(tmp, target, true);
            }
        }
        finally
        {
            try { File.Delete(zip); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}

using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace RetroScrap;

/// <summary>
/// Mises à jour de RetroScrap, depuis les versions publiées sur GitHub.
/// Un programme ne peut pas se remplacer pendant qu'il tourne : la nouvelle version, téléchargée et vérifiée dans un dossier à part,
/// est lancée avec --install-over. Elle attend la fermeture de l'ancienne, prend sa place, puis la relance.
/// Tant que le remplacement n'a pas réussi, l'ancien fichier reste intact.
/// </summary>
public static class Updater
{
    private const string Repository = "https://github.com/badcats72/RetroScrap";
    public const string HomePage = Repository + "/releases/latest";
    private const string AssetName = "RetroScrap.exe";

#if UPDATE_TEST
    // Version de test seulement (jamais publiée) : une fausse page de versions sur ce PC.
    private static readonly string Feed = Environment.GetEnvironmentVariable("RETROSCRAP_UPDATE_FEED") ?? "http://127.0.0.1:1/";
    private static readonly string Files = new Uri(new Uri(Feed), "/").ToString();
#else
    private const string Feed = "https://api.github.com/repos/badcats72/RetroScrap/releases/latest";
    private const string Files = Repository + "/releases/download/";
#endif

    private sealed record Release(string Version, string Url, long Size, string Sha256);

    private static readonly object Gate = new();
    private static readonly string Dir = Path.Combine(AppPaths.LocalDir, "update");
    private static readonly string NewExe = Path.Combine(Dir, AssetName);
    private static Release? _latest;
    private static bool _checked;
    private static Ffmpeg.InstallState _state = new("idle", 0, 0, "");

    /// <summary>Demande la fermeture de la fenêtre ; absent quand l'application tourne sans fenêtre.</summary>
    public static Action? CloseWindow { get; set; }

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
                automatic = available && _latest!.Sha256.Length == 64 && CloseWindow is not null && FolderWritable.Value,
                justUpdated = JustUpdated, page = HomePage, step = _state.Step, done = _state.Done, total = _state.Total, error = _state.Error,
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

    private static Release Read(JsonElement release)
    {
        var version = release.GetProperty("tag_name").GetString()!.TrimStart('v', 'V');
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != AssetName) continue;
            var url = asset.GetProperty("browser_download_url").GetString() ?? "";
            var digest = asset.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString()! : "";
            var sha = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..] : "";
            // Seulement un fichier du dépôt de RetroScrap, dont l'empreinte est connue ; sinon on renvoie vers la page.
            if (url.StartsWith(Files, StringComparison.Ordinal) && sha.Length == 64) return new Release(version, url, asset.GetProperty("size").GetInt64(), sha);
        }
        return new Release(version, "", 0, "");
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
            await using var file = File.Create(NewExe);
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
        if (!IsRetroScrap(NewExe)) throw new UserError("Le fichier téléchargé n'est pas RetroScrap : il n'a pas été installé.");
    }

    /// <summary>Lecture depuis Internet : une coupure n'est pas confondue avec un problème de disque.</summary>
    private static async Task<int> Receive(Stream source, byte[] buffer, CancellationToken cancel)
    {
        try { return await source.ReadAsync(buffer, cancel); }
        catch (IOException e) { throw new HttpRequestException(e.Message, e); }
    }

    private static bool Intact(string sha256)
    {
        try
        {
            using var file = File.OpenRead(NewExe);
            return Convert.ToHexString(SHA256.HashData(file)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool IsRetroScrap(string file) => File.Exists(file) && FileVersionInfo.GetVersionInfo(file).ProductName == "RetroScrap";

    // --- Remplacement ---

    private static string CurrentExe => Environment.ProcessPath ?? "";

    /// <summary>Programme portable : on ne peut le remplacer que si son dossier est modifiable (pas dans Program Files, par exemple).</summary>
    private static readonly Lazy<bool> FolderWritable = new(() =>
    {
        // Compilation de développement (plusieurs fichiers) : remplacer le seul exe la casserait.
#pragma warning disable IL3000
        if (typeof(Updater).Assembly.Location.Length > 0) return false;
#pragma warning restore IL3000
        try
        {
            var probe = Path.Combine(Path.GetDirectoryName(CurrentExe)!, $".retroscrap-{Guid.NewGuid():N}.tmp");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    });

    private static string Signal(int process) => $"RetroScrap-update-{process}";

    /// <summary>Lance la nouvelle version, attend qu'elle réponde, puis ferme celle-ci. Si elle ne démarre pas, rien ne change.</summary>
    public static void Restart(bool busy)
    {
        if (busy) throw new UserError("Un transfert ou un scrap automatique est en cours. Attends qu'il se termine, puis réessaie.");
        Action close;
        string expected;
        lock (Gate)
        {
            if (_state.Step != "ready" || CloseWindow is null) throw new UserError("La mise à jour n'est pas encore téléchargée.");
            close = CloseWindow;
            expected = _latest!.Sha256;
            _state = _state with { Step = "restart" };
        }

        // Le fichier a pu changer depuis le téléchargement (antivirus, nettoyage) : Windows afficherait une erreur obscure en le lançant.
        if (!Intact(expected))
        {
            DeleteDownload();
            var damaged = new UserError("Le fichier téléchargé est abîmé (empreinte différente). Réessaie.");
            Set("failed", error: damaged.Message);
            throw damaged;
        }

        using var alive = new EventWaitHandle(false, EventResetMode.ManualReset, Signal(Environment.ProcessId));
        var start = new ProcessStartInfo(NewExe) { UseShellExecute = false, WorkingDirectory = Dir };
        foreach (var argument in new[] { "--install-over", CurrentExe, "--wait", Environment.ProcessId.ToString(), "--lang", Tr.Lang }) start.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(start)!;
            var answered = false;
            // Le premier lancement peut être lent : l'antivirus analyse le nouveau fichier.
            for (var i = 0; i < 240 && !answered && !process.HasExited; i++) answered = alive.WaitOne(250);
            if (!answered)
            {
                if (!process.HasExited) process.Kill();
                throw new InvalidOperationException("la nouvelle version n'a pas répondu");
            }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("Mise à jour", e);
            var error = new UserError("La nouvelle version n'a pas démarré, peut-être à cause de l'antivirus. Rien n'a changé : tu peux continuer avec celle-ci.");
            Set("failed", error: error.Message);
            throw error;
        }
        Log.Info("Mise à jour prête : fermeture pour laisser la place à la nouvelle version");
        _ = Task.Delay(300).ContinueWith(_ => close());   // le temps que la page reçoive la réponse
    }

    /// <summary>Exécuté par la nouvelle version, depuis son dossier de téléchargement. Renvoie le code de sortie.</summary>
    public static int InstallOver(string target, string? oldProcess, string? lang)
    {
        if (lang is not null) Tr.Lang = lang;
        // Cette option ne doit pouvoir remplacer que RetroScrap.
        if (!Path.IsPathFullyQualified(target) || !IsRetroScrap(target) || Path.GetFullPath(target).Equals(CurrentExe, StringComparison.OrdinalIgnoreCase)) return 2;

        if (int.TryParse(oldProcess, out var id))
        {
            Process? old = null;
            try { old = Process.GetProcessById(id); } catch (ArgumentException) { }   // déjà fermée
            if (EventWaitHandle.TryOpenExisting(Signal(id), out var alive)) using (alive) alive.Set();
            // Une copie vers la console en cours d'écriture peut retarder la fermeture d'une minute.
            using (old)
                if (old is not null && !old.WaitForExit(TimeSpan.FromMinutes(2))) { Log.Info("Mise à jour abandonnée : l'ancienne version est restée ouverte"); return 3; }
        }

        var installed = false;
        var temp = target + ".new";
        for (var attempt = 0; attempt < 40 && !installed; attempt++)
        {
            try
            {
                File.Copy(CurrentExe, temp, true);
                File.Move(temp, target, true);   // d'un seul coup : jamais de fichier à moitié écrit
                installed = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Fichier retenu un instant par Windows ou l'antivirus.
                if (attempt == 39) Log.Error("Mise à jour : remplacement impossible", e);
                Thread.Sleep(250);
            }
        }
        if (installed) Log.Info($"Mise à jour installée : {AppInfo.Version}");
        else
        {
            try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            MessageBox.Show(Tr.F("La mise à jour n'a pas pu remplacer ce fichier :\n{0}\n\nTa version actuelle est toujours là et va se rouvrir. Tu peux aussi télécharger la nouvelle à la main :\n{1}", target, HomePage),
                "RetroScrap", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        var start = new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target)! };
        if (installed) start.ArgumentList.Add("--updated");
        Process.Start(start)?.Dispose();
        return installed ? 0 : 1;
    }

    /// <summary>Au démarrage : retire le fichier téléchargé par une mise à jour (il peut finir de se fermer).</summary>
    public static async Task CleanUp()
    {
        for (var i = 0; i < 20 && Directory.Exists(Dir) && !DeleteDownload(); i++) await Task.Delay(500);
    }

    private static bool DeleteDownload()
    {
        try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

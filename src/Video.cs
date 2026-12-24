using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace RetroScrap;

public sealed record PreparedVideo(byte[] Data, string Crop);

/// <summary>Découpe et compresse les vidéos de présentation avec ffmpeg (rangé dans tools\ à côté de l'application).</summary>
public static partial class VideoTool
{
    public const int MaxSeconds = 30;
    public const int Width = 480;



    /// <summary>Vérifie qu'une vidéo préparée est bien un MP4 avant de l'envoyer sur la console.</summary>
    public static (byte[] Data, string Ext) Check(byte[] data) =>
        ImageTool.Sniff(data) == "mp4" ? (data, "mp4") : throw new UserError("Cette vidéo n'est pas prête : prépare-la d'abord.");

    private static string Num(double value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Produit un MP4 H.264 léger (480 px de large, 30 i/s, son AAC) à partir d'une adresse (y compris un flux HLS Steam)
    /// ou d'un fichier local, en retirant si demandé les bandes noires ou gris foncé.
    /// </summary>
    public static async Task<PreparedVideo> Make(string input, double start, double duration, bool cropBars, CancellationToken stop = default)
    {
        var ffmpeg = Require();
        start = Math.Max(0, start);
        duration = Math.Clamp(duration, 3, MaxSeconds);

        var crop = cropBars ? await DetectBars(ffmpeg, input, start, duration, stop) : null;
        var filter = (crop is null ? "" : $"crop={crop.Value.W}:{crop.Value.H}:{crop.Value.X}:{crop.Value.Y},")
                     + $"scale='min({Width},iw)':-2,fps=30";

        var output = Path.Combine(AppPaths.CacheDir, Guid.NewGuid().ToString("N") + ".mp4");
        try
        {
            var (exit, errors) = await Run(ffmpeg, TimeSpan.FromMinutes(4), stop,
                "-hide_banner", "-nostdin", "-y",
                "-ss", Num(start), "-t", Num(duration), "-i", input,
                "-map", "0:v:0", "-map", "0:a:0?",
                "-vf", filter,
                "-c:v", "libx264", "-preset", "veryfast", "-crf", "28", "-profile:v", "main", "-pix_fmt", "yuv420p",
                "-c:a", "aac", "-b:a", "64k", "-ac", "2",
                "-movflags", "+faststart",
                output);

            if (exit != 0 || !File.Exists(output) || new FileInfo(output).Length < 1000)
            {
                Log.Info($"ffmpeg a échoué ({exit}) pour {input} :\n{errors.Trim()}");
                throw new UserError(Explain(errors));
            }
            var cropText = crop is null ? "" : $"{crop.Value.SourceW}×{crop.Value.SourceH} → {crop.Value.W}×{crop.Value.H}";
            return new PreparedVideo(await File.ReadAllBytesAsync(output), cropText);
        }
        finally
        {
            File.Delete(output);
        }
    }

    /// <summary>Chemin de ffmpeg, ou erreur claire (que l'interface reconnaît) s'il n'est pas installé.</summary>
    public static string Require() => Ffmpeg.Location
        ?? throw new UserError("Les vidéos ont besoin de ffmpeg, un outil gratuit qui n'est pas encore installé.") { Code = "ffmpeg-missing" };

    private readonly record struct Crop(int W, int H, int X, int Y, int SourceW, int SourceH);

    [GeneratedRegex(@"crop=(\d+):(\d+):(\d+):(\d+)")]
    private static partial Regex CropLine();

    [GeneratedRegex(@"Video: .*?, (\d{2,5})x(\d{2,5})")]
    private static partial Regex VideoSize();

    /// <summary>
    /// Analyse l'extrait (2 images par seconde) et retient le recadrage le plus fréquent, à condition qu'il ressemble
    /// à de vraies bandes :
    /// - seuil 0,26, pour attraper aussi les bandes gris foncé (en vidéo, le noir vaut déjà 16/255) ;
    /// - stable sur au moins la moitié des images, axe par axe (une scène sombre change d'une image à l'autre) ;
    /// - symétrique (autant de bande d'un côté que de l'autre) ;
    /// - pas plus de 45 % retirés sur une dimension.
    /// </summary>
    private static async Task<Crop?> DetectBars(string ffmpeg, string input, double start, double duration, CancellationToken stop)
    {
        var (exit, log) = await Run(ffmpeg, TimeSpan.FromMinutes(3), stop,
            "-hide_banner", "-nostdin",
            "-ss", Num(start), "-t", Num(duration), "-i", input,
            "-map", "0:v:0", "-vf", "fps=2,cropdetect=limit=0.26:round=2:reset=1", "-an", "-f", "null", "-");
        if (exit != 0) return null;

        var size = VideoSize().Match(log);
        if (!size.Success) return null;
        int sourceW = int.Parse(size.Groups[1].Value), sourceH = int.Parse(size.Groups[2].Value);

        var frames = CropLine().Matches(log)
            .Select(m => (W: int.Parse(m.Groups[1].Value), H: int.Parse(m.Groups[2].Value), X: int.Parse(m.Groups[3].Value), Y: int.Parse(m.Groups[4].Value)))
            .Where(c => c.W > 0 && c.H > 0)
            .ToList();
        if (frames.Count == 0) return null;

        // Haut/bas et gauche/droite sont jugés séparément : dans une scène sombre, ffmpeg rogne parfois
        // les côtés en plus, ce qui ne doit pas empêcher de retirer des bandes horizontales bien nettes.
        var vertical = Axis(frames.Select(f => (f.H, f.Y)).ToList(), sourceH);
        var horizontal = Axis(frames.Select(f => (f.W, f.X)).ToList(), sourceW);
        if (vertical is null && horizontal is null) return null;

        var (h, y) = vertical ?? (sourceH, 0);
        var (w, x) = horizontal ?? (sourceW, 0);
        return new Crop(w, h, x, y, sourceW, sourceH);
    }

    /// <summary>Bandes sur un axe : même taille sur au moins la moitié des images, symétriques, au moins 2 % de l'image.</summary>
    private static (int Size, int Offset)? Axis(List<(int Size, int Offset)> values, int full)
    {
        var best = values.GroupBy(v => v).OrderByDescending(g => g.Count()).First().Key;
        var stable = values.Count(v => Math.Abs(v.Size - best.Size) <= 4 && Math.Abs(v.Offset - best.Offset) <= 4);
        if (stable < values.Count * 0.5) return null;

        int before = best.Offset, after = full - best.Size - best.Offset;
        if (before + after < full * 0.02) return null;                      // rien de notable à retirer
        if (best.Size < full * 0.55) return null;                           // trop fort pour être des bandes
        if (Math.Abs(before - after) > Math.Max(6, full * 0.03)) return null; // bandes toujours centrées
        return best;
    }

    /// <summary>Message clair pour les échecs de ffmpeg les plus courants (le détail complet va dans le journal).</summary>
    private static string Explain(string errors)
    {
        var text = errors.ToLowerInvariant();
        if (text.Contains("403 forbidden") || text.Contains("404 not found") || text.Contains("server returned"))
            return "La vidéo n'est plus disponible sur le site d'origine. Relance la recherche ou choisis une autre vidéo.";
        if (text.Contains("connection") || text.Contains("timed out") || text.Contains("network is unreachable") || text.Contains("resolve"))
            return "La vidéo n'a pas pu être téléchargée (connexion Internet). Réessaie dans un instant.";
        if (text.Contains("invalid data found") || text.Contains("does not contain any stream") || text.Contains("matches no streams"))
            return "Ce fichier ne contient pas de vidéo lisible.";
        if (text.Contains("no space left"))
            return "Plus assez de place sur le disque du PC pour préparer la vidéo.";
        var detail = errors.Trim().Split('\n').LastOrDefault()?.Trim() ?? "";
        return Tr.F("ffmpeg n'a pas pu préparer la vidéo. {0}", detail);
    }

    private static async Task<(int Exit, string Errors)> Run(string ffmpeg, TimeSpan timeout, CancellationToken stop, params string[] args)
    {
        var info = new ProcessStartInfo(ffmpeg)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);

        Process? started;
        try { started = Process.Start(info); }
        catch (System.ComponentModel.Win32Exception e)
        {
            // Fichier abîmé, bloqué par l'antivirus, ou version 32 bits incompatible…
            Log.Error("Lancement de ffmpeg (" + ffmpeg + ")", e);
            throw new UserError("Impossible de lancer ffmpeg ({0}). Il est peut-être bloqué par l'antivirus : réinstalle-le depuis les Paramètres.", e.Message);
        }
        using var process = started ?? throw new UserError("Impossible de lancer ffmpeg.");
        var errors = process.StandardError.ReadToEndAsync();
        _ = process.StandardOutput.ReadToEndAsync();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(stop);
        cancel.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(cancel.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(true);
            stop.ThrowIfCancellationRequested();
            throw new UserError("La préparation de la vidéo a pris trop de temps.");
        }
        return (process.ExitCode, await errors);
    }
}

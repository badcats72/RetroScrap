using System.Diagnostics;

namespace RetroScrap;

/// <summary>
/// Remplacement de l'application PC. Un programme ne peut pas se remplacer pendant qu'il tourne : la nouvelle version, téléchargée et
/// vérifiée dans un dossier à part, est lancée avec --install-over. Elle attend la fermeture de l'ancienne, prend sa place, puis la relance.
/// Tant que le remplacement n'a pas réussi, l'ancien fichier reste intact.
/// </summary>
public static partial class Updater
{
    private const string AssetName = "RetroScrap.exe";
    private const string TagPrefix = "v";
    private const string FeedPath = "releases/latest";   // la version « Latest » de la page est toujours celle de Windows
    public const string HomePage = Repository + "/releases/latest";

    /// <summary>Demande la fermeture de la fenêtre ; absent quand l'application tourne sans fenêtre.</summary>
    public static Action? CloseWindow { get; set; }

    private static bool CanReplace => CloseWindow is not null && FolderWritable.Value;
    private static bool Allowed => true;

    private static void Accept(string file)
    {
        if (!IsRetroScrap(file)) throw new UserError("Le fichier téléchargé n'est pas RetroScrap : il n'a pas été installé.");
    }

    private static bool IsRetroScrap(string file) => File.Exists(file) && FileVersionInfo.GetVersionInfo(file).ProductName == "RetroScrap";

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
    private static void Replace()
    {
        var close = CloseWindow!;
        using var alive = new EventWaitHandle(false, EventResetMode.ManualReset, Signal(Environment.ProcessId));
        var start = new ProcessStartInfo(NewFile) { UseShellExecute = false, WorkingDirectory = Dir };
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
}

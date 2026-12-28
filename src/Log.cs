namespace RetroScrap;

/// <summary>
/// Journal des erreurs, pour comprendre un problème après coup :
/// %LOCALAPPDATA%\RetroScrap\retroscrap.log (remis à zéro au-delà de 1 Mo, l'ancien gardé en .old).
/// </summary>
public static class Log
{
    public static string FilePath { get; } = Path.Combine(AppPaths.LocalDir, "retroscrap.log");
    private static readonly object Gate = new();

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string context, Exception e) => Write("ERREUR", $"{context} : {e}");

    /// <summary>Le journal est souvent joint à un message public : le nom de session, dans les chemins, n'y figure pas.</summary>
    private static string Discreet(string message)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home.Length < 4 ? message : message
            .Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase)
            .Replace(home.Replace('\\', '/'), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
    }

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                var file = new FileInfo(FilePath);
                if (file.Exists && file.Length > 1_000_000) File.Move(FilePath, FilePath + ".old", true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {Discreet(message)}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public static class AppInfo
{
    /// <summary>Version affichée (balise Version du projet).</summary>
    public static string Version { get; } =
        (System.Reflection.Assembly.GetExecutingAssembly()
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .FirstOrDefault() as System.Reflection.AssemblyInformationalVersionAttribute)?.InformationalVersion.Split('+')[0] ?? "?";
}

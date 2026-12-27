using System.Collections.Concurrent;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace RetroScrap;

public readonly record struct FsEntry(string Name, bool IsDir, long Size, DateTime Modified = default);

/// <summary>
/// Accès au dossier des ROMs d'une console. Tous les chemins sont relatifs à ce dossier
/// et utilisent "/", que l'accès se fasse en SSH ou sur la carte SD.
/// </summary>
public interface IConsoleFs : IDisposable
{
    bool IsAlive { get; }
    List<FsEntry> List(string rel);

    /// <summary>Cherche récursivement les fichiers ayant ces extensions ; chemins renvoyés relatifs à <paramref name="rel"/>.</summary>
    /// <remarks>
    /// <paramref name="extensions"/> null = tous les fichiers. La profondeur est limitée : parcourir les dossiers de données
    /// des ports (des milliers) prenait une demi-minute sur une carte SD, pour ne rien trouver de plus.
    /// </remarks>
    List<string> FindFiles(string rel, IReadOnlyCollection<string>? extensions, int maxDepth);

    /// <summary>Sous-dossiers, même vides ; chemins relatifs à <paramref name="rel"/>.</summary>
    List<string> FindDirs(string rel, int maxDepth);

    bool Exists(string rel);

    /// <summary>
    /// Tous les fichiers de ces dossiers, avec taille et date (<c>Name</c> = chemin depuis la racine de cet accès).
    /// Les dossiers absents sont ignorés.
    /// </summary>
    List<FsEntry> Tree(IReadOnlyCollection<string> dirs, int maxDepth);

    /// <summary>Morceau d'un fichier, sans le lire en entier (en-tête d'une image disque de plusieurs Go).</summary>
    byte[] ReadPart(string rel, long offset, int count);

    /// <summary>Supprime un dossier et tout son contenu (dossier d'un port).</summary>
    void DeleteDir(string rel);

    byte[] Read(string rel);
    void Write(string rel, byte[] data);

    /// <summary>Copie un fichier envoyé depuis le PC (ROM, port…), sans le charger en mémoire. En SSH, reprend après une coupure.</summary>
    void Upload(string rel, Stream data, bool executable, Transfer? job = null);

    /// <summary>Copie un fichier de la console vers <paramref name="output"/>, sans le charger en mémoire.</summary>
    void Download(string rel, Stream output, Transfer? job = null);

    /// <summary>Fichier provisoire d'un envoi en cours (à ne pas montrer), par opposition à un reste d'envoi interrompu.</summary>
    bool IsBeingWritten(string rel);

    void CreateDir(string rel);
    void Move(string from, string to);
    void Delete(string rel);
    string Exec(string command);

    /// <summary>
    /// Place libre et taille de la carte qui contient ce dossier (ou son premier parent, s'il n'existe pas encore), en octets ;
    /// null si le système ne le dit pas.
    /// </summary>
    (long Free, long Total)? Space(string rel = "");

    /// <summary>Taille d'un dossier et de tout son contenu, en octets ; null si le savoir demanderait trop de temps.</summary>
    long? Size(string rel, CancellationToken cancel);

    /// <summary>Batterie de la console ; null si elle n'en a pas, ou si c'est sa carte SD qui est lue sur le PC.</summary>
    Battery? Battery();
}

/// <param name="Level">Niveau en pourcentage.</param>
public sealed record Battery(int Level, bool Charging);

public static class RelPath
{
    /// <summary>Refuse tout chemin qui sortirait du dossier des ROMs.</summary>
    public static string Clean(string path)
    {
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p != ".").ToArray();
        if (parts.Contains("..") || path.StartsWith('/') || path.Contains(':'))
            throw new UserError("Chemin refusé : {0}", path);
        return string.Join('/', parts);
    }

    public static string Join(params string[] parts) =>
        string.Join('/', parts.Where(p => p.Length > 0));

    public static string Dir(string rel)
    {
        var i = rel.LastIndexOf('/');
        return i < 0 ? "" : rel[..i];
    }

    public static string Name(string rel) => rel[(rel.LastIndexOf('/') + 1)..];
}

public sealed class LocalFs(string root) : IConsoleFs
{
    private string Full(string rel) => Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));

    public bool IsAlive => Directory.Exists(root);

    public List<FsEntry> List(string rel)
    {
        var dir = new DirectoryInfo(Full(rel));
        if (!dir.Exists) throw new UserError("Dossier introuvable : {0}", dir.FullName);
        return dir.EnumerateFileSystemInfos()
            .Select(i => new FsEntry(i.Name, i is DirectoryInfo, i is FileInfo f ? f.Length : 0, i.LastWriteTime))
            .ToList();
    }

    public List<string> FindFiles(string rel, IReadOnlyCollection<string>? extensions, int maxDepth)
    {
        var start = Full(rel);
        // MaxRecursionDepth compte les sous-dossiers : 0 = le dossier lui-même.
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = maxDepth - 1, IgnoreInaccessible = true, AttributesToSkip = 0 };
        return Directory.EnumerateFiles(start, "*", options)
            .Where(f => extensions is null || extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(start, f).Replace(Path.DirectorySeparatorChar, '/'))
            .ToList();
    }

    public List<string> FindDirs(string rel, int maxDepth)
    {
        var start = Full(rel);
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = maxDepth - 1, IgnoreInaccessible = true, AttributesToSkip = 0 };
        return Directory.EnumerateDirectories(start, "*", options)
            .Select(d => Path.GetRelativePath(start, d).Replace(Path.DirectorySeparatorChar, '/')).ToList();
    }

    public bool Exists(string rel) => File.Exists(Full(rel)) || Directory.Exists(Full(rel));

    public List<FsEntry> Tree(IReadOnlyCollection<string> dirs, int maxDepth)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = maxDepth - 1, IgnoreInaccessible = true, AttributesToSkip = 0 };
        return dirs.Select(d => new DirectoryInfo(Full(d))).Where(d => d.Exists)
            .SelectMany(d => d.EnumerateFiles("*", options))
            .Select(f => new FsEntry(Path.GetRelativePath(root, f.FullName).Replace(Path.DirectorySeparatorChar, '/'), false, f.Length, f.LastWriteTime))
            .DistinctBy(f => f.Name).ToList();
    }

    public byte[] ReadPart(string rel, long offset, int count)
    {
        using var file = File.OpenRead(Full(rel));
        return Part(file, offset, count);
    }

    internal static byte[] Part(Stream file, long offset, int count)
    {
        if (offset < 0 || offset >= file.Length) return [];
        file.Seek(offset, SeekOrigin.Begin);
        var buffer = new byte[Math.Min(count, file.Length - offset)];
        var read = file.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        return read == buffer.Length ? buffer : buffer[..read];
    }

    public void DeleteDir(string rel)
    {
        if (rel.Split('/').Length < 2) throw new UserError("Suppression refusée : {0}", rel);
        if (Directory.Exists(Full(rel))) Directory.Delete(Full(rel), true);
    }

    public byte[] Read(string rel) => File.ReadAllBytes(Full(rel));

    public void Write(string rel, byte[] data)
    {
        var full = Full(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var tmp = full + ".rstmp";
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, full, true);
    }

    public void Upload(string rel, Stream data, bool executable, Transfer? job = null)
    {
        job ??= new Transfer();
        var full = Full(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var tmp = full + Partial.Suffix;
        using var claim = Partial.Claim(tmp, job.Cancel);
        try
        {
            using (var file = File.Create(tmp)) Copy(data, file, job);
            File.Move(tmp, full, true);
        }
        catch
        {
            File.Delete(tmp);
            throw;
        }
        finally { job.End(); }
    }

    public void Download(string rel, Stream output, Transfer? job = null)
    {
        job ??= new Transfer();
        using var file = File.OpenRead(Full(rel));
        job.Opened?.Invoke(file.Length);
        try { Copy(file, output, job); }
        finally { job.End(); }
    }

    private static void Copy(Stream from, Stream to, Transfer job)
    {
        var buffer = new byte[1 << 20];
        long done = 0;
        for (int n; (n = from.Read(buffer)) > 0; job.Advance(done += n))
        {
            job.Cancel.ThrowIfCancellationRequested();
            to.Write(buffer.AsSpan(0, n));
        }
    }

    public bool IsBeingWritten(string rel) => Partial.InUse(Full(rel));

    public void CreateDir(string rel) => Directory.CreateDirectory(Full(rel));

    public void Move(string from, string to)
    {
        if (Directory.Exists(Full(from))) Directory.Move(Full(from), Full(to));
        else File.Move(Full(from), Full(to));
    }

    public void Delete(string rel) => File.Delete(Full(rel));

    public string Exec(string command) =>
        throw new UserError("Cette action n'est disponible qu'en connexion SSH.");

    public (long Free, long Total)? Space(string rel = "")
    {
        while (rel.Length > 0 && !Directory.Exists(Full(rel))) rel = RelPath.Dir(rel);
        return Platform.Space(Full(rel));
    }

    public long? Size(string rel, CancellationToken cancel)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 12, IgnoreInaccessible = true, AttributesToSkip = 0 };
        long total = 0;
        foreach (var file in new DirectoryInfo(Full(rel)).EnumerateFiles("*", options))
        {
            cancel.ThrowIfCancellationRequested();
            total += file.Length;
        }
        return total;
    }

    /// <summary>Change dès que le fichier est remplacé ; null s'il n'existe pas.</summary>
    public string? Stamp(string rel) => new FileInfo(Full(rel)) is { Exists: true } file ? $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}" : null;

    public Battery? Battery() => null;

    public void Dispose() { }
}

public sealed class SshFs : IConsoleFs
{
    // Assez long pour un Wi-Fi hésitant, assez court pour ne pas rester bloqué sur une connexion morte.
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan SmallPatience = TimeSpan.FromSeconds(60);

    private readonly object _gate = new();
    private readonly Profile _profile;
    private readonly string _password;
    private readonly Action<string> _rememberFingerprint;
    private readonly string _root;
    private readonly SshLink<SftpClient> _browse;     // listes et petits fichiers
    private readonly SshLink<SftpClient> _heavy;      // gros fichiers : à part, pour ne pas bloquer la navigation
    private readonly SshLink<SshClient> _shell;
    private readonly SftpTransfer _small;
    private readonly SftpTransfer _big;
    private volatile bool _disposed;

    /// <summary>
    /// Réglages de connexion. Chaque client doit avoir les siens : partagés, deux connexions ouvertes en même temps
    /// se mélangent pendant l'authentification.
    /// </summary>
    private static Renci.SshNet.ConnectionInfo Connection(Profile profile, string password)
    {
        var methods = new List<AuthenticationMethod>();
        if (profile.KeyFile.Length > 0)
        {
            try
            {
                methods.Add(new PrivateKeyAuthenticationMethod(profile.User, new PrivateKeyFile(profile.KeyFile)));
            }
            catch (Exception e) when (e is IOException or SshException or UnauthorizedAccessException or ArgumentException)
            {
                throw new UserError("Clé SSH illisible ({0}) : {1}", profile.KeyFile, e.Message);
            }
        }
        if (password.Length > 0)
        {
            var keyboard = new KeyboardInteractiveAuthenticationMethod(profile.User);
            keyboard.AuthenticationPrompt += (_, e) =>
            {
                foreach (var prompt in e.Prompts) prompt.Response = password;
            };
            methods.Add(new PasswordAuthenticationMethod(profile.User, password));
            methods.Add(keyboard);
        }
        if (methods.Count == 0)
            throw new UserError("Indique un mot de passe ou une clé SSH pour cette console dans les Paramètres.");

        return new Renci.SshNet.ConnectionInfo(profile.Host, profile.Port, profile.User, methods.ToArray())
        { Timeout = TimeSpan.FromSeconds(10) };
    }

    public SshFs(Profile profile, string password, Action<string> rememberFingerprint, string? root = null)
    {
        if (string.IsNullOrWhiteSpace(profile.Host))
            throw new UserError("Renseigne l'adresse IP de cette console dans les Paramètres.");
        _root = (root ?? profile.SshRoot).TrimEnd('/');
        _profile = profile;
        _password = password;
        _rememberFingerprint = rememberFingerprint;

        var console = $"{profile.User}@{profile.Host}:{profile.Port}";
        _browse = new(() => Connect(new SftpClient(Connection(_profile, _password)) { OperationTimeout = ReplyTimeout }));
        // Plus patient : une carte SD presque pleine peut bloquer une écriture bien plus de 20 s, sans que la liaison soit en cause.
        // Les vraies coupures sont repérées par le transfert lui-même, quand plus rien n'avance.
        _heavy = new(() => Connect(new SftpClient(Connection(_profile, _password)) { OperationTimeout = ReplyTimeout * 3 }));
        _shell = new(() => Connect(new SshClient(Connection(_profile, _password))));
        void Sync() => Run(_shell.Get(), "sync", TimeSpan.FromMinutes(2));   // sans verrou : la navigation continue pendant ce temps
        _small = new(_browse, console, Sync);
        _big = new(_heavy, console, Sync);

        // Les deux connexions en même temps : l'ouverture prend moitié moins de temps.
        var shell = Task.Run(_shell.Get);
        try
        {
            _browse.Get();
            shell.GetAwaiter().GetResult();
        }
        catch
        {
            try { shell.Wait(); } catch (AggregateException) { }
            Dispose();
            throw;
        }
    }

    private T Connect<T>(T client) where T : BaseClient
    {
        var hostRejected = false;
        client.KeepAliveInterval = TimeSpan.FromSeconds(15);   // une connexion coupée en silence est ainsi repérée
        client.HostKeyReceived += (_, e) =>
        {
            var known = _profile.HostFingerprint;
            if (known.Length == 0) _rememberFingerprint(e.FingerPrintSHA256);
            e.CanTrust = known.Length == 0 || known == e.FingerPrintSHA256;
            hostRejected |= !e.CanTrust;
        };
        try
        {
            client.Connect();
            return client;
        }
        catch (Exception e)
        {
            client.Dispose();
            throw e switch
            {
                SshAuthenticationException => new UserError("Connexion refusée : identifiant, mot de passe ou clé incorrect pour {0}@{1}.", _profile.User, _profile.Host),
                SshConnectionException when hostRejected => new UserError("L'empreinte SSH de cette console a changé. C'est normal après une réinstallation ou un changement de carte SD ; sinon, un autre appareil se fait peut-être passer pour elle.") { Code = "hostkey" },
                System.Net.Sockets.SocketException or SshOperationTimeoutException or SshConnectionException
                    => new UserError("Impossible de joindre {0}:{1}. Vérifie que la console est allumée et connectée au Wi-Fi.", _profile.Host, _profile.Port) { Code = "unreachable" },
                _ => e,
            };
        }
    }

    private string Full(string rel) => rel.Length == 0 ? _root : _root + "/" + rel;

    private static string Quote(string text) => "'" + text.Replace("'", "'\\''") + "'";

    /// <summary>Les connexions se rouvrent toutes seules : cet accès reste utilisable après une coupure.</summary>
    public bool IsAlive => !_disposed;

    /// <summary>
    /// Petite opération, refaite sur une nouvelle connexion si la liaison casse. <paramref name="again"/> : version à utiliser
    /// après une coupure quand l'opération a pu être faite sans que la réponse nous parvienne.
    /// </summary>
    private T Browse<T>(Func<SftpClient, T> action, Func<SftpClient, T>? again = null)
    {
        lock (_gate) return Retrying(_browse, action, again);
    }

    private static T Retrying<TClient, T>(SshLink<TClient> link, Func<TClient, T> action, Func<TClient, T>? again = null) where TClient : BaseClient
    {
        var began = false;
        for (var tries = 0; ; tries++)
        {
            var client = link.Get();
            try
            {
                var run = began && again is not null ? again : action;
                began = true;
                return run(client);
            }
            catch (Exception e) when (SshLink<TClient>.Lost(e, client) && tries < 5)
            {
                link.Drop(client);
            }
        }
    }

    public List<FsEntry> List(string rel) => Browse(sftp =>
    {
        var result = new List<FsEntry>();
        foreach (var f in sftp.ListDirectory(Full(rel)))
        {
            if (f.Name is "." or "..") continue;
            var isDir = f.IsDirectory;
            if (f.IsSymbolicLink)
            {
                try { isDir = sftp.GetAttributes(f.FullName).IsDirectory; }
                catch (SftpPathNotFoundException) { continue; }
            }
            result.Add(new FsEntry(f.Name, isDir, isDir ? 0 : f.Length, f.LastWriteTime));
        }
        return result;
    });

    public List<string> FindFiles(string rel, IReadOnlyCollection<string>? extensions, int maxDepth)
    {
        // « find » sur la console évite des milliers d'allers-retours SFTP dans les dossiers de jeux.
        var names = extensions is null ? "" : " \\( " + string.Join(" -o ", extensions.Select(e => "-iname " + Quote("*" + e))) + " \\)";
        return Find(rel, maxDepth, "-type f" + names);
    }

    public List<string> FindDirs(string rel, int maxDepth) => Find(rel, maxDepth, "-type d");

    private List<string> Find(string rel, int maxDepth, string what)
    {
        var start = Full(rel);
        // -L : sur certains systèmes, le dossier des jeux est un lien vers une deuxième carte.
        var output = Exec($"find -L {Quote(start)} -maxdepth {maxDepth} {what} 2>/dev/null || true", TimeSpan.FromMinutes(2), repeat: true);
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line.StartsWith(start + "/", StringComparison.Ordinal))
            .Select(line => line[(start.Length + 1)..])
            .ToList();
    }

    public bool Exists(string rel) => Browse(sftp => sftp.Exists(Full(rel)));

    public List<FsEntry> Tree(IReadOnlyCollection<string> dirs, int maxDepth)
    {
        if (dirs.Count == 0) return [];
        // Une seule commande pour tous les dossiers, avec tailles et dates : bien plus rapide que dossier par dossier.
        var starts = string.Join(' ', dirs.Select(d => Quote(Full(d))));
        var output = Exec($"find -L {starts} -maxdepth {maxDepth} -type f -exec stat -L -c '%s %Y %n' {{}} + 2>/dev/null || true", TimeSpan.FromMinutes(2), repeat: true);
        var files = new List<FsEntry>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(' ', 3);
            if (parts.Length != 3 || !long.TryParse(parts[0], out var size) || !long.TryParse(parts[1], out var time)
                || !parts[2].StartsWith(_root + "/", StringComparison.Ordinal)) continue;
            files.Add(new FsEntry(parts[2][(_root.Length + 1)..], false, size, DateTimeOffset.FromUnixTimeSeconds(time).LocalDateTime));
        }
        // Rien trouvé : soit il n'y a rien, soit la commande « stat » de cette console est différente.
        if (files.Count == 0) foreach (var dir in dirs) TreeBySftp(dir, maxDepth, files);
        return files.DistinctBy(f => f.Name).ToList();
    }

    private void TreeBySftp(string rel, int depth, List<FsEntry> files)
    {
        if (depth <= 0 || !Exists(rel)) return;
        foreach (var entry in List(rel))
        {
            var path = RelPath.Join(rel, entry.Name);
            if (entry.IsDir) TreeBySftp(path, depth - 1, files);
            else files.Add(entry with { Name = path });
        }
    }

    public byte[] ReadPart(string rel, long offset, int count) => Browse(sftp =>
    {
        using var file = sftp.OpenRead(Full(rel));
        return LocalFs.Part(file, offset, count);
    });

    public void DeleteDir(string rel)
    {
        if (rel.Split('/').Length < 2) throw new UserError("Suppression refusée : {0}", rel);
        Exec("rm -rf -- " + Quote(Full(rel)), TimeSpan.FromMinutes(2), repeat: true);
        ForgetDirs();
    }

    public byte[] Read(string rel)
    {
        using var ms = new MemoryStream();
        _small.Receive(Full(rel), ms, new Transfer { Patience = SmallPatience });
        return ms.ToArray();
    }

    public void Write(string rel, byte[] data) =>
        _small.Send(_root, rel, new MemoryStream(data), false, new Transfer(data.Length) { Patience = SmallPatience });

    public void Upload(string rel, Stream data, bool executable, Transfer? job = null)
    {
        job ??= new Transfer();
        try { _big.Send(_root, rel, data, executable, job); }
        finally { job.End(); }
    }

    public void Download(string rel, Stream output, Transfer? job = null)
    {
        job ??= new Transfer();
        try { _big.Receive(Full(rel), output, job); }
        finally { job.End(); }
    }

    public bool IsBeingWritten(string rel) => Partial.InUse(_big.Key(Full(rel)));

    private void ForgetDirs()
    {
        _small.ForgetDirs();
        _big.ForgetDirs();
    }

    public void CreateDir(string rel) => Browse(sftp =>
    {
        _small.ForgetDirs();
        _small.EnsureDirectory(sftp, _root, rel);
        return true;
    });

    public void Move(string from, string to)
    {
        Browse(sftp => { sftp.RenameFile(Full(from), Full(to)); return true; }, sftp =>
        {
            if (sftp.Exists(Full(from)) || !sftp.Exists(Full(to))) sftp.RenameFile(Full(from), Full(to));
            return true;
        });
        ForgetDirs();
    }

    public void Delete(string rel) => Browse(sftp => { sftp.DeleteFile(Full(rel)); return true; }, sftp =>
    {
        if (sftp.Exists(Full(rel))) sftp.DeleteFile(Full(rel));
        return true;
    });

    public string Exec(string command) => Exec(command, TimeSpan.FromSeconds(30), repeat: false);

    public (long Free, long Total)? Space(string rel = "") =>
        ReadSpace(Exec($"d={Quote(Full(rel))}; while [ ! -e \"$d\" ] && [ \"$d\" != / ]; do d=$(dirname \"$d\"); done; df -Pk \"$d\"", TimeSpan.FromSeconds(15), repeat: true));

    public long? Size(string rel, CancellationToken cancel) =>
        long.TryParse(Exec($"du -sk {Quote(Full(rel))} 2>/dev/null", TimeSpan.FromSeconds(30), repeat: false).Split('\t', ' ')[0], out var kilobytes) ? kilobytes * 1024 : null;

    /// <summary>« /dev/mmcblk1p1 122000000 84000000 38000000 69% /userdata » : taille, utilisé et libre, en Ko.</summary>
    internal static (long Free, long Total)? ReadSpace(string output)
    {
        var line = System.Text.RegularExpressions.Regex.Matches(output, @"\s(\d+)\s+(\d+)\s+(-?\d+)\s+\d+%").LastOrDefault();
        if (line is null || !long.TryParse(line.Groups[1].Value, out var total) || !long.TryParse(line.Groups[3].Value, out var free) || total <= 0) return null;
        return (Math.Max(0, free) * 1024, total * 1024);
    }

    // Le nom de la batterie change d'une console à l'autre (axp2202-battery, battery, BAT0…) : on les lit toutes, sans lancer
    // de programme sur la console (une partie peut être en cours).
    internal const string BatteryCommand =
        "for d in /sys/class/power_supply/*; do l=; for f in type scope present status capacity; do v=; read -r v 2>/dev/null < \"$d/$f\"; l=\"$l$v|\"; done; echo \"$l\"; done; true";

    public Battery? Battery() => ReadBattery(Exec(BatteryCommand, TimeSpan.FromSeconds(15), repeat: true));

    /// <summary>« Battery||1|Discharging|76| » : genre, portée, présente, état, niveau. Le chargeur a aussi sa ligne.</summary>
    internal static Battery? ReadBattery(string output)
    {
        var found = new List<Battery>();
        foreach (var line in output.Split('\n'))
        {
            var parts = line.Trim().Split('|');
            // « Device » : batterie d'une manette sans fil reliée à la console.
            if (parts.Length < 5 || parts[0] != "Battery" || parts[1] == "Device" || parts[2] == "0") continue;
            if (int.TryParse(parts[4], out var level) && level >= 0) found.Add(new(Math.Min(level, 100), parts[3] == "Charging"));
        }
        // Une batterie fictive annonce toujours 0.
        return found.Find(b => b.Level > 0) ?? found.FirstOrDefault();
    }

    /// <param name="repeat">La commande peut être relancée sans risque si la liaison casse pendant qu'elle tourne.</param>
    private string Exec(string command, TimeSpan timeout, bool repeat)
    {
        lock (_shell) return repeat ? Retrying(_shell, ssh => Run(ssh, command, timeout)) : Run(_shell.Get(), command, timeout);
    }

    private static string Run(SshClient ssh, string command, TimeSpan timeout)
    {
        using var cmd = ssh.CreateCommand(command);
        cmd.CommandTimeout = timeout;
        var output = cmd.Execute();
        if (cmd.ExitStatus != 0)
            throw new UserError("La commande a échoué ({0}) : {1}", cmd.ExitStatus, cmd.Error.Trim());
        return output;
    }

    public void Dispose()
    {
        _disposed = true;
        _browse.Dispose();
        _heavy.Dispose();
        _shell.Dispose();
    }
}

/// <summary>Garde un accès ouvert par console.</summary>
public sealed class FsManager(SettingsStore store)
{
    private readonly ConcurrentDictionary<string, IConsoleFs> _open = new();
    // Un verrou par console : une console éteinte (10 s d'essai) ne fait pas attendre les autres.
    private readonly ConcurrentDictionary<string, object> _gates = new();
    private object Gate(string profileId) => _gates.GetOrAdd(profileId, _ => new object());

    /// <summary>Accès au dossier des ROMs.</summary>
    public IConsoleFs Get(string profileId) => Open(profileId, sd: false);

    /// <summary>
    /// Accès à la carte entière, pour l'explorateur de fichiers : le dossier qui contient celui des ROMs
    /// (/userdata, /storage, la racine de la carte SD…). <c>Roms</c> = chemin du dossier des ROMs depuis cette racine.
    /// </summary>
    public (IConsoleFs Fs, string Roms) GetSd(string profileId)
    {
        var (_, roms) = SdRoot(store.Profile(profileId));
        return (Open(profileId, sd: true), roms);
    }

    private static (string Root, string Roms) SdRoot(Profile profile)
    {
        if (profile.Mode == "local")
        {
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(profile.LocalRoot));
            var parent = Path.GetDirectoryName(full);
            return parent is null ? (full, "") : (parent, Path.GetFileName(full));
        }
        var root = profile.SshRoot.TrimEnd('/');
        var cut = root.LastIndexOf('/');
        // Android : l'application FTP partage tout, jeux d'un côté et sauvegardes de l'autre (RetroArch, PSP…).
        if (profile is { Mode: "ftp", Os: "android" }) return ("", root.TrimStart('/'));
        // En FTP, « / » est le dossier partagé par la console, pas la racine de son système.
        if (profile.Mode == "ftp") return cut < 0 ? ("", "") : (root[..cut], root[(cut + 1)..]);
        // « /roms » (RogueOS) : on ne remonte pas jusqu'à la racine du système Linux.
        return cut <= 0 ? (root, "") : (root[..cut], root[(cut + 1)..]);
    }

    private IConsoleFs Open(string profileId, bool sd)
    {
        var key = sd ? profileId + "|sd" : profileId;
        lock (Gate(profileId))
        {
            if (_open.TryGetValue(key, out var fs) && fs.IsAlive) return fs;
            fs?.Dispose();
            _open.TryRemove(key, out _);

            var profile = store.Profile(profileId);
            IConsoleFs created;
            if (profile.Mode == "local")
            {
                if (string.IsNullOrWhiteSpace(profile.LocalRoot))
                    throw new UserError("Choisis le dossier de la carte SD dans les Paramètres.");
                if (!Directory.Exists(profile.LocalRoot))
                    throw new UserError("Carte SD introuvable : {0}", profile.LocalRoot) { Code = "unreachable" };
                created = new LocalFs(sd ? SdRoot(profile).Root : profile.LocalRoot);
            }
            else if (profile.Mode == "ftp")
            {
                if (string.IsNullOrWhiteSpace(profile.Host)) throw new UserError("Renseigne l'adresse IP de cette console dans les Paramètres.");
                var link = FtpLinks.Get(profile.Host, profile.Port, profile.User, SettingsStore.Unprotect(profile.PasswordEnc));
                created = new FtpFs(link, sd ? SdRoot(profile).Root : profile.SshRoot);
                try { link.Return(link.Rent()); }   // une console éteinte ou un mauvais mot de passe se voit tout de suite
                catch { created.Dispose(); throw; }
            }
            else
            {
                created = new SshFs(profile, SettingsStore.Unprotect(profile.PasswordEnc), fingerprint =>
                {
                    profile.HostFingerprint = fingerprint;
                    store.Save();
                }, sd ? SdRoot(profile).Root : null);
            }
            _open[key] = created;
            return created;
        }
    }

    public void Forget(string profileId)
    {
        lock (Gate(profileId))
        {
            if (_open.TryRemove(profileId, out var fs)) fs.Dispose();
            if (_open.TryRemove(profileId + "|sd", out var sd)) sd.Dispose();
        }
    }
}

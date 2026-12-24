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

    bool Exists(string rel);

    /// <summary>
    /// Renomme les sauvegardes d'un jeu : à côté de la ROM, et dans le dossier « saves » voisin du dossier des ROMs
    /// (Knulli : /userdata/saves/&lt;système&gt;). Renvoie le nombre de fichiers renommés.
    /// </summary>
    int RenameSaves(string system, string romDir, string oldStem, string newStem);

    /// <summary>Sauvegardes d'un jeu (mêmes emplacements que <see cref="RenameSaves"/>) ; supprimées si <paramref name="delete"/>.</summary>
    List<string> Saves(string system, string romDir, string stem, bool delete);

    /// <summary>Supprime un dossier et tout son contenu (dossier d'un port).</summary>
    void DeleteDir(string rel);

    byte[] Read(string rel);
    void Write(string rel, byte[] data);

    /// <summary>Copie un fichier envoyé depuis le PC (ROM, port…), sans le charger en mémoire.</summary>
    void Upload(string rel, Stream data, bool executable);

    /// <summary>Copie un fichier de la console vers <paramref name="output"/>, sans le charger en mémoire.</summary>
    void Download(string rel, Stream output);

    void CreateDir(string rel);
    void Move(string from, string to);
    void Delete(string rel);
    string Exec(string command);
}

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

public static class SaveFiles
{
    private static readonly string[] Kinds = ["srm", "sav", "rtc", "eep", "mpk", "fla", "sra", "dsv", "ldci", "state"];

    /// <summary>« Jeu.srm », « Jeu.state1 », « Jeu.state.auto.png »… pour une ROM nommée « Jeu.ext ».</summary>
    public static bool Matches(string fileName, string stem)
    {
        if (!fileName.StartsWith(stem + ".", StringComparison.Ordinal)) return false;
        var rest = fileName[(stem.Length + 1)..].ToLowerInvariant();
        return Kinds.Any(rest.StartsWith);
    }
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

    public bool Exists(string rel) => File.Exists(Full(rel)) || Directory.Exists(Full(rel));

    public int RenameSaves(string system, string romDir, string oldStem, string newStem)
    {
        var dirs = new List<string> { Full(RelPath.Join(system, romDir)) };
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)));
        if (!string.IsNullOrEmpty(parent)) dirs.Add(Path.Combine(parent, "saves", system));

        var count = 0;
        foreach (var dir in dirs.Distinct().Where(Directory.Exists))
        {
            foreach (var file in Directory.GetFiles(dir))
            {
                var name = Path.GetFileName(file);
                if (!SaveFiles.Matches(name, oldStem)) continue;
                var target = Path.Combine(dir, newStem + name[oldStem.Length..]);
                if (File.Exists(target)) continue;
                File.Move(file, target);
                count++;
            }
        }
        return count;
    }

    public List<string> Saves(string system, string romDir, string stem, bool delete)
    {
        var dirs = new List<string> { Full(RelPath.Join(system, romDir)) };
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)));
        if (!string.IsNullOrEmpty(parent)) dirs.Add(Path.Combine(parent, "saves", system));

        var found = new List<string>();
        foreach (var dir in dirs.Distinct().Where(Directory.Exists))
        {
            foreach (var file in Directory.GetFiles(dir).Where(f => SaveFiles.Matches(Path.GetFileName(f), stem)))
            {
                if (delete) File.Delete(file);
                found.Add(file);
            }
        }
        return found;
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

    public void Upload(string rel, Stream data, bool executable)
    {
        var full = Full(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var tmp = full + ".rstmp";
        try
        {
            using (var file = File.Create(tmp)) data.CopyTo(file, 1 << 20);
            File.Move(tmp, full, true);
        }
        catch
        {
            File.Delete(tmp);
            throw;
        }
    }

    public void Download(string rel, Stream output)
    {
        using var file = File.OpenRead(Full(rel));
        file.CopyTo(output, 1 << 20);
    }

    public void CreateDir(string rel) => Directory.CreateDirectory(Full(rel));

    public void Move(string from, string to)
    {
        if (Directory.Exists(Full(from))) Directory.Move(Full(from), Full(to));
        else File.Move(Full(from), Full(to));
    }

    public void Delete(string rel) => File.Delete(Full(rel));

    public string Exec(string command) =>
        throw new UserError("Cette action n'est disponible qu'en connexion SSH.");

    public void Dispose() { }
}

public sealed class SshFs : IConsoleFs
{
    private readonly object _gate = new();
    private readonly SftpClient _sftp;
    private readonly SshClient _ssh;
    private readonly string _root;
    private readonly Func<Renci.SshNet.ConnectionInfo> _connection;
    private readonly EventHandler<HostKeyEventArgs> _checkHost;
    private readonly object _uploadGate = new();
    private SftpClient? _upload;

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

        var hostRejected = false;

        void CheckHost(object? _, HostKeyEventArgs e)
        {
            var known = profile.HostFingerprint;
            if (known.Length == 0) rememberFingerprint(e.FingerPrintSHA256);
            e.CanTrust = known.Length == 0 || known == e.FingerPrintSHA256;
            hostRejected |= !e.CanTrust;
        }

        _sftp = new SftpClient(Connection(profile, password)) { KeepAliveInterval = TimeSpan.FromSeconds(30) };
        _ssh = new SshClient(Connection(profile, password));
        _connection = () => Connection(profile, password);
        _checkHost = CheckHost;
        _sftp.HostKeyReceived += CheckHost;
        _ssh.HostKeyReceived += CheckHost;

        try
        {
            // Les deux connexions en même temps : l'ouverture prend moitié moins de temps.
            var commands = Task.Run(_ssh.Connect);
            try { _sftp.Connect(); }
            catch { try { commands.Wait(); } catch (AggregateException) { } throw; }
            commands.GetAwaiter().GetResult();
        }
        catch (SshAuthenticationException)
        {
            Dispose();
            throw new UserError("Connexion refusée : identifiant, mot de passe ou clé incorrect pour {0}@{1}.", profile.User, profile.Host);
        }
        catch (SshConnectionException) when (hostRejected)
        {
            Dispose();
            throw new UserError("L'empreinte SSH de cette console a changé. C'est normal après une réinstallation ou un changement de carte SD ; sinon, un autre appareil se fait peut-être passer pour elle.") { Code = "hostkey" };
        }
        catch (Exception e) when (e is System.Net.Sockets.SocketException or SshOperationTimeoutException or SshConnectionException)
        {
            Dispose();
            throw new UserError("Impossible de joindre {0}:{1}. Vérifie que la console est allumée et connectée au Wi-Fi.", profile.Host, profile.Port) { Code = "unreachable" };
        }
    }

    private string Full(string rel) => rel.Length == 0 ? _root : _root + "/" + rel;

    public bool IsAlive => _sftp.IsConnected && _ssh.IsConnected;

    public List<FsEntry> List(string rel)
    {
        lock (_gate)
        {
            var result = new List<FsEntry>();
            foreach (var f in _sftp.ListDirectory(Full(rel)))
            {
                if (f.Name is "." or "..") continue;
                var isDir = f.IsDirectory;
                if (f.IsSymbolicLink)
                {
                    try { isDir = _sftp.GetAttributes(f.FullName).IsDirectory; }
                    catch (SftpPathNotFoundException) { continue; }
                }
                result.Add(new FsEntry(f.Name, isDir, isDir ? 0 : f.Length, f.LastWriteTime));
            }
            return result;
        }
    }

    public List<string> FindFiles(string rel, IReadOnlyCollection<string>? extensions, int maxDepth)
    {
        // « find » sur la console évite des milliers d'allers-retours SFTP dans les dossiers de jeux.
        static string Quote(string text) => "'" + text.Replace("'", "'\\''") + "'";
        var start = Full(rel);
        var names = extensions is null ? "" : " \\( " + string.Join(" -o ", extensions.Select(e => "-iname " + Quote("*" + e))) + " \\)";
        // -L : sur certains systèmes, le dossier des jeux est un lien vers une deuxième carte.
        var output = Exec($"find -L {Quote(start)} -maxdepth {maxDepth} -type f{names} 2>/dev/null || true", TimeSpan.FromMinutes(2));
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line.StartsWith(start + "/", StringComparison.Ordinal))
            .Select(line => line[(start.Length + 1)..])
            .ToList();
    }

    public bool Exists(string rel) { lock (_gate) return _sftp.Exists(Full(rel)); }

    public int RenameSaves(string system, string romDir, string oldStem, string newStem)
    {
        lock (_gate)
        {
            var dirs = new List<string> { Full(RelPath.Join(system, romDir)) };
            var cut = _root.LastIndexOf('/');
            if (cut > 0) dirs.Add(_root[..cut] + "/saves/" + system);

            var count = 0;
            foreach (var dir in dirs.Distinct().Where(_sftp.Exists))
            {
                foreach (var file in _sftp.ListDirectory(dir))
                {
                    if (file.IsDirectory || !SaveFiles.Matches(file.Name, oldStem)) continue;
                    var target = dir + "/" + newStem + file.Name[oldStem.Length..];
                    if (_sftp.Exists(target)) continue;
                    _sftp.RenameFile(file.FullName, target);
                    count++;
                }
            }
            return count;
        }
    }

    public List<string> Saves(string system, string romDir, string stem, bool delete)
    {
        lock (_gate)
        {
            var dirs = new List<string> { Full(RelPath.Join(system, romDir)) };
            var cut = _root.LastIndexOf('/');
            if (cut > 0) dirs.Add(_root[..cut] + "/saves/" + system);

            var found = new List<string>();
            foreach (var dir in dirs.Distinct().Where(_sftp.Exists))
            {
                foreach (var file in _sftp.ListDirectory(dir).Where(f => !f.IsDirectory && SaveFiles.Matches(f.Name, stem)))
                {
                    if (delete) _sftp.DeleteFile(file.FullName);
                    found.Add(file.FullName);
                }
            }
            return found;
        }
    }

    public void DeleteDir(string rel)
    {
        if (rel.Split('/').Length < 2) throw new UserError("Suppression refusée : {0}", rel);
        Exec("rm -rf -- '" + Full(rel).Replace("'", "'\\''") + "'");
    }

    public byte[] Read(string rel)
    {
        lock (_gate)
        {
            using var ms = new MemoryStream();
            _sftp.DownloadFile(Full(rel), ms);
            return ms.ToArray();
        }
    }

    public void Write(string rel, byte[] data)
    {
        lock (_gate)
        {
            EnsureDirectory(RelPath.Dir(rel));
            var full = Full(rel);
            var tmp = full + ".rstmp";
            using (var ms = new MemoryStream(data)) _sftp.UploadFile(ms, tmp, true);
            try
            {
                _sftp.RenameFile(tmp, full, true);
            }
            catch (Exception e) when (e is SshException or NotSupportedException)
            {
                if (_sftp.Exists(full)) _sftp.DeleteFile(full);
                _sftp.RenameFile(tmp, full);
            }
        }
    }

    private void EnsureDirectory(string rel)
    {
        var current = "";
        foreach (var part in rel.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = RelPath.Join(current, part);
            if (!_sftp.Exists(Full(current))) _sftp.CreateDirectory(Full(current));
        }
    }

    public void Upload(string rel, Stream data, bool executable)
    {
        // Connexion à part : un gros fichier en cours d'envoi ne bloque pas la navigation dans les jeux.
        lock (_uploadGate)
        {
            var client = OpenTransfer();

            var current = "";
            foreach (var part in RelPath.Dir(rel).Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                current = RelPath.Join(current, part);
                if (!client.Exists(Full(current))) client.CreateDirectory(Full(current));
            }

            var full = Full(rel);
            var tmp = full + ".rstmp";
            try
            {
                client.UploadFile(data, tmp, true);
                if (client.Exists(full)) client.DeleteFile(full);
                client.RenameFile(tmp, full);
                if (executable) client.ChangePermissions(full, 755);   // SSH.NET lit les chiffres comme en octal
            }
            catch
            {
                try { if (client.IsConnected && client.Exists(tmp)) client.DeleteFile(tmp); }
                catch (Exception e) when (e is SshException or IOException) { }
                throw;
            }
        }
    }

    private SftpClient OpenTransfer()
    {
        if (_upload is not null && _upload.IsConnected) return _upload;
        _upload?.Dispose();
        _upload = new SftpClient(_connection()) { KeepAliveInterval = TimeSpan.FromSeconds(30) };
        _upload.HostKeyReceived += _checkHost;
        _upload.Connect();
        return _upload;
    }

    public void Download(string rel, Stream output)
    {
        lock (_uploadGate)
        {
            OpenTransfer().DownloadFile(Full(rel), output);
        }
    }

    public void CreateDir(string rel) { lock (_gate) EnsureDirectory(rel); }

    public void Move(string from, string to) { lock (_gate) _sftp.RenameFile(Full(from), Full(to)); }

    public void Delete(string rel) { lock (_gate) _sftp.DeleteFile(Full(rel)); }

    public string Exec(string command) => Exec(command, TimeSpan.FromSeconds(30));

    private string Exec(string command, TimeSpan timeout)
    {
        lock (_gate)
        {
            using var cmd = _ssh.CreateCommand(command);
            cmd.CommandTimeout = timeout;
            var output = cmd.Execute();
            if (cmd.ExitStatus != 0)
                throw new UserError("La commande a échoué ({0}) : {1}", cmd.ExitStatus, cmd.Error.Trim());
            return output;
        }
    }

    public void Dispose()
    {
        _sftp.Dispose();
        _ssh.Dispose();
        _upload?.Dispose();
    }
}

/// <summary>Garde une connexion ouverte par console et la rouvre si elle est tombée.</summary>
public sealed class FsManager(SettingsStore store)
{
    private readonly ConcurrentDictionary<string, IConsoleFs> _open = new();
    private readonly object _gate = new();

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
        // « /roms » (RogueOS) : on ne remonte pas jusqu'à la racine du système Linux.
        return cut <= 0 ? (root, "") : (root[..cut], root[(cut + 1)..]);
    }

    private IConsoleFs Open(string profileId, bool sd)
    {
        var key = sd ? profileId + "|sd" : profileId;
        lock (_gate)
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
        lock (_gate)
        {
            if (_open.TryRemove(profileId, out var fs)) fs.Dispose();
            if (_open.TryRemove(profileId + "|sd", out var sd)) sd.Dispose();
        }
    }
}

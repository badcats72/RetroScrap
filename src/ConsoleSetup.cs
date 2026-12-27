using System.Collections.Concurrent;
using System.Net.Sockets;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace RetroScrap;

public sealed record IdentifyIn(string? Host, int Port, string? User, string? Password, string? KeyFile, string? Os, string? Root);   // Port 0 = à trouver
public sealed record AddConsoleIn(string Id, string? Name, string? Root, bool InstallKey, string? Shape);

/// <summary>
/// Ajout guidé d'une console : on se connecte à celle que l'utilisateur a choisie, on reconnaît son système et tout se remplit seul ;
/// il ne reste qu'à lui donner un nom. Sans mot de passe indiqué, les identifiants d'usine publiés par chaque système sont essayés,
/// une seule fois et uniquement sur cette console.
/// </summary>
public sealed class ConsoleSetup(SettingsStore store, FsManager manager)
{
    private static readonly (string Os, string User, string Password)[] Factory =
    [
        ("knulli", "root", "linux"), ("batocera", "root", "linux"),
        ("amberelec", "root", "amberelec"), ("amberelec", "root", "351elec"),   // 351elec : anciennes versions
        ("rocknix", "root", "rocknix"),
        ("darkos", "ark", "ark"),
    ];

    // Applications « serveur FTP » d'Android. La connexion anonyme vient en dernier : souvent, elle ne permet que de lire.
    private static readonly (string User, string Password)[] FtpFactory = [("android", "android"), ("", "")];

    private sealed record Draft(Profile Profile, string Suggested, DateTime Created);

    private readonly ConcurrentDictionary<string, Draft> _drafts = new();

    /// <summary>Identifiant dont on retient s'il a été accepté : plusieurs mots de passe sont essayés sur une même connexion.</summary>
    private sealed class PasswordTry(string user, string password) : PasswordAuthenticationMethod(user, password)
    {
        public string Password { get; } = password;
        public bool Accepted { get; private set; }

        public override AuthenticationResult Authenticate(Session session)
        {
            var result = base.Authenticate(session);
            Accepted = result == AuthenticationResult.Success;
            return result;
        }
    }

    public object Identify(IdentifyIn input)
    {
        var host = (input.Host ?? "").Trim();
        if (host.Length == 0) throw new UserError("Indique l'adresse IP de la console.");
        var (mode, port, awake) = NetworkScan.Locate(host, input.Port is > 0 and < 65536 ? input.Port : 0).GetAwaiter().GetResult();
        if (mode is null) throw awake
            ? new UserError("{0} est bien allumé, mais n'accepte ni SSH ni FTP. Active l'un des deux sur la console (sur Android : ouvre une application « serveur FTP »), puis réessaie.", host) { Code = "unreachable" }
            : new UserError("Impossible de joindre {0}:{1}. Vérifie que la console est allumée et connectée au Wi-Fi.", host, port) { Code = "unreachable" };
        var profile = new Profile { Host = host, Port = port, Mode = mode, KeyFile = (input.KeyFile ?? "").Trim().Trim('"') };
        if (mode == "ftp") return IdentifyFtp(profile, input);
        var output = Login(profile, (input.User ?? "").Trim(), input.Password ?? "", input.Os ?? "");

        NetworkScan.Remember(profile.Host, profile.Port, profile.HostFingerprint);
        var known = store.Current.Profiles.FirstOrDefault(p => p.Mode == "ssh" && p.HostFingerprint.Length > 0 && p.HostFingerprint == profile.HostFingerprint);
        if (known is not null) return new { existing = known.Id, port = profile.Port };

        OsPreset preset;
        string root;
        try { (preset, root) = OsPresets.Detect(output, input.Os ?? ""); }
        catch (UserError e) when (e.Code == "unknown-os") { (preset, root) = (OsPresets.Get("other"), ""); }
        profile.Os = preset.Id;
        profile.SshRoot = input.Root is { Length: > 0 } chosen ? chosen.Trim() : root;
        profile.ReloadCommand = preset.Reload;

        profile.Model = OsPresets.Model(output);
        // « Anbernic RG351P » si la console le dit, sinon le nom de son système.
        return Keep(profile, preset, OsPresets.IsBranded(profile.Model) ? profile.Model : preset.Id == "other" ? "" : preset.Name, []);
    }

    /// <summary>Garde la fiche en attendant que l'utilisateur lui donne un nom.</summary>
    private object Keep(Profile profile, OsPreset preset, string suggested, List<string> roots)
    {
        // Un ajout abandonné n'est pas gardé en mémoire indéfiniment.
        foreach (var (key, old) in _drafts) if (DateTime.UtcNow - old.Created > TimeSpan.FromHours(1)) _drafts.TryRemove(key, out _);
        _drafts[profile.Id] = new Draft(profile, suggested, DateTime.UtcNow);
        return new
        {
            id = profile.Id, mode = profile.Mode, os = preset.Id, osName = preset.Id == "other" ? null : preset.Name, host = profile.Host, user = profile.User, root = profile.SshRoot, roots,
            name = suggested, model = profile.Model, hasKey = profile.KeyFile.Length > 0 || profile.Mode == "ftp",
        };
    }

    // --- FTP ---

    private object IdentifyFtp(Profile profile, IdentifyIn input)
    {
        profile.KeyFile = "";
        var known = store.Current.Profiles.FirstOrDefault(p => p.Mode == "ftp" && p.Host == profile.Host && p.Port == profile.Port);
        if (known is not null) return new { existing = known.Id, port = profile.Port };
        using var fs = LoginFtp(profile, (input.User ?? "").Trim(), input.Password ?? "");
        var found = RomFinder.Search(fs);
        profile.Os = found.Os;
        profile.SshRoot = input.Root?.Trim() is { Length: > 0 } chosen ? chosen : found.Roots.FirstOrDefault() ?? "";
        return Keep(profile, OsPresets.Get(found.Os), "", found.Roots);
    }

    /// <summary>Accès à tout ce que la console partage ; les identifiants acceptés sont mis dans la fiche.</summary>
    private static FtpFs LoginFtp(Profile profile, string user, string password)
    {
        var given = user.Length > 0 || password.Length > 0;
        foreach (var (name, secret) in given ? [(user, password)] : FtpFactory)
        {
            var link = FtpLinks.Get(profile.Host, profile.Port, name, secret);
            try
            {
                link.Return(link.Rent());
                (profile.User, profile.PasswordEnc) = (name, SettingsStore.Protect(secret));
                return new FtpFs(link, "");
            }
            catch (UserError e) when (e.Code == "login") { FtpLinks.Release(link); }
            catch { FtpLinks.Release(link); throw; }
        }
        throw given
            ? new UserError("La console a refusé cet identifiant ou ce mot de passe. Vérifie-les, puis réessaie.") { Code = "login" }
            : new UserError("Cette console demande un identifiant : saisis celui qu'affiche son application FTP.") { Code = "login" };
    }

    /// <summary>Reconnaît une console FTP déjà enregistrée et trouve son dossier de jeux.</summary>
    internal RomFinder.Found DescribeFtp(Profile profile)
    {
        manager.Forget(profile.Id);
        using var fs = LoginFtp(profile, profile.User, SettingsStore.Unprotect(profile.PasswordEnc));
        var found = RomFinder.Search(fs);
        return found.Roots.Count > 0 ? found
            : throw new UserError("Connecté, mais aucun dossier de jeux trouvé. Indique-le dans les Paramètres (« Dossier des ROMs sur la console »).") { Code = "unknown-os" };
    }

    /// <summary>
    /// Ce que dit la console d'une fiche déjà enregistrée. Sans mot de passe ni clé (console éteinte au moment de l'ajout),
    /// les identifiants d'usine sont essayés maintenant et gardés s'ils conviennent.
    /// </summary>
    public string Describe(Profile profile)
    {
        manager.Forget(profile.Id);
        if (profile.PasswordEnc.Length > 0 || profile.KeyFile.Length > 0) return manager.Get(profile.Id).Exec(OsPresets.DetectScript);
        return Login(profile, "", "", profile.Os);
    }

    /// <summary>Se connecte, remplit l'identifiant accepté dans le profil, et renvoie ce que la console dit d'elle-même.</summary>
    private static string Login(Profile profile, string user, string password, string os)
    {
        var methods = new List<AuthenticationMethod>();
        if (password.Length > 0 || profile.KeyFile.Length > 0)
        {
            foreach (var name in user.Length > 0 ? [user] : os == "darkos" ? new[] { "ark", "root" } : ["root", "ark"])
            {
                if (profile.KeyFile.Length > 0) methods.Add(SshKey.Method(name, profile.KeyFile));
                if (password.Length == 0) continue;
                methods.Add(new PasswordTry(name, password));
                var keyboard = new KeyboardInteractiveAuthenticationMethod(name);
                keyboard.AuthenticationPrompt += (_, e) => { foreach (var prompt in e.Prompts) prompt.Response = password; };
                methods.Add(keyboard);
            }
        }
        else
        {
            var defaults = Factory.Where(f => user.Length == 0 || f.User == user).ToList();
            var sure = defaults.Where(f => f.Os == os).ToList();
            if (sure.Count > 0) defaults = sure;
            foreach (var name in defaults.Select(f => f.User).Append(user).Where(u => u.Length > 0).Distinct())
            {
                if (SshKey.Exists) methods.Add(SshKey.Method(name, SshKey.File));
                methods.AddRange(defaults.Where(f => f.User == name).Select(f => f.Password).Distinct().Select(p => new PasswordTry(name, p)));
            }
        }

        // Une connexion par utilisateur : les serveurs récents bloquent quelques secondes une adresse qui rate plusieurs connexions de suite.
        foreach (var group in methods.GroupBy(m => m.Username))
        {
            var tries = group.ToArray();
            using var ssh = new SshClient(new Renci.SshNet.ConnectionInfo(profile.Host, profile.Port, group.Key, tries) { Timeout = TimeSpan.FromSeconds(10) });
            ssh.HostKeyReceived += (_, e) => profile.HostFingerprint = e.FingerPrintSHA256;
            try { ssh.Connect(); }
            catch (SshAuthenticationException) { continue; }
            // Trop d'essais refusés : certains serveurs raccrochent au lieu de répondre non.
            catch (SshConnectionException) when (profile.HostFingerprint.Length > 0) { continue; }
            catch (Exception e) when (e is SocketException or SshOperationTimeoutException or SshConnectionException)
            {
                throw new UserError("Impossible de joindre {0}:{1}. Vérifie que la console est allumée et connectée au Wi-Fi.", profile.Host, profile.Port) { Code = "unreachable" };
            }

            profile.User = group.Key;
            if (tries.OfType<PasswordTry>().FirstOrDefault(t => t.Accepted) is { } accepted) profile.PasswordEnc = SettingsStore.Protect(accepted.Password);
            else if (password.Length > 0) profile.PasswordEnc = SettingsStore.Protect(password);
            else if (profile.KeyFile.Length == 0) profile.KeyFile = SshKey.File;
            using var command = ssh.CreateCommand(OsPresets.DetectScript);
            command.CommandTimeout = TimeSpan.FromSeconds(20);
            return command.Execute();
        }
        throw password.Length > 0 || profile.KeyFile.Length > 0
            ? new UserError("La console a refusé cet identifiant ou ce mot de passe. Vérifie-les, puis réessaie.") { Code = "login" }
            : new UserError("Cette console a un mot de passe personnel : saisis-le pour continuer.") { Code = "login" };
    }

    /// <summary>Enregistre la console reconnue. Un échec de la clé n'empêche pas l'ajout : il est seulement signalé.</summary>
    public (string Id, string? Note) Add(AddConsoleIn input)
    {
        if (!_drafts.TryRemove(input.Id, out var draft)) throw new UserError("Cet ajout a expiré : relance la recherche de la console.");
        var profile = draft.Profile;
        profile.Name = input.Name?.Trim() is { Length: > 0 } name ? name : draft.Suggested.Length > 0 ? draft.Suggested : "Console";
        if (input.Root?.Trim() is { Length: > 0 } root) profile.SshRoot = root;
        if (Profile.Shapes.Contains(input.Shape)) profile.Shape = input.Shape!;
        if (profile.SshRoot.Length == 0) profile.SshRoot = OsPresets.Get("other").Root;
        store.Current.Profiles.Add(profile);
        store.Save();
        if (!input.InstallKey) return (profile.Id, null);
        try { InstallKey(profile.Id); return (profile.Id, null); }
        catch (UserError e) { return (profile.Id, e.Message); }
    }

    // --- Clé SSH installée automatiquement ---

    /// <summary>
    /// Ajoute la clé de RetroScrap aux clés autorisées de la console, puis vérifie qu'elle ouvre vraiment la connexion.
    /// Si la console la refuse, la ligne ajoutée est retirée et rien ne change dans les réglages.
    /// </summary>
    public string InstallKey(string profileId)
    {
        var profile = store.Profile(profileId);
        if (profile.Mode != "ssh") throw new UserError("La clé SSH ne sert que pour une connexion en Wi-Fi.");
        var fs = manager.Get(profileId);
        var line = SshKey.PublicLine();
        var added = fs.Exec(
            "umask 077; d=~/.ssh; f=$d/authorized_keys; mkdir -p \"$d\" && touch \"$f\" || exit 1; " +
            $"if grep -qF '{line}' \"$f\"; then echo RS_KNOWN; else " +
            $"[ -s \"$f\" ] && [ -n \"$(tail -c 1 \"$f\")\" ] && echo >> \"$f\"; echo '{line}' >> \"$f\" || exit 1; echo RS_ADDED; fi; " +
            "chmod 700 \"$d\" 2>/dev/null; chmod 600 \"$f\" 2>/dev/null; true").Contains("RS_ADDED");
        try
        {
            using var test = new SshClient(new Renci.SshNet.ConnectionInfo(profile.Host, profile.Port, profile.User, SshKey.Method(profile.User, SshKey.File)) { Timeout = TimeSpan.FromSeconds(10) });
            test.HostKeyReceived += (_, e) => e.CanTrust = profile.HostFingerprint.Length == 0 || e.FingerPrintSHA256 == profile.HostFingerprint;
            test.Connect();
        }
        catch (SshAuthenticationException)
        {
            if (added) fs.Exec($"f=~/.ssh/authorized_keys; grep -vF '{line}' \"$f\" > \"$f.rs\"; cat \"$f.rs\" > \"$f\"; rm -f \"$f.rs\"; [ -s \"$f\" ] || rm -f \"$f\"; true");
            throw new UserError("Cette console refuse les clés SSH (c'est le cas de Knulli et Batocera quand la carte est en exFAT). Rien n'a été changé : ton mot de passe reste enregistré, chiffré, et tu n'as pas à le ressaisir.");
        }
        catch (Exception e) when (e is SshException or SocketException)
        {
            throw new UserError("La connexion avec la console a été perdue. Vérifie qu'elle est allumée et en Wi-Fi, puis réessaie.") { Code = "connection-lost" };
        }
        profile.KeyFile = SshKey.File;
        store.Save();
        manager.Forget(profileId);
        return Tr.T("Clé SSH installée : cette console s'ouvre maintenant sans mot de passe.");
    }
}

/// <summary>Clé SSH propre à RetroScrap, créée la première fois qu'elle sert et gardée dans le dossier de réglages de l'utilisateur.</summary>
public static class SshKey
{
    private static readonly object Gate = new();

    public static string File { get; } = Path.Combine(AppPaths.DataDir, "ssh", "id_ed25519");
    public static bool Exists => System.IO.File.Exists(File) && System.IO.File.Exists(File + ".pub");

    public static AuthenticationMethod Method(string user, string file)
    {
        try { return new PrivateKeyAuthenticationMethod(user, new PrivateKeyFile(file)); }
        catch (Exception e) when (e is IOException or SshException or UnauthorizedAccessException or ArgumentException)
        {
            throw new UserError("Clé SSH illisible ({0}) : {1}", file, e.Message);
        }
    }

    /// <summary>Ligne à ajouter aux clés autorisées. Elle ne contient ni nom d'utilisateur ni nom de PC.</summary>
    public static string PublicLine()
    {
        lock (Gate)
        {
            if (!Exists) Create();
            return System.IO.File.ReadAllText(File + ".pub").Trim();
        }
    }

    private static void Create()
    {
        var generator = new Org.BouncyCastle.Crypto.Generators.Ed25519KeyPairGenerator();
        generator.Init(new Org.BouncyCastle.Crypto.Parameters.Ed25519KeyGenerationParameters(new Org.BouncyCastle.Security.SecureRandom()));
        var pair = generator.GenerateKeyPair();
        var secret = Convert.ToBase64String(Org.BouncyCastle.Crypto.Utilities.OpenSshPrivateKeyUtilities.EncodePrivateKey(pair.Private));
        var open = Convert.ToBase64String(Org.BouncyCastle.Crypto.Utilities.OpenSshPublicKeyUtilities.EncodePublicKey(pair.Public));
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, "-----BEGIN OPENSSH PRIVATE KEY-----\n" + string.Join('\n', secret.Chunk(70).Select(c => new string(c))) + "\n-----END OPENSSH PRIVATE KEY-----\n");
        System.IO.File.WriteAllText(File + ".pub", $"ssh-ed25519 {open} RetroScrap\n");
    }
}

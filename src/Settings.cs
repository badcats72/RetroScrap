using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RetroScrap;

/// <summary>
/// Erreur destinée à être affichée telle quelle à l'utilisateur. Le message est un modèle en français ({0}, {1}…),
/// traduit dans la langue de l'interface. <see cref="Code"/> permet à l'interface de réagir sans lire le texte.
/// </summary>
public sealed class UserError(string message, params object?[] args) : Exception(Tr.F(message, args))
{
    public string? Code { get; init; }
}

public sealed class Profile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Os { get; set; } = "other";
    public string Mode { get; set; } = "ssh";          // "ssh", "ftp" ou "local"
    public string Host { get; set; } = "";
    public int Port { get; set; } = 22;
    public string User { get; set; } = "root";
    public string PasswordEnc { get; set; } = "";
    public string KeyFile { get; set; } = "";          // clé SSH privée (facultatif), utilisée avant le mot de passe
    public string HostFingerprint { get; set; } = "";
    public string SshRoot { get; set; } = "/roms";
    public string LocalRoot { get; set; } = "";
    public string ReloadCommand { get; set; } = "";
    public string Model { get; set; } = "";            // modèle annoncé par la console, s'il est connu
    public string Shape { get; set; } = "";            // forme choisie par l'utilisateur ; vide = devinée (ui/shapes.js)

    public static readonly string[] Shapes = ["horizontal", "vertical", "clamshell", "dual", "slider", "other"];
}

public sealed class AppSettings
{
    public string SgdbKeyEnc { get; set; } = "";
    public int MaxImageWidth { get; set; } = 960;
    public bool CheckUpdates { get; set; } = true;
    public string Theme { get; set; } = "dark";        // apparence : voir Look.cs
    public string Accent { get; set; } = "red";
    public List<Profile> Profiles { get; set; } = [];
}

public static class AppPaths
{
    // RETROSCRAP_DATA isole les données, par exemple pour tester sans toucher aux vrais réglages.
    private static readonly string? Override = Environment.GetEnvironmentVariable("RETROSCRAP_DATA");

    public static string DataDir { get; } = Make(Environment.SpecialFolder.ApplicationData);
    public static string LocalDir { get; } = Make(Environment.SpecialFolder.LocalApplicationData);
    public static string CacheDir { get; } = Directory.CreateDirectory(Path.Combine(LocalDir, "cache")).FullName;
    public static string WebViewDir { get; } = Directory.CreateDirectory(Path.Combine(LocalDir, "webview")).FullName;

    private static string Make(Environment.SpecialFolder f) =>
        Directory.CreateDirectory(Path.Combine(Override ?? Environment.GetFolderPath(f), "RetroScrap")).FullName;
}

/// <summary>Paramètres persistés ; les secrets sont chiffrés avec DPAPI (liés au compte Windows).</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _file = Path.Combine(AppPaths.DataDir, "settings.json");
    private readonly object _gate = new();

    public AppSettings Current { get; }

    public SettingsStore()
    {
        AppSettings? loaded = null;
        if (File.Exists(_file))
        {
            try { loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file)); }
            catch (JsonException e)
            {
                Log.Error("Réglages illisibles, copie gardée dans settings.json.corrompu", e);
                File.Copy(_file, _file + ".corrompu", true);
            }
        }
        Current = loaded ?? Seed();
        if (loaded is null) Save();
    }

    // Premier lancement : aucune console, l'interface ouvre directement l'écran d'ajout.
    private static AppSettings Seed() => new();

    public void Save()
    {
        lock (_gate)
        {
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, Json));
            File.Move(tmp, _file, true);
        }
    }

    public Profile Profile(string id) =>
        Current.Profiles.FirstOrDefault(p => p.Id == id) ?? throw new UserError("Console inconnue.");

    public static string Protect(string value) => value.Length == 0
        ? ""
        : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));

    public static string Unprotect(string value)
    {
        if (value.Length == 0) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return ""; }
    }
}

/// <summary>Réglages connus de chaque système de console. Le mot de passe n'est qu'une indication affichée, jamais utilisé tel quel.</summary>
public sealed record OsPreset(string Id, string Name, string Root, string User, string Reload, string PasswordHint);

public static class OsPresets
{
    public static readonly OsPreset[] All =
    [
        new("knulli", "Knulli", "/userdata/roms", "root", "curl -s http://127.0.0.1:1234/reloadgames", "linux"),
        new("batocera", "Batocera", "/userdata/roms", "root", "curl -s http://127.0.0.1:1234/reloadgames", "linux"),
        new("rocknix", "ROCKNIX", "/storage/roms", "root", "systemctl restart essway", "rocknix"),   // affiché et modifiable dans les réglages système, partie sécurité
        new("amberelec", "AmberELEC", "/storage/roms", "root", "systemctl restart emustation", "amberelec"),
        new("darkos", "ArkOS / dArkOS", "/roms", "ark", "sudo systemctl restart emulationstation", "ark"),
        new("rogueos", "RogueOS", "/roms", "root", "sudo systemctl restart emulationstation", ""),
        new("android", "Android", "/ROMs", "", "", ""),   // en FTP : le chemin part du dossier partagé par l'application
        new("other", "Autre", "/roms", "root", "", ""),
    ];

    public static OsPreset Get(string os) => All.FirstOrDefault(p => p.Id == os) ?? All[^1];

    public static string Root(string os) => Get(os).Root;
    public static string User(string os) => Get(os).User;
    public static string Reload(string os) => Get(os).Reload;

    /// <summary>Petit script lu sur la console pour reconnaître son système et le dossier des jeux.</summary>
    public const string DetectScript =
        "cat /etc/os-release 2>/dev/null; echo; " +
        "for d in /userdata/roms /storage/roms /roms /roms2 /mnt/mmc/ROMS /mnt/sdcard/ROMS; do [ -d \"$d\" ] && echo \"RS_DIR=$d\"; done; " +
        "[ -d /mnt/mmc/MUOS ] && echo RS_MUOS; " +
        "[ -e /usr/bin/batocera-version ] && echo RS_BATOCERA; " +
        "[ -r /proc/device-tree/model ] && echo \"RS_MODEL=$(tr -d '\\000' < /proc/device-tree/model)\"; " +
        "[ -r /boot/boot/batocera.board ] && echo \"RS_BOARD=$(head -n 1 /boot/boot/batocera.board)\"; true";

    private static readonly string[] Brands = ["anbernic", "powkiddy", "odroid", "gkd", "game kiddy", "retroid", "miyoo", "trimui", "ayn", "magicx"];

    /// <summary>Modèle annoncé par la console ; Knulli et Batocera donnent parfois un nom de carte plus parlant (« rg34xx-sp »).</summary>
    public static string Model(string output)
    {
        string Line(string key) => output.Split('\n').FirstOrDefault(l => l.StartsWith(key))?[key.Length..].Trim('\0', ' ', '\r') ?? "";
        var (model, board) = (Line("RS_MODEL="), Line("RS_BOARD="));
        if (IsBranded(model)) return model;
        if (board.StartsWith("rg", StringComparison.OrdinalIgnoreCase) && board.Any(char.IsDigit)) board = board.ToUpperInvariant();
        else if (IsBranded(board)) board = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(board.Replace('-', ' '));
        else return model.Length < 60 ? model : model[..60];
        return board.Length < 40 ? board : "";
    }

    /// <summary>Vrai si ce modèle est un nom que l'utilisateur reconnaîtra, et pas celui d'une puce.</summary>
    public static bool IsBranded(string model) =>
        model.Length is > 0 and < 40 && (Brands.Any(b => model.Contains(b, StringComparison.OrdinalIgnoreCase)) || model.StartsWith("RG"));

    public static (OsPreset Preset, string Root) Detect(string output, string current)
    {
        var text = output.ToLowerInvariant();
        if (text.Contains("rs_muos"))
            throw new UserError("muOS détecté : il range ses images autrement (pas de gamelist.xml), RetroScrap ne le gère pas encore.");

        var dirs = output.Split('\n').Where(l => l.StartsWith("RS_DIR=")).Select(l => l[7..].Trim()).ToList();
        OsPreset? preset =
            text.Contains("knulli") ? Get("knulli")
            : text.Contains("rocknix") ? Get("rocknix")
            : text.Contains("amberelec") ? Get("amberelec")
            : text.Contains("batocera") || text.Contains("rs_batocera") ? Get("batocera")
            : text.Contains("rogueos") ? Get("rogueos")
            : text.Contains("arkos") ? Get("darkos")
            // Sans nom reconnaissable, le dossier des jeux suffit souvent à trancher.
            : dirs.Contains("/userdata/roms") ? Get("batocera")
            : dirs.Contains("/storage/roms") ? Get("rocknix")
            : dirs.Contains("/roms") ? Get(current is "darkos" or "rogueos" ? current : "darkos")
            : null;
        if (preset is null) throw new UserError("Système non reconnu : choisis-le dans la liste.") { Code = "unknown-os" };

        var root = dirs.Contains(preset.Root) ? preset.Root : dirs.FirstOrDefault() ?? preset.Root;
        return (preset, root);
    }
}

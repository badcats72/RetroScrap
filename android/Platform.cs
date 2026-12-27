using System.Net;
using System.Security.Cryptography;
using Android.Content;
using Android.Graphics;
using Android.Net;
using Android.OS;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using Application = Android.App.Application;
using CipherMode = Javax.Crypto.CipherMode;
using Environment = Android.OS.Environment;
using Settings = Android.Provider.Settings;

namespace RetroScrap;

/// <summary>Ce qui dépend du système. Mêmes noms que dans src/Windows/Platform.cs : tout le reste du code est commun.</summary>
internal static class Platform
{
    public const string Id = "android";
    public const string UserAgent = "(application Android)";

    private static Context App => Application.Context;

    // --- Secrets : chiffrés par une clé qui ne quitte pas le coffre d'Android ---

    private const string Store = "AndroidKeyStore", KeyName = "retroscrap", Transformation = "AES/GCM/NoPadding";
    private const int IvSize = 12;

    private static IKey SecretKey()
    {
        var store = KeyStore.GetInstance(Store)!;
        store.Load(null);
        if (store.GetKey(KeyName, null) is { } known) return known;
        using var spec = new KeyGenParameterSpec.Builder(KeyName, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm).SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone).Build();
        var maker = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Store)!;
        maker.Init(spec);
        return maker.GenerateKey()!;
    }

    public static byte[] Encrypt(byte[] data)
    {
        using var cipher = Cipher.GetInstance(Transformation)!;
        cipher.Init(CipherMode.EncryptMode, SecretKey());
        return [.. cipher.GetIV()!, .. cipher.DoFinal(data)!];   // le coffre choisit lui-même un vecteur neuf de 12 octets
    }

    /// <summary>Lève <see cref="CryptographicException"/> si le secret vient d'un autre appareil.</summary>
    public static byte[] Decrypt(byte[] data)
    {
        if (data.Length <= IvSize) throw new CryptographicException("Secret trop court");
        try
        {
            using var cipher = Cipher.GetInstance(Transformation)!;
            cipher.Init(CipherMode.DecryptMode, SecretKey(), new GCMParameterSpec(128, data, 0, IvSize));
            return cipher.DoFinal(data, IvSize, data.Length - IvSize)!;
        }
        catch (GeneralSecurityException e) { throw new CryptographicException(e.Message, e); }
    }

    // --- Système ---

    public static void OpenLink(string address)
    {
        var view = new Intent(Intent.ActionView, Android.Net.Uri.Parse(address));
        Start(view);
    }

    /// <summary>Ouvre une autre application sur l'écran où se trouve l'interface.</summary>
    public static void Start(Intent intent)
    {
        Screens.Opening();
        ((Context?)(Screens.Partner as ControlActivity) ?? Screens.Main ?? App).StartActivity(intent.AddFlags(ActivityFlags.NewTask));
    }

    public static void ShowFile(string path) => throw new UserError("Cette action n'est pas disponible sur Android.");

    public static (long Free, long Total)? Space(string folder)
    {
        using var stat = new StatFs(folder);
        return stat.TotalBytes > 0 ? (stat.AvailableBytes, stat.TotalBytes) : null;
    }

    /// <summary>
    /// Pour chaque réseau en Wi-Fi ou par câble : l'adresse de la box, et celles de cet appareil. Ni réseau mobile, ni VPN.
    /// .NET ne sait pas lire l'adresse de la box sur Android : c'est à lui qu'il faut la demander.
    /// </summary>
    public static IEnumerable<(IEnumerable<IPAddress> Boxes, IEnumerable<IPAddress> Addresses)> Networks()
    {
        var manager = (ConnectivityManager)App.GetSystemService(Context.ConnectivityService)!;
        static IPAddress Read(Java.Net.InetAddress address) => new(address.GetAddress()!);
#pragma warning disable CA1422 // la remplaçante n'annonce que les réseaux à venir
        foreach (var network in manager.GetAllNetworks() ?? [])
#pragma warning restore CA1422
        {
            if (manager.GetNetworkCapabilities(network) is not { } can || can.HasTransport(TransportType.Vpn)
                || !(can.HasTransport(TransportType.Wifi) || can.HasTransport(TransportType.Ethernet))
                || manager.GetLinkProperties(network) is not { } link) continue;
            yield return (link.Routes.Where(r => r.IsDefaultRoute && r.Gateway is not null).Select(r => Read(r.Gateway!)).ToList(),
                link.LinkAddresses.Where(a => a.Address is not null).Select(a => Read(a.Address!)).ToList());
        }
    }

    /// <summary>Mémoire interne et cartes SD (« /storage/emulated/0 », « /storage/1A2B-3C4D »).</summary>
    public static IEnumerable<string> Volumes() => (App.GetExternalFilesDirs(null) ?? [])
        .Where(d => d is not null && Environment.GetExternalStorageState(d) == Environment.MediaMounted)
        .Select(d => d.AbsolutePath[..d.AbsolutePath.IndexOf("/Android/", StringComparison.Ordinal)]);

    /// <summary>Dossiers de jeux de cet appareil, cartes SD d'abord.</summary>
    public static IEnumerable<string> GameFolders() => !Environment.IsExternalStorageManager ? []
        : Volumes().Reverse().SelectMany(v => RomFinder.Search(new LocalFs(v)).Roots.Select(root => v + root)).ToList();

    // --- Pages qui n'existent que sur Android ---

    /// <summary>La même interface que sur PC, avec une disposition pour petits écrans par-dessus.</summary>
    public static string Page(string html) => html
        .Replace("</head>", "<link rel=\"stylesheet\" href=\"/mobile.css\"></head>")
        .Replace("</body>", "<script src=\"/mobile.js\"></script><script src=\"/intro.js\"></script><script src=\"/pad.js\"></script></body>");

    private static Stream Resource(string name)
    {
#if DEBUG
        // Pendant le développement, un fichier déposé ici remplace celui de l'application sans la recompiler.
        if (File.Exists("/data/local/tmp/rsui/" + name)) return File.OpenRead("/data/local/tmp/rsui/" + name);
#endif
        return typeof(Platform).Assembly.GetManifestResourceStream("ui/" + name)!;
    }

    public static void MapRoutes(WebApplication app, HttpClient http)
    {
        app.MapGet("/mobile.css", () => Results.Stream(Resource("mobile.css"), "text/css; charset=utf-8"));
        app.MapGet("/mobile.js", () => Results.Stream(Resource("mobile.js"), "text/javascript; charset=utf-8"));

        // Les jeux de l'appareil lui-même
        app.MapGet("/api/device", () => (object)new { allowed = Environment.IsExternalStorageManager, name = DeviceName(), roots = GameFolders() });

        // « Accès à tous les fichiers » ne se demande pas par une simple question : Android ouvre sa page de réglages.
        app.MapPost("/api/device/allow", () =>
        {
            var page = new Intent(Settings.ActionManageAppAllFilesAccessPermission, Android.Net.Uri.Parse("package:" + App.PackageName));
            Start(page);
            return Results.NoContent();
        });

        // Fichiers enregistrés dans Téléchargements (voir Downloads.cs)
        app.MapGet("/api/device/downloads", () => Downloads.News());
        app.MapPost("/api/device/downloads", (string address, string name) => { Downloads.Start(address, name); return Results.NoContent(); });
        app.MapPost("/api/device/downloads/cancel", (int id) => { Downloads.Cancel(id); return Results.NoContent(); });
        app.MapPost("/api/device/downloads/show", () => { Downloads.Show(); return Results.NoContent(); });

        // Le second écran (voir Screens.cs)
        foreach (var (file, type) in new[] { ("stage.css", "text/css"), ("stage.js", "text/javascript"), ("intro.js", "text/javascript"), ("pad.js", "text/javascript") })
            app.MapGet("/" + file, () => Results.Stream(Resource(file), type + "; charset=utf-8"));
        app.MapGet("/stage", () => Results.Stream(Resource("stage.html"), "text/html; charset=utf-8"));
        app.MapGet("/api/device/screens", () => (object)new { available = Screens.Available, on = Screens.On, pad = Pad.Present, keys = (object)new { open = Pad.SwapOpen ? "B" : "A", menu = Pad.SwapMenu ? "Y" : "X" } });
        app.MapPost("/api/device/keys", (string open, string menu) => { Pad.Set(open == "B", menu == "Y"); return Results.NoContent(); });
        app.MapPost("/api/device/screens", (bool on) => { Screens.Set(on); return Results.NoContent(); });
        app.MapPost("/api/device/swap", () => { Screens.Swap(); return Results.NoContent(); });
        app.MapPost("/api/device/front", () => { Screens.Main?.RunOnUiThread(() => Screens.Main?.OpenPartner()); return Results.NoContent(); });
        app.MapPost("/api/device/look", (string page, string panel, string ink, string accent, bool light, string cancel) =>
        {
            Screens.Paint(new Style(Color.ParseColor(page), Color.ParseColor(panel), Color.ParseColor(ink), Color.ParseColor(accent), light, cancel));
            return Results.NoContent();
        });
    }

    /// <summary>« AYN Thor » ; la marque n'est pas répétée quand elle est déjà dans le modèle.</summary>
    private static string DeviceName()
    {
        var (brand, model) = (Build.Manufacturer ?? "", Build.Model ?? "");
        return model.StartsWith(brand, StringComparison.OrdinalIgnoreCase) ? model : $"{brand} {model}".Trim();
    }
}

/// <summary>Image ouverte pour être mesurée ou réduite. Lève <see cref="ArgumentException"/> si elle est illisible.</summary>
internal sealed class Picture : IDisposable
{
    private readonly byte[] _data;

    public Picture(byte[] data)
    {
        _data = data;
        // Les dimensions seulement : une grande image n'est décodée que si elle doit être réduite.
        using var options = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(data, 0, data.Length, options);
        if (options.OutWidth <= 0) throw new ArgumentException("Image illisible");
        (Width, Height) = (options.OutWidth, options.OutHeight);
        HasAlpha = PngHasAlpha(data);
    }

    public int Width { get; }
    public int Height { get; }
    public bool HasAlpha { get; }

    /// <summary>PNG : type de couleur (4 et 6 ont une couche alpha), ou palette avec transparence.</summary>
    private static bool PngHasAlpha(byte[] data)
    {
        if (ImageTool.Sniff(data) != "png" || data.Length < 26) return false;
        return data[25] is 4 or 6 || data.AsSpan(0, Math.Min(data.Length, 4096)).IndexOf("tRNS"u8) > 0;
    }

    /// <summary>PNG si l'image a de la transparence, JPEG sinon.</summary>
    public byte[] Resize(int width, int height)
    {
        // Décodée à la moitié, au quart… tant qu'elle reste plus grande que demandé : bien moins de mémoire.
        var step = 1;
        while (Width / (step * 2) >= width) step *= 2;
        using var options = new BitmapFactory.Options { InSampleSize = step };
        using var source = BitmapFactory.DecodeByteArray(_data, 0, _data.Length, options) ?? throw new ArgumentException("Image illisible");
        using var target = Bitmap.CreateScaledBitmap(source, width, height, true)!;
        using var output = new MemoryStream();
        target.Compress(HasAlpha ? Bitmap.CompressFormat.Png! : Bitmap.CompressFormat.Jpeg!, 90, output);
        if (!ReferenceEquals(target, source)) target.Recycle();
        source.Recycle();
        return output.ToArray();
    }

    public void Dispose() { }
}

using System.Diagnostics;
using System.Drawing.Imaging;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace RetroScrap;

/// <summary>
/// Ce qui dépend du système. L'application Android a les mêmes noms dans android/Platform.cs : tout le reste du code est commun.
/// </summary>
internal static class Platform
{
    public const string Id = "windows";
    public const string UserAgent = "(application de bureau)";

    // --- Secrets : chiffrés avec DPAPI, liés au compte Windows ---

    public static byte[] Encrypt(byte[] data) => ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);

    /// <summary>Lève <see cref="CryptographicException"/> si le secret vient d'un autre compte.</summary>
    public static byte[] Decrypt(byte[] data) => ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);

    // --- Système ---

    public static void OpenLink(string address) => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });

    /// <summary>Montre un fichier dans l'Explorateur.</summary>
    public static void ShowFile(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    // DriveInfo ne connaît que les lettres de lecteur : ceci marche aussi pour un partage réseau (\\KNULLI\share).
    [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceEx(string folder, out ulong free, out ulong total, out ulong allFree);

    public static (long Free, long Total)? Space(string folder) =>
        GetDiskFreeSpaceEx(folder, out var free, out var total, out _) && total > 0 ? ((long)free, (long)total) : null;

    /// <summary>Cartes SD et disques qui contiennent des jeux.</summary>
    public static IEnumerable<string> GameFolders() => DriveInfo.GetDrives()
        .Where(d => d.IsReady && d.DriveType is DriveType.Removable or DriveType.Fixed)
        .Select(d => d.RootDirectory.FullName)
        .Select(root => Directory.Exists(Path.Combine(root, "roms")) ? Path.Combine(root, "roms")
            : Directory.Exists(Path.Combine(root, "ports")) ? root : null)
        .OfType<string>();

    /// <summary>Pour chaque réseau actif : l'adresse de la box, et celles de ce PC.</summary>
    public static IEnumerable<(IEnumerable<IPAddress> Boxes, IEnumerable<IPAddress> Addresses)> Networks() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
        .Select(n => n.GetIPProperties())
        .Select(p => (p.GatewayAddresses.Select(g => g.Address), p.UnicastAddresses.Select(a => a.Address)));

    // --- Pages qui n'existent que sur PC ---

    /// <summary>L'interface du PC est ui/index.html telle quelle.</summary>
    public static string Page(string html) => html;

    public static void MapRoutes(WebApplication app, HttpClient http)
    {
        // WebView2 (affichage) : ne manque que sur de rares Windows 10 ; l'interface tourne alors dans un navigateur ordinaire.
        app.MapGet("/api/webview", () => WebViewRuntime.Status());
        app.MapPost("/api/webview/install", () => { WebViewRuntime.StartInstall(http); return WebViewRuntime.Status(); });
    }
}

/// <summary>Image ouverte pour être mesurée ou réduite. Lève <see cref="ArgumentException"/> si elle est illisible.</summary>
internal sealed class Picture : IDisposable
{
    private readonly MemoryStream _data;
    private readonly Image _image;

    public Picture(byte[] data)
    {
        _data = new MemoryStream(data);   // doit rester ouvert aussi longtemps que l'image
        _image = Image.FromStream(_data, false, false);
        HasAlpha = Image.IsAlphaPixelFormat(_image.PixelFormat);
    }

    public int Width => _image.Width;
    public int Height => _image.Height;
    public bool HasAlpha { get; }

    /// <summary>PNG si l'image a de la transparence, JPEG sinon.</summary>
    public byte[] Resize(int width, int height)
    {
        using var target = new Bitmap(width, height, HasAlpha ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(target))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.DrawImage(_image, 0, 0, width, height);
        }
        using var output = new MemoryStream();
        if (HasAlpha)
        {
            target.Save(output, ImageFormat.Png);
            return output.ToArray();
        }
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var quality = new EncoderParameters(1);
        quality.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
        target.Save(output, codec, quality);
        return output.ToArray();
    }

    public void Dispose()
    {
        _image.Dispose();
        _data.Dispose();
    }
}

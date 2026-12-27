using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Web.WebView2.Core;

namespace RetroScrap;

/// <summary>
/// WebView2, le composant de Microsoft qui affiche l'interface. Il est fourni avec Windows 11 et presque tous les Windows 10 ;
/// s'il manque, RetroScrap propose de télécharger le petit installeur officiel, dont la signature Microsoft est vérifiée avant de le lancer.
/// </summary>
public static class WebViewRuntime
{
    // Lien permanent donné par Microsoft pour cet usage (« Distribute your app and the WebView2 Runtime »).
    private const string DownloadUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
    public const string HomePage = "https://developer.microsoft.com/microsoft-edge/webview2/consumer/";

    private static readonly object Gate = new();
    private static Ffmpeg.InstallState _state = new("idle", 0, 0, "");

    /// <summary>Version installée, ou null si le composant manque.</summary>
    public static string? Version
    {
        get
        {
            try { return CoreWebView2Environment.GetAvailableBrowserVersionString() is { Length: > 0 } version ? version : null; }
            catch (Exception e) when (e is WebView2RuntimeNotFoundException or COMException or DllNotFoundException) { return null; }
        }
    }

    public static Ffmpeg.InstallState State { get { lock (Gate) return _state; } }
    public static bool Busy => State.Step is "download" or "verify" or "install";

    public static object Status()
    {
        var version = Version;
        return new { found = version is not null, version, install = State, homePage = HomePage };
    }

    private static void Set(string step, string error = "") { lock (Gate) _state = new Ffmpeg.InstallState(step, 0, 0, error); }

    /// <summary>Lance l'installation en arrière-plan ; l'avancement se lit dans <see cref="State"/>.</summary>
    public static void StartInstall(HttpClient http)
    {
        lock (Gate)
        {
            if (_state.Step is "download" or "verify" or "install") return;
            _state = new Ffmpeg.InstallState("download", 0, 0, "");
        }
        _ = Task.Run(async () =>
        {
            try { await Install(http); Set("done"); }
            catch (Exception e)
            {
                Log.Error("Installation de WebView2", e);
                Set("failed", e is UserError ? e.Message : Tr.F("Erreur inattendue : {0} — {1}", e.GetType().Name, e.Message));
            }
        });
    }

    private static async Task Install(HttpClient http)
    {
        var folder = Directory.CreateDirectory(Path.Combine(AppPaths.LocalDir, "tools")).FullName;
        var setup = Path.Combine(folder, "MicrosoftEdgeWebview2Setup.exe");
        try
        {
            await Download(http, DownloadUrl, setup);
            Set("verify");
            if (!SignedByMicrosoft(setup)) throw new UserError("Le fichier téléchargé n'est pas signé par Microsoft : il n'a pas été lancé. Passe par la page officielle.");

            Set("install");
            using var process = Process.Start(new ProcessStartInfo(setup, "/silent /install") { UseShellExecute = false })
                ?? throw new UserError("L'installation de WebView2 n'a pas abouti. Passe par la page officielle.");
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(15));
            await process.WaitForExitAsync(limit.Token);
            if (Version is null) throw new UserError("L'installation de WebView2 n'a pas abouti. Passe par la page officielle.");
        }
        finally
        {
            try { File.Delete(setup); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    internal static async Task Download(HttpClient http, string url, string target)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            response.EnsureSuccessStatusCode();
            await using var file = File.Create(target);
            await response.Content.CopyToAsync(file, limit.Token);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new UserError("Impossible de joindre Microsoft pour télécharger WebView2. Vérifie la connexion Internet, ou passe par la page officielle.");
        }
    }

    // --- Signature du fichier téléchargé ---

    internal static bool SignedByMicrosoft(string file)
    {
        if (!TrustedSignature(file)) return false;
        try
        {
#pragma warning disable SYSLIB0057   // seule façon de lire le signataire d'un exécutable ; sa validité est vérifiée juste au-dessus
            using var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(file));
#pragma warning restore SYSLIB0057
            return certificate.SubjectName.EnumerateRelativeDistinguishedNames()
                .Any(part => part.GetSingleElementType().Value == "2.5.4.10" && part.GetSingleElementValue() == "Microsoft Corporation");
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or InvalidOperationException) { return false; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfoData { public uint Size; public string FilePath; public IntPtr File; public IntPtr KnownSubject; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size; public IntPtr PolicyCallback; public IntPtr SipClient; public uint UiChoice; public uint Revocation; public uint UnionChoice;
        public IntPtr FileInfo; public uint StateAction; public IntPtr StateData; public IntPtr UrlReference; public uint ProviderFlags; public uint UiContext; public IntPtr SignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);

    /// <summary>Signature valide, non modifiée, et remontant à une autorité reconnue par Windows.</summary>
    private static bool TrustedSignature(string file)
    {
        var info = new FileInfoData { Size = (uint)Marshal.SizeOf<FileInfoData>(), FilePath = file };
        var pointer = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfoData>());
        try
        {
            Marshal.StructureToPtr(info, pointer, false);
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");   // WINTRUST_ACTION_GENERIC_VERIFY_V2
            var data = new TrustData { Size = (uint)Marshal.SizeOf<TrustData>(), UiChoice = 2, UnionChoice = 1, FileInfo = pointer };   // sans fenêtre, sur un fichier
            return WinVerifyTrust(new IntPtr(-1), ref action, ref data) == 0;
        }
        finally
        {
            Marshal.DestroyStructure<FileInfoData>(pointer);
            Marshal.FreeHGlobal(pointer);
        }
    }
}

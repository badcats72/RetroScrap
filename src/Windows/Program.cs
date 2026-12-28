using System.Security.Cryptography;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;

namespace RetroScrap;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var serveOnly = args.Contains("--serve");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Log.Error("Plantage", ex); };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            // Restes d'une connexion coupée : déjà signalés et repris par le transfert lui-même.
            if (!SshLink.IsLost(e.Exception.Flatten())) Log.Error("Tâche en arrière-plan", e.Exception);
            e.SetObserved();
        };

        // Nouvelle version tout juste téléchargée : elle prend la place de l'ancienne, puis la relance.
        if (Arg(args, "--install-over") is { } target) return Updater.InstallOver(target, Arg(args, "--wait"), Arg(args, "--lang"));

        // Une seule fenêtre à la fois : deux copies se disputeraient les réglages et le cache (sauf si l'une a ses propres réglages).
        var apart = Environment.GetEnvironmentVariable("RETROSCRAP_DATA")?.Replace('\\', '/');
        using var single = new Mutex(true, serveOnly ? "RetroScrap-serve-" + Arg(args, "--port") : "RetroScrap-single-instance" + apart, out var first);
        if (!first)
        {
            if (ShowOpened()) return 0;
            MessageBox.Show(Tr.T("RetroScrap est déjà ouvert."), "RetroScrap", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        Log.Info($"Démarrage de RetroScrap {AppInfo.Version} (Windows {Environment.OSVersion.Version})");
        var token = Arg(args, "--token") ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var port = int.TryParse(Arg(args, "--port"), out var p) ? p : WebApi.FreePort();

        var web = WebApi.Build(port, token);
        web.StartAsync().GetAwaiter().GetResult();
        var url = $"http://127.0.0.1:{port}/?t={token}";

        if (serveOnly)
        {
            web.WaitForShutdownAsync().GetAwaiter().GetResult();
            return 0;
        }

        Updater.JustUpdated = args.Contains("--updated");
        _ = Task.Run(Updater.CleanUp);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.ThreadException += (_, e) =>
        {
            Log.Error("Fenêtre", e.Exception);
            MessageBox.Show(Tr.F("Une erreur est survenue : {0}\n\nDétails dans {1}", e.Exception.Message, Log.FilePath), "RetroScrap",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        Application.Run(new MainWindow(url));
        // Inutile d'attendre une recherche ou une console éteinte ; une écriture en cours, elle, doit aller au bout.
        using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1)))
        {
            try { web.StopAsync(limit.Token).GetAwaiter().GetResult(); }
            catch (Exception e) when (e is OperationCanceledException or AggregateException) { }
        }
        for (var i = 0; i < 600 && WebApi.Writing > 0; i++) Thread.Sleep(100);
        return 0;
    }

    private static string? Arg(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>RetroScrap est déjà ouvert : sa fenêtre repasse devant.</summary>
    private static bool ShowOpened()
    {
        foreach (var other in System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Environment.ProcessPath)!))
        {
            if (other.Id == Environment.ProcessId || other.MainWindowHandle == IntPtr.Zero) continue;
            if (IsIconic(other.MainWindowHandle)) ShowWindow(other.MainWindowHandle, 9);   // SW_RESTORE
            return SetForegroundWindow(other.MainWindowHandle);
        }
        return false;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);
}

internal sealed class MainWindow : Form
{
    private readonly string _url;

    public MainWindow(string url)
    {
        _url = url;
        Text = "RetroScrap";
        WindowPlace.Restore(this);
        BackColor = Color.FromArgb(Look.Background.Red, Look.Background.Green, Look.Background.Blue);
        FormClosing += (_, _) => WindowPlace.Save(this);
        Look.Changed += () => { if (IsHandleCreated) BeginInvoke(() => Question.DarkTitle(this)); };
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (ArgumentException) { }

        Load += async (_, _) => await ShowApp();
        Updater.CloseWindow = () => BeginInvoke(Close);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Question.DarkTitle(this);
    }


    private async Task ShowApp()
    {
        if (WebViewRuntime.Version is null) { ShowMissing(); return; }

        // Juste après une fermeture, l'affichage de la fenêtre précédente peut encore se terminer : on réessaie pendant quelques secondes.
        const int busy = unchecked((int)0x800700AA);
        for (var tries = 1; !IsDisposed; tries++)
        {
            try { await ShowView(); return; }
            catch (System.Runtime.InteropServices.COMException e) when (e.HResult == busy && tries < 10) { Log.Info("Affichage encore occupé, nouvel essai"); }
            catch (Exception e) when (e is WebView2RuntimeNotFoundException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                Log.Error("WebView2", e);
                ShowMissing();
                return;
            }
            await Task.Delay(500);
        }
    }

    private async Task ShowView()
    {
        var view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
        view.CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = AppPaths.WebViewDir };
        Controls.Add(view);
        try
        {
            await view.EnsureCoreWebView2Async();
            view.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            view.CoreWebView2.Settings.AreDefaultScriptDialogsEnabled = false;
            view.CoreWebView2.ScriptDialogOpening += (_, e) =>
            {
                // La page attend la réponse, mais WebView2 interdit d'ouvrir une fenêtre pendant l'événement lui-même.
                var pause = e.GetDeferral();
                BeginInvoke(() =>
                {
                    using (pause)
                    {
                        var kind = e.Kind;
                        var answer = kind == CoreWebView2ScriptDialogKind.Beforeunload ? ""
                            : Question.Ask(this, e.Message, kind == CoreWebView2ScriptDialogKind.Prompt ? e.DefaultText : null, kind != CoreWebView2ScriptDialogKind.Alert);
                        if (answer is null) return;
                        if (kind == CoreWebView2ScriptDialogKind.Prompt) e.ResultText = answer;
                        e.Accept();
                    }
                });
            };
            // Les liens vers l'extérieur (gyan.dev, SteamGridDB…) s'ouvrent dans le navigateur habituel.
            view.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var target) && target.Scheme is "http" or "https" && !target.IsLoopback) Platform.OpenLink(target.AbsoluteUri);
            };
            _ = new Downloads(view.CoreWebView2);
            view.CoreWebView2.Navigate(_url);
        }
        catch
        {
            Controls.Remove(view);
            view.Dispose();
            throw;
        }
    }

    /// <summary>Le composant d'affichage de Microsoft manque sur ce PC : on propose de l'installer, ou de continuer dans le navigateur.</summary>
    private void ShowMissing()
    {
        BackColor = Color.FromArgb(16, 18, 24);   // cet écran n'existe qu'en sombre
        var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1 };
        var box = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Anchor = AnchorStyles.None };
        var wide = LogicalToDeviceUnits(620);

        Label Line(string text, float size, Color color) => new()
        {
            Text = text, AutoSize = true, MaximumSize = new Size(wide, 0), ForeColor = color, Font = new Font("Segoe UI", size), Margin = new Padding(0, 0, 0, LogicalToDeviceUnits(14)),
        };
        Button Choice(string text, Color back, Action action)
        {
            var button = new Button
            {
                Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = Color.White,
                Font = new Font("Segoe UI", 10.5f), Padding = new Padding(LogicalToDeviceUnits(12), LogicalToDeviceUnits(6), LogicalToDeviceUnits(12), LogicalToDeviceUnits(6)),
                Margin = new Padding(0, 0, LogicalToDeviceUnits(10), LogicalToDeviceUnits(10)), Cursor = Cursors.Hand,
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (_, _) => action();
            return button;
        }

        var soft = Color.FromArgb(168, 175, 190);
        var note = Line("", 10, soft);
        var bar = new ProgressBar { Style = ProgressBarStyle.Marquee, Width = wide, Height = LogicalToDeviceUnits(6), Visible = false, Margin = new Padding(0, 0, 0, LogicalToDeviceUnits(14)) };
        var buttons = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(wide, 0) };
        var timer = new System.Windows.Forms.Timer { Interval = 400 };

        buttons.Controls.Add(Choice(Tr.T("Installer WebView2"), Color.FromArgb(229, 56, 59), () =>
        {
            WebViewRuntime.StartInstall(new HttpClient());
            timer.Start();
        }));
        buttons.Controls.Add(Choice(Tr.T("Page officielle"), Color.FromArgb(44, 49, 62), () => Platform.OpenLink(WebViewRuntime.HomePage)));
        buttons.Controls.Add(Choice(Tr.T("Continuer dans mon navigateur"), Color.FromArgb(44, 49, 62), () =>
        {
            Platform.OpenLink(_url);
            note.Text = Tr.T("RetroScrap est ouvert dans ton navigateur. Garde cette fenêtre ouverte pendant l'utilisation.");
        }));
        timer.Tick += async (_, _) =>
        {
            var state = WebViewRuntime.State;
            buttons.Enabled = !(bar.Visible = WebViewRuntime.Busy);
            note.Text = state.Step switch
            {
                "download" => Tr.T("Téléchargement depuis Microsoft…"),
                "verify" => Tr.T("Vérification du fichier…"),
                "install" => Tr.T("Installation… (une à deux minutes, selon la connexion)"),
                "failed" => state.Error,
                _ => "",
            };
            if (WebViewRuntime.Busy) return;
            timer.Stop();
            if (state.Step != "done") return;
            Controls.Remove(page);
            page.Dispose();
            timer.Dispose();
            await ShowApp();
        };

        box.Controls.AddRange([
            Line(Tr.T("Il manque un composant de Windows"), 18, Color.White),
            Line(Tr.T("RetroScrap s'affiche grâce à WebView2, un composant gratuit de Microsoft. Il est déjà présent sur presque tous les PC, mais pas sur celui-ci. RetroScrap peut télécharger l'installeur officiel et s'en occuper."), 11, soft),
            buttons, bar, note]);
        page.Controls.Add(box, 0, 0);
        Controls.Add(page);
    }
}


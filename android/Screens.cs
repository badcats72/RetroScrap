using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Hardware.Display;
using Android.OS;
using Android.Views;
using Android.Webkit;
using Activity = Android.App.Activity;
using FrameLayout = Android.Widget.FrameLayout;
using Uri = Android.Net.Uri;

namespace RetroScrap;

/// <summary>
/// Consoles à deux écrans : celui du bas, sous les pouces, porte l'interface ; celui du haut montre le jeu.
/// Android ne dit pas lequel est en haut, et l'écran principal n'est pas toujours le même : on le déduit de leur forme
/// (voir <see cref="IsControl"/>), et l'utilisateur peut les échanger.
/// </summary>
internal static class Screens
{
    public static MainActivity? Main { get; set; }
    public static Screen? Partner { get; set; }

    private static long _opened = long.MinValue / 2;

    /// <summary>L'application ouvre elle-même une page d'Android (navigateur, choix de fichier) : l'écran recouvert n'est pas quitté.</summary>
    public static void Opening() => _opened = SystemClock.ElapsedRealtime();
    public static bool JustOpened => SystemClock.ElapsedRealtime() - _opened < 5000;

    private static ISharedPreferences Memory => Android.App.Application.Context.GetSharedPreferences("screens", FileCreationMode.Private)!;
    public static bool On => Memory.GetBoolean("both", true);

    private static bool Swapped => Memory.GetBoolean("swapped", false);

    /// <summary>Largeur et hauteur, quel que soit le sens dans lequel l'écran est tenu.</summary>
    private static (int Long, int Short) Size(Display display)
    {
        using var metrics = new Android.Util.DisplayMetrics();
#pragma warning disable CA1422 // la remplaçante ne sait mesurer que l'écran de la fenêtre en cours
        display.GetRealMetrics(metrics);
#pragma warning restore CA1422
        return (Math.Max(metrics.WidthPixels, metrics.HeightPixels), Math.Max(1, Math.Min(metrics.WidthPixels, metrics.HeightPixels)));
    }

    /// <summary>
    /// L'écran à toucher est-il <paramref name="one"/> plutôt que <paramref name="other"/> ?
    /// - De formes différentes, c'est le plus carré : AYN Thor (1240×1080 sous 1920×1080), Retroid Pocket Duo (1280×960 sous 1920×1080),
    ///   RG DDS (960×720 sous 1200×720), Ayaneo Pocket DS, Retroid Pocket Nova ou Mini avec l'écran ajouté de Retroid (1920×1080).
    /// - Tous deux larges : un écran ajouté au-dessus d'une console (Retroid Pocket 5 et 6) ou branché à un téléphone ; c'est l'appareil, écran principal.
    /// - Tous deux carrés : une console pliante à la façon de la DS (RG DS), dont l'écran principal est celui du haut.
    /// </summary>
    public static bool IsControl(Display one, Display other)
    {
        static bool Wide(Display d) => Size(d) is var (length, height) && length > height * 1.5;
        var main = one.DisplayId == Display.DefaultDisplay;
        var control = (Wide(one), Wide(other)) switch
        {
            (true, false) => false,
            (false, true) => true,
            (true, true) => main,
            _ => !main,
        };
        return control != Swapped;
    }

    private static Display? Second(Activity activity) =>
        ((DisplayManager)activity.GetSystemService(Context.DisplayService)!).GetDisplays()!
            .Where(d => d.DisplayId != activity.Display!.DisplayId && d.IsValid && !d.Flags.HasFlag(DisplayFlags.Private))
            .MaxBy(d => Size(d) is var (length, height) ? length * height : 0);

    /// <summary>L'autre écran, s'il existe et si l'utilisateur ne l'a pas désactivé.</summary>
    public static Display? Other(Activity activity) => On ? Second(activity) : null;

    public static bool Available => Main is { } main && Second(main) is not null;

    public static void Set(bool on) => Remember("both", on);
    public static void Swap() => Remember("swapped", !Swapped);

    private static void Remember(string choice, bool value)
    {
        Memory.Edit()!.PutBoolean(choice, value)!.Commit();
        Main?.RunOnUiThread(() => { Partner?.Finish(); Main?.Reopen(); });
    }

    public static void Paint(Style look)
    {
        foreach (var screen in new[] { Main, Partner }) screen?.RunOnUiThread(() => screen.Paint(look));
    }
}

/// <summary>Ce qu'Android doit savoir de l'interface pour s'accorder avec elle : couleurs du thème, et « Annuler » dans la langue choisie.</summary>
internal sealed record Style(Color Page, Color Panel, Color Ink, Color Accent, bool Light, string Cancel);

/// <summary>Les boutons de la console, ou d'une manette. Ce qu'ils font est décidé par l'interface (voir ui/pad.js).</summary>
internal static class Pad
{
    /// <summary>Cet appareil a-t-il des boutons de jeu ?</summary>
    public static bool Present => (InputDevice.GetDeviceIds() ?? []).Any(id => InputDevice.GetDevice(id) is { IsVirtual: false } device && device.SupportsSource(InputSourceType.Gamepad));

    // Selon les consoles, et l'habitude de chacun, on valide avec A ou avec B : au choix dans Paramètres → Apparence.
    private static ISharedPreferences Memory => Android.App.Application.Context.GetSharedPreferences("pad", FileCreationMode.Private)!;
    public static bool SwapOpen { get; private set; } = Memory.GetBoolean("open", false);
    public static bool SwapMenu { get; private set; } = Memory.GetBoolean("menu", false);

    public static void Set(bool open, bool menu)
    {
        Memory.Edit()!.PutBoolean("open", SwapOpen = open)!.PutBoolean("menu", SwapMenu = menu)!.Apply();
    }

    /// <summary>Nom du bouton pour l'interface ; null si ce n'en est pas un, ou s'il vient d'un vrai clavier, qui garde ses habitudes.</summary>
    public static string? Name(KeyEvent key)
    {
        if (key.Device is { IsVirtual: false, KeyboardType: InputKeyboardType.Alphabetic } keyboard && !keyboard.SupportsSource(InputSourceType.Gamepad)) return null;
        return key.KeyCode switch
        {
            Keycode.DpadUp => "up", Keycode.DpadDown => "down", Keycode.DpadLeft => "left", Keycode.DpadRight => "right",
            Keycode.DpadCenter => "ok",
            Keycode.ButtonA => SwapOpen ? "back" : "ok", Keycode.ButtonB => SwapOpen ? "ok" : "back",
            Keycode.ButtonL1 => "previous", Keycode.ButtonR1 => "next",
            Keycode.ButtonX => SwapMenu ? "search" : "menu", Keycode.ButtonY => SwapMenu ? "menu" : "search", Keycode.ButtonStart => "save",
            _ => null,
        };
    }
}

/// <summary>Un écran de l'application : une page servie par le serveur interne, dans un navigateur sans bouton.</summary>
public abstract class Screen : Activity
{
    protected const string Second = "io.github.badcats72.retroscrap.second";
    protected const ConfigChanges Kept = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout
        | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.UiMode | ConfigChanges.Density;
    private const int ChooseFile = 1;

    private WebView? _view;
    private FrameLayout? _frame;
    private IValueCallback? _chosen;
    private bool _ready, _drawn, _reopen;
    private bool _buttons;   // dernière action : un bouton de la console, et non un doigt
    private int _display;
    private Style _look = new(Color.Rgb(16, 18, 24), Color.Rgb(30, 34, 43), Color.White, Color.Rgb(229, 56, 59), false, "Annuler");

    /// <summary>Déplacé par Android sur l'autre écran : son rôle n'est plus le bon.</summary>
    protected bool Moved => Display!.DisplayId != _display;

    /// <summary>L'écran que cette page occupait vient d'être débranché.</summary>
    public bool WasOn(int display) => _display == display;

    protected void Open(bool stage)
    {
        _display = Display!.DisplayId;
        _view = new WebView(this);
        _view.SetBackgroundColor(Color.Transparent);
        _view.DefaultFocusHighlightEnabled = false;   // sinon Android voile tout l'écran de gris dès qu'un bouton est pressé
        _view.Settings.JavaScriptEnabled = true;
        _view.Settings.DomStorageEnabled = true;
        _view.Settings.UseWideViewPort = _view.Settings.LoadWithOverviewMode = true;   // laisse la page choisir sa largeur (voir fitScreen dans mobile.js)
        _view.Settings.MediaPlaybackRequiresUserGesture = false;
        _view.Settings.TextZoom = 100;   // l'interface a ses propres tailles : un grossissement d'Android la ferait déborder
        _view.SetWebViewClient(new Client(() => _ready = true));
        _view.SetWebChromeClient(new Chrome(this));
        // Laisse la place des barres d'Android, même sur les versions qui étendent les applications dessous.
        _frame = new FrameLayout(this);
        _frame.SetFitsSystemWindows(!stage);
        _frame.AddView(_view, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        SetContentView(_frame);
        _view.RequestFocus();   // sinon Android garde pour lui le premier bouton pressé
        // Android garde le logo de l'application à l'écran tant que rien n'est dessiné : l'interface n'apparaît qu'une fois chargée.
        _frame.ViewTreeObserver!.AddOnPreDrawListener(new FirstDraw(_frame, () => _ready, () =>
        {
            _drawn = true;
            if (_reopen) Recreate();
        }));
        if (OperatingSystem.IsAndroidVersionAtLeast(33)) OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(0, new BackCallback(Back));

        // Un écran peu haut n'a pas de place à donner à l'heure ; elle revient en glissant depuis le bord.
        if (stage || Resources!.Configuration!.ScreenHeightDp < 600)
        {
            var bars = Window!.InsetsController!;
            bars.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
            bars.Hide(stage ? WindowInsets.Type.SystemBars() : WindowInsets.Type.StatusBars());
        }
        if (stage) Window!.AddFlags(WindowManagerFlags.LayoutNoLimits);
        _ = Load(stage);
    }

    private async Task Load(bool stage)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var url = await Task.Run(() => Server.Url);
            Log.Info($"RetroScrap {AppInfo.Version} (Android {Android.OS.Build.VERSION.Release}, {Android.OS.Build.Model}) : serveur prêt en {started.ElapsedMilliseconds} ms");
#if DEBUG
            Android.Util.Log.Debug("RetroScrap", $"{url}?t={Server.Token}");   // pour ouvrir la même interface depuis le PC pendant le développement
#endif
            CookieManager.Instance!.SetCookie(url, "rs=" + Server.Token);
            _view?.LoadUrl(url + (stage ? "stage" : ""));
        }
        catch (Exception e)
        {
            Log.Error("Démarrage", e);
            Android.Util.Log.Error("RetroScrap", e.ToString());
            _view?.LoadData($"<body style='background:#101218;color:#e8eaf0;font-family:sans-serif;padding:2em'>RetroScrap : {WebUtility.HtmlEncode(e.Message)}", "text/html; charset=utf-8", null);
        }
    }

    /// <summary>L'interface ferme une fenêtre ou revient d'un écran ; s'il ne reste rien à fermer, l'application passe en arrière-plan.</summary>
    protected virtual void Back() => _view?.EvaluateJavascript("typeof goBack === 'function' && goBack()",
        new Answer(done =>
        {
            if (done == "true") return;
            Twin?.Leave();
            Leave();
        }));

    /// <summary>
    /// Repart de zéro avec l'autre rôle. Jamais avant le premier affichage : Android laisserait son logo de démarrage
    /// par-dessus la nouvelle page.
    /// </summary>
    public void Reopen() { if (_drawn) Recreate(); else _reopen = true; }

    protected bool Showing { get; private set; }
    private bool _active;   // au premier plan de son écran
    private HomeButton? _home;

    protected override void OnStart()
    {
        base.OnStart();
        Showing = true;
        Stay();
        // Seulement tant que la page est affichée : Android garderait les anciennes pressions en réserve, et l'application se fermerait en s'ouvrant.
        var filter = new IntentFilter(HomeButton.Pressed);
        if (OperatingSystem.IsAndroidVersionAtLeast(33)) RegisterReceiver(_home = new HomeButton(this), filter, ReceiverFlags.NotExported);
        else RegisterReceiver(_home = new HomeButton(this), filter);
    }

    protected override void OnResume() { base.OnResume(); _active = true; }
    protected override void OnPause() { base.OnPause(); _active = false; }

    /// <summary>L'autre page de l'application, sur l'autre écran.</summary>
    protected virtual Screen? Twin => Screens.Main;

    private int _leaving;

    protected override void OnStop()
    {
        base.OnStop();
        Showing = false;
        if (_home is not null) UnregisterReceiver(_home);
        _home = null;
        // Accueil, ou une autre application, ne vide qu'un des deux écrans : l'autre suit. Sauf si l'application a elle-même ouvert
        // le navigateur ou un choix de fichier, ou si l'on vient d'éteindre l'écran.
        var on = ((Android.OS.PowerManager)GetSystemService(PowerService)!).IsInteractive && Display?.State != DisplayState.Off;
        if (on && !IsFinishing && !IsChangingConfigurations && !Screens.JustOpened) Twin?.Leave();
    }

    /// <summary>
    /// L'utilisateur quitte cette page. <see cref="OnStop"/> peut tarder si l'accueil est lent à s'ouvrir : l'autre écran suit sans attendre.
    /// </summary>
    protected override void OnUserLeaveHint()
    {
        base.OnUserLeaveHint();
        if (Twin is null || Screens.JustOpened) return;
        _frame?.PostDelayed(() => { if (!_active && Showing && !IsFinishing) { Twin?.Leave(); Leave(); } }, 200);
    }

    /// <summary>Bouton Accueil : chaque écran encore affiché s'en va, même si Android ne montre l'accueil que sur l'autre.</summary>
    private sealed class HomeButton(Screen screen) : BroadcastReceiver
    {
        public const string Pressed = "android.intent.action.CLOSE_SYSTEM_DIALOGS";
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (intent?.GetStringExtra("reason") == "homekey" && screen.Twin is not null) screen.Leave();
        }
    }

    /// <summary>Bouton Retour pressé sur l'autre écran.</summary>
    public void Press() => Back();

    /// <summary>
    /// L'application passe en arrière-plan : cet écran s'en va avec l'autre. Le second se ferme pour de bon : tant qu'il y reste une page,
    /// certaines consoles n'y remettent pas leur accueil. Seul un travail en cours (choix à enregistrer, envoi) la garde ouverte dessous.
    /// </summary>
    public void Leave()
    {
        if (!Showing || IsFinishing) return;
        var turn = ++_leaving;
        if (this == Screens.Main && Twin is null) { MoveTaskToBack(true); return; }
        Hide(true);
        void Go(bool keep) => _frame?.PostDelayed(() =>   // le temps que le noir soit affiché
        {
            if (turn != _leaving) return;
            if (keep) MoveTaskToBack(true); else FinishAndRemoveTask();
            if (Display?.DisplayId == 0) _frame?.PostDelayed(() => { if (turn == _leaving && _active) GoHome(); }, 600);
        }, 60);
        if (this == Screens.Main) Go(keep: true);
        else _view?.EvaluateJavascript("typeof busy === 'function' && busy()", new Answer(busy => Go(keep: busy == "true")));
    }

    /// <summary>Certains accueils ne reprennent pas leur place d'eux-mêmes : on les appelle.</summary>
    private void GoHome()
    {
        try { StartActivity(new Intent(Intent.ActionMain).AddCategory(Intent.CategoryHome)!.AddFlags(ActivityFlags.NewTask)); }
        catch (ActivityNotFoundException e) { Log.Error("Accueil", e); }
    }

    /// <summary>L'application vient d'être rouverte : ne pas fermer cet écran.</summary>
    public void Stay() { _leaving++; Hide(false); }

    /// <summary>Un écran où aucun accueil ne revient garde affichée la dernière image qu'il a reçue : elle doit être noire.</summary>
    private void Hide(bool hide)
    {
        if (_frame is null || hide == (_frame.Visibility == ViewStates.Invisible)) return;
        _frame.Visibility = hide ? ViewStates.Invisible : ViewStates.Visible;
        if (!hide) { Paint(_look); return; }
        Window!.SetBackgroundDrawable(new ColorDrawable(Color.Black));
        if (OperatingSystem.IsAndroidVersionAtLeast(35)) return;
        Window.SetStatusBarColor(Color.Black);
        Window.SetNavigationBarColor(Color.Black);
    }

    /// <summary>Les barres d'Android suivent le thème choisi dans l'application.</summary>
    internal void Paint(Style look)
    {
        _look = look;
        _frame?.SetBackgroundColor(look.Page);
        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            Window!.SetStatusBarColor(look.Page);
            Window.SetNavigationBarColor(look.Page);
        }
        const int both = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
        Window!.InsetsController?.SetSystemBarsAppearance(look.Light ? both : 0, both);
    }

    /// <summary>
    /// Question posée par l'interface (<c>confirm</c>, <c>alert</c>, <c>prompt</c>). La boîte d'Android parlerait de « la page 127.0.0.1 »
    /// et n'aurait ni les couleurs ni la langue de l'application.
    /// </summary>
    private bool Ask(string? message, JsResult answer, bool canRefuse, string? start = null)
    {
        var style = _look.Light ? Android.Resource.Style.ThemeMaterialLightDialogAlert : Android.Resource.Style.ThemeMaterialDialogAlert;
        using var builder = new Android.App.AlertDialog.Builder(this, style);
        float dp = Resources!.DisplayMetrics!.Density;
        var field = start is null ? null : new Android.Widget.EditText(builder.Context) { Text = start };
        builder.SetMessage(message);
        builder.SetPositiveButton("OK", (_, _) => { if (field is null) answer.Confirm(); else ((JsPromptResult)answer).Confirm(field.Text); });
        if (canRefuse) builder.SetNegativeButton(_look.Cancel, (_, _) => answer.Cancel());
        if (field is not null)
        {
            field.SetSingleLine();
            field.SelectAll();
            field.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(_look.Accent);
            // Écran large et peu haut : sans ces options, le clavier prendrait tout l'écran et cacherait la question.
            field.ImeOptions = Android.Views.InputMethods.ImeAction.Done | (Android.Views.InputMethods.ImeAction)(Android.Views.InputMethods.ImeFlags.NoExtractUi | Android.Views.InputMethods.ImeFlags.NoFullscreen);
            var box = new FrameLayout(builder.Context!);
            box.SetPadding((int)(20 * dp), 0, (int)(20 * dp), 0);
            box.AddView(field);
            builder.SetView(box);
        }

        var dialog = builder.Create()!;
        dialog.CancelEvent += (_, _) => answer.Cancel();
        GradientDrawable Shape(Color fill, float radius)
        {
            var shape = new GradientDrawable();
            shape.SetColor(fill);
            shape.SetCornerRadius(radius * dp);
            return shape;
        }
        dialog.Window!.SetBackgroundDrawable(new InsetDrawable(Shape(_look.Panel, 20), (int)(20 * dp)));
        dialog.SetOnKeyListener(new Buttons());
        dialog.Show();
        if (field is not null)
        {
            field.RequestFocus();
            field.EditorAction += (_, _) => dialog.GetButton((int)DialogButtonType.Positive)!.PerformClick();   // la touche ✓ du clavier
            field.PostDelayed(() => (GetSystemService(InputMethodService) as Android.Views.InputMethods.InputMethodManager)?.ShowSoftInput(field, Android.Views.InputMethods.ShowFlags.Implicit), 200);
        }
        foreach (var which in new[] { DialogButtonType.Positive, DialogButtonType.Negative })
        {
            if (dialog.GetButton((int)which) is not { } button) continue;
            button.SetTextColor(which == DialogButtonType.Positive ? _look.Accent : _look.Ink);
            // Avec les boutons de la console, on doit voir lequel des deux est choisi.
            var frame = Shape(Color.Transparent, 10);
            frame.SetStroke((int)(3 * dp), _look.Ink);
            var states = new StateListDrawable();
            states.AddState([Android.Resource.Attribute.StateFocused], frame);
            button.Foreground = states;
            button.SetBackgroundColor(Color.Transparent);   // sinon grisé quand il est choisi, et le rouge ne se lit plus
        }
        // Choix déjà visible, au lieu d'attendre une première pression. « Annuler » : deux appuis rapides sur A ne doivent rien effacer.
        if (_buttons && field is null && dialog.GetButton((int)(canRefuse ? DialogButtonType.Negative : DialogButtonType.Positive)) is { } first)
        {
            first.FocusableInTouchMode = true;
            first.RequestFocus();
        }
        return true;
    }

    /// <summary>L'écran qui porte l'interface : les boutons lui reviennent, même si l'autre a été touché en dernier.</summary>
    protected virtual Screen? Control => this;

    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e is null || Pad.Name(e) is not { } name) return base.DispatchKeyEvent(e);
        if (Window!.DecorView.RootWindowInsets?.IsVisible(WindowInsets.Type.Ime()) == true)
        {
            // Clavier affiché : les flèches déplacent le curseur dans le texte, le bouton Retour referme le clavier.
            if (e.KeyCode is not (Keycode.ButtonA or Keycode.ButtonB)) return base.DispatchKeyEvent(e);
            if (name == "back" && e.Action == KeyEventActions.Down) Window.InsetsController?.Hide(WindowInsets.Type.Ime());
            return true;
        }
        if (e.Action == KeyEventActions.Down && (e.RepeatCount == 0 || name is "up" or "down" or "left" or "right")) Control?.Press(name);
        return true;
    }

    /// <summary>Le stick ferait défiler la page. Laissé à Android, il devient des flèches, avec la répétition.</summary>
    public override bool DispatchGenericMotionEvent(MotionEvent? e) => e?.IsFromSource(InputSourceType.Joystick) != true && base.DispatchGenericMotionEvent(e);

    public override bool DispatchTouchEvent(MotionEvent? e) { _buttons = false; return base.DispatchTouchEvent(e); }

    private void Press(string button)
    {
        _buttons = true;
        if (button == "back") { Back(); return; }
        // Réponse : l'endroit à toucher, en parts de la page (« 0.52,0.31 »). Un vrai contact ouvre aussi les listes, le choix d'un fichier et le clavier.
        _view?.EvaluateJavascript($"typeof padKey === 'function' ? padKey('{button}') : ''", new Answer(place =>
        {
            var at = (place ?? "").Trim('"').Split(',').Select(p => float.TryParse(p, System.Globalization.CultureInfo.InvariantCulture, out var part) ? part : -1).ToArray();
            if (at.Length == 2 && at.All(p => p is >= 0 and <= 1)) Touch(at[0] * _view!.Width, at[1] * _view.Height);
        }));
    }

    private void Touch(float x, float y)
    {
        _view!.RequestFocus();
        var now = SystemClock.UptimeMillis();
        foreach (var (action, delay) in new[] { (MotionEventActions.Down, 0), (MotionEventActions.Up, 40) })
        {
            using var touch = MotionEvent.Obtain(now, now + delay, action, x, y, 0)!;
            touch.SetSource(InputSourceType.Touchscreen);
            _view.DispatchTouchEvent(touch);
        }
    }

    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        if (keyCode != Keycode.Back) return base.OnKeyDown(keyCode, e);
        Back();
        return true;
    }

    protected override void OnDestroy()
    {
        _view?.Destroy();
        _view = null;
        base.OnDestroy();
    }

    // --- Choix d'un fichier (image, sauvegarde, ROM…) ---

    private bool Choose(IValueCallback answer, WebChromeClient.FileChooserParams request)
    {
        _chosen?.OnReceiveValue(null);
        _chosen = answer;
        var intent = request.CreateIntent()!;
        intent.PutExtra(Intent.ExtraAllowMultiple, request.Mode == ChromeFileChooserMode.OpenMultiple);
        Screens.Opening();
        try { StartActivityForResult(intent, ChooseFile); return true; }
        catch (ActivityNotFoundException) { _chosen = null; return false; }
    }

    protected override void OnActivityResult(int requestCode, Android.App.Result resultCode, Intent? data)
    {
        if (requestCode != ChooseFile) { base.OnActivityResult(requestCode, resultCode, data); return; }
        Uri[]? files = null;
        if (resultCode == Android.App.Result.Ok)
        {
            if (data?.ClipData is { } several) files = [.. Enumerable.Range(0, several.ItemCount).Select(i => several.GetItemAt(i)!.Uri!)];
            else if (data?.Data is { } one) files = [one];
        }
        using var answer = files is null ? null : new Java.Lang.Object(Android.Runtime.JNIEnv.NewArray(files), Android.Runtime.JniHandleOwnership.TransferLocalRef);
        _chosen?.OnReceiveValue(answer);
        _chosen = null;
    }

    /// <summary>Sans lui, les questions de l'interface (« Abandonner les modifications ? ») et le choix de fichiers sont ignorés.</summary>
    private sealed class Chrome(Screen screen) : WebChromeClient
    {
        public override bool OnShowFileChooser(WebView? view, IValueCallback? answer, FileChooserParams? request) => screen.Choose(answer!, request!);
        public override bool OnJsAlert(WebView? view, string? url, string? message, JsResult? answer) => screen.Ask(message, answer!, canRefuse: false);
        public override bool OnJsConfirm(WebView? view, string? url, string? message, JsResult? answer) => screen.Ask(message, answer!, canRefuse: true);
        public override bool OnJsPrompt(WebView? view, string? url, string? message, string? start, JsPromptResult? answer) => screen.Ask(message, answer!, canRefuse: true, start ?? "");
    }

    /// <summary>Dans une boîte de question, Android valide toujours avec A : on suit plutôt le choix de l'utilisateur.</summary>
    private sealed class Buttons : Java.Lang.Object, IDialogInterfaceOnKeyListener
    {
        public bool OnKey(IDialogInterface? dialog, Keycode code, KeyEvent? e)
        {
            if (dialog is not Android.App.AlertDialog box || e is null || code is not (Keycode.ButtonA or Keycode.ButtonB) || Pad.Name(e) is not { } name) return false;
            if (e.Action != KeyEventActions.Down || e.RepeatCount > 0) return true;
            if (name == "back") box.Cancel();
            else if (box.CurrentFocus is Android.Widget.Button chosen) chosen.PerformClick();
            else box.GetButton((int)DialogButtonType.Positive)?.PerformClick();
            return true;
        }
    }

    private sealed class Client(Action loaded) : WebViewClient
    {
        public override void OnPageFinished(WebView? view, string? url) => loaded();

        /// <summary>Les liens vers l'extérieur s'ouvrent dans le navigateur habituel.</summary>
        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
        {
            if (request?.Url is not { } url || url.Host == "127.0.0.1") return false;
            Platform.OpenLink(url.ToString()!);
            return true;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android33.0")]
    private sealed class BackCallback(Action back) : Java.Lang.Object, Android.Window.IOnBackInvokedCallback
    {
        public void OnBackInvoked() => back();
    }

    private sealed class FirstDraw(View view, Func<bool> ready, Action done) : Java.Lang.Object, ViewTreeObserver.IOnPreDrawListener
    {
        public bool OnPreDraw()
        {
            if (!ready()) return false;
            view.ViewTreeObserver!.RemoveOnPreDrawListener(this);
            view.PostDelayed(done, 400);   // le temps que le logo s'efface
            return true;
        }
    }

    private sealed class Answer(Action<string?> then) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => then(value?.ToString());
    }
}

/// <summary>Le serveur interne : démarré une fois, il vit aussi longtemps que l'application.</summary>
internal static class Server
{
    public static string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    private static readonly Lazy<string> Started = new(() =>
    {
        Updater.Opened();
        var port = WebApi.FreePort();
        WebApi.Build(port, Token).StartAsync().GetAwaiter().GetResult();
        return $"http://127.0.0.1:{port}/";
    });

    public static string Url => Started.Value;
}

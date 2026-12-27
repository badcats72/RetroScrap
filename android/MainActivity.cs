using Android.Content;
using Android.Content.PM;
using Android.Hardware.Display;
using Android.OS;
using Activity = Android.App.Activity;

namespace RetroScrap;

/// <summary>
/// L'écran ouvert depuis le lanceur. Sur une console à deux écrans, il montre l'interface ou le jeu en grand selon l'écran
/// où il se trouve (voir <see cref="Screens"/>), et ouvre l'autre à côté de lui.
/// </summary>
[Android.App.Activity(Label = "RetroScrap", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    WindowSoftInputMode = Android.Views.SoftInput.AdjustResize, ConfigurationChanges = Kept)]
public sealed class MainActivity : Screen
{
    private bool _stage;
    private Plugged? _plugged;
    private DisplayManager Displays => (DisplayManager)GetSystemService(DisplayService)!;

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        Screens.Main = this;
        _stage = IsStage();
        Open(_stage);
        Displays.RegisterDisplayListener(_plugged = new Plugged(this), null);
    }

    private bool IsStage() => Screens.Other(this) is { } other && !Screens.IsControl(Display!, other);

    protected override void OnStart()
    {
        base.OnStart();
        if (Moved || IsStage() != _stage) Reopen(); else OpenPartner();
    }

    /// <summary>Relancée depuis le lanceur de l'autre écran alors qu'elle est déjà ouverte.</summary>
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        OpenPartner();
    }

    /// <summary>Écran ajouté branché ou débranché pendant que l'application est ouverte.</summary>
    private sealed class Plugged(MainActivity main) : Java.Lang.Object, DisplayManager.IDisplayListener
    {
        public void OnDisplayAdded(int id) => Changed();

        public void OnDisplayRemoved(int id)
        {
            // Android déplacerait cette page par-dessus l'interface.
            if (Screens.Partner?.WasOn(id) == true) Screens.Partner.Finish();
            Changed();
        }

        public void OnDisplayChanged(int id) { }

        private void Changed()
        {
            if (!main.Showing) return;
            if (main.IsStage() != main._stage) main.Reopen(); else if (Screens.Partner is null) main.OpenPartner();
        }
    }

    public void OpenPartner()
    {
        Stay();
        Screens.Partner?.Stay();
        if (Screens.Other(this) is not { } other) return;
        var options = Android.App.ActivityOptions.MakeBasic()!;
        options.SetLaunchDisplayId(other.DisplayId);
        try { StartActivity(new Intent(this, _stage ? typeof(ControlActivity) : typeof(StageActivity)).AddFlags(ActivityFlags.NewTask), options.ToBundle()); }
        catch (Java.Lang.Exception e)
        {
            // Un écran réservé par le fabricant : l'application reste utilisable sur un seul.
            Log.Error("Second écran", e);
            if (_stage) Screens.Set(false);
        }
    }


    protected override void OnDestroy()
    {
        Displays.UnregisterDisplayListener(_plugged);
        if (Screens.Main == this)
        {
            Screens.Main = null;
            if (!IsChangingConfigurations) Screens.Partner?.Finish();
        }
        base.OnDestroy();
    }

    protected override Screen? Twin => Screens.Partner;
    protected override Screen? Control => _stage ? Screens.Partner : this;
    protected override void Back() { if (_stage) Screens.Partner?.Press(); else base.Back(); }
}

/// <summary>L'interface sur le petit écran, quand l'application a été ouverte depuis le grand.</summary>
[Android.App.Activity(Label = "RetroScrap", LaunchMode = LaunchMode.SingleInstance, TaskAffinity = Second, ExcludeFromRecents = true,
    WindowSoftInputMode = Android.Views.SoftInput.AdjustResize, ConfigurationChanges = Kept)]
public sealed class ControlActivity : Screen
{
    protected override void OnCreate(Bundle? state) { base.OnCreate(state); Screens.Partner = this; Open(stage: false); }
    protected override void OnDestroy() { if (Screens.Partner == this) Screens.Partner = null; base.OnDestroy(); }
}

/// <summary>Le jeu en grand, quand l'application a été ouverte depuis le petit écran.</summary>
[Android.App.Activity(Label = "RetroScrap", LaunchMode = LaunchMode.SingleInstance, TaskAffinity = Second, ExcludeFromRecents = true, ConfigurationChanges = Kept)]
public sealed class StageActivity : Screen
{
    protected override void OnCreate(Bundle? state) { base.OnCreate(state); Screens.Partner = this; Open(stage: true); }
    protected override void OnDestroy() { if (Screens.Partner == this) Screens.Partner = null; base.OnDestroy(); }
    protected override Screen? Control => Screens.Main;
    protected override void Back() => Screens.Main?.Press();
}

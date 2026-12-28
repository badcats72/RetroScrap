using System.Text.Json;

namespace RetroScrap;

/// <summary>
/// Place de la fenêtre, retrouvée à l'ouverture suivante (window.json). La première fois, une taille adaptée au zoom de Windows,
/// ou tout l'écran s'il est trop petit pour elle.
/// </summary>
internal sealed record WindowPlace(int X, int Y, int Width, int Height, bool Maximized)
{
    private static readonly string Saved = Path.Combine(AppPaths.LocalDir, "window.json");

    public static void Restore(Form window)
    {
        var last = Read();
        var bounds = last is null ? Rectangle.Empty : new Rectangle(last.X, last.Y, last.Width, last.Height);
        // L'écran où elle était a pu être débranché : il doit en rester assez pour l'attraper.
        var known = last is not null && Screen.AllScreens.Any(s => Rectangle.Intersect(s.WorkingArea, bounds) is { Width: > 200, Height: > 100 });
        var area = (known ? Screen.FromRectangle(bounds) : Screen.FromPoint(Cursor.Position)).WorkingArea;   // la première fois : l'écran où l'on vient de cliquer

        Size Fit(int width, int height) => new(Math.Min(window.LogicalToDeviceUnits(width), area.Width), Math.Min(window.LogicalToDeviceUnits(height), area.Height));
        window.MinimumSize = Fit(1000, 620);
        if (known)
        {
            window.StartPosition = FormStartPosition.Manual;
            window.Bounds = bounds;
        }
        else
        {
            window.StartPosition = FormStartPosition.CenterScreen;
            window.Size = Fit(1400, 900);
        }
        if (known ? last!.Maximized : window.LogicalToDeviceUnits(1400) > area.Width || window.LogicalToDeviceUnits(900) > area.Height)
            window.WindowState = FormWindowState.Maximized;
    }

    public static void Save(Form window)
    {
        var bounds = window.WindowState == FormWindowState.Normal ? window.Bounds : window.RestoreBounds;
        var place = new WindowPlace(bounds.X, bounds.Y, bounds.Width, bounds.Height, window.WindowState == FormWindowState.Maximized);
        try { File.WriteAllText(Saved, JsonSerializer.Serialize(place)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // simple confort
    }

    private static WindowPlace? Read()
    {
        try { return File.Exists(Saved) ? JsonSerializer.Deserialize<WindowPlace>(File.ReadAllText(Saved)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}

using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace RetroScrap;

/// <summary>
/// Téléchargements annoncés dans la page (en bas à droite) au lieu de la bulle d'Edge, que Windows peut placer hors de l'écran.
/// La page reçoit { type, id, name, state, received, total } et peut répondre { action: "show" | "cancel", id }.
/// </summary>
internal sealed class Downloads
{
    private readonly CoreWebView2 _web;
    private readonly Dictionary<int, CoreWebView2DownloadOperation> _all = [];
    private readonly Dictionary<int, long> _lastTold = [];

    public Downloads(CoreWebView2 web)
    {
        _web = web;
        web.DownloadStarting += (_, e) =>
        {
            e.Handled = true;   // pas de bulle d'Edge ; le fichier va quand même dans Téléchargements
            var id = _all.Count + 1;
            var operation = _all[id] = e.DownloadOperation;
            operation.BytesReceivedChanged += (_, _) => Tell(id, always: false);
            operation.StateChanged += (_, _) => Tell(id, always: true);
            Tell(id, always: true, e.ResultFilePath);
        };
        web.WebMessageReceived += (_, e) => Answer(e.WebMessageAsJson);
        // Plusieurs fichiers à la suite : Edge ouvrirait sa propre bulle pour demander l'autorisation.
        web.PermissionRequested += (_, e) =>
        {
            if (e.PermissionKind != CoreWebView2PermissionKind.MultipleAutomaticDownloads) return;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var origin) || !origin.IsLoopback) return;
            e.State = CoreWebView2PermissionState.Allow;
            e.Handled = true;
        };
    }

    private void Tell(int id, bool always, string? path = null)
    {
        var now = Environment.TickCount64;
        if (!always && now - _lastTold.GetValueOrDefault(id) < 300) return;
        _lastTold[id] = now;
        var operation = _all[id];
        var state = operation.State switch
        {
            CoreWebView2DownloadState.InProgress => "running",
            CoreWebView2DownloadState.Completed => "done",
            _ => operation.InterruptReason == CoreWebView2DownloadInterruptReason.UserCanceled ? "cancelled" : "failed",
        };
        if (state == "failed") Log.Info($"Téléchargement interrompu : {operation.InterruptReason}");
        _web.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            type = "download", id, name = Path.GetFileName(path ?? operation.ResultFilePath), state,
            received = operation.BytesReceived, total = operation.TotalBytesToReceive,
        }));
    }

    private void Answer(string json)
    {
        try
        {
            using var message = JsonDocument.Parse(json);
            // Seuls des téléchargements faits par l'application peuvent être montrés, jamais un chemin envoyé par la page.
            if (!_all.TryGetValue(message.RootElement.GetProperty("id").GetInt32(), out var operation)) return;
            switch (message.RootElement.GetProperty("action").GetString())
            {
                case "cancel": operation.Cancel(); break;
                case "show":
                    var path = operation.ResultFilePath;
                    var target = File.Exists(path) ? $"/select,\"{path}\"" : $"\"{Path.GetDirectoryName(path)}\"";
                    Process.Start(new ProcessStartInfo("explorer.exe", target) { UseShellExecute = true });
                    break;
            }
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Error("Téléchargement", e); }
    }
}

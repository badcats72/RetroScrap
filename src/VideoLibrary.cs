using System.Globalization;
using System.Text;
using System.Text.Json;

namespace RetroScrap;

/// <summary>
/// Mémoire des extraits vidéo déjà préparés, avec le nom du jeu pour lequel ils ont été faits.
/// Permet de les reproposer pour le même jeu sur une autre console, même s'il y porte un nom un peu différent.
/// </summary>
public sealed class VideoLibrary
{
    public const string FileName = "library.json";

    private sealed record Entry(string Key, string Game, string Source, DateTime Created);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly HashSet<string> StopWords =
        ["the", "of", "and", "a", "an", "le", "la", "les", "l", "de", "des", "du", "d", "et", "un", "une", "edition", "version"];

    private readonly string _file = Path.Combine(MediaCache.VideoDir, FileName);
    private readonly object _gate = new();
    private List<Entry> _entries;

    public VideoLibrary()
    {
        try { _entries = File.Exists(_file) ? JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(_file)) ?? [] : []; }
        catch (JsonException) { _entries = []; }
    }

    public void Add(string key, string game, string source)
    {
        if (string.IsNullOrWhiteSpace(game)) return;
        lock (_gate)
        {
            _entries.RemoveAll(e => e.Key == key);
            _entries.Add(new Entry(key, game.Trim(), source.Trim(), DateTime.UtcNow));
            Save();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries = [];
            Save();
        }
    }

    private void Save() => File.WriteAllText(_file, JsonSerializer.Serialize(_entries, Json));

    /// <summary>Extraits encore présents dont le nom de jeu ressemble à celui demandé, les plus proches d'abord.</summary>
    public List<Candidate> Find(string game)
    {
        var wanted = Tokens(game);
        if (wanted.Count == 0) return [];
        lock (_gate)
        {
            _entries.RemoveAll(e => !File.Exists(MediaCache.VideoFile(e.Key)));   // vidéos sorties du cache
            return _entries
                .Select(e => (Entry: e, Score: Similarity(wanted, Tokens(e.Game))))
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Entry.Created)
                .Take(8)
                .Select(x => new Candidate(x.Entry.Key, "library", "Déjà préparée", "video", 0, 0, x.Entry.Game)
                {
                    Title = x.Entry.Game + (x.Entry.Source.Length > 0 ? $" — {x.Entry.Source}" : ""),
                    Length = "0:30",
                    Preview = $"/api/proxy?key={x.Entry.Key}&full=1",
                })
                .ToList();
        }
    }

    /// <summary>
    /// Mots en commun : il faut au moins 2 mots (ou le seul mot du nom le plus court) et que 75 % des mots
    /// du nom le plus court se retrouvent dans l'autre. « need for speed - underground » ≈ « Need for Speed Underground 2 ».
    /// </summary>
    private static double Similarity(HashSet<string> a, HashSet<string> b)
    {
        if (b.Count == 0) return 0;
        var common = a.Count(b.Contains);
        var shortest = Math.Min(a.Count, b.Count);
        if (common < Math.Min(2, shortest) || common < shortest * 0.75) return 0;
        return common / (double)(a.Count + b.Count - common);   // proximité, pour le classement
    }

    private static HashSet<string> Tokens(string text)
    {
        var plain = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            plain.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }
        return plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !StopWords.Contains(w))
            .ToHashSet();
    }
}

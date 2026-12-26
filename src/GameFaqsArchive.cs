using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>
/// Sauvegardes publiées sur GameFAQs, conservées par Archive.org. Une copie de 2024 (un .zip de 9 Go) a tous les fichiers, mais
/// anonymes ; une copie plus ancienne, un .zip par console, a en plus la fiche de chacun : auteur, date, région et description.
/// Seuls les sommaires sont téléchargés (une fois), puis les petits morceaux qui concernent le jeu.
/// </summary>
public sealed partial class GameFaqsArchive(HttpClient http)
{
    /// <summary>Page du jeu sur GameFAQs, pour en savoir plus : son adresse reprend le nom du dossier (« ds/948966-need-for-speed-undercover »).</summary>
    public static string PageOf(Entry entry) => $"https://gamefaqs.gamespot.com/{entry.Folder}/saves";

    private const string Files = "https://archive.org/download/game-faqs-saves-2024-09-05/GameFAQs%20Saves%202024-09-05.zip";
    private const string Cards = "https://archive.org/download/gamefaqs_savegames/{0}_savegames.zip";
    private const int Format = 1, MaxBytes = 8 << 20, MaxFiles = 160;

    // Dossiers du .zip et formats que SaveFormats sait lire ; le reste (PS2, Xbox, Wii…) n'est même pas gardé dans le sommaire.
    private static readonly Dictionary<string, (string Folder, string[] Extensions)> Families = new()
    {
        [SaveFormats.Gba] = ("gba", [".sps", ".xps", ".gsv", ".sav", ".zip"]),
        [SaveFormats.Ds] = ("ds", [".duc", ".dst", ".dsv", ".sav", ".zip"]),
        [SaveFormats.Psp] = ("psp", [".zip"]),
        [SaveFormats.Psx] = ("ps", [".gme", ".mcr", ".mcd", ".mcs", ".psv", ".zip"]),
        [SaveFormats.N64] = ("n64", [".n64", ".zip"]),
        [SaveFormats.Nes] = ("nes", [".sav", ".zip"]),
        [SaveFormats.Snes] = ("snes", [".srm", ".sav", ".zip"]),
    };

    public sealed record Entry(string Folder, string Name, RemoteZip.Slot Slot)
    {
        /// <summary>« gba/516709-metroid-fusion » → « metroid fusion » ; l'éditeur mis devant (« disney-pixar-finding-nemo ») gênerait la comparaison.</summary>
        public string Game => Regex.Replace(Folder[(Folder.IndexOf('/') + 1)..], @"^\d+-(disneys?-(pixar-)?)?", "").Replace('-', ' ');

        /// <summary>Numéro de la sauvegarde sur GameFAQs, écrit dans son nom (« metroid-fusion.25238.xps »).</summary>
        public int Number => int.TryParse(Path.GetFileNameWithoutExtension(Name).Split('.')[^1], out var number) ? number : 0;
    }

    /// <summary>Fiche d'une sauvegarde, telle que son auteur l'a remplie.</summary>
    public sealed record Card(string Author, DateTime? Date, GameRegion Region, string Note);

    public static bool Covers(string family) => Families.ContainsKey(family);

    // --- Les fichiers ---

    private static readonly string CacheFile = Path.Combine(SaveSources.Dir, "gamefaqs.bin");
    private readonly SemaphoreSlim _gate = new(1);
    private readonly RemoteZip _zip = new(http, Files);
    private List<Entry>? _entries;

    /// <summary>Sauvegardes d'une console, d'après le sommaire (lu une seule fois, puis gardé sur le PC).</summary>
    public async Task<List<Entry>> Entries(string family, CancellationToken stop)
    {
        await _gate.WaitAsync(stop);
        try
        {
            _entries ??= Load() ?? await Fetch(stop);
            var prefix = Families[family].Folder + "/";
            return _entries.Where(e => e.Folder.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        }
        finally { _gate.Release(); }
    }

    private static List<Entry>? Load() => Cached(CacheFile, reader =>
    {
        var entries = new List<Entry>(reader.ReadInt32());
        var folder = "";
        for (var i = entries.Capacity; i > 0; i--)
        {
            if (reader.ReadString() is { Length: > 0 } next) folder = next;   // écrit seulement quand il change
            entries.Add(new Entry(folder, reader.ReadString(), ReadSlot(reader)));
        }
        return entries;
    });

    private async Task<List<Entry>> Fetch(CancellationToken stop)
    {
        var wanted = Families.Values.ToDictionary(f => f.Folder, f => f.Extensions);
        var entries = new List<Entry>();
        foreach (var (path, slot) in await _zip.List(stop))
        {
            var cut = path.LastIndexOf('/');
            if (cut > 0 && cut < path.Length - 1 && wanted.TryGetValue(path[..path.IndexOf('/')], out var extensions) && extensions.Contains(Path.GetExtension(path).ToLowerInvariant()))
                entries.Add(new Entry(path[..cut], path[(cut + 1)..], slot));
        }
        if (entries.Count == 0) throw new InvalidDataException("zip");
        Store(CacheFile, writer =>
        {
            writer.Write(entries.Count);
            var folder = "";
            foreach (var e in entries)
            {
                writer.Write(e.Folder == folder ? "" : folder = e.Folder);
                writer.Write(e.Name);
                WriteSlot(writer, e.Slot);
            }
        });
        return entries;
    }

    /// <summary>Télécharge ces fichiers, les plus récents d'abord ; <c>Left</c> : ceux qu'on a laissés, pour rester rapide.</summary>
    public async Task<(List<(Entry Entry, byte[] Data)> Files, int Left)> Read(List<Entry> entries, CancellationToken stop)
    {
        var kept = new List<Entry>();
        long bytes = 0;
        foreach (var entry in entries.OrderByDescending(e => e.Slot.Offset))
        {
            if (kept.Count >= MaxFiles || (bytes += entry.Slot.Packed) > MaxBytes) break;
            kept.Add(entry);
        }
        return (await _zip.Read(kept, e => e.Slot, stop), entries.Count - kept.Count);
    }

    // --- Leurs fiches ---

    private readonly SemaphoreSlim _cardGate = new(1);
    private readonly Dictionary<string, Dictionary<int, (GameRegion Region, RemoteZip.Slot Slot)>> _cards = [];

    /// <summary>Fiches de ces sauvegardes, par numéro. Les plus récentes n'en ont pas.</summary>
    public async Task<Dictionary<int, Card>> Describe(string family, List<Entry> entries, CancellationToken stop)
    {
        var zip = new RemoteZip(http, string.Format(CultureInfo.InvariantCulture, Cards, Families[family].Folder));
        await _cardGate.WaitAsync(stop);
        try
        {
            if (!_cards.ContainsKey(family)) _cards[family] = await CardIndex(Families[family].Folder, zip, stop);
        }
        finally { _cardGate.Release(); }

        var index = _cards[family];
        var numbers = entries.Select(e => e.Number).Where(index.ContainsKey).ToHashSet();
        var files = numbers.Select(n => index[n]).DistinctBy(x => x.Slot.Offset).Take(40).ToList();
        var cards = new Dictionary<int, Card>();
        foreach (var ((region, _), data) in await zip.Read(files, f => f.Slot, stop))
            foreach (Match m in CardText().Matches(Encoding.UTF8.GetString(data).Replace("\r", "")))
            {
                if (!int.TryParse(m.Groups["number"].Value, out var number) || !numbers.Contains(number)) continue;
                cards[number] = new Card(m.Groups["author"].Value.Trim(),
                    DateTime.TryParseExact(m.Groups["date"].Value, "MM/dd/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null,
                    region, SaveFormats.Clean(m.Groups["note"].Value));
            }
        return cards;
    }

    /// <summary>Un bloc par sauvegarde : « 18312 / From joueur (12/09/2008; 256KB) / description ».</summary>
    [GeneratedRegex(@"^(?<number>\d+)\n(From (?<author>.+?) )?\((?<date>\d\d/\d\d/\d{4});[^)\n]*\)\n(?<note>.*?)(?=\n+\d+\n(From .+ )?\(\d\d/|\z)", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex CardText();

    /// <summary>
    /// Pour chaque numéro : le fichier « description.txt » de son dossier, et la région écrite dans le nom de ce dossier
    /// (« Metroid Fusion/gameboy-advance-gameshark-save-europe/25238.xps »).
    /// </summary>
    private static async Task<Dictionary<int, (GameRegion, RemoteZip.Slot)>> CardIndex(string console, RemoteZip zip, CancellationToken stop)
    {
        var file = Path.Combine(SaveSources.Dir, $"gamefaqs-{console}.bin");
        var known = Cached(file, reader =>
        {
            var index = new Dictionary<int, (GameRegion, RemoteZip.Slot)>();
            for (var folders = reader.ReadInt32(); folders > 0; folders--)
            {
                var folder = ((GameRegion)reader.ReadByte(), ReadSlot(reader));
                for (var count = reader.ReadInt32(); count > 0; count--) index[reader.ReadInt32()] = folder;
            }
            return index;
        });
        if (known is not null) return known;

        var files = await zip.List(stop);
        var texts = files.Where(f => f.Path.EndsWith("/description.txt", StringComparison.Ordinal)).ToDictionary(f => RelPath.Dir(f.Path), f => f.Slot);
        var folders = files.GroupBy(f => RelPath.Dir(f.Path)).Where(g => texts.ContainsKey(g.Key))
            .Select(g => (Region: FolderRegion(g.Key), Slot: texts[g.Key],
                Numbers: g.Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f.Path), out var number) ? number : 0).Where(n => n > 0).ToList()))
            .Where(f => f.Numbers.Count > 0).ToList();
        Store(file, writer =>
        {
            writer.Write(folders.Count);
            foreach (var (region, slot, numbers) in folders)
            {
                writer.Write((byte)region);
                WriteSlot(writer, slot);
                writer.Write(numbers.Count);
                foreach (var number in numbers) writer.Write(number);
            }
        });
        var result = new Dictionary<int, (GameRegion, RemoteZip.Slot)>();
        foreach (var (region, slot, numbers) in folders) foreach (var number in numbers) result[number] = (region, slot);
        return result;
    }

    private static GameRegion FolderRegion(string folder) =>
        folder.EndsWith("-north-america", StringComparison.Ordinal) ? GameRegion.Usa
        : folder.EndsWith("-europe", StringComparison.Ordinal) || folder.EndsWith("-australia", StringComparison.Ordinal) ? GameRegion.Europe
        : folder.EndsWith("-japan", StringComparison.Ordinal) ? GameRegion.Japan : GameRegion.None;

    // --- Sommaires gardés sur le PC ---

    private static T? Cached<T>(string file, Func<BinaryReader, T> read) where T : class
    {
        try
        {
            if (!File.Exists(file)) return null;
            using var reader = new BinaryReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress));
            return reader.ReadInt32() == Format ? read(reader) : null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { return null; }
    }

    private static void Store(string file, Action<BinaryWriter> write)
    {
        try
        {
            using var writer = new BinaryWriter(new GZipStream(File.Create(file), CompressionLevel.Optimal));
            writer.Write(Format);
            write(writer);
        }
        catch (IOException e) { Log.Error("Sommaire des sauvegardes", e); }   // simple confort : il sera relu la prochaine fois
    }

    private static RemoteZip.Slot ReadSlot(BinaryReader reader) => new(reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt64());

    private static void WriteSlot(BinaryWriter writer, RemoteZip.Slot slot)
    {
        writer.Write((byte)slot.Method);
        writer.Write(slot.Packed);
        writer.Write(slot.Size);
        writer.Write(slot.Offset);
    }
}

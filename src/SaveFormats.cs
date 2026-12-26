using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace RetroScrap;

[Flags]
public enum GameRegion { None = 0, Usa = 1, Europe = 2, Japan = 4 }

/// <summary>
/// Sauvegarde lue dans un fichier téléchargé, prête à être importée. <c>Code</c> : identifiant du jeu quand le format le donne
/// (« AMTE », « ULUS10160 », « SLUS-00594 ») ; <c>Dump</c> : copie faite par un accessoire GBA, dont le type de puce reste à vérifier.
/// </summary>
public sealed record ReadSave(List<(string Path, byte[] Data)> Files, string Name)
{
    public string Note { get; init; } = "";
    public string Code { get; init; } = "";
    public GameRegion Region { get; init; }
    public bool Dump { get; init; }

    public long Size => Files.Sum(f => (long)f.Data.Length);
}

/// <summary>
/// Lit les sauvegardes publiées sur Internet et les ramène au format brut des émulateurs : GameShark et CodeBreaker (GBA),
/// Action Replay (DS), DexDrive et PS3 (PlayStation), dossiers PSP, et bien sûr les .sav, .srm… déjà bruts.
/// </summary>
public static partial class SaveFormats
{
    public const string Gba = "gba", Gb = "gb", Ds = "nds", Psp = "psp", Psx = "psx", Snes = "snes", Nes = "nes", N64 = "n64", MegaDrive = "megadrive";

    /// <summary>Famille d'un système de la console ; null si aucune sauvegarde publique n'est lisible pour lui.</summary>
    public static string? Family(string system) => system.ToLowerInvariant() switch
    {
        "gba" or "gbah" => Gba,
        "gb" or "gbc" or "gbh" or "gbch" or "gb2players" or "gbc2players" => Gb,
        "nds" or "ds" => Ds,
        "psp" or "pspminis" or "psp-minis" => Psp,
        "psx" or "ps1" or "playstation" => Psx,
        "snes" or "sfc" or "snesh" or "snesna" or "snes-msu1" => Snes,
        "nes" or "famicom" or "nesh" => Nes,
        "n64" => N64,
        "megadrive" or "genesis" or "genh" => MegaDrive,
        _ => null,
    };

    private const int MaxInside = 24 << 20;   // archive déballée : bien plus que n'importe quelle sauvegarde

    /// <summary>Toutes les sauvegardes utilisables d'un fichier (ou d'une archive .zip), pour ce type de console.</summary>
    public static List<ReadSave> Read(string family, string name, byte[] data)
    {
        try
        {
            return data.AsSpan().StartsWith("PK\x03\x04"u8) ? ReadAll(family, Unzip(data)) : ReadAll(family, [(name, data)]);
        }
        catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException or OverflowException or EndOfStreamException)
        {
            return [];   // fichier abîmé : les autres restent proposés
        }
    }

    public static List<(string Path, byte[] Data)> Unzip(byte[] data)
    {
        using var zip = new ZipArchive(new MemoryStream(data));
        var files = new List<(string, byte[])>();
        long total = 0;
        foreach (var entry in zip.Entries.Where(e => e.Length > 0 && e.Name.Length > 0))
        {
            if (files.Count >= 400 || (total += entry.Length) > MaxInside) break;
            using var stream = entry.Open();
            var bytes = new byte[entry.Length];
            stream.ReadExactly(bytes);
            files.Add((entry.FullName.Replace('\\', '/'), bytes));
        }
        return files;
    }

    /// <summary>Même lecture pour des fichiers déjà sortis d'une archive.</summary>
    public static List<ReadSave> ReadAll(string family, List<(string Path, byte[] Data)> files)
    {
        files = files.Where(f => !SaveFiles.IsJunk(f.Path)).ToList();
        if (family == Psp) return ReadPsp(files);
        var saves = new List<ReadSave>();
        foreach (var (path, data) in files)
        {
            if (data.AsSpan().StartsWith("PK\x03\x04"u8)) { saves.AddRange(ReadAll(family, Unzip(data).Where(f => !f.Data.AsSpan().StartsWith("PK\x03\x04"u8)).ToList())); continue; }
            var name = path.Split('/')[^1];
            var save = family switch
            {
                Gba => SharkPort(name, data) ?? GameSharkSp(name, data) ?? Raw(name, data, [".sav", ".srm", ".sa1", ".sps", ".xps"], 512, 140_000),
                Ds => ActionReplay(name, data) ?? Raw(name, data, [".sav", ".dsv", ".srm"], 512, 9 << 20),
                Psx => MemoryCard(name, data),
                Gb => Raw(name, Untrim(data), [".sav", ".srm"], 512, 131_072 + 64),
                Snes => Raw(name, data, [".srm", ".sav"], 512, 131_072 + 512),
                Nes => Raw(name, data, [".sav", ".srm"], 512, 65_536),
                MegaDrive => Raw(name, data, [".srm", ".sav"], 64, 131_072 + 512),
                N64 => ControllerPak(name, data) ?? Raw(name, data, [".srm", ".eep", ".sra", ".fla", ".mpk"], 512, 300_000),
                _ => null,
            };
            if (save is not null) saves.Add(save.Region == GameRegion.None ? save with { Region = RegionOf(name) } : save);
        }
        return saves;
    }

    /// <summary>Tailles des mémoires de sauvegarde Game Boy, dans l'ordre du code écrit en 0x149 dans la ROM.</summary>
    public static readonly int[] GbChips = [0, 2048, 8192, 32_768, 131_072, 65_536];

    /// <summary>De vieux émulateurs Game Boy coupaient la fin vide de la mémoire : elle est remise. Quelques octets en plus sont l'horloge.</summary>
    private static byte[] Untrim(byte[] data)
    {
        if (data.Length < 512 || data.Length % 512 <= 64 || data.Length > 131_072) return data;
        Array.Resize(ref data, GbChips.Where(c => c > data.Length).Min());
        return data;
    }

    /// <summary>Fichier écrit par un accessoire (Action Replay DS, GameShark et GameShark SP GBA, DexDrive, PS3) : illisible tel quel par un émulateur.</summary>
    public static bool IsAccessory(ReadOnlySpan<byte> head) =>
        head.StartsWith("ARDS0000"u8) || head.StartsWith("\x0D\0\0\0SharkPortSave"u8) || head.StartsWith("ADVSAVEG"u8) || head.StartsWith("123-456-STD"u8) || head.StartsWith("\0VSP"u8);

    private static ReadSave? Raw(string name, byte[] data, string[] extensions, int min, int max) =>
        extensions.Contains(Path.GetExtension(name).ToLowerInvariant()) && data.Length >= min && data.Length <= max && !IsBlank(data)
            ? new ReadSave([(name.EndsWith("ps", StringComparison.OrdinalIgnoreCase) ? Rename(name, ".sav") : name, data)], name) : null;   // .sps ou .xps déjà brut

    /// <summary>Mémoire jamais écrite : que des 00 ou que des FF.</summary>
    public static bool IsBlank(ReadOnlySpan<byte> data) => data.Length == 0 || (data[0] is 0 or 0xFF && data.IndexOfAnyExcept(data[0]) < 0);

    private static string Rename(string name, string extension) => Path.GetFileNameWithoutExtension(name) + extension;

    [GeneratedRegex(@"[\p{C}\s]+")]
    private static partial Regex Blanks();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+\.[\w.-]+")]
    private static partial Regex Mail();

    /// <summary>Commentaire laissé par le joueur, sur une ligne et sans adresse e-mail.</summary>
    public static string Clean(string text)
    {
        text = Mail().Replace(text, "");
        text = Blanks().Replace(text, " ").Trim(' ', '.', '-', '\uFFFD');
        if (text.All(c => char.IsDigit(c))) return "";   // reste d’un champ mal rempli
        return text.Length > 300 ? text[..300].TrimEnd() + "…" : text;
    }

    private static string Latin(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        return Clean(Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]));
    }

    // --- Région : d'après les étiquettes du nom, ou l'identifiant du jeu ---

    [GeneratedRegex(@"[\(\[](?<tag>[^\)\]]*)[\)\]]")]
    private static partial Regex Tag();

    public static GameRegion RegionOf(string name)
    {
        var region = GameRegion.None;
        foreach (Match m in Tag().Matches(name))
            foreach (var part in m.Groups["tag"].Value.Split([',', '/', '&', '+', ' '], StringSplitOptions.RemoveEmptyEntries))
                region |= part.ToLowerInvariant() switch
                {
                    "usa" or "us" or "u" or "ue" or "ntsc" or "ntsc-u" or "canada" => GameRegion.Usa,
                    "europe" or "eur" or "eu" or "e" or "pal" or "france" or "f" or "fr" or "germany" or "g" or "spain" or "italy" or "uk" or "australia" => GameRegion.Europe,
                    "japan" or "jp" or "j" or "ntsc-j" => GameRegion.Japan,
                    "ju" => GameRegion.Usa | GameRegion.Japan,
                    "world" or "w" => GameRegion.Usa | GameRegion.Europe | GameRegion.Japan,
                    _ => GameRegion.None,
                };
        return region;
    }

    /// <summary>Région d'un identifiant : « AMTE » (GBA, DS), « ULES00248 » ou « NPEH00027 » (PSP), « SLUS-00594 » (PlayStation).</summary>
    public static GameRegion RegionOfCode(string family, string code)
    {
        if (family is Gba or Ds or N64) return code.Length == 4 ? code[3] switch
        {
            'E' => GameRegion.Usa, 'J' => GameRegion.Japan,
            'P' or 'F' or 'D' or 'S' or 'I' or 'X' or 'Y' or 'U' => GameRegion.Europe, _ => GameRegion.None,
        } : GameRegion.None;
        if (code.Length < 4) return GameRegion.None;
        return code[2] switch { 'U' => GameRegion.Usa, 'E' => GameRegion.Europe, 'J' or 'P' => GameRegion.Japan, _ => GameRegion.None };
    }

    // --- Game Boy Advance ---

    /// <summary>GameShark, Action Replay… (.sps, .xps). Les mêmes fichiers existent pour PS2 : le type 0x000F0000 désigne la GBA.</summary>
    private static ReadSave? SharkPort(string name, byte[] data)
    {
        ReadOnlySpan<byte> magic = "\x0D\0\0\0SharkPortSave"u8;
        if (!data.AsSpan().StartsWith(magic)) return null;
        var at = magic.Length;
        int Int() { var value = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at)); at += 4; return value; }
        string Text()
        {
            var length = Int();
            if (length < 0 || length > 4096) throw new InvalidDataException();
            var text = Latin(data.AsSpan(at, length));
            at += length;
            return text;
        }

        if (Int() != 0x000F0000) return null;
        var (title, date, note) = (Text(), Text(), Text());
        var size = Int() - 0x1C;
        if (size is < 512 or > 131_072) return null;
        var header = data.AsSpan(at, 0x1C);
        var internalName = Latin(header[..12]);
        var payload = data.AsSpan(at + 0x1C, size).ToArray();
        if (IsBlank(payload)) return null;

        // Le titre reprend souvent le nom interne du jeu, qui n'apprend rien : seul le commentaire du joueur est gardé.
        var written = title.Length > 0 && !title.StartsWith(internalName, StringComparison.OrdinalIgnoreCase) && !internalName.StartsWith(title, StringComparison.OrdinalIgnoreCase);
        return new ReadSave([(Rename(name, ".sav"), payload)], name)
        {
            Note = Clean(string.Join(" — ", new[] { written ? title : "", Commented(date), note }.Where(t => t.Length > 0))),
            Code = GameCode(header.Slice(12, 4)),
            Region = RegionOfCode(Gba, GameCode(header.Slice(12, 4))),
            Dump = true,
        };
    }

    [GeneratedRegex(@"^(Save ?)?\d{1,4}[/.-]\d{1,2}[/.-]\d{1,4}\s+\d{1,2}:\d{2}(:\d{2})?\s*([ap]\.?\s?m?\.?)?[\s:>)]*", RegexOptions.IgnoreCase)]
    private static partial Regex DateStart();

    /// <summary>Le champ « date » contient parfois un commentaire à la suite, ou à la place.</summary>
    private static string Commented(string date) => Clean(DateStart().Replace(date, ""));

    private static string GameCode(ReadOnlySpan<byte> bytes) =>
        bytes.IndexOfAnyExceptInRange((byte)'0', (byte)'Z') < 0 ? Encoding.ASCII.GetString(bytes) : "";

    /// <summary>GameShark SP (.gsv) : le type de puce est écrit dans l'en-tête.</summary>
    private static ReadSave? GameSharkSp(string name, byte[] data)
    {
        const int start = 0x430;
        if (!data.AsSpan().StartsWith("ADVSAVEG"u8) || data.Length <= start) return null;
        var size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(0x1C)) switch { 2 => 32_768, 3 => 512, 4 => 8192, 5 => 65_536, 6 => 131_072, _ => data.Length - start };
        if (size > data.Length - start || size is < 512 or > 131_072) return null;
        var payload = data.AsSpan(start, size).ToArray();
        if (IsBlank(payload)) return null;
        return new ReadSave([(Rename(name, ".sav"), payload)], name) { Note = Latin(data.AsSpan(0x2C, 0x400)), Dump = true };
    }

    /// <summary>Puces de sauvegarde des cartouches GBA, telles que la ROM les nomme.</summary>
    public static readonly (string Marker, int Size)[] GbaChips =
        [("EEPROM_V", 8192), ("SRAM_V", 32_768), ("SRAM_F_V", 32_768), ("FLASH_V", 65_536), ("FLASH512_V", 65_536), ("FLASH1M_V", 131_072)];

    /// <summary>
    /// Ramène la copie d'un accessoire à ce que l'émulateur attend. <paramref name="chip"/> : taille de la puce (8192 = EEPROM),
    /// 0 si elle est inconnue. Une EEPROM se lit par groupes de 8 octets, que certains accessoires écrivent dans l'autre sens :
    /// la sauvegarde déjà sur la console (<paramref name="known"/>) donne le bon ; sinon il est deviné, et <c>Guessed</c> le dit.
    /// </summary>
    public static (byte[] Data, bool Guessed) FinishGba(byte[] data, int chip, byte[]? known = null, bool flip = false)
    {
        if (chip == 0 && data.Length <= 8192) chip = 8192;
        if (chip == 0) return (data, false);
        if (chip != 8192)
        {
            var full = new byte[chip];
            full.AsSpan().Fill(0xFF);   // un accessoire ne copie que 64 Ko : le reste d'une puce de 128 Ko est vierge
            data.AsSpan(0, Math.Min(chip, data.Length)).CopyTo(full);
            return (full, false);
        }

        var size = data.Length <= 512 || IsRest(data, 512) ? 512 : 8192;
        var save = data[..Math.Min(size, data.Length)];
        var turned = (byte[])save.Clone();
        for (var i = 0; i + 8 <= turned.Length; i += 8) Array.Reverse(turned, i, 8);

        var (same, opposite) = known is null ? (0, 0) : (Alike(save, known), Alike(turned, known));
        var sure = Math.Max(same, opposite) >= 8 && Math.Abs(same - opposite) * 4 > Math.Max(same, opposite);
        var turn = sure ? opposite > same : IsPlainOrder(save);
        return (turn != flip ? turned : save, !sure);
    }

    /// <summary>Octets identiques au même endroit, sans compter le vide.</summary>
    private static int Alike(byte[] a, byte[] b)
    {
        var count = 0;
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++) if (a[i] == b[i] && a[i] is not (0 or 0xFF)) count++;
        return count;
    }

    /// <summary>Au-delà de <paramref name="size"/>, il n'y a rien de plus : du vide, ou le début répété.</summary>
    private static bool IsRest(byte[] data, int size)
    {
        if (IsBlank(data.AsSpan(size, Math.Min(8192, data.Length) - size))) return true;
        for (var i = size; i < Math.Min(8192, data.Length); i++) if (data[i] != data[i - size]) return false;
        return true;
    }

    /// <summary>
    /// Sens des octets : un jeu GBA écrit ses petits nombres octet faible en tête (05 00 00 00). Un fichier d'émulateur
    /// range l'EEPROM à l'envers (00 00 00 05). On compte lesquels dominent.
    /// </summary>
    public static bool IsPlainOrder(ReadOnlySpan<byte> data)
    {
        int plain = 0, swapped = 0;
        for (var i = 0; i + 4 <= data.Length; i += 4)
        {
            var (a, b, c, d) = (data[i], data[i + 1], data[i + 2], data[i + 3]);
            if (a is not (0 or 0xFF) && b == 0 && c == 0 && d == 0) plain += 2;
            else if (d is not (0 or 0xFF) && a == 0 && b == 0 && c == 0) swapped += 2;
            else if (a is not (0 or 0xFF) && b is not (0 or 0xFF) && c == 0 && d == 0) plain++;
            else if (d is not (0 or 0xFF) && c is not (0 or 0xFF) && a == 0 && b == 0) swapped++;
        }
        return plain > swapped;
    }

    // --- Nintendo DS ---

    /// <summary>Action Replay DS (.duc, .dst) : 500 octets d'en-tête, puis la sauvegarde brute.</summary>
    private static ReadSave? ActionReplay(string name, byte[] data)
    {
        const int header = 500;
        if (!data.AsSpan().StartsWith("ARDS0000"u8) || data.Length <= header) return null;
        var size = data.Length - header;
        if (size < 512 || (size & (size - 1)) != 0) return null;   // sauvegarde compressée : illisible
        var payload = data.AsSpan(header).ToArray();
        if (IsBlank(payload)) return null;
        static string Wide(ReadOnlySpan<byte> bytes) => Clean(Encoding.Unicode.GetString(bytes).Split('\0')[0]);
        var title = Wide(data.AsSpan(16, 128));
        return new ReadSave([(Rename(name, ".sav"), payload)], name)
        {
            Note = title.StartsWith("Converted Savegame", StringComparison.OrdinalIgnoreCase) ? "" : Clean(string.Join(" — ", new[] { title, Wide(data.AsSpan(144, 192)) }.Where(t => t.Length > 0 && !t.StartsWith("Downloaded from", StringComparison.OrdinalIgnoreCase)))),
            Region = RegionOf(title),
        };
    }

    // --- PlayStation : tout devient une carte mémoire de 128 Ko ---

    private const int Card = 131_072, Block = 8192, Frame = 128;

    private static ReadSave? MemoryCard(string name, byte[] data)
    {
        byte[]? card = null;
        var note = "";
        var span = data.AsSpan();
        if (span.StartsWith("123-456-STD"u8) && data.Length > 3904 + Block)   // DexDrive (.gme), parfois coupé après la dernière partie
        {
            card = Fit(span[3904..]);
            note = Clean(string.Join(" — ", Enumerable.Range(0, 15).Select(i => Latin(data.AsSpan(64 + (i * 256), 256))).Where(t => t.Length > 2).Distinct().Take(4)));
        }
        else if (span.StartsWith("MC"u8) && data.Length >= 2 * Block) card = Fit(span);
        else if (span.StartsWith("\0VSP"u8) && data.Length >= 0x84 + Block && data[0x3C] == 1) card = Build(span.Slice(0x64, 20), span[0x84..]);   // PS3 (.psv)
        else if (data.Length > Frame && data[0] == 0x51 && (data.Length - Frame) % Block == 0) card = Build(span.Slice(10, 20), span[Frame..]);      // .mcs
        if (card is null) return null;

        var saves = Directory(card);
        if (saves.Count == 0) return null;
        var titles = Clean(string.Join(" · ", saves.Select(s => s.Title).Where(t => t.Length > 0).Distinct().Take(4)));
        var code = saves[0].File.Length >= 12 ? saves[0].File.Substring(2, 10) : "";
        return new ReadSave([(Rename(name, ".mcr"), card)], name)
        {
            Note = note.Length > 0 ? note : titles,
            Code = code,
            Region = RegionOfCode(Psx, code),
        };
    }

    private static byte[] Fit(ReadOnlySpan<byte> data)
    {
        var card = new byte[Card];
        data[..Math.Min(Card, data.Length)].CopyTo(card);
        return card;
    }

    /// <summary>Parties présentes sur la carte : nom de fichier (« BASLUS-00594… ») et titre écrit par le jeu.</summary>
    private static List<(string File, string Title)> Directory(byte[] card)
    {
        var saves = new List<(string, string)>();
        for (var i = 1; i <= 15; i++)
        {
            var entry = card.AsSpan(i * Frame, Frame);
            if (entry[0] != 0x51) continue;
            var block = card.AsSpan(i * Block, Block);
            if (!block.StartsWith("SC"u8)) continue;   // bloc absent d'un fichier coupé
            var end = block.Slice(4, 64).IndexOf((byte)0);
            var title = ShiftJis.GetString(block.Slice(4, end < 0 ? 64 : end)).Normalize(NormalizationForm.FormKC);
            saves.Add((Latin(entry.Slice(10, 20)), Clean(title)));
        }
        return saves;
    }

    private static readonly Encoding ShiftJis = CodePagesEncodingProvider.Instance.GetEncoding(932) ?? Encoding.ASCII;

    /// <summary>Carte neuve qui ne contient qu'une partie.</summary>
    private static byte[]? Build(ReadOnlySpan<byte> file, ReadOnlySpan<byte> data)
    {
        var blocks = data.Length / Block;
        if (blocks is < 1 or > 15) return null;
        var card = new byte[Card];
        void Seal(int frame)
        {
            byte sum = 0;
            for (var i = 0; i < Frame - 1; i++) sum ^= card[(frame * Frame) + i];
            card[(frame * Frame) + Frame - 1] = sum;
        }

        foreach (var frame in new[] { 0, 63 }) { "MC"u8.CopyTo(card.AsSpan(frame * Frame)); Seal(frame); }
        for (var i = 1; i <= 15; i++)
        {
            var entry = card.AsSpan(i * Frame, Frame);
            entry[0] = i > blocks ? (byte)0xA0 : i == 1 ? (byte)0x51 : i == blocks ? (byte)0x53 : (byte)0x52;
            BinaryPrimitives.WriteUInt16LittleEndian(entry[8..], i < blocks ? (ushort)i : (ushort)0xFFFF);
            if (i == 1)
            {
                BinaryPrimitives.WriteInt32LittleEndian(entry[4..], blocks * Block);
                file.CopyTo(entry[10..]);
            }
            Seal(i);
        }
        for (var i = 16; i < 36; i++)   // liste des secteurs abîmés : aucun
        {
            var entry = card.AsSpan(i * Frame, Frame);
            entry[..4].Fill(0xFF);
            entry.Slice(8, 2).Fill(0xFF);
            Seal(i);
        }
        data[..(blocks * Block)].CopyTo(card.AsSpan(Block));
        return card;
    }

    // --- Nintendo 64 ---

    /// <summary>DexDrive N64 : carte mémoire de la manette (Controller Pak).</summary>
    private static ReadSave? ControllerPak(string name, byte[] data)
    {
        const int header = 4160;
        if (!data.AsSpan().StartsWith("123-456-STD"u8) || data.Length != header + PakSize) return null;
        // Les 16 fiches de la carte commencent au 4e bloc : sans aucune, la carte est vide (le jeu enregistre ailleurs).
        var games = Enumerable.Range(0, 16).Select(i => GameCode(data.AsSpan(header + 0x300 + (i * 32), 4))).Where(c => c.Length == 4).ToList();
        if (games.Count == 0) return null;
        return new ReadSave([(Rename(name, ".mpk"), data[header..])], name) { Code = string.Join(' ', games), Region = RegionOfCode(N64, games[0]), Note = Clean(string.Join(" — ", Enumerable.Range(0, 16).Select(i => Latin(data.AsSpan(64 + (i * 256), 256))).Where(t => t.Length > 2).Distinct().Take(4))) };
    }

    private const int PakSize = 32_768, N64Size = 296_960;

    /// <summary>Un fichier par type de mémoire pour les émulateurs seuls ; RetroArch les met bout à bout dans un .srm.</summary>
    private static readonly (string Extension, int At, int Size)[] N64Parts =
        [(".eep", 0, 2048), (".mpk", 2048, 4 * PakSize), (".sra", 133_120, PakSize), (".fla", 165_888, 131_072)];

    /// <summary>
    /// Passe une sauvegarde N64 au format qu'attend la console : <paramref name="wanted"/> = « .srm » (RetroArch), ou l'extension
    /// qu'utilise son émulateur. Le reste du .srm vient de la sauvegarde actuelle : un jeu peut aussi avoir une carte de manette.
    /// </summary>
    public static (string Name, byte[] Data) FinishN64(string name, byte[] data, string wanted, byte[]? known = null)
    {
        var part = N64Parts.FirstOrDefault(p => name.EndsWith(p.Extension, StringComparison.OrdinalIgnoreCase));
        if (wanted == ".srm" && part.Size > 0)
        {
            var card = known?.Length == N64Size ? (byte[])known.Clone() : BlankN64();
            data.AsSpan(0, Math.Min(data.Length, part.Extension == ".mpk" ? PakSize : part.Size)).CopyTo(card.AsSpan(part.At));   // .mpk : la carte du joueur 1
            return (Rename(name, ".srm"), card);
        }
        var needed = N64Parts.FirstOrDefault(p => p.Extension == wanted);
        if (needed.Size > 0 && data.Length == N64Size && name.EndsWith(".srm", StringComparison.OrdinalIgnoreCase))
            return (Rename(name, wanted), data[needed.At..(needed.At + needed.Size)]);
        return (name, data);
    }

    /// <summary>Mémoires neuves : cartes de manette formatées, mémoire flash à FF.</summary>
    private static byte[] BlankN64()
    {
        var card = new byte[N64Size];
        card.AsSpan(N64Parts[3].At).Fill(0xFF);
        for (var pak = 0; pak < 4; pak++)
        {
            var page = card.AsSpan(N64Parts[1].At + (pak * PakSize), PakSize);
            for (var i = 0; i < 32; i++) page[i] = (byte)i;
            page[0] = 0x81;
            foreach (var at in (int[])[0x20, 0x60, 0x80, 0xC0]) PakId.CopyTo(page[at..]);
            for (var i = 0x100; i < PakSize; i += 2) page[i + 1] = 3;   // 0003 = page libre
            (page[0x101], page[0x103]) = (0x71, 3);
        }
        return card;
    }

    private static ReadOnlySpan<byte> PakId => [0xFF, 0xFF, 0xFF, 0xFF, 0x05, 0x1A, 0x5F, 0x13, 0, 0, 0, 0, 0, 0, 0, 0,
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x01, 0xFF, 0x66, 0x25, 0x99, 0xCD];

    // --- PSP : un dossier par sauvegarde, reconnu à son PARAM.SFO ---

    private static List<ReadSave> ReadPsp(List<(string Path, byte[] Data)> files)
    {
        var saves = new List<ReadSave>();
        foreach (var (path, data) in files.Where(f => RelPath.Name(f.Path).Equals("PARAM.SFO", StringComparison.OrdinalIgnoreCase)))
        {
            var info = PspFiles.ReadSfo(data);
            var dir = RelPath.Dir(path);
            var folder = info.GetValueOrDefault("SAVEDATA_DIRECTORY") is { Length: >= 9 } written ? written : RelPath.Name(dir);
            // Les mêmes archives existent pour PS3 (« BLUS… ») : un dossier PSP porte l'identifiant d'un jeu PSP.
            if (!PspFolder().IsMatch(folder)) continue;
            // Certains publient aussi la partie déchiffrée, pour les outils : l'émulateur attend l'autre.
            if (dir.EndsWith("decrypted", StringComparison.OrdinalIgnoreCase) && files.Any(f => RelPath.Dir(f.Path).EndsWith("encrypted", StringComparison.OrdinalIgnoreCase))) continue;
            var content = files.Where(f => RelPath.Dir(f.Path) == dir).Select(f => (folder + "/" + RelPath.Name(f.Path), f.Data)).ToList();
            if (content.Count < 2) continue;
            var code = folder[..9].ToUpperInvariant();
            saves.Add(new ReadSave(content, folder)
            {
                Note = Clean(string.Join(" — ", new[] { info.GetValueOrDefault("SAVEDATA_TITLE"), info.GetValueOrDefault("SAVEDATA_DETAIL") }.Where(t => !string.IsNullOrWhiteSpace(t)))),
                Code = code,
                Region = RegionOfCode(Psp, code),
            });
        }
        return saves;
    }

    [GeneratedRegex(@"^(U[CL][A-Z]{2}|NP[A-Z]{2})\d{5}[^/\\:]*$", RegexOptions.IgnoreCase)]
    private static partial Regex PspFolder();
}

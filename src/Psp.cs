using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace RetroScrap;

/// <summary>
/// PSP : les sauvegardes sont des dossiers nommés d'après l'identifiant du disque (ULES00968…), pas d'après la ROM.
/// L'identifiant est lu dans l'image du jeu, en n'en lisant que quelques kilo-octets.
/// </summary>
public static class PspFiles
{
    private const int Sector = 2048;

    /// <summary>Lit un morceau du fichier : position, nombre d'octets.</summary>
    public delegate byte[] Reader(long offset, int count);

    /// <summary>Identifiant du jeu sans tiret (ULES00968), ou null si l'image n'est pas lisible (.chd…).</summary>
    public static string? DiscId(Reader read)
    {
        try
        {
            var head = read(0, 32);
            if (head.Length < 32) return null;
            if (head.AsSpan(0, 4).SequenceEqual("\0PBP"u8)) return FromPbp(read, head);
            if (head.AsSpan(0, 4).SequenceEqual("CISO"u8)) return FromIso(CisoReader(read, head));
            return FromIso(read);
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or OverflowException or IndexOutOfRangeException)
        {
            return null;   // image abîmée ou format inattendu : le titre servira à reconnaître la sauvegarde
        }
    }

    private static string? Normalize(string? id)
    {
        id = id?.Replace("-", "").Trim();
        return id is { Length: 9 } && id.All(char.IsAsciiLetterOrDigit) ? id.ToUpperInvariant() : null;
    }

    private static string? FromPbp(Reader read, byte[] head)
    {
        var start = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(8));
        var end = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(12));
        return end <= start || end - start > 1 << 20 ? null : Normalize(ReadSfo(read(start, (int)(end - start))).GetValueOrDefault("DISC_ID"));
    }

    private static string? FromIso(Reader read)
    {
        var volume = read(16 * Sector, Sector);
        if (volume.Length < Sector || !volume.AsSpan(1, 5).SequenceEqual("CD001"u8)) return null;
        var root = Record(volume, 156);

        // « ULES-00968|… » : le plus direct.
        if (Find(read, root, "UMD_DATA.BIN") is { } data)
        {
            var text = Encoding.ASCII.GetString(read(data.Start, (int)Math.Min(data.Size, 64)));
            if (Normalize(text.Split('|')[0]) is { } id) return id;
        }
        if (Find(read, root, "PSP_GAME") is { } folder && Find(read, folder, "PARAM.SFO") is { } sfo)
            return Normalize(ReadSfo(read(sfo.Start, (int)Math.Min(sfo.Size, 1 << 16))).GetValueOrDefault("DISC_ID"));
        return null;
    }

    private static (long Start, long Size) Record(byte[] data, int at) =>
        ((long)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at + 2)) * Sector, BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at + 10)));

    /// <summary>Cherche un nom dans un dossier de l'image disque (ISO 9660).</summary>
    private static (long Start, long Size)? Find(Reader read, (long Start, long Size) dir, string name)
    {
        var data = read(dir.Start, (int)Math.Min(dir.Size, 1 << 16));
        for (var at = 0; at + 33 < data.Length;)
        {
            int length = data[at];
            if (length == 0) { at = (at / Sector + 1) * Sector; continue; }   // fin de secteur
            int size = data[at + 32];
            if (at + 33 + size > data.Length) break;
            var entry = Encoding.ASCII.GetString(data, at + 33, size).Split(';')[0];
            if (entry.Equals(name, StringComparison.OrdinalIgnoreCase)) return Record(data, at);
            at += length;
        }
        return null;
    }

    /// <summary>Lecture d'une image compressée .cso comme si elle était décompressée, bloc par bloc.</summary>
    private static Reader CisoReader(Reader read, byte[] head)
    {
        var total = BinaryPrimitives.ReadInt64LittleEndian(head.AsSpan(8));
        var block = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(16));
        int align = head[21];
        if (block is < 512 or > 1 << 20 || total <= 0) throw new InvalidDataException();

        return (offset, count) =>
        {
            count = (int)Math.Clamp(total - offset, 0, count);
            var output = new byte[count];
            for (var done = 0; done < count;)
            {
                var number = (offset + done) / block;
                var skip = (int)((offset + done) % block);
                var index = read(24 + number * 4, 8);
                var first = BinaryPrimitives.ReadUInt32LittleEndian(index);
                var next = BinaryPrimitives.ReadUInt32LittleEndian(index.AsSpan(4));
                var start = (long)(first & 0x7FFFFFFF) << align;
                var raw = read(start, (int)Math.Min(((long)(next & 0x7FFFFFFF) << align) - start, block * 2L));
                if ((first & 0x80000000) == 0) raw = Inflate(raw, block);
                var part = Math.Min(raw.Length - skip, count - done);
                if (part <= 0) throw new InvalidDataException();
                Array.Copy(raw, skip, output, done, part);
                done += part;
            }
            return output;
        };
    }

    private static byte[] Inflate(byte[] raw, int size)
    {
        using var stream = new DeflateStream(new MemoryStream(raw), CompressionMode.Decompress);
        var buffer = new byte[size];
        var read = stream.ReadAtLeast(buffer, size, throwOnEndOfStream: false);
        return buffer[..read];
    }

    /// <summary>Textes d'un fichier PARAM.SFO (TITLE, SAVEDATA_TITLE, DISC_ID…).</summary>
    public static Dictionary<string, string> ReadSfo(byte[] data)
    {
        var result = new Dictionary<string, string>();
        if (data.Length < 20 || !data.AsSpan(0, 4).SequenceEqual("\0PSF"u8)) return result;
        int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at));
        var (keys, values, count) = (Int(8), Int(12), Int(16));
        for (var i = 0; i < count && 20 + (i + 1) * 16 <= data.Length; i++)
        {
            var at = 20 + i * 16;
            var key = keys + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at));
            var format = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 2));
            var (length, value) = (Int(at + 4), values + Int(at + 12));
            if (format is not (0x0204 or 0x0004) || key < 0 || key >= data.Length || value < 0 || length < 0 || value + length > data.Length) continue;
            var end = Array.IndexOf(data, (byte)0, key);
            if (end > key) result[Encoding.ASCII.GetString(data, key, end - key)] = Encoding.UTF8.GetString(data, value, length).TrimEnd('\0').Trim();
        }
        return result;
    }
}

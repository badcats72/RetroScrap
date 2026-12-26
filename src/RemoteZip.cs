using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace RetroScrap;

/// <summary>
/// Lit quelques fichiers d'une grosse archive .zip en ligne sans la télécharger : d'abord son sommaire, à la fin, puis les seuls
/// morceaux utiles. Le serveur doit accepter les demandes partielles (Archive.org le fait).
/// </summary>
public sealed class RemoteZip(HttpClient http, string url)
{
    public const int MaxFile = 8 << 20;

    /// <summary>Où se trouve un fichier dans l'archive.</summary>
    public sealed record Slot(int Method, int Packed, int Size, long Offset);

    /// <summary>Sommaire complet, au format ZIP64 si l'archive dépasse 4 Go. Dossiers et très gros fichiers sont ignorés.</summary>
    public async Task<List<(string Path, Slot Slot)>> List(CancellationToken stop)
    {
        var (tail, total) = await Range(new RangeHeaderValue(null, 65_536 + 256), stop);
        var end = tail.AsSpan().LastIndexOf("PK\x05\x06"u8);
        if (end < 0) throw new InvalidDataException("zip");
        long size = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(end + 12)), start = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(end + 16));
        var large = tail.AsSpan(0, end).LastIndexOf("PK\x06\x06"u8);
        if (large >= 0) (size, start) = (BinaryPrimitives.ReadInt64LittleEndian(tail.AsSpan(large + 40)), BinaryPrimitives.ReadInt64LittleEndian(tail.AsSpan(large + 48)));
        if (size is <= 0 or > 64 << 20 || start < 0 || start + size > total) throw new InvalidDataException("zip");

        var (list, _) = await Range(new RangeHeaderValue(start, start + size - 1), stop);
        var files = new List<(string, Slot)>();
        for (var at = 0; at + 46 <= list.Length && list.AsSpan(at).StartsWith("PK\x01\x02"u8);)
        {
            var head = list.AsSpan(at);
            int name = BinaryPrimitives.ReadUInt16LittleEndian(head[28..]), extra = BinaryPrimitives.ReadUInt16LittleEndian(head[30..]), comment = BinaryPrimitives.ReadUInt16LittleEndian(head[32..]);
            uint packed = BinaryPrimitives.ReadUInt32LittleEndian(head[20..]), full = BinaryPrimitives.ReadUInt32LittleEndian(head[24..]);
            if (packed < MaxFile && full is > 0 and < MaxFile * 3u)
            {
                long offset = BinaryPrimitives.ReadUInt32LittleEndian(head[42..]);
                if (offset == uint.MaxValue)
                    for (var x = 46 + name; x + 4 <= 46 + name + extra;)
                    {
                        int id = BinaryPrimitives.ReadUInt16LittleEndian(head[x..]), length = BinaryPrimitives.ReadUInt16LittleEndian(head[(x + 2)..]);
                        // Les tailles tiennent sur 32 bits ici : la position est le seul nombre long, écrit en dernier.
                        if (id == 1 && length >= 8) offset = BinaryPrimitives.ReadInt64LittleEndian(head[(x + 4 + length - 8)..]);
                        x += 4 + length;
                    }
                files.Add((Encoding.UTF8.GetString(head.Slice(46, name)), new Slot(BinaryPrimitives.ReadUInt16LittleEndian(head[10..]), (int)packed, (int)full, offset)));
            }
            at += 46 + name + extra + comment;
        }
        return files.Count > 0 ? files : throw new InvalidDataException("zip");
    }

    /// <summary>Télécharge ces fichiers, en une seule demande pour ceux qui se suivent. Un fichier abîmé est laissé de côté.</summary>
    public async Task<List<(T Item, byte[] Data)>> Read<T>(IEnumerable<T> items, Func<T, Slot> slot, CancellationToken stop)
    {
        const int header = 30, names = 512, gap = 64 << 10;
        var groups = new List<List<(T Item, Slot Slot)>>();
        foreach (var next in items.Select(i => (Item: i, Slot: slot(i))).OrderBy(x => x.Slot.Offset))
        {
            if (groups.Count > 0 && groups[^1][^1].Slot is var last && next.Slot.Offset - (last.Offset + last.Packed) < gap) groups[^1].Add(next);
            else groups.Add([next]);
        }

        using var lanes = new SemaphoreSlim(4);
        var parts = await Task.WhenAll(groups.Select(async group =>
        {
            await lanes.WaitAsync(stop);
            try
            {
                var from = group[0].Slot.Offset;
                var (data, _) = await Range(new RangeHeaderValue(from, group[^1].Slot.Offset + group[^1].Slot.Packed + header + names), stop);
                return group.Select(x => (x.Item, Data: Inflate(data, (int)(x.Slot.Offset - from), x.Slot))).Where(x => x.Data is not null).Select(x => (x.Item, x.Data!)).ToList();
            }
            finally { lanes.Release(); }
        }));
        return parts.SelectMany(p => p).ToList();
    }

    private static byte[]? Inflate(byte[] data, int at, Slot slot)
    {
        try
        {
            if (!data.AsSpan(at).StartsWith("PK\x03\x04"u8)) return null;
            var start = at + 30 + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 26)) + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 28));
            if (slot.Method == 0) return data.AsSpan(start, slot.Size).ToArray();
            if (slot.Method != 8) return null;
            using var stream = new DeflateStream(new MemoryStream(data, start, slot.Packed), CompressionMode.Decompress);
            var result = new byte[slot.Size];
            stream.ReadExactly(result);
            return result;
        }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or EndOfStreamException) { return null; }
    }

    private async Task<(byte[] Data, long Total)> Range(RangeHeaderValue range, CancellationToken stop)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Range = range;
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop);
                // Sans réponse partielle, le serveur enverrait toute l'archive.
                if (response.StatusCode != HttpStatusCode.PartialContent) throw new HttpRequestException($"{new Uri(url).Host} : {(int)response.StatusCode}");
                return (await response.Content.ReadAsByteArrayAsync(stop), response.Content.Headers.ContentRange?.Length ?? 0);
            }
            catch (Exception e) when (attempt == 0 && !stop.IsCancellationRequested && e is HttpRequestException or IOException) { await Task.Delay(700, stop); }
        }
    }
}

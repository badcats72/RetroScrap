using System.IO.Compression;
using System.Text;

namespace RetroScrap;

/// <summary>
/// Ce que la ROM et la console apprennent sur la sauvegarde attendue : le jeu en garde-t-il une, sur quelle puce,
/// et sous quelle forme l'émulateur la veut.
/// </summary>
public static class SaveConvert
{
    /// <summary>
    /// Met une sauvegarde lue au format qu'attend la console. <paramref name="flip"/> : l'autre sens des octets, quand le jeu ne la
    /// reconnaît pas ; <c>CanFlip</c> dit que ce sens a été deviné. <paramref name="example"/> : vraie sauvegarde d'émulateur de ce jeu.
    /// </summary>
    public static (List<(string Path, byte[] Data)> Files, bool CanFlip) Finish(SaveScan scan, ReadSave save, bool flip, byte[]? example = null)
    {
        var (path, data) = save.Files[0];
        if (save.Dump)
        {
            var known = Current(scan);
            var chip = Chip(scan, known, data);
            if (chip >= 65_536 && data.Length <= 32_768) throw new UserError("Cette sauvegarde est incomplète pour ce jeu : choisis-en une autre.");
            // Pas encore de partie sur la console : une vraie sauvegarde d'émulateur trouvée pour ce jeu montre aussi le bon sens.
            if (chip == 8192 && known?.Length is not (512 or 8192)) known = example;
            var (finished, guessed) = SaveFormats.FinishGba(data, chip, known, flip);
            return ([(path, finished)], guessed);
        }
        if (SaveFormats.Family(scan.System) == SaveFormats.N64)
        {
            var wanted = scan.BatteryExt?.ToLowerInvariant() is { } usual && !SaveFiles.IsRaw(usual) ? usual : ".srm";
            return ([SaveFormats.FinishN64(RelPath.Name(path), data, wanted, Current(scan))], false);
        }
        // Un accessoire DS copie toujours 256 Ko : la sauvegarde de la console montre la vraie taille, le reste est vide.
        if (SaveFormats.Family(scan.System) == SaveFormats.Ds && Current(scan) is { Length: >= 512 } used && used.Length < data.Length && int.IsPow2(used.Length) && SaveFormats.IsBlank(data.AsSpan(used.Length)))
            return ([(path, data[..used.Length])], false);
        if (SaveFormats.Family(scan.System) == SaveFormats.Gb && Head(scan, 0x150) is { Length: 0x150 } head && head[0x149] < SaveFormats.GbChips.Length && data.Length < SaveFormats.GbChips[head[0x149]])
        {
            var full = new byte[SaveFormats.GbChips[head[0x149]]];
            data.CopyTo(full, 0);
            return ([(path, full)], false);
        }
        return (save.Files, false);
    }

    /// <summary>Sauvegarde de ce jeu déjà sur la console : elle montre la taille et le sens attendus.</summary>
    private static byte[]? Current(SaveScan scan)
    {
        var item = scan.Items.Where(i => i.Kind == SaveFiles.Battery && i.Size is > 0 and <= 300_000).OrderByDescending(i => i.Modified).FirstOrDefault();
        return item is null ? null : scan.Fs.Read(item.Id);
    }

    // --- Ce que dit la ROM ---

    private static string RomPath(SaveScan scan) => RelPath.Join(scan.Roms, scan.System, scan.Game);

    /// <summary>Premiers octets de la ROM, même rangée dans un .zip ; moins que demandé si elle est plus petite ou illisible.</summary>
    public static byte[] Head(SaveScan scan, int count)
    {
        var path = RomPath(scan);
        var zipped = path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        var head = scan.Fs.ReadPart(path, 0, zipped ? Math.Max(65_536, count + 4096) : count);
        return head.AsSpan().StartsWith("PK\x03\x04"u8) ? FirstInZip(head, count) : head;
    }

    /// <summary>Début du premier fichier d'un .zip dont on n'a que les premiers octets.</summary>
    private static byte[] FirstInZip(byte[] zip, int count)
    {
        try
        {
            var start = 30 + BitConverter.ToUInt16(zip, 26) + BitConverter.ToUInt16(zip, 28);
            if (BitConverter.ToUInt16(zip, 8) == 0) return zip.AsSpan(start, Math.Min(count, zip.Length - start)).ToArray();
            using var stream = new DeflateStream(new MemoryStream(zip, start, zip.Length - start), CompressionMode.Decompress);
            var result = new byte[count];
            return result[..stream.ReadAtLeast(result, count, false)];
        }
        catch (Exception e) when (e is ArgumentException or InvalidDataException) { return []; }
    }

    private static readonly System.Buffers.SearchValues<byte> Codes = System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"u8);

    /// <summary>
    /// Vrai si la cartouche garde les parties, faux si elle n'a pas de quoi le faire (jeu à mots de passe), null si on ne sait pas.
    /// La ROM le dit dans son en-tête ; sur GBA, elle contient le nom de sa bibliothèque de sauvegarde.
    /// </summary>
    public static bool? KeepsSaves(SaveScan scan, string family)
    {
        try
        {
            switch (family)
            {
                case SaveFormats.Gb:
                {
                    var head = Head(scan, 0x150);
                    if (head.Length < 0x150) return null;
                    byte sum = 0;
                    for (var i = 0x134; i < 0x14D; i++) sum = (byte)(sum - head[i] - 1);
                    if (sum != head[0x14D]) return null;   // en-tête modifié : la suite ne prouve rien
                    return head[0x147] is 0x03 or 0x06 or 0x09 or 0x0D or 0x0F or 0x10 or 0x13 or 0x1B or 0x1E or 0x20 or 0x22 or >= 0xFC;
                }
                case SaveFormats.Nes:
                {
                    var head = Head(scan, 16);
                    return head.AsSpan().StartsWith("NES\x1A"u8) ? (head[6] & 2) != 0 : null;
                }
                case SaveFormats.Snes:
                {
                    var head = Head(scan, 0x10200);
                    foreach (var at in new[] { 0x7FC0, 0xFFC0, 0x81C0, 0x101C0 })   // les deux derniers : ROM précédée de 512 octets
                    {
                        if (head.Length < at + 0x20 || (BitConverter.ToUInt16(head, at + 0x1C) ^ BitConverter.ToUInt16(head, at + 0x1E)) != 0xFFFF) continue;
                        return head[at + 0x18] > 0 && (head[at + 0x16] & 0x0F) is 2 or 5 or 6 or 9 or 0xA;
                    }
                    return null;
                }
                case SaveFormats.Gba:
                {
                    if (GbaChip(scan) is not { } chip) return null;
                    if (chip > 0) return true;
                    // Un jeu amateur enregistre souvent sans cette bibliothèque : seul un jeu du commerce, reconnu à ses codes, prouve quelque chose.
                    var codes = Head(scan, 0xC0).AsSpan(0xAC, 6);
                    var official = "ABCFKMPRUV"u8.Contains(codes[0]) && codes.IndexOfAnyExcept(Codes) < 0 && !codes[4..].SequenceEqual("00"u8)
                        && SaveFormats.RegionOfCode(SaveFormats.Gba, Encoding.ASCII.GetString(codes[..4])) != GameRegion.None;
                    return official ? false : null;
                }
                default:
                    return null;
            }
        }
        catch (Exception e) when (e is UserError or IOException) { return null; }
    }

    /// <summary>
    /// Taille de la puce du jeu. Certains émulateurs écrivent toujours 128 Ko : seules les autres tailles renseignent.
    /// Sinon la ROM le dit.
    /// </summary>
    private static int Chip(SaveScan scan, byte[]? known, byte[] dump)
    {
        if (known?.Length is 512 or 8192) return 8192;
        if (known?.Length is 32_768 or 65_536) return known.Length;
        return dump.Length <= 8192 ? 8192 : GbaChip(scan) ?? 0;
    }

    /// <summary>Puce de sauvegarde GBA, d'après le nom de la bibliothèque présente dans la ROM (« EEPROM_V124 ») ; 0 sans aucune, null si la ROM est illisible.</summary>
    private static int? GbaChip(SaveScan scan)
    {
        const int limit = 64 << 20;
        try
        {
            var path = RomPath(scan);
            if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var zip = new ZipArchive(new MemoryStream(scan.Fs.Read(path)));
                var rom = zip.Entries.Where(e => e.Length is > 0 and <= limit).MaxBy(e => e.Length);
                if (rom is null) return null;
                using var stream = rom.Open();
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                return Marker(copy.GetBuffer().AsSpan(0, (int)copy.Length));
            }
            const int part = 4 << 20, overlap = 16;
            if (!path.EndsWith(".gba", StringComparison.OrdinalIgnoreCase)) return null;
            for (long at = 0; at < limit; at += part)
            {
                var data = scan.Fs.ReadPart(path, at, part + overlap);
                if (at == 0 && data.Length < 1 << 20) return null;   // pas une ROM complète : elle ne prouve rien
                if (Marker(data) is > 0 and var chip) return chip;
                if (data.Length < part) break;
            }
            return 0;
        }
        catch (Exception e) when (e is UserError or IOException or InvalidDataException)
        {
            Log.Info($"Type de sauvegarde GBA : {e.Message}");
            return null;
        }
    }

    private static int Marker(ReadOnlySpan<byte> rom)
    {
        var (first, size) = (int.MaxValue, 0);
        foreach (var (marker, chip) in SaveFormats.GbaChips)
        {
            var at = rom.IndexOf(Encoding.ASCII.GetBytes(marker));
            // « SRAM_V » se cache aussi dans d'autres mots : le nom doit être suivi d'un numéro de version.
            if (at >= 0 && at < first && at + marker.Length < rom.Length && char.IsAsciiDigit((char)rom[at + marker.Length])) (first, size) = (at, chip);
        }
        return size;
    }
}

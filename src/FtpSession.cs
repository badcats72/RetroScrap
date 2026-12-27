using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>Le serveur FTP a répondu non. La liaison, elle, marche encore.</summary>
internal sealed class FtpException(int code, string text) : IOException($"{code} {text}")
{
    public int Code { get; } = code;
    public string Reply { get; } = text;
}

/// <summary>La liaison est coupée ou muette : à retenter sur une nouvelle connexion.</summary>
internal sealed class FtpLostException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>
/// Une connexion à un serveur FTP (applications Android, vieux systèmes…). Mode passif et binaire ; une seule commande à la
/// fois. Les dossiers sont ouverts avant d'être listés : plusieurs serveurs prennent « Jeu [!] » pour un filtre.
/// </summary>
internal sealed partial class FtpSession : IDisposable
{
    private const int Block = 1 << 16;
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(20);
    // Une carte presque pleine peut bloquer une écriture bien plus longtemps, sans que la liaison soit en cause.
    private static readonly TimeSpan DataTimeout = TimeSpan.FromSeconds(60);
    private static readonly Encoding Utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

    private readonly Socket _control;
    private readonly HashSet<string> _features = new(StringComparer.OrdinalIgnoreCase);
    private readonly byte[] _in = new byte[8192];
    private int _at, _end;
    private bool _latin;          // serveur ancien, qui n'écrit pas les accents en UTF-8
    private bool _extended;       // EPSV au lieu de PASV
    private bool _plainLists;     // pas de MLSD : listes au format « ls »

    /// <summary>État inconnu après un transfert interrompu : ne plus s'en servir.</summary>
    public bool Dead { get; private set; }
    public long LastUse { get; private set; } = Environment.TickCount64;
    public bool CanResume => _features.Contains("REST STREAM") || _features.Contains("REST");

    private readonly record struct Reply(int Code, string Text, List<string> Lines);

    private FtpSession(Socket control) => _control = control;

    // --- Ouverture ---

    public static FtpSession Open(string host, int port, string user, string password, TimeSpan timeout)
    {
        var socket = Connect(new DnsEndPoint(host, port), timeout);
        var session = new FtpSession(socket);
        try
        {
            var hello = session.Read(timeout);
            if (hello.Code != 220) throw new FtpException(hello.Code, hello.Text);
            var reply = session.Send("USER " + (user.Length > 0 ? user : "anonymous"));
            if (reply.Code is 331 or 332) reply = session.Send("PASS " + (user.Length > 0 || password.Length > 0 ? password : "anonymous@"));
            if (reply.Code is not (230 or 202)) throw new FtpException(reply.Code, reply.Text);

            var features = session.Send("FEAT");
            if (features.Code == 211) foreach (var line in features.Lines.Skip(1)) session._features.Add(line.Trim().ToUpperInvariant());
            session._plainLists = !session._features.Any(f => f.StartsWith("MLST") || f.StartsWith("MLSD"));
            if (session._features.Contains("UTF8")) session.Send("OPTS UTF8 ON");
            session.Expect("TYPE I", 200);
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    private static Socket Connect(EndPoint target, TimeSpan timeout)
    {
        var socket = target is IPEndPoint ip ? new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) : new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            using var limit = new CancellationTokenSource(timeout);
            socket.ConnectAsync(target, limit.Token).AsTask().GetAwaiter().GetResult();
            socket.NoDelay = true;
            return socket;
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException)
        {
            socket.Dispose();
            throw new FtpLostException(e.Message, e);
        }
    }

    // --- Commandes et réponses ---

    private Reply Send(string command, TimeSpan? timeout = null)
    {
        // Un retour à la ligne dans un nom de fichier ferait passer la suite pour une autre commande.
        if (command.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0) throw new UserError("Ce nom contient des caractères interdits : \\ / : * ? \" < > |");
        LastUse = Environment.TickCount64;
        var bytes = (_latin ? Encoding.Latin1 : Encoding.UTF8).GetBytes(command + "\r\n");
        try
        {
            _control.SendTimeout = (int)ReplyTimeout.TotalMilliseconds;
            for (var sent = 0; sent < bytes.Length;) sent += _control.Send(bytes, sent, bytes.Length - sent, SocketFlags.None);
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { throw Lost(e); }
        return Read(timeout ?? ReplyTimeout);
    }

    private Reply Expect(string command, params int[] codes)
    {
        var reply = Send(command);
        return codes.Contains(reply.Code) ? reply : throw new FtpException(reply.Code, reply.Text);
    }

    private Reply Read(TimeSpan timeout)
    {
        var lines = new List<string> { ReadLine(timeout) };
        var first = lines[0];
        if (first.Length < 3 || !int.TryParse(first.AsSpan(0, 3), NumberStyles.None, CultureInfo.InvariantCulture, out var code))
            throw Lost(null, "Réponse inattendue du serveur : " + first[..Math.Min(first.Length, 60)]);
        // « 211-… » : réponse sur plusieurs lignes, terminée par « 211 … ».
        if (first.Length > 3 && first[3] == '-')
            while (!lines[^1].StartsWith(first[..3] + " ", StringComparison.Ordinal)) lines.Add(ReadLine(timeout));
        if (code == 421) throw Lost(null, first);   // « je ferme la connexion »
        return new Reply(code, first.Length > 4 ? first[4..] : "", lines);
    }

    private string ReadLine(TimeSpan timeout)
    {
        var line = new List<byte>();
        while (true)
        {
            if (_at == _end)
            {
                try
                {
                    _control.ReceiveTimeout = (int)timeout.TotalMilliseconds;
                    _end = _control.Receive(_in);
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException) { throw Lost(e); }
                _at = 0;
                if (_end == 0) throw Lost(null, "La console a fermé la connexion.");
            }
            var b = _in[_at++];
            if (b == '\n') return Decode([.. line]);
            if (b != '\r') line.Add(b);
            if (line.Count > Block) throw Lost(null, "Réponse trop longue.");
        }
    }

    private string Decode(byte[] bytes)
    {
        try { return Utf8.GetString(bytes); }
        catch (DecoderFallbackException)
        {
            _latin = true;
            return Encoding.Latin1.GetString(bytes);
        }
    }

    private FtpLostException Lost(Exception? cause, string? message = null)
    {
        Dead = true;
        return new FtpLostException(message ?? cause?.Message ?? "", cause);
    }

    /// <summary>La console a-t-elle fermé cette connexion pendant qu'elle ne servait pas ?</summary>
    public bool Closed()
    {
        try { return Dead || _control.Poll(0, SelectMode.SelectRead); }   // rien n'est attendu ici : du nouveau = « au revoir »
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { return true; }
    }

    // --- Connexion de données ---

    /// <summary>Lance une commande qui échange des données ; <paramref name="from"/> : position de départ (reprise).</summary>
    private Socket OpenData(string command, long from = 0)
    {
        var data = Connect(Passive(), TimeSpan.FromSeconds(10));
        try
        {
            if (from > 0) Expect("REST " + from.ToString(CultureInfo.InvariantCulture), 350);
            Expect(command, 125, 150);
            return data;
        }
        catch
        {
            data.Dispose();
            throw;
        }
    }

    private IPEndPoint Passive()
    {
        var remote = ((IPEndPoint)_control.RemoteEndPoint!).Address;
        if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
        if (!_extended && remote.AddressFamily == AddressFamily.InterNetwork)
        {
            var reply = Send("PASV");
            // L'adresse annoncée est ignorée : derrière un partage de connexion, elle est souvent fausse.
            if (reply.Code == 227 && PassivePort().Match(reply.Text) is { Success: true } m)
                return new IPEndPoint(remote, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) << 8 | int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
            if (reply.Code < 500) throw new FtpException(reply.Code, reply.Text);
            _extended = true;
        }
        var extended = Expect("EPSV", 229);
        if (ExtendedPort().Match(extended.Text) is not { Success: true } port) throw new FtpException(extended.Code, extended.Text);
        return new IPEndPoint(remote, int.Parse(port.Groups[1].Value, CultureInfo.InvariantCulture));
    }

    [GeneratedRegex(@"\d{1,3},\d{1,3},\d{1,3},\d{1,3},(\d{1,3}),(\d{1,3})")]
    private static partial Regex PassivePort();

    [GeneratedRegex(@"\|\|\|(\d{1,5})\|")]
    private static partial Regex ExtendedPort();

    /// <summary>Réponse finale d'un transfert.</summary>
    private void Finish(TimeSpan timeout)
    {
        var reply = Read(timeout);
        if (reply.Code is >= 200 and < 300) return;
        throw reply.Code is 425 or 426 ? Lost(null, reply.Text) : new FtpException(reply.Code, reply.Text);
    }

    /// <summary>Lit un fichier à partir de <paramref name="from"/> ; <paramref name="count"/> négatif = jusqu'au bout. Renvoie le nombre d'octets lus.</summary>
    public long Fetch(string path, long from, long count, Action<byte[], int> block, CancellationToken cancel = default)
    {
        var done = false;
        using var data = OpenData("RETR " + path, from);
        using var stop = cancel.Register(data.Dispose);
        try
        {
            data.ReceiveTimeout = (int)ReplyTimeout.TotalMilliseconds;
            var buffer = new byte[Block];
            long got = 0;
            while (count < 0 || got < count)
            {
                var n = data.Receive(buffer, 0, count < 0 ? Block : (int)Math.Min(Block, count - got), SocketFlags.None);
                if (n == 0) break;
                block(buffer, n);
                got += n;
            }
            LastUse = Environment.TickCount64;
            data.Dispose();
            if (count >= 0 && got == count)
            {
                // On raccroche avant la fin : la console répond « interrompu », ou « terminé » si tout était déjà parti.
                try { Read(TimeSpan.FromSeconds(5)); }
                catch (FtpLostException) { }   // le morceau demandé est là ; la connexion ne resservira pas (Dead)
            }
            else Finish(ReplyTimeout);
            done = true;
            return got;
        }
        catch (FtpException) { done = true; throw; }
        catch (Exception e) when (cancel.IsCancellationRequested) { throw new OperationCanceledException(e.Message, e, cancel); }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { throw Lost(e); }
        finally { if (!done) Dead = true; }
    }

    /// <summary>Écrit un fichier ; <paramref name="next"/> donne le bloc suivant (vide = fin).</summary>
    public void Store(string path, long from, Func<ReadOnlyMemory<byte>> next, CancellationToken cancel = default)
    {
        var done = false;
        using var data = OpenData("STOR " + path, from);
        using var stop = cancel.Register(data.Dispose);
        try
        {
            data.SendTimeout = (int)DataTimeout.TotalMilliseconds;
            data.SendBufferSize = 1 << 20;   // borne ce qui peut être en route au moment d'une coupure
            try
            {
                while (next() is { Length: > 0 } part)
                    for (var sent = 0; sent < part.Length;) sent += data.Send(part.Span[sent..]);
                data.Shutdown(SocketShutdown.Send);
                data.Dispose();
            }
            catch (SocketException e) when (!cancel.IsCancellationRequested)
            {
                // La console a raccroché : si elle dit pourquoi (carte pleine…), inutile d'insister.
                data.Dispose();
                try { Finish(TimeSpan.FromSeconds(3)); } catch (FtpLostException) { }
                throw Lost(e);
            }
            Finish(TimeSpan.FromMinutes(2));   // le temps d'écrire ce qui attendait en mémoire
            LastUse = Environment.TickCount64;
            done = true;
        }
        catch (FtpException) { done = true; throw; }
        catch (Exception e) when (cancel.IsCancellationRequested) { throw new OperationCanceledException(e.Message, e, cancel); }
        catch (ObjectDisposedException e) { throw Lost(e); }
        finally { if (!done) Dead = true; }
    }

    // --- Fichiers et dossiers (chemins absolus) ---

    /// <summary>Taille d'un fichier ; -1 s'il n'existe pas (ou si c'est un dossier).</summary>
    public long Size(string path)
    {
        var reply = Send("SIZE " + path);
        if (reply.Code == 213 && long.TryParse(reply.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var size)) return size;
        if (reply.Code is not (500 or 502)) return -1;
        // Serveur sans SIZE : la taille est dans la liste du dossier.
        var cut = path.LastIndexOf('/');
        try { return List(cut <= 0 ? "/" : path[..cut]).Where(e => !e.Entry.IsDir && e.Entry.Name == path[(cut + 1)..]).Select(e => e.Entry.Size).FirstOrDefault(-1); }
        catch (DirectoryNotFoundException) { return -1; }
    }

    public bool DirExists(string path) => Send("CWD " + path).Code is 250 or 200;

    public bool Exists(string path) => Size(path) >= 0 || DirExists(path);

    /// <param name="hidden">Demande aussi les fichiers cachés, que beaucoup de serveurs passent sous silence.</param>
    public List<(FsEntry Entry, bool Link)> List(string path, bool hidden = false)
    {
        var opened = Send("CWD " + path);
        if (opened.Code is not (250 or 200))
            throw Denied(opened.Text) ? new UnauthorizedAccessException(opened.Text) : new DirectoryNotFoundException(path);

        var machine = !hidden && !_plainLists;
        string text;
        try { text = ReadList(machine ? "MLSD" : hidden ? "LIST -a" : "LIST"); }
        catch (FtpException e) when (machine && e.Code is 500 or 501 or 502 or 504)
        {
            _plainLists = true;
            return List(path);
        }
        catch (FtpException e) when (e.Code is 450 or 550 && !Denied(e.Reply)) { return []; }   // « aucun fichier » dans un dossier vide

        var result = new List<(FsEntry, bool)>();
        foreach (var line in text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0))
            if ((machine ? MachineEntry(line) : PlainEntry(line)) is { } entry && entry.Entry.Name is not ("." or "..")) result.Add(entry);
        // Lien vers un dossier ou vers un fichier ? Seul le serveur le sait.
        for (var i = 0; i < result.Count; i++)
            if (result[i] is (var entry, true)) result[i] = (entry with { IsDir = DirExists((path == "/" ? "" : path) + "/" + entry.Name) }, true);
        return result;
    }

    private string ReadList(string command)
    {
        using var data = OpenData(command);
        var all = new MemoryStream();
        var done = false;
        try
        {
            data.ReceiveTimeout = (int)ReplyTimeout.TotalMilliseconds;
            var buffer = new byte[Block];
            for (int n; (n = data.Receive(buffer)) > 0;) all.Write(buffer, 0, n);
            data.Dispose();
            Finish(ReplyTimeout);
            done = true;
            return Decode(all.ToArray());
        }
        catch (FtpException) { done = true; throw; }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { throw Lost(e); }
        finally { if (!done) Dead = true; }
    }

    /// <summary>« type=file;size=1234;modify=20261227101500; Jeu.gba » (heure universelle).</summary>
    internal static (FsEntry Entry, bool Link)? MachineEntry(string line)
    {
        var cut = line.IndexOf(' ');
        if (cut <= 0) return null;
        string type = "file";
        long size = 0;
        DateTime modified = default;
        foreach (var fact in line[..cut].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var (key, value) = fact.Split('=', 2) is [var k, var v] ? (k.ToLowerInvariant(), v) : ("", "");
            if (key == "type") type = value.ToLowerInvariant();
            else if (key is "size") _ = long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out size);
            else if (key == "modify" && value.Length >= 14
                && DateTime.TryParseExact(value[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date)) modified = date.ToLocalTime();
        }
        if (type is "cdir" or "pdir") return null;
        return (new FsEntry(line[(cut + 1)..], type == "dir", type == "dir" ? 0 : size, modified), type.Contains("link"));
    }

    /// <summary>Format « ls -l » de presque tous les serveurs, ou « dir » de Windows.</summary>
    internal static (FsEntry Entry, bool Link)? PlainEntry(string line)
    {
        if (UnixLine().Match(line) is { Success: true } u)
        {
            var (kind, name) = (u.Groups["kind"].Value, u.Groups["name"].Value);
            if (kind == "l" && name.IndexOf(" -> ", StringComparison.Ordinal) is > 0 and var arrow) name = name[..arrow];
            _ = long.TryParse(u.Groups["size"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var size);
            return (new FsEntry(name, kind == "d", kind == "d" ? 0 : size, PlainDate(u.Groups["date"].Value)), kind == "l");
        }
        if (WindowsLine().Match(line) is not { Success: true } w) return null;
        var dir = w.Groups["size"].Value.StartsWith('<');
        _ = DateTime.TryParse(w.Groups["date"].Value, CultureInfo.InvariantCulture, out var date);
        return (new FsEntry(w.Groups["name"].Value, dir, dir ? 0 : long.Parse(w.Groups["size"].Value, CultureInfo.InvariantCulture), date), false);
    }

    private static DateTime PlainDate(string text)
    {
        text = Regex.Replace(text, @"\s+", " ");
        if (DateTime.TryParseExact(text, ["MMM d yyyy", "yyyy-MM-dd HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
        // « Dec 27 10:15 » : date des six derniers mois, l'année n'est pas écrite.
        var now = DateTime.Now;
        if (!DateTime.TryParseExact(now.Year + " " + text, "yyyy MMM d H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
            && !DateTime.TryParseExact(now.Year - 1 + " " + text, "yyyy MMM d H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) return default;
        return date > now.AddDays(1) ? date.AddYears(-1) : date;
    }

    [GeneratedRegex(@"^(?<kind>[-dlbcps])\S{9}\S?\s+\d+\s+\S+(?:\s+\S+)?\s+(?<size>\d+)\s+(?<date>[A-Za-z]{3}\s+\d{1,2}\s+(?:\d{1,2}:\d\d|\d{4})|\d{4}-\d\d-\d\d\s+\d\d:\d\d)\s(?<name>.+)$")]
    private static partial Regex UnixLine();

    [GeneratedRegex(@"^(?<date>\d\d-\d\d-\d\d(?:\d\d)?\s+\d\d:\d\d(?:AM|PM)?)\s+(?<size><DIR>|\d+)\s+(?<name>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsLine();

    public void MakeDir(string path) => Expect("MKD " + path, 257, 250, 200);
    public void RemoveDir(string path) => Expect("RMD " + path, 250, 200);
    public void DeleteFile(string path) => Expect("DELE " + path, 250, 200);

    public void Rename(string from, string to)
    {
        Expect("RNFR " + from, 350);
        Expect("RNTO " + to, 250, 200);
    }

    internal static bool Denied(string text) => DeniedText().IsMatch(text);

    [GeneratedRegex(@"denied|permission|not allowed|read.?only|forbidden", RegexOptions.IgnoreCase)]
    private static partial Regex DeniedText();

    public void Dispose()
    {
        Dead = true;
        _control.Dispose();
    }
}

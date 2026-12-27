using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Renci.SshNet;

namespace RetroScrap;

/// <summary>
/// Cherche les appareils qui acceptent SSH ou FTP sur le réseau local. Aucune tentative d'identification : on regarde seulement
/// qui répond, son nom, et son empreinte SSH, qui permet de reconnaître une console déjà enregistrée même si son adresse a changé.
/// </summary>
public sealed class NetworkScan(SettingsStore store)
{
    // Laisse le temps à un deuxième essai de Windows : une console en veille Wi-Fi rate souvent le premier.
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(3.5);

    public sealed record Found(string Host, int Port, string Mode, string Name, string? Os, string? ProfileId, string? ProfileName, bool Moved, bool Console);

    /// <summary>Ports des applications « serveur FTP » d'Android les plus courantes, et celui d'origine du FTP.</summary>
    private static readonly int[] FtpPorts = [2221, 2121, 3721, 2211, 12345, 21];

    private static readonly (string Word, string Os)[] Hints =
    [
        ("knulli", "knulli"), ("batocera", "batocera"), ("rocknix", "rocknix"), ("amberelec", "amberelec"), ("351elec", "amberelec"), ("arkos", "darkos"), ("rogueos", "rogueos"),
    ];

    // Noms d'appareils courants : ROCKNIX, par exemple, annonce le modèle de la console (« RG351P ») et non son système.
    private static readonly System.Text.RegularExpressions.Regex ConsoleName = new(
        @"^(rg|rgb|r3\dh?|r36|x55|gkd|k36|ogu|odroid-?go|odin|thor|ayn|retroid|rp\d|trimui|tsp|miyoo|powkiddy|anbernic|magicx|xu\d)[-_ a-z0-9]*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public async Task<List<Found>> Run(CancellationToken cancel)
    {
        var networks = Networks();
        var saved = store.Current.Profiles.Where(p => p.Mode is "ssh" or "ftp" && p.Host.Trim().Length > 0).ToList();
        var boxes = networks.Select(n => n.Box.ToString()).ToHashSet();   // une box a souvent son propre serveur FTP
        var targets = networks.SelectMany(n => Neighbours(n.Address)).Select(ip => ip.ToString())
            .SelectMany(host => (boxes.Contains(host) ? [22] : FtpPorts.Prepend(22)).Select(port => (Host: host, Port: port)))
            .Concat(saved.Select(p => (Host: p.Host.Trim(), p.Port)))   // autre port, ou autre réseau
            .Distinct().ToList();
        if (targets.Count == 0) throw new UserError("Ce PC n'est relié à aucun réseau. Connecte-le au même réseau que la console, puis réessaie.");

        var answers = await Task.WhenAll(targets.Select(async t => (t.Host, t.Port, Answer: await Probe(t.Host, t.Port, cancel))).ToArray());
        cancel.ThrowIfCancellationRequested();
        var ssh = answers.Where(a => a.Answer == Answer.Ssh).Select(a => (a.Host, a.Port, Mode: "ssh")).ToList();
        // Une console qui a les deux : le SSH sait faire plus de choses.
        var ftp = answers.Where(a => a.Answer == Answer.Ftp).Select(a => (a.Host, a.Port, Mode: "ftp"))
            .Where(a => ssh.All(s => s.Host != a.Host) || saved.Any(p => IsAt(p, a.Host, a.Port, "ftp")));
        var open = ssh.Concat(ftp).ToList();

        var addresses = open.Select(t => IPAddress.TryParse(t.Host, out var ip) ? ip : null).OfType<IPAddress>().Distinct().ToList();
        var announced = AnnouncedNames(networks.Select(n => n.Address).ToList(), addresses, cancel);
        var found = await Task.WhenAll(open.Select(t => Describe(t.Host, t.Port, t.Mode, saved, announced, cancel)));
        return found
            .OrderByDescending(f => f.Console)
            .ThenBy(f => IPAddress.TryParse(f.Host, out var ip) ? BitConverter.ToString(ip.GetAddressBytes()) : f.Host, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Réseaux locaux de ce PC : seulement ceux qui ont une box (pas les réseaux virtuels de WSL ou d'un VPN).</summary>
    private static List<(IPAddress Address, IPAddress Box)> Networks() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
        .Select(n => (Interface: n, Properties: n.GetIPProperties()))
        .Select(n => (n.Properties, Box: n.Properties.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any))))
        .Where(n => n.Box is not null)
        .SelectMany(n => n.Properties.UnicastAddresses.Where(a => IsPrivate(a.Address)).Select(a => (a.Address, n.Box!)))
        .ToList();

    /// <summary>Uniquement des adresses de réseau domestique : l'application ne scanne jamais Internet.</summary>
    private static bool IsPrivate(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] is >= 16 and < 32 || b[0] == 192 && b[1] == 168;
    }

    private static IEnumerable<IPAddress> Neighbours(IPAddress self)
    {
        var b = self.GetAddressBytes();
        return Enumerable.Range(1, 254).Where(i => i != b[3]).Select(i => new IPAddress([b[0], b[1], b[2], (byte)i]));
    }

    public enum Answer { Silent, Refused, Other, Ssh, Ftp }

    /// <summary>Qui répond sur ce port ? On écoute seulement le premier mot, que le serveur SSH ou FTP dit tout seul.</summary>
    public static async Task<Answer> Probe(string host, int port, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(ConnectTimeout);
        using var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        var connected = false;
        try
        {
            await socket.ConnectAsync(host, port, limit.Token);
            connected = true;
            limit.CancelAfter(ConnectTimeout);
            var hello = new byte[4];
            var got = 0;
            while (got < 4)
            {
                var n = await socket.ReceiveAsync(hello.AsMemory(got), limit.Token);
                if (n == 0) return Answer.Other;
                got += n;
            }
            return Encoding.ASCII.GetString(hello) switch { "SSH-" => Answer.Ssh, "220 " or "220-" => Answer.Ftp, _ => Answer.Other };
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException)
        {
            return connected ? Answer.Other : e is SocketException { SocketErrorCode: SocketError.ConnectionRefused } ? Answer.Refused : Answer.Silent;
        }
    }

    /// <summary>
    /// Où et comment joindre cette console ? Sans port indiqué, SSH d'abord, puis les ports FTP habituels.
    /// <c>Awake</c> : l'appareil est allumé, même s'il n'accepte aucune des deux connexions.
    /// </summary>
    public static async Task<(string? Mode, int Port, bool Awake)> Locate(string host, int port)
    {
        using var stop = new CancellationTokenSource();
        var tries = (port > 0 ? [port] : FtpPorts.Prepend(22)).Select(p => (Port: p, Answer: Probe(host, p, stop.Token))).ToList();
        var awake = false;
        foreach (var (number, answer) in tries)
        {
            var said = await answer;
            awake |= said is Answer.Refused or Answer.Other;
            if (said is not (Answer.Ssh or Answer.Ftp)) continue;
            stop.Cancel();
            return (said == Answer.Ssh ? "ssh" : "ftp", number, true);
        }
        return (null, port > 0 ? port : 22, awake);
    }

    private static bool IsAt(Profile p, string host, int port, string mode) => p.Mode == mode && p.Host.Trim() == host && p.Port == port;

    private static async Task<Found> Describe(string host, int port, string mode, List<Profile> saved, Task<Dictionary<string, string>> announced, CancellationToken cancel)
    {
        if (mode == "ftp")
        {
            var known = saved.FirstOrDefault(p => IsAt(p, host, port, "ftp"));
            var called = (await announced).GetValueOrDefault(host) ?? await RouterName(host);
            // Port 21 : aussi bien une imprimante ou un NAS. Les autres sont ceux d'applications qu'on vient d'ouvrir exprès.
            return new Found(host, port, mode, called, null, known?.Id, known?.Name, false, known is not null || port != 21 || ConsoleName.IsMatch(called));
        }
        saved = saved.Where(p => p.Mode == "ssh").ToList();
        var fingerprint = Task.Run(() => Fingerprint(host, port), cancel);
        var name = (await announced).GetValueOrDefault(host) ?? await RouterName(host);
        var print = await fingerprint;

        var profile = saved.FirstOrDefault(p => print.Length > 0 && p.HostFingerprint == print)
            ?? saved.FirstOrDefault(p => (p.HostFingerprint.Length == 0 || print.Length == 0) && p.Host.Trim() == host && p.Port == port);
        var os = Hints.FirstOrDefault(h => name.Contains(h.Word, StringComparison.OrdinalIgnoreCase)).Os;
        return new Found(host, port, mode, name, os, profile?.Id, profile?.Name, profile is not null && profile.Host.Trim() != host,
            profile is not null || os is not null || ConsoleName.IsMatch(name));
    }

    // Dernière empreinte vue à chaque adresse : une console retrouvée ailleurs garde la sienne quand on enregistre sa nouvelle adresse.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Seen = new();
    public static void Remember(string host, int port, string fingerprint) => Seen[$"{host}:{port}"] = fingerprint;
    public static bool SeenAt(string host, int port, string fingerprint) => fingerprint.Length > 0 && Seen.GetValueOrDefault($"{host}:{port}") == fingerprint;

    /// <summary>Empreinte SSH, présentée par l'appareil avant toute identification ; on raccroche aussitôt.</summary>
    private static string Fingerprint(string host, int port)
    {
        var print = "";
        try
        {
            using var client = new SshClient(new Renci.SshNet.ConnectionInfo(host, port, "root", new NoneAuthenticationMethod("root")) { Timeout = TimeSpan.FromSeconds(6) });
            client.HostKeyReceived += (_, e) => { print = e.FingerPrintSHA256; e.CanTrust = false; };
            client.Connect();
        }
        catch (Exception e) when (e is Renci.SshNet.Common.SshException or SocketException or ObjectDisposedException) { }
        Remember(host, port, print);
        return print;
    }

    /// <summary>Nom donné par la box, si elle en connaît un.</summary>
    private static async Task<string> RouterName(string host)
    {
        try
        {
            var name = (await Dns.GetHostEntryAsync(host).WaitAsync(TimeSpan.FromSeconds(2))).HostName;
            return IPAddress.TryParse(name, out _) ? "" : name.Split('.')[0];
        }
        catch (Exception e) when (e is SocketException or TimeoutException or ArgumentException) { return ""; }
    }

    // --- Nom annoncé par la console elle-même (mDNS : « KNULLI.local ») ---

    private static async Task<Dictionary<string, string>> AnnouncedNames(List<IPAddress> locals, List<IPAddress> addresses, CancellationToken cancel)
    {
        var names = new Dictionary<string, string>();
        if (addresses.Count == 0) return names;
        await Task.WhenAll(locals.Select(async local =>
        {
            try
            {
                using var udp = new UdpClient(new IPEndPoint(local, 0));
                var group = new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                limit.CancelAfter(TimeSpan.FromSeconds(1.5));
                foreach (var address in addresses) await udp.SendAsync(ReverseQuery(address), group, limit.Token);
                while (true)
                {
                    var answer = await udp.ReceiveAsync(limit.Token);
                    foreach (var (ip, name) in ReadPointers(answer.Buffer)) lock (names) names[ip] = name;
                }
            }
            catch (Exception e) when (e is SocketException or OperationCanceledException) { }
        }));
        return names;
    }

    internal static byte[] ReverseQuery(IPAddress address)
    {
        var packet = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var label in address.GetAddressBytes().Reverse().Select(b => b.ToString()).Concat(["in-addr", "arpa"]))
        {
            packet.Add((byte)label.Length);
            packet.AddRange(Encoding.ASCII.GetBytes(label));
        }
        packet.AddRange([0, 0, 12, 0, 1]);   // fin du nom, type PTR, classe Internet
        return [.. packet];
    }

    internal static List<(string Ip, string Name)> ReadPointers(byte[] data)
    {
        var result = new List<(string, string)>();
        try
        {
            var at = 12;
            for (var questions = data[4] << 8 | data[5]; questions > 0; questions--) { ReadName(data, ref at); at += 4; }
            for (var answers = data[6] << 8 | data[7]; answers > 0; answers--)
            {
                var owner = ReadName(data, ref at);
                var type = data[at] << 8 | data[at + 1];
                var next = at + 10 + (data[at + 8] << 8 | data[at + 9]);
                at += 10;
                if (type == 12 && owner.EndsWith(".in-addr.arpa", StringComparison.OrdinalIgnoreCase))
                {
                    var ip = string.Join('.', owner.Split('.').Take(4).Reverse());
                    result.Add((ip, ReadName(data, ref at).Split('.')[0]));
                }
                at = next;
            }
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException) { }   // réponse abîmée : ignorée
        return result;
    }

    private static string ReadName(byte[] data, ref int at)
    {
        var labels = new List<string>();
        var position = at;
        var jumped = false;
        for (var guard = 0; guard < 64; guard++)
        {
            int length = data[position];
            if (length >= 0xC0)
            {
                // Suite du nom ailleurs dans le paquet (compression DNS).
                if (!jumped) at = position + 2;
                jumped = true;
                position = (length & 0x3F) << 8 | data[position + 1];
                continue;
            }
            position++;
            if (length == 0) break;
            labels.Add(Encoding.UTF8.GetString(data, position, length));
            position += length;
        }
        if (!jumped) at = position;
        return string.Join('.', labels);
    }
}

using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Threading.Channels;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace RetroScrap;

/// <summary>Suivi d'un transfert : lu par l'interface pendant qu'il tourne, et de quoi l'annuler ou le reprendre.</summary>
public sealed class Transfer(long? length = null, CancellationToken cancel = default, long start = 0)
{
    private long _done = start;
    private long _last = Environment.TickCount64;
    private long _safe;
    private int _resumes;
    private volatile bool _ended;

    /// <summary>Taille totale du fichier, si elle est connue d'avance.</summary>
    public long? Length { get; } = length;
    public CancellationToken Cancel { get; } = cancel;
    /// <summary>Reprise : le début est déjà sur la console, les données commencent à cette position.</summary>
    public long Start { get; } = start;
    /// <summary>Durée pendant laquelle on attend le retour de la console avant d'abandonner.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromMinutes(2);
    /// <summary>En cas d'abandon, garder ce qui est déjà envoyé pour reprendre plus tard.</summary>
    public bool Keep { get; init; }
    /// <summary>Démarrage de la console au début du transfert (voir <see cref="SshLink{T}"/>).</summary>
    public string? Boot { get; set; }
    /// <summary>Octets sûrement écrits sur la carte, même si la console s'éteint d'un coup.</summary>
    public long Safe { get => Interlocked.Read(ref _safe); set => Interlocked.Exchange(ref _safe, value); }
    /// <summary>Appelé avec la taille du fichier avant le premier octet reçu.</summary>
    public Action<long>? Opened { get; init; }
    public Action? Discard { get; set; }
    public UserError? Failure { get; set; }

    /// <summary>Octets confirmés par la console, d'affilée depuis le début.</summary>
    public long Done => Interlocked.Read(ref _done);
    /// <summary>Nombre de coupures surmontées.</summary>
    public int Resumes => Volatile.Read(ref _resumes);
    /// <summary>Secondes écoulées sans que rien n'avance.</summary>
    public double Idle => _ended ? 0 : (Environment.TickCount64 - Interlocked.Read(ref _last)) / 1000.0;

    internal void Advance(long done) { Interlocked.Exchange(ref _done, done); Touch(); }
    internal void Touch() => Interlocked.Exchange(ref _last, Environment.TickCount64);
    internal void CountResume() => Interlocked.Increment(ref _resumes);
    internal void End() => _ended = true;
}

/// <summary>Fichiers en cours d'écriture : on écrit à côté (« .rstmp »), puis on renomme quand tout est arrivé.</summary>
internal static class Partial
{
    public const string Suffix = ".rstmp";
    private static readonly HashSet<string> Active = [];

    /// <summary>Réserve un fichier : deux écritures au même endroit passent l'une après l'autre.</summary>
    public static IDisposable Claim(string key, CancellationToken cancel = default)
    {
        lock (Active)
        {
            while (!Active.Add(key))
            {
                Monitor.Wait(Active, 500);
                cancel.ThrowIfCancellationRequested();
            }
        }
        return new Release(key);
    }

    public static bool InUse(string key) { lock (Active) return Active.Contains(key); }

    private sealed class Release(string key) : IDisposable
    {
        public void Dispose() { lock (Active) { Active.Remove(key); Monitor.PulseAll(Active); } }
    }
}

/// <summary>Une connexion à la console qui se rouvre toute seule après une coupure.</summary>
internal sealed class SshLink<T>(Func<T> open) : IDisposable where T : BaseClient
{
    private readonly object _gate = new();
    private T? _client;
    private bool _disposed;

    /// <summary>Connexion ouverte ; échoue avec le code « unreachable » si la console ne répond pas.</summary>
    public T Get()
    {
        lock (_gate)
        {
            if (_disposed) throw new UserError("La connexion avec la console a été perdue. Vérifie qu'elle est allumée et en Wi-Fi, puis réessaie.") { Code = "connection-lost" };
            if (SshLink.IsOpen(_client)) return _client!;
            Close(_client);
            _client = null;
            for (var tries = 0; ; tries++)
            {
                var start = Environment.TickCount64;
                try { return _client = open(); }
                // Un refus rapide est un sursaut du Wi-Fi, à retenter ; une longue attente sans réponse, une console éteinte.
                catch (UserError e) when (e.Code == "unreachable" && tries < 4 && Environment.TickCount64 - start < 2500) { Thread.Sleep(200 + 200 * tries); }
            }
        }
    }

    /// <summary>Cette connexion ne marche plus : la prochaine demande en ouvrira une autre.</summary>
    public void Drop(T? client)
    {
        lock (_gate)
        {
            if (client is null || !ReferenceEquals(_client, client)) return;
            _client = null;
        }
        Close(client);
    }

    public T? Current { get { lock (_gate) return SshLink.IsOpen(_client) ? _client : null; } }

    // Fermer une connexion morte peut bloquer tant que Windows essaie encore d'envoyer : à part, donc.
    private static void Close(T? client)
    {
        if (client is null) return;
        _ = Task.Run(() =>
        {
            try { client.Dispose(); }
            catch (Exception e) when (e is SshException or SocketException or ObjectDisposedException or InvalidOperationException) { }
        });
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Close(_client);
            _client = null;
        }
    }

    /// <summary>L'erreur vient-elle de la liaison (à retenter), et non du fichier lui-même ?</summary>
    public static bool Lost(Exception e, T? client) => SshLink.IsLost(e)
        || client is not null && !SshLink.IsOpen(client) && e is not (UserError or OperationCanceledException or SftpException);
}

internal static class SshLink
{
    /// <summary>Une connexion déjà fermée par un autre transfert lève une erreur au lieu de répondre « non ».</summary>
    public static bool IsOpen(BaseClient? client)
    {
        try { return client is { IsConnected: true }; }
        catch (ObjectDisposedException) { return false; }
    }

    public static bool IsLost(Exception e) => e switch
    {
        AggregateException a => a.InnerExceptions.Any(IsLost),
        SshConnectionException or SshOperationTimeoutException or SocketException or ObjectDisposedException => true,
        UserError { Code: "unreachable" } => true,
        _ => false,
    };
}

/// <summary>
/// Envoi et réception de fichiers qui survivent aux coupures. Les blocs sont écrits à leur position exacte, plusieurs à la
/// fois ; ceux que la console n'a pas encore confirmés restent en mémoire et repartent sur la nouvelle connexion.
/// </summary>
internal sealed class SftpTransfer(SshLink<SftpClient> link, string console, Action sync)
{
    private const int Block = 32000;      // tient dans un paquet SSH
    private const int Window = 16;        // blocs en route en même temps
    private const long SyncEvery = 64_000_000;
    private static readonly TimeSpan Stall = TimeSpan.FromSeconds(15);

    private readonly ConcurrentDictionary<string, bool> _dirs = new();
    private readonly ConcurrentDictionary<string, bool> _orphans = new();
    private (SftpClient Client, string Id)? _boot;

    public string Key(string path) => console + path;

    /// <summary>Les dossiers connus ne sont pas revérifiés à chaque fichier ; à oublier après une suppression.</summary>
    public void ForgetDirs() => _dirs.Clear();

    public void EnsureDirectory(SftpClient client, string root, string rel)
    {
        var current = root;
        foreach (var part in rel.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current += "/" + part;
            if (_dirs.ContainsKey(current)) continue;
            if (!client.Exists(current))
            {
                try { client.CreateDirectory(current); }
                catch (SshException e) when (!SshLink.IsLost(e) && client.Exists(current)) { }   // créé entre-temps par un autre envoi
            }
            _dirs[current] = true;
        }
    }

    // --- Envoi ---

    private sealed class Sending(long start)
    {
        public readonly SortedDictionary<long, byte[]> Pending = [];   // lus, pas encore confirmés
        public long Next = start;
        public bool End;
        public bool Renaming;
    }

    public void Send(string root, string rel, Stream source, bool executable, Transfer job)
    {
        var target = root + "/" + rel;
        var tmp = target + Partial.Suffix;
        using var claim = Partial.Claim(Key(tmp), job.Cancel);
        _orphans.TryRemove(tmp, out _);
        job.Discard = () => Discard(tmp);

        var origin = source.CanSeek ? source.Position : -1;
        var state = new Sending(job.Start);
        var retry = new Retry(job);
        var mustCheck = job.Start > 0;
        var dirsChecked = false;
        try
        {
            while (true)
            {
                SftpClient? client = null;
                try
                {
                    client = link.Get();
                    DeleteOrphans(client);
                    if (mustCheck && !StillThere(client, target, tmp, state, job))
                    {
                        // Seul ce qui est sûrement écrit sur la carte compte ; le reste est renvoyé.
                        var safe = Size(client, tmp) >= job.Safe ? job.Safe : 0;
                        job.Safe = safe;
                        job.Boot = Boot(client);
                        job.Advance(safe);
                        if (origin < 0 || safe < job.Start) throw new UserError("La console a redémarré pendant l'envoi. Recommence.") { Code = "restart" };
                        source.Position = origin + safe - job.Start;
                        state = new Sending(safe);
                    }
                    job.Boot ??= Boot(client);
                    mustCheck = true;
                    if (!state.Renaming)
                    {
                        EnsureDirectory(client, root, RelPath.Dir(rel));
                        if (state.Next == 0) CheckSpace(client, RelPath.Dir(target), job.Length);
                        Pump(client, tmp, source, state, job, retry);
                        if (job.Length is { } length && state.Next != length) throw new IOException(Tr.F("« {0} » n'a pas la bonne taille sur la console", RelPath.Name(rel)));
                        if (executable) MakeExecutable(client, tmp);
                        state.Renaming = true;
                    }
                    Rename(client, tmp, target, state.Next);
                    if (state.Next >= SyncEvery) _ = Task.Run(() => TrySync(job, state.Next));   // on éteint souvent la console juste après
                    return;
                }
                catch (SftpPathNotFoundException) when (!dirsChecked)
                {
                    dirsChecked = true;   // dossier supprimé entre-temps : on le recrée, une seule fois
                    ForgetDirs();
                }
                catch (Exception e) when (SshLink<SftpClient>.Lost(e, client))
                {
                    link.Drop(client);
                    retry.Wait(e);
                }
            }
        }
        catch (Exception e)
        {
            if (!(job.Keep && e is UserError { Code: "connection-lost" or "restart" })) Discard(tmp);
            if (e is SftpException and not (SftpPathNotFoundException or SftpPermissionDeniedException))
            {
                Log.Error("Envoi de " + rel, e);
                throw new UserError("La console a refusé d'écrire ce fichier : la carte est pleine, ou le fichier dépasse 4 Go sur une carte en FAT32.");
            }
            throw;
        }
    }

    /// <summary>Lit la source et fait écrire les blocs par plusieurs flux ; ne revient que quand tout est confirmé.</summary>
    private void Pump(SftpClient client, string tmp, Stream source, Sending state, Transfer job, Retry retry)
    {
        var queue = Channel.CreateUnbounded<(long At, byte[] Data)>();
        var events = new BlockingCollection<(long At, Exception? Error)>();
        var stop = new CancellationTokenSource();
        var writers = new List<Task>();
        long total = -1;
        var sized = 0;

        void Queue(long at, byte[] data)
        {
            queue.Writer.TryWrite((at, data));
            if (writers.Count < Window) writers.Add(Task.Run(Write));
        }

        async Task Write()
        {
            Renci.SshNet.Sftp.SftpFileStream? file = null;
            try
            {
                await foreach (var (at, data) in queue.Reader.ReadAllAsync(stop.Token))
                {
                    file ??= await client.OpenAsync(tmp, FileMode.OpenOrCreate, FileAccess.Write, stop.Token);
                    file.Seek(at, SeekOrigin.Begin);
                    await file.WriteAsync(data, stop.Token);
                    await file.FlushAsync(stop.Token);
                    events.Add((at, null));
                }
                if (file is null) return;
                // Un reste plus long d'un ancien envoi : on coupe à la bonne taille.
                if (Interlocked.Exchange(ref sized, 1) == 0)
                {
                    var size = file.Length;
                    if (size > total) file.SetLength(total);
                    else if (size < total) throw new IOException(Tr.F("« {0} » n'a pas la bonne taille sur la console", RelPath.Name(tmp[..^Partial.Suffix.Length])));
                }
                await file.DisposeAsync();
            }
            catch (Exception e)
            {
                events.Add((-1, e));
                if (file is not null && SshLink.IsOpen(client)) try { await file.DisposeAsync(); } catch (Exception) { /* l'erreur utile est déjà transmise */ }
            }
        }

        try
        {
            foreach (var (at, data) in state.Pending) Queue(at, data);
            job.Touch();
            var began = Environment.TickCount64;
            long sent = 0;
            var syncing = Task.CompletedTask;
            while (true)
            {
                job.Cancel.ThrowIfCancellationRequested();
                // Pas plus de 3 s de données en route : sur un Wi-Fi lent, le reste de l'application répond encore.
                var elapsed = (Environment.TickCount64 - began) / 1000.0;
                var limit = elapsed < 2 ? Window : (int)Math.Clamp(sent / elapsed * 3 / Block, 2, Window);
                while (!state.End && state.Pending.Count < limit)
                {
                    var data = new byte[Block];
                    var n = source.ReadAtLeast(data, Block, throwOnEndOfStream: false);
                    if (n < Block) { state.End = true; data = data[..n]; }
                    if (state.Pending.Count == 0) job.Touch();   // le temps de lecture sur le PC n'est pas une coupure
                    if (n == 0) break;
                    state.Pending.Add(state.Next, data);
                    Queue(state.Next, data);
                    state.Next += n;
                }
                if (state.Pending.Count == 0) break;

                if (!events.TryTake(out var done, 250))
                {
                    // Une carte lente peut bloquer les écritures le temps du point de reprise.
                    if (job.Idle > retry.Stall.TotalSeconds * (syncing.IsCompleted ? 1 : 3)) throw new SshOperationTimeoutException("Aucune réponse de la console.");
                    continue;
                }
                do
                {
                    if (done.Error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(done.Error);
                    sent += state.Pending[done.At].Length;
                    state.Pending.Remove(done.At);
                    job.Advance(state.Pending.Count > 0 ? state.Pending.First().Key : state.Next);
                    retry.Reset();
                } while (events.TryTake(out done));

                // Point de reprise : tout ce qui précède survivra même à une panne de batterie.
                if (syncing.IsCompleted && job.Done - job.Safe >= SyncEvery)
                {
                    var reached = job.Done;
                    syncing = Task.Run(() => TrySync(job, reached));
                }
            }

            total = state.Next;
            queue.Writer.TryComplete();
            if (total == 0) client.Create(tmp).Dispose();
            if (!Task.WaitAll([.. writers], retry.Stall * 2)) throw new SshOperationTimeoutException("Aucune réponse de la console.");
            if (events.TryTake(out var last) && last.Error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(last.Error);
        }
        finally
        {
            queue.Writer.TryComplete();
            stop.Cancel();
        }
    }

    /// <summary>Fait écrire la mémoire de la console sur la carte. Sans gravité si ça échoue : la reprise partira d'un peu plus tôt.</summary>
    private void TrySync(Transfer job, long reached)
    {
        try
        {
            sync();
            job.Safe = reached;
        }
        catch (Exception e) when (e is SshException or SocketException or UserError or ObjectDisposedException or InvalidOperationException) { }
    }

    /// <summary>Après une coupure : ce que la console avait confirmé est-il encore là ?</summary>
    private bool StillThere(SftpClient client, string target, string tmp, Sending state, Transfer job)
    {
        if (job.Boot is null) return state.Next == 0 && state.Pending.Count == 0;
        // Après un redémarrage brutal, des données « confirmées » ont pu ne jamais atteindre la carte.
        if (Boot(client) != job.Boot) return false;
        var size = Size(client, tmp);
        // Coupure pendant le renommage : il a pu être fait sans que la réponse nous parvienne.
        if (state.Renaming) return size == state.Next || size < 0 && Size(client, target) == state.Next;
        return size >= job.Done || job.Done == 0;
    }

    private static long Size(SftpClient client, string path)
    {
        try { return client.GetAttributes(path).Size; }
        catch (SftpPathNotFoundException) { return -1; }
    }

    private static void Rename(SftpClient client, string tmp, string target, long size)
    {
        try { client.RenameFile(tmp, target, true); }   // remplace l'ancien fichier d'un seul coup
        catch (SftpPathNotFoundException) when (Size(client, target) == size) { }   // déjà renommé juste avant une coupure
        catch (Exception e) when (e is NotSupportedException or SftpException and not SftpPermissionDeniedException)
        {
            if (client.Exists(target)) client.DeleteFile(target);
            client.RenameFile(tmp, target);
        }
    }

    private static void MakeExecutable(SftpClient client, string path)
    {
        try { client.ChangePermissions(path, 755); }   // SSH.NET lit les chiffres comme en octal
        catch (SftpException e) { Log.Error("Droits de " + path, e); }   // les cartes en FAT n'ont pas de droits : sans importance
    }

    /// <summary>Mieux vaut le dire tout de suite qu'après une heure d'envoi.</summary>
    private static void CheckSpace(SftpClient client, string dir, long? length)
    {
        if (length is not > 8_000_000) return;
        long free;
        try
        {
            var disk = client.GetStatus(dir);
            free = (long)(disk.AvailableBlocks * disk.BlockSize);
        }
        catch (Exception e) when (e is SftpException or NotSupportedException) { return; }
        if (free > 0 && free < length)
            throw new UserError("Pas assez de place sur la carte : ce fichier fait {0} Mo, il reste {1} Mo.", length.Value / 1_000_000, free / 1_000_000);
    }

    /// <summary>Identifiant du démarrage en cours de la console ; vide si elle ne le donne pas.</summary>
    private string Boot(SftpClient client)
    {
        if (_boot is { } known && ReferenceEquals(known.Client, client)) return known.Id;
        string id;
        try { id = client.ReadAllText("/proc/sys/kernel/random/boot_id").Trim(); }
        catch (SftpException) { id = ""; }
        _boot = (client, id);
        return id;
    }

    /// <summary>Efface un envoi inachevé : tout de suite si la console répond, sinon à la prochaine connexion.</summary>
    private void Discard(string tmp)
    {
        _orphans[tmp] = true;
        if (link.Current is not { } client) return;
        Task.Run(() => DeleteOrphans(client)).Wait(TimeSpan.FromSeconds(3));
    }

    private void DeleteOrphans(SftpClient client)
    {
        foreach (var path in _orphans.Keys)
        {
            try { client.DeleteFile(path); }
            catch (SftpException) { }   // déjà parti
            catch (Exception e) when (SshLink<SftpClient>.Lost(e, client)) { return; }
            _orphans.TryRemove(path, out _);
        }
    }

    // --- Réception ---

    public void Receive(string path, Stream output, Transfer job)
    {
        long at = 0, length = -1;
        var retry = new Retry(job);
        while (true)
        {
            SftpClient? client = null;
            var stop = new CancellationTokenSource();
            try
            {
                client = link.Get();
                var current = client;
                var from = at;
                var blocks = Channel.CreateBounded<byte[]>(Window);
                long size = -1;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await using var file = await current.OpenAsync(path, FileMode.Open, FileAccess.Read, stop.Token);
                        Volatile.Write(ref size, file.Length);
                        if (from > 0) file.Seek(from, SeekOrigin.Begin);
                        while (true)
                        {
                            var data = new byte[Block * 2];
                            var n = await file.ReadAsync(data, stop.Token);
                            if (n == 0) break;
                            await blocks.Writer.WriteAsync(n == data.Length ? data : data[..n], stop.Token);
                        }
                        blocks.Writer.TryComplete();
                    }
                    catch (Exception e) { blocks.Writer.TryComplete(e); }
                });

                job.Touch();
                while (true)
                {
                    var ready = blocks.Reader.WaitToReadAsync().AsTask();
                    while (Task.WaitAny([ready], 250) < 0)
                    {
                        job.Cancel.ThrowIfCancellationRequested();
                        if (job.Idle > retry.Stall.TotalSeconds) throw new SshOperationTimeoutException("Aucune réponse de la console.");
                    }
                    var more = ready.GetAwaiter().GetResult();
                    var now = Volatile.Read(ref size);
                    if (length < 0) { length = now; job.Opened?.Invoke(length); }
                    else if (now != length) throw new UserError("Ce fichier a changé sur la console pendant le téléchargement. Recommence.");
                    if (!more) break;
                    while (blocks.Reader.TryRead(out var data))
                    {
                        output.Write(data);
                        at += data.Length;
                        job.Advance(at);
                        retry.Reset();
                    }
                }
                if (at < length) throw new IOException(Tr.T("Téléchargement incomplet. Recommence."));
                return;
            }
            catch (Exception e) when (SshLink<SftpClient>.Lost(e, client) && !job.Cancel.IsCancellationRequested)
            {
                link.Drop(client);
                retry.Wait(e);
            }
            finally { stop.Cancel(); }
        }
    }

    /// <summary>Attente entre deux essais : de plus en plus longue, jusqu'à la limite de patience du transfert.</summary>
    private sealed class Retry(Transfer job)
    {
        private int _tries;
        private bool _counted;

        /// <summary>Silence au-delà duquel la liaison est considérée comme morte ; allongé si la console est très lente.</summary>
        public TimeSpan Stall => SftpTransfer.Stall * Math.Min(1 << Math.Min(_tries, 2), 4);

        public void Reset() { _tries = 0; _counted = false; _since = null; }

        private long? _since;

        public void Wait(Exception cause)
        {
            _since ??= Environment.TickCount64 - (long)(job.Idle * 1000);
            if (!_counted) { job.CountResume(); _counted = true; Log.Info($"Connexion perdue pendant un transfert ({cause.GetType().Name} : {cause.Message}), reprise automatique"); }
            if (Environment.TickCount64 - _since > job.Patience.TotalMilliseconds)
                throw new UserError("La connexion avec la console a été perdue. Vérifie qu'elle est allumée et en Wi-Fi, puis réessaie.") { Code = "connection-lost" };
            var pause = TimeSpan.FromSeconds(Math.Min(_tries++ * 1.5 + 0.3, 5));
            if (job.Cancel.WaitHandle.WaitOne(pause)) throw new OperationCanceledException(job.Cancel);
        }
    }
}

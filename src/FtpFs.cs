using System.Net.Sockets;
using System.Collections.Concurrent;

namespace RetroScrap;

/// <summary>
/// Quelques connexions FTP vers la même console, partagées entre la navigation et les transferts : une connexion ne fait
/// qu'une chose à la fois. Elles se rouvrent toutes seules après une coupure.
/// </summary>
internal sealed class FtpLink(string host, int port, string user, string password) : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(45);

    private readonly object _gate = new();
    private readonly Stack<FtpSession> _idle = new();
    private readonly SemaphoreSlim _heavy = new(2);
    private int _open;
    private int _max = 4;      // baisse si la console en accepte moins
    private bool _disposed;

    public string Name { get; } = $"ftp:{user}@{host}:{port}";
    public int Lanes { get { lock (_gate) return _max; } }

    public UserError Unreachable() => new("Impossible de joindre {0}:{1}. Vérifie que la console est allumée, en Wi-Fi, et que son serveur FTP est ouvert.", host, port) { Code = "unreachable" };

    public static UserError ConnectionLost() => new("La connexion avec la console a été perdue. Vérifie qu'elle est allumée et en Wi-Fi, puis réessaie.") { Code = "connection-lost" };

    /// <summary>Petite opération, refaite sur une nouvelle connexion si la liaison casse. <paramref name="again"/> : version à utiliser
    /// après une coupure quand l'opération a pu être faite sans que la réponse nous parvienne.</summary>
    public T Use<T>(Func<FtpSession, T> action, Func<FtpSession, T>? again = null)
    {
        var began = false;
        for (var tries = 0; ; tries++)
        {
            var session = Rent();
            try
            {
                var run = began && again is not null ? again : action;
                began = true;
                return run(session);
            }
            catch (FtpLostException e)
            {
                Log.Info($"Connexion FTP perdue ({e.Message}), nouvel essai");
                Forget();
                if (tries >= 4) throw ConnectionLost();
            }
            finally { Return(session); }
        }
    }

    public FtpSession Rent()
    {
        var until = Environment.TickCount64 + (long)Patience.TotalMilliseconds;
        while (true)
        {
            lock (_gate)
            {
                if (_disposed) throw ConnectionLost();
                while (_idle.TryPop(out var ready))
                {
                    // Les applications FTP raccrochent après quelques minutes sans rien faire.
                    if (!ready.Closed()) return ready;
                    ready.Dispose();
                    _open--;
                }
                if (_open >= _max)
                {
                    var left = until - Environment.TickCount64;
                    if (left <= 0) throw new UserError("La console est occupée par un transfert. Réessaie quand il sera fini.");
                    Monitor.Wait(_gate, (int)Math.Min(left, 1000));
                    continue;
                }
                _open++;
            }
            if (Open() is { } session) return session;
        }
    }

    /// <summary>Nouvelle connexion ; null si la console en refuse une de plus (on se partage alors celles qui sont ouvertes).</summary>
    private FtpSession? Open()
    {
        for (var tries = 0; ; tries++)
        {
            var start = Environment.TickCount64;
            Exception error;
            try { return FtpSession.Open(host, port, user, password, TimeSpan.FromSeconds(10)); }
            catch (Exception e) when (e is IOException or UserError) { error = e; }

            lock (_gate)
            {
                if (_open > 1 && error is FtpException or FtpLostException { InnerException: null })
                {
                    _open--;
                    _max = Math.Max(1, _open);
                    Log.Info($"La console n'accepte que {_max} connexion(s) FTP à la fois ({error.Message})");
                    return null;
                }
            }
            // Un refus rapide est un sursaut du Wi-Fi, à retenter ; une longue attente sans réponse, une console éteinte.
            // Console allumée mais port fermé (Windows a déjà insisté 2 s) : son application FTP n'est pas ouverte.
            var closed = error is FtpLostException { InnerException: SocketException { SocketErrorCode: SocketError.ConnectionRefused } };
            if (error is FtpLostException && !closed && tries < 4 && Environment.TickCount64 - start < 2500) { Thread.Sleep(200 + 200 * tries); continue; }

            lock (_gate) { _open--; Monitor.PulseAll(_gate); }
            throw error switch
            {
                FtpLostException => Unreachable(),
                FtpException { Code: 530 or 430 or 331 or 332 } => new UserError("Connexion refusée : identifiant, mot de passe ou clé incorrect pour {0}@{1}.", user, host) { Code = "login" },
                FtpException refused => new UserError("La console a refusé la connexion FTP : {0}", refused.Reply),
                _ => error,
            };
        }
    }

    public void Return(FtpSession session)
    {
        lock (_gate)
        {
            if (session.Dead || _disposed) { session.Dispose(); _open--; }
            else _idle.Push(session);
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Une connexion a cassé : celles qui attendent ont sans doute subi la même coupure.</summary>
    public void Forget()
    {
        lock (_gate)
            while (_idle.TryPop(out var session)) { session.Dispose(); _open--; }
    }

    /// <summary>Deux gros transferts au plus : il reste toujours une connexion pour naviguer.</summary>
    public IDisposable Heavy(CancellationToken cancel)
    {
        _heavy.Wait(cancel);
        return new Release(_heavy);
    }

    private sealed class Release(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            while (_idle.TryPop(out var session)) { session.Dispose(); _open--; }
            Monitor.PulseAll(_gate);
        }
    }
}

/// <summary>
/// Accès en FTP : consoles Android avec une application « serveur FTP », et systèmes sans SSH. Le FTP ne sait ni lancer une
/// commande, ni donner la place libre ou la batterie ; tout le reste se fait comme en SSH.
/// </summary>
internal sealed class FtpFs(FtpLink link, string root) : IConsoleFs
{
    /// <summary>L'ancien fichier, mis de côté pendant qu'on le remplace.</summary>
    public const string OldSuffix = ".rsold";
    private const int MaxFolders = 5000;
    private static readonly TimeSpan SmallPatience = TimeSpan.FromSeconds(60);

    private readonly string _root = root.TrimEnd('/');
    private readonly ConcurrentDictionary<string, bool> _orphans = new();
    private volatile bool _disposed;
    private volatile bool _noResume;     // la reprise annoncée par ce serveur ne marche pas

    public FtpLink Link => link;

    private string Full(string rel) => rel.Length == 0 ? (_root.Length == 0 ? "/" : _root) : _root + "/" + rel;

    public bool IsAlive => !_disposed;

    // --- Lecture ---

    /// <summary>Exceptions habituelles de Windows : le reste de l'application les connaît déjà.</summary>
    private static Exception Explain(FtpException e, string path) =>
        FtpSession.Denied(e.Reply) ? new UnauthorizedAccessException(e.Reply) : e.Code is 550 or 450 or 501 or 553 ? new FileNotFoundException(e.Reply, path) : e;

    private T Reading<T>(string path, Func<FtpSession, T> action)
    {
        try { return link.Use(action); }
        catch (FtpException e) { throw Explain(e, path); }
    }

    public List<FsEntry> List(string rel) => Reading(rel, ftp => ftp.List(Full(rel))).Select(e => e.Entry).ToList();

    public bool Exists(string rel) => link.Use(ftp =>
    {
        var path = Full(rel);
        if (ftp.Exists(path)) return true;
        // Liste de jeux dont le remplacement a été coupé net : l'ancienne est encore là, sous son nom provisoire.
        if (RelPath.Name(rel) != "gamelist.xml" || Partial.InUse(Key(path + Partial.Suffix)) || ftp.Size(path + OldSuffix) < 0) return false;
        ftp.Rename(path + OldSuffix, path);
        return true;
    });

    /// <summary>Parcourt des dossiers, plusieurs à la fois. Les chemins renvoyés partent de <paramref name="start"/>.</summary>
    private List<FsEntry> Walk(string start, IEnumerable<string> dirs, int maxDepth)
    {
        var all = new List<FsEntry>();
        var level = dirs.Distinct().ToList();
        var seen = level.Count;
        for (var depth = 0; depth < maxDepth && level.Count > 0; depth++)
        {
            var found = new List<FsEntry>[level.Count];
            var folders = level;
            try
            {
                Parallel.For(0, folders.Count, new ParallelOptions { MaxDegreeOfParallelism = link.Lanes }, i =>
                {
                    try { found[i] = List(RelPath.Join(start, folders[i])).Select(e => e with { Name = RelPath.Join(folders[i], e.Name) }).ToList(); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { found[i] = []; }   // absent ou interdit : ignoré, comme en SSH
                });
            }
            catch (AggregateException e)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e.Flatten().InnerExceptions[0]);
            }
            var entries = found.SelectMany(f => f).ToList();
            all.AddRange(entries);
            level = entries.Where(e => e.IsDir).Select(e => e.Name).Take(MaxFolders - seen).ToList();
            seen += level.Count;
        }
        return all;
    }

    public List<string> FindFiles(string rel, IReadOnlyCollection<string>? extensions, int maxDepth) => Walk(rel, [""], maxDepth)
        .Where(e => !e.IsDir && (extensions is null || extensions.Contains(Path.GetExtension(e.Name), StringComparer.OrdinalIgnoreCase)))
        .Select(e => e.Name).ToList();

    public List<string> FindDirs(string rel, int maxDepth) => Walk(rel, [""], maxDepth).Where(e => e.IsDir).Select(e => e.Name).ToList();

    public List<FsEntry> Tree(IReadOnlyCollection<string> dirs, int maxDepth) => Walk("", dirs, maxDepth).Where(e => !e.IsDir).DistinctBy(e => e.Name).ToList();

    public byte[] ReadPart(string rel, long offset, int count)
    {
        if (offset < 0 || count <= 0) return [];
        return Reading(rel, ftp =>
        {
            var part = new MemoryStream();
            try { ftp.Fetch(Full(rel), offset, count, (data, n) => part.Write(data, 0, n)); }
            catch (FtpException) when (offset > 0)
            {
                // Au-delà de la fin du fichier : rien à lire (certains serveurs refusent la position).
                if (ftp.Size(Full(rel)) is var size && (size < 0 || size > offset)) throw;
            }
            return part.ToArray();
        });
    }

    public byte[] Read(string rel)
    {
        using var ms = new MemoryStream();
        Receive(rel, ms, new Transfer { Patience = SmallPatience });
        return ms.ToArray();
    }

    public void Download(string rel, Stream output, Transfer? job = null)
    {
        job ??= new Transfer();
        try
        {
            using var turn = link.Heavy(job.Cancel);
            Receive(rel, output, job);
        }
        finally { job.End(); }
    }

    private void Receive(string rel, Stream output, Transfer job)
    {
        long at = 0, length = -1;
        var retry = new Retry(job);
        while (true)
        {
            FtpSession? ftp = null;
            try
            {
                ftp = link.Rent();
                var size = ftp.Size(Full(rel));
                if (size < 0) throw new FileNotFoundException(null, rel);
                if (length < 0) { length = size; job.Opened?.Invoke(size); }
                else if (size != length) throw new UserError("Ce fichier a changé sur la console pendant le téléchargement. Recommence.");
                if (at < length)
                    ftp.Fetch(Full(rel), at, -1, (data, n) =>
                    {
                        output.Write(data, 0, n);
                        job.Advance(at += n);
                        retry.Reset();
                    }, job.Cancel);
                if (at < length) throw new FtpLostException("Transfert incomplet");
                return;
            }
            catch (FtpException e) { throw Explain(e, rel); }
            catch (FtpLostException) when (at == length) { return; }   // tout est arrivé, seule la confirmation manque
            catch (Exception e) when (e is FtpLostException or UserError { Code: "unreachable" })
            {
                link.Forget();
                retry.Wait(e);
            }
            finally { if (ftp is not null) link.Return(ftp); }
        }
    }

    // --- Écriture ---

    private static UserError Refused(FtpException e) => new("La console a refusé cette modification ({0}). Vérifie que son serveur FTP n'est pas en lecture seule et que la carte n'est pas pleine.", e.Reply);

    private T Writing<T>(Func<FtpSession, T> action, Func<FtpSession, T>? again = null)
    {
        try { return link.Use(action, again); }
        catch (FtpException e) { throw Refused(e); }
    }

    public void Write(string rel, byte[] data) => Send(rel, new MemoryStream(data), new Transfer(data.Length) { Patience = SmallPatience });

    public void Upload(string rel, Stream data, bool executable, Transfer? job = null)
    {
        job ??= new Transfer();
        try
        {
            using var turn = link.Heavy(job.Cancel);
            Send(rel, data, job);
        }
        finally { job.End(); }
    }

    private string Key(string path) => link.Name + path;
    public bool IsBeingWritten(string rel) => Partial.InUse(Key(Full(rel)));

    /// <summary>
    /// Ce qui a été lu sur le PC et confié au réseau. Le FTP ne confirme rien en route : après une coupure, la console a pu
    /// perdre les derniers Mo, qu'on garde donc en mémoire pour les renvoyer.
    /// </summary>
    private sealed class Replay(Stream source, long start)
    {
        private const int Block = 1 << 16;
        private const long Kept = 24_000_000;   // bien plus que ce que les deux appareils peuvent garder en attente

        private readonly LinkedList<(long At, byte[] Data)> _blocks = [];
        private readonly long _origin = source.CanSeek ? source.Position : -1;
        private readonly long _start = start;
        private long _held;
        private LinkedListNode<(long At, byte[] Data)>? _again;

        /// <summary>Position suivante à envoyer.</summary>
        public long Next { get; private set; } = start;
        /// <summary>Position la plus basse d'où l'on peut encore repartir.</summary>
        public long Oldest => _origin >= 0 ? _start : _blocks.First?.Value.At ?? Next;

        public ReadOnlyMemory<byte> Take()
        {
            if (_again is { } node)
            {
                var part = node.Value.Data.AsMemory((int)(Next - node.Value.At));
                Next += part.Length;
                _again = node.Next;
                return part;
            }
            var data = new byte[Block];
            var n = source.ReadAtLeast(data, Block, throwOnEndOfStream: false);
            if (n == 0) return default;
            if (n < Block) data = data[..n];
            _blocks.AddLast((Next, data));
            _held += n;
            while (_held > Kept) { _held -= _blocks.First!.Value.Data.Length; _blocks.RemoveFirst(); }
            Next += n;
            return data;
        }

        public void GoBack(long at)
        {
            if (_blocks.First is { } first && at >= first.Value.At)
            {
                _again = first;
                while (_again is { } node && node.Value.At + node.Value.Data.Length <= at) _again = node.Next;
            }
            else if (at != Next)
            {
                source.Position = _origin + at - _start;
                _blocks.Clear();
                _held = 0;
                _again = null;
            }
            Next = at;
        }
    }

    private void Send(string rel, Stream source, Transfer job)
    {
        var target = Full(rel);
        var tmp = target + Partial.Suffix;
        using var claim = Partial.Claim(Key(tmp), job.Cancel);
        _orphans.TryRemove(tmp, out _);
        job.Discard = () => Discard(tmp);

        var data = new Replay(source, job.Start);
        var retry = new Retry(job);
        var resuming = job.Start > 0;
        var (complete, swapped, folderMade) = (false, false, false);
        long reached = -1;
        var stuck = 0;
        try
        {
            while (true)
            {
                FtpSession? ftp = null;
                try
                {
                    ftp = link.Rent();
                    DeleteOrphans(ftp);
                    if (!complete)
                    {
                        long from = 0;
                        if (resuming)
                        {
                            from = ftp.CanResume && !_noResume ? Math.Min(Settled(ftp, tmp), data.Next) : 0;
                            // Coupé sans cesse au même endroit : ce n'est plus la faute du Wi-Fi.
                            stuck = from > reached ? 0 : stuck + 1;
                            reached = Math.Max(reached, from);
                            if (stuck > 6) throw CardFull();
                            if (from < data.Oldest) throw FromStart(job, from);
                        }
                        else if (job.Start == 0) MakeFolder(ftp, RelPath.Dir(rel), ref folderMade);
                        resuming = true;
                        data.GoBack(from);
                        job.Advance(from);
                        ftp.Store(tmp, from, () =>
                        {
                            // Tout ce qui a été pris avant est parti : le suivi avance d'un bloc à l'autre.
                            job.Advance(data.Next);
                            if (data.Next > from) retry.Reset();
                            return data.Take();
                        }, job.Cancel);
                        if (job.Length is { } length && data.Next != length) throw new IOException(Tr.F("« {0} » n'a pas la bonne taille sur la console", RelPath.Name(rel)));
                        var size = ftp.Size(tmp);
                        if (size != data.Next)
                        {
                            if (from == 0) throw new IOException(Tr.F("« {0} » n'a pas la bonne taille sur la console", RelPath.Name(rel)));
                            // Ce serveur annonce la reprise mais ne la fait pas bien : on repart du début.
                            _noResume = true;
                            ftp.DeleteFile(tmp);
                            if (data.Oldest > 0) throw FromStart(job, 0);
                            continue;
                        }
                        job.Advance(data.Next);
                        complete = true;
                    }
                    Replace(ftp, tmp, target, data.Next, ref swapped);
                    return;
                }
                catch (FtpException e) when (!folderMade && !complete && e.Code is 550 or 553)
                {
                    // Dossier supprimé entre-temps par quelqu'un d'autre : on le recrée, une seule fois.
                    if (ftp is null) throw;
                    try { MakeFolder(ftp, RelPath.Dir(rel), ref folderMade); } catch (FtpLostException) { }
                    folderMade = true;
                }
                catch (Exception e) when (e is FtpLostException or UserError { Code: "unreachable" })
                {
                    link.Forget();
                    // Abandon possible pendant l'attente : ne compter comme arrivé que ce qui l'est sûrement.
                    var sure = data.Oldest;
                    try { retry.Wait(e); }
                    catch (UserError) { job.Advance(Math.Min(sure, job.Done)); throw; }
                }
                finally { if (ftp is not null) link.Return(ftp); }
            }
        }
        catch (Exception e)
        {
            // Pendant le remplacement, le nouveau fichier peut être le seul exemplaire : on n'y touche pas.
            if (!swapped && !(job.Keep && e is UserError { Code: "connection-lost" or "restart" })) Discard(tmp);
            if (e is not FtpException refused) throw;
            Log.Error("Envoi de " + rel, e);
            throw refused.Code is 452 or 552 or 451 or 551 ? CardFull() : Refused(refused);
        }
    }

    /// <summary>L'interface a encore le fichier : elle le renvoie toute seule à partir de cette position.</summary>
    private static UserError FromStart(Transfer job, long at)
    {
        job.Advance(at);
        return new("La console a perdu le début de cet envoi. Recommence.") { Code = "restart" };
    }

    private static UserError CardFull() => new("La console a refusé d'écrire ce fichier : la carte est pleine, ou le fichier dépasse 4 Go sur une carte en FAT32.");

    /// <summary>Taille déjà arrivée ; après une coupure, la console peut encore être en train d'écrire ce qu'elle avait reçu.</summary>
    private static long Settled(FtpSession ftp, string path)
    {
        var size = ftp.Size(path);
        for (var i = 0; i < 20; i++)
        {
            Thread.Sleep(250);
            var now = ftp.Size(path);
            if (now == size) break;
            size = now;
        }
        return Math.Max(0, size);
    }

    private void MakeFolder(FtpSession ftp, string rel, ref bool made)
    {
        if (rel.Length == 0 || ftp.DirExists(Full(rel))) return;
        made = true;
        var current = "";
        foreach (var part in rel.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = RelPath.Join(current, part);
            if (ftp.DirExists(Full(current))) continue;
            try { ftp.MakeDir(Full(current)); }
            catch (FtpException) { if (!ftp.DirExists(Full(current))) throw; }   // sinon : créé entre-temps par un autre envoi
        }
    }

    /// <summary>
    /// Met le fichier arrivé à la place de l'ancien. Beaucoup de serveurs refusent de renommer par-dessus un fichier : l'ancien
    /// est alors mis de côté le temps de l'échange, pour qu'il en reste toujours un entier. Peut être rappelé après une coupure.
    /// </summary>
    private static void Replace(FtpSession ftp, string tmp, string target, long size, ref bool swapped)
    {
        var old = target + OldSuffix;
        if (ftp.Size(tmp) >= 0)
        {
            try { ftp.Rename(tmp, target); }
            catch (FtpException)
            {
                if (ftp.Size(target) < 0) throw;
                if (ftp.Size(old) >= 0) ftp.DeleteFile(old);   // reste d'un échange interrompu ; le fichier en place est entier
                swapped = true;
                ftp.Rename(target, old);
                try { ftp.Rename(tmp, target); }
                catch (FtpException)
                {
                    ftp.Rename(old, target);
                    swapped = false;
                    throw;
                }
            }
        }
        else if (ftp.Size(target) != size) throw new FtpException(550, target);   // ni l'un ni l'autre : effacé par quelqu'un
        if (ftp.Size(old) >= 0) ftp.DeleteFile(old);
        swapped = false;
    }

    /// <summary>Efface un envoi inachevé : tout de suite si la console répond, sinon au prochain envoi.</summary>
    private void Discard(string tmp)
    {
        _orphans[tmp] = true;
        Task.Run(() =>
        {
            FtpSession? ftp = null;
            try { DeleteOrphans(ftp = link.Rent()); }
            catch (Exception e) when (e is IOException or UserError) { }
            finally { if (ftp is not null) link.Return(ftp); }
        }).Wait(TimeSpan.FromSeconds(3));
    }

    private void DeleteOrphans(FtpSession ftp)
    {
        foreach (var path in _orphans.Keys)
        {
            if (!_orphans.ContainsKey(path)) continue;   // un nouvel envoi du même fichier vient de le reprendre
            try { if (ftp.Size(path) >= 0) ftp.DeleteFile(path); }
            catch (FtpException) { }
            _orphans.TryRemove(path, out _);
        }
    }

    public void CreateDir(string rel) => Writing(ftp =>
    {
        var made = false;
        MakeFolder(ftp, rel, ref made);
        return true;
    });

    public void Move(string from, string to)
    {
        var (a, b) = (Full(from), Full(to));
        // Seules les majuscules changent : pour une carte SD, c'est le même fichier. On passe par un autre nom.
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
        {
            var middle = b + OldSuffix;
            Writing(ftp => { ftp.Rename(a, middle); return true; }, ftp => { if (!ftp.Exists(middle)) ftp.Rename(a, middle); return true; });
            Writing(ftp => { ftp.Rename(middle, b); return true; }, ftp => { if (ftp.Exists(middle)) ftp.Rename(middle, b); return true; });
            return;
        }
        Writing(ftp =>
        {
            // Certains serveurs écraseraient le fichier déjà là sans rien dire.
            if (ftp.Exists(b)) throw new UserError("« {0} » existe déjà.", RelPath.Name(to));
            ftp.Rename(a, b);
            return true;
        }, ftp =>
        {
            if (ftp.Exists(a) || !ftp.Exists(b)) ftp.Rename(a, b);
            return true;
        });
    }

    public void Delete(string rel) => Writing(ftp => { ftp.DeleteFile(Full(rel)); return true; }, ftp =>
    {
        if (ftp.Size(Full(rel)) >= 0) ftp.DeleteFile(Full(rel));
        return true;
    });

    public void DeleteDir(string rel)
    {
        if (rel.Split('/').Length < 2) throw new UserError("Suppression refusée : {0}", rel);
        Writing(ftp =>
        {
            if (ftp.DirExists(Full(rel))) Empty(ftp, Full(rel));
            return true;
        });
    }

    private static void Empty(FtpSession ftp, string path)
    {
        void Clear(bool hidden)
        {
            foreach (var (entry, isLink) in ftp.List(path, hidden))
            {
                var full = path + "/" + entry.Name;
                // Un lien est retiré, jamais suivi : ce qu'il désigne est ailleurs.
                if (entry.IsDir && !isLink) Empty(ftp, full); else ftp.DeleteFile(full);
            }
        }

        Clear(hidden: false);
        ftp.DirExists("/");   // on ne peut pas effacer le dossier où l'on se trouve
        try { ftp.RemoveDir(path); }
        catch (FtpException)
        {
            Clear(hidden: true);
            ftp.DirExists("/");
            ftp.RemoveDir(path);
        }
    }

    // --- Ce que le FTP ne sait pas faire ---

    public string Exec(string command) => throw new UserError("Cette action n'est disponible qu'en connexion SSH.");
    public (long Free, long Total)? Space(string rel = "") => null;
    public long? Size(string rel, CancellationToken cancel) => null;   // il faudrait demander chaque dossier l'un après l'autre
    public Battery? Battery() => null;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        FtpLinks.Release(link);
    }
}

/// <summary>Le dossier des ROMs et la carte entière d'une même console se partagent les connexions.</summary>
internal static class FtpLinks
{
    private static readonly Dictionary<string, (FtpLink Link, int Users)> Open = [];

    public static FtpLink Get(string host, int port, string user, string password)
    {
        var key = $"{host}|{port}|{user}|{password}";
        lock (Open)
        {
            var (link, users) = Open.GetValueOrDefault(key);
            link ??= new FtpLink(host, port, user, password);
            Open[key] = (link, users + 1);
            return link;
        }
    }

    public static void Release(FtpLink link)
    {
        lock (Open)
        {
            var key = Open.FirstOrDefault(x => ReferenceEquals(x.Value.Link, link)).Key;
            if (key is null) return;
            if (Open[key].Users > 1) { Open[key] = (link, Open[key].Users - 1); return; }
            Open.Remove(key);
        }
        link.Dispose();
    }
}

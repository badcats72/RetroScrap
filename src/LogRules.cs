using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>Ce qu'un journal raconte. <c>Key</c> : nature du problème ; <c>Lines</c> : extrait à montrer, sans donnée privée.</summary>
public sealed record Verdict(string Level, string Key, string Title, string Text, string Advice, List<string> Lines);

/// <summary>
/// Reconnaît les plantages dans le journal d'un port ou d'un émulateur. Un jeu quitté avec Select + Start est tué par PortMaster
/// (« Killed », code 137) : ce n'est pas un plantage, ROCKNIX le traite pareil.
/// </summary>
public static partial class LogRules
{
    public const string Bad = "bad", Maybe = "maybe", Info = "info", Fine = "ok";

    /// <summary>Une erreur fatale arrive à la fin du journal ; plus haut, le jeu a continué malgré elle.</summary>
    private const int Ending = 40;

    /// <summary>Où chercher : à la fin, partout, ou seulement si le jeu s'est fermé avec une erreur (partout, à la fin).</summary>
    private enum Where { End, Anywhere, Failed, FailedEnd }

    private sealed record Rule(string Key, string Level, Regex Test, Where Where, string Title, string Text, string Advice);

    private const string Again = "Relance-le une fois. Si ça revient, mets ce port à jour. Si tu viens d'importer une sauvegarde, remets l'ancienne depuis « Sauvegardes ».";
    private const string BadFile = "Le fichier est peut-être abîmé, incomplet ou dans un format non géré. Recopie-le, ou choisis un autre émulateur pour ce jeu.";

    // De la cause la plus précise à la plus vague : la première reconnue l'emporte.
    private static readonly Rule[] Rules =
    [
        new("memory", Bad, OutOfMemory(), Where.Failed, "Plus assez de mémoire", "La console a manqué de mémoire pendant le jeu.",
            "Redémarre la console, puis lance ce jeu en premier. Si ça revient, baisse ses réglages graphiques s'il en a."),
        new("full", Bad, CardFull(), Where.Anywhere, "Carte SD pleine", "Le jeu n'a pas pu écrire ses fichiers.", "Libère de la place sur la carte, puis relance le jeu."),
        new("readonly", Bad, ReadOnly(), Where.Anywhere, "La console ne peut plus écrire sur la carte SD", "Cela arrive souvent après une extinction brutale.",
            "Éteins la console, mets la carte dans le PC, puis répare-la : clic droit sur le lecteur, Propriétés, Outils, Vérifier."),
        new("card", Bad, ReadError(), Where.End, "Erreur de lecture de la carte SD", "La console n'arrive pas à lire certains fichiers. La carte est peut-être en train de lâcher.",
            "Copie tes fichiers importants sur le PC sans tarder, puis vérifie la carte."),
        new("library", Bad, MissingLibrary(), Where.End, "Il manque un composant : {0}", "Le jeu en a besoin pour démarrer, et il n'est pas sur la console.",
            "Mets PortMaster à jour, puis réinstalle ce port. Si ça continue, ce port n'est pas prévu pour le système de ta console."),
        new("system", Bad, OldSystem(), Where.End, "Système trop ancien pour ce jeu", "Le jeu demande {0}, que le système de la console n'a pas.",
            "Mets à jour le système de la console, ou prends une version plus ancienne de ce port."),
        new("processor", Bad, WrongProcessor(), Where.End, "Programme prévu pour un autre processeur", "La console ne peut pas exécuter ce programme.",
            "Vérifie que ce port existe pour ta console (version ARM, « aarch64 »), puis réinstalle-le."),
        new("disc", Bad, BadDisc(), Where.Anywhere, "L'émulateur refuse le fichier du jeu", "Le blocage arrive à l'ouverture du disque, avant la lecture de la sauvegarde.", BadFile),
        new("core", Bad, BadCore(), Where.Anywhere, "Émulateur introuvable ou abîmé", "RetroArch n'a pas pu charger l'émulateur de ce jeu.",
            "Choisis un autre émulateur pour ce jeu, ou mets à jour le système de la console."),
        new("bios", Bad, MissingBios(), Where.Failed, "BIOS manquant", "L'émulateur réclame un fichier BIOS absent de la console.",
            "Copie le BIOS de ce système dans le dossier « bios » de la carte, avec son nom exact."),
        new("content", Bad, NotLoaded(), Where.Anywhere, "L'émulateur n'a pas pu ouvrir ce jeu", "Il s'est arrêté pendant le chargement.", BadFile),
        new("script", Bad, PythonError(), Where.End, "Erreur dans le lanceur du jeu", "Le script qui prépare le jeu s'est arrêté.",
            "Mets à jour PortMaster ou le système de la console. L'extrait du journal aide à chercher la cause."),
        new("instruction", Bad, IllegalInstruction(), Where.End, "Programme incompatible avec ce processeur", "Le jeu utilise une fonction que le processeur de la console n'a pas.",
            "Cherche une autre version de ce port, prévue pour ta console."),
        new("crash", Bad, Crash(), Where.End, "Le jeu a planté", "Il s'est arrêté d'un coup, sur une erreur du programme.", Again),
        new("abort", Bad, Aborted(), Where.End, "Le jeu s'est arrêté sur une erreur", "Le programme a détecté un problème et s'est fermé.", Again),
        new("missing", Maybe, MissingFile(), Where.FailedEnd, "Un fichier du jeu semble manquer", "Le jeu s'est fermé avec une erreur après avoir cherché un fichier.",
            "Vérifie que les fichiers du jeu sont au bon endroit (voir la page du port), avec les mêmes majuscules."),
    ];

    /// <param name="failed">Le lanceur a signalé un échec par ailleurs (journal du système).</param>
    public static Verdict Read(string text, bool failed = false)
    {
        var lines = Escape().Replace(text, "").Split('\n').Select(l => l.Trim('\r', '\0', ' ', '\t')).Where(l => l.Length > 0).ToList();
        var useful = lines.Where(l => !Helper().IsMatch(l)).ToList();

        // Dernier code de sortie annoncé. Négatif : numéro du signal (Python) ; au-dessus de 128 : idem pour un script.
        int? exit = null;
        var exitAt = -1;
        for (var i = useful.Count - 1; i >= 0 && exit is null; i--)
            if (ExitCode().Match(useful[i]) is { Success: true } m && int.TryParse(m.Groups["code"].Value, out var code)) (exit, exitAt) = (code < 0 ? 128 - code : code, i);
        var closed = exit is 130 or 137 or 143;            // Ctrl+C, tué ou arrêté : c'est ainsi que se ferme un jeu
        var broken = failed || (exit is not (null or 0) && !closed);

        foreach (var rule in Rules)
        {
            var from = rule.Where is Where.Anywhere or Where.Failed ? 0 : Math.Max(0, useful.Count - Ending);
            for (var i = useful.Count - 1; i >= from; i--)
            {
                var m = rule.Test.Match(useful[i]);
                if (!m.Success || Harmless().IsMatch(useful[i])) continue;
                if (rule.Where is Where.Failed or Where.FailedEnd && !broken && !(rule.Key == "memory" && (exit == 137 || Starved().IsMatch(useful[i])))) continue;
                if (rule.Key is "full" or "readonly" or "card" && SystemPath().IsMatch(useful[i])) continue;
                if (rule.Key == "missing" && exit is 126 or 127) break;                  // c'est le jeu lui-même qui manque
                if (exit == 0 && exitAt > i && rule.Where != Where.Anywhere) break;       // sorti normalement ensuite
                if (exit == 0 && exitAt > i && !broken && rule.Key is "disc" or "core" or "content") break;
                var name = m.Groups["name"].Value;
                return new Verdict(rule.Level, rule.Key, Tr.F(rule.Title, name), Tr.F(rule.Text, name), Tr.T(rule.Advice), Excerpt(useful, i));
            }
        }

        if (exit is 132) return Of("instruction", useful, exitAt);
        if (exit is 134) return Of("abort", useful, exitAt);
        if (exit is 135 or 136 or 139) return Of("crash", useful, exitAt);
        if (exit is 126 or 127)
            return new Verdict(Bad, "script", Tr.T("Le programme du jeu est introuvable"), Tr.T("Le lanceur n'a pas pu démarrer le jeu : son programme manque ou n'a pas le droit de s'exécuter."),
                Tr.T("Réinstalle ce port avec PortMaster, ou recopie son dossier avec RetroScrap."), Excerpt(useful, exitAt));

        var killedAt = useful.FindLastIndex(l => Killed().IsMatch(l));
        if (closed || killedAt >= Math.Max(0, useful.Count - Ending))
            return new Verdict(Info, "killed", Tr.T("Fermé de force"), Tr.T("C'est normal si tu as quitté avec Select + Start. Sinon, la console l'a arrêté, souvent par manque de mémoire."), "",
                Excerpt(useful, killedAt >= 0 ? killedAt : exitAt));
        if (broken)
            return new Verdict(Maybe, "exit", exit is null or 0 ? Tr.T("Le jeu ne s'est pas lancé correctement") : Tr.F("Fermé avec une erreur (code {0})", exit),
                Tr.T("Le journal ne dit pas clairement pourquoi."), Tr.T("Les dernières lignes ci-dessous donnent parfois un indice. Relance le jeu, puis refais l'analyse."),
                Excerpt(useful, useful.Count - 1));
        return new Verdict(Fine, "ok", Tr.T("Aucune erreur"), Tr.T("Le journal ne montre pas de plantage."), "", Excerpt(useful, useful.Count - 1));
    }

    private static Verdict Of(string key, List<string> lines, int at)
    {
        var rule = Rules.First(r => r.Key == key);
        return new Verdict(rule.Level, rule.Key, Tr.T(rule.Title), Tr.T(rule.Text), Tr.T(rule.Advice), Excerpt(lines, at));
    }

    /// <summary>Quelques lignes autour de l'erreur, puis la fin du journal.</summary>
    private static List<string> Excerpt(List<string> lines, int at)
    {
        if (lines.Count == 0) return [];
        at = Math.Clamp(at, 0, lines.Count - 1);
        var (first, last) = (Math.Max(0, at - 4), Math.Min(lines.Count - 1, at + 3));
        var result = lines.GetRange(first, last - first + 1);
        var tail = Math.Max(last + 1, lines.Count - 4);
        if (tail < lines.Count)
        {
            if (tail > last + 1) result.Add("…");
            result.AddRange(lines.GetRange(tail, lines.Count - tail));
        }
        return result.Select(Private).ToList();
    }

    /// <summary>L'extrait peut être publié pour demander de l'aide : ni adresse, ni mot de passe.</summary>
    private static string Private(string line)
    {
        line = Address().Replace(line, "x.x.x.x");
        line = Secret().Replace(line, "$1***");
        line = Control().Replace(line, " ");
        return line.Length > 260 ? line[..260] + "…" : line;
    }

    private const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]")] private static partial Regex Escape();
    [GeneratedRegex(@"[\x00-\x08\x0B-\x1F\x7F]")] private static partial Regex Control();
    [GeneratedRegex(@"\b\d{1,3}(?:\.\d{1,3}){3}\b|\b(?:[0-9a-f]{2}:){5}[0-9a-f]{2}\b|[\w.+-]+@[\w-]+\.[a-z]{2,}", Any)] private static partial Regex Address();
    [GeneratedRegex(@"((?:pass(?:word|wd|phrase)?|token|secret|api_?key|session_?id)[""']?\s*[=:]\s*[""']?)[^\s""',]+", Any)] private static partial Regex Secret();

    /// <summary>Programmes qui accompagnent le jeu (manette, écran, son) : leur fin ne dit rien du jeu.</summary>
    [GeneratedRegex(@"gptokeyb|\bseatd\b|westonwrap|xwayland|oga_controls|evmapy|glxinfo|systemctl|pulse/|alc_cleanup|weston_runtime|drmpipe|pkill|killall", Any)]
    private static partial Regex Helper();

    /// <summary>Lignes qui parlent d'une erreur sans en être une.</summary>
    [GeneratedRegex(@"UnhandledExceptionFilter|\bdemux|\bhandler\b|install(?:ed|ing) signal|Missing: __|\b(?:no|0) (?:errors?|crash)", Any)]
    private static partial Regex Harmless();

    [GeneratedRegex(@"(?<![a-z])exit(?:ed|ing)?[ _](?:configgen )?(?:with )?(?:exit )?(?:code|status)\s*[:=(]?\s*(?<code>-?\d{1,3})\b|exiting with (?<code>\d{1,3})\b|exited \((?<code>\d{1,3})\)|runtime_exit=(?<code>\d{1,3})\b|\breturn code:?\s*(?<code>-?\d{1,3})\b|session complete status=(?<code>\d{1,3})\b", Any)]
    private static partial Regex ExitCode();

    [GeneratedRegex(@"\bout of memory\b|oom-kill|cannot allocate memory|impossible d'allouer (?:de )?la m[ée]moire|std::bad_alloc|OutOfMemoryError|ran out of memory", Any)] private static partial Regex OutOfMemory();
    [GeneratedRegex(@"killed because the device ran out of memory|java\.lang\.OutOfMemoryError|what\(\):\s+std::bad_alloc", Any)] private static partial Regex Starved();
    [GeneratedRegex(@"no space left on device|aucun espace disponible sur le p[ée]riph[ée]rique|\bdisk full\b", Any)] private static partial Regex CardFull();
    [GeneratedRegex(@"read-only file system|syst[èe]me de fichiers (?:accessible )?en lecture seul", Any)] private static partial Regex ReadOnly();
    [GeneratedRegex(@"input/output error|erreur d'entr[ée]e/sortie", Any)] private static partial Regex ReadError();
    [GeneratedRegex(@"error while loading shared libraries:\s*(?<name>[^\s:]+)|(?<name>[\w.+-]+\.so[\w.]*): cannot open shared object file", Any)] private static partial Regex MissingLibrary();
    [GeneratedRegex(@"version [`'""‘](?<name>(?:GLIBC|GLIBCXX|CXXABI)_[\d.]+)['""’] not found", Any)] private static partial Regex OldSystem();
    /// <summary>Hors de la carte de jeux : le système est souvent en lecture seule exprès, et /sys refuse bien des lectures.</summary>
    [GeneratedRegex(@"(?:^|[\s'""=:>«‘])/(?:sys|dev|proc|etc|usr|run|var|tmp|lib\d*|opt|root|s?bin|boot|flash)(?:/|\b)")] private static partial Regex SystemPath();
    [GeneratedRegex(@"exec format error|cannot execute binary file|erreur de format pour exec", Any)] private static partial Regex WrongProcessor();
    [GeneratedRegex(@"unsupported/invalid CD image|(?:failed|unable) to (?:open|load|mount) (?:the )?(?:cd|disc|disk|iso)[ -]?(?:image)?\b", Any)] private static partial Regex BadDisc();
    [GeneratedRegex(@"failed to (?:open|load) (?:the )?(?:dynamic )?libretro core|\[ERROR\] \[Core\]", Any)] private static partial Regex BadCore();
    [GeneratedRegex(@"(?:missing|no|not find|introuvable|manquant)\b.{0,40}\b(?:bios|firmware)\b|\b(?:bios|firmware)\b.{0,60}\b(?:missing|not found|introuvable|manquant|required)", Any)] private static partial Regex MissingBios();
    [GeneratedRegex(@"\[ERROR\] \[Content\]|failed to load content|could not load content", Any)] private static partial Regex NotLoaded();
    [GeneratedRegex(@"^(?:\w*Error|\w*Exception|\w+\.\w*Error): .+|Traceback \(most recent call last\)")] private static partial Regex PythonError();
    [GeneratedRegex(@"illegal instruction|\bSIGILL\b|instruction non permise", Any)] private static partial Regex IllegalInstruction();
    [GeneratedRegex(@"segmentation fault|\bSIGSEGV\b|(?:received|caught|by|fatal|got) signal:? (?:7|8|11)\b|erreur de segmentation|\bbus error\b|\bSIGBUS\b|floating point exception|access violation|unhandled page fault|fatal error has been detected by the Java|\bcore dumped\b", Any)] private static partial Regex Crash();
    [GeneratedRegex(@"\bAborted\b|\bSIGABRT\b|terminate called|assertion .{0,120}failed|\bAbandon \(core|(?:received|caught|by|fatal|got) signal:? 6\b|unhandled exception|uncaught exception|kernel panic", Any)] private static partial Regex Aborted();
    [GeneratedRegex(@"(?:can'?t|cannot|could(?: not|n'?t)|unable to|failed to) (?:find|open|load|read|locate|stat)\b|no such file or directory|aucun fichier ou dossier de ce (?:nom|type)|\bfile not found\b", Any)] private static partial Regex MissingFile();
    [GeneratedRegex(@"^(?:Killed|Terminated|Processus arr[êe]t[ée]|Compl[ée]t[ée])$|\b\d+ (?:Killed|Terminated|Processus arr[êe]t[ée])\b", Any)] private static partial Regex Killed();
}

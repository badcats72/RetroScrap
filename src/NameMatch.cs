using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RetroScrap;

/// <summary>
/// Compare le nom d'un jeu à un résultat de recherche. En mode automatique personne ne vérifie :
/// mieux vaut ne rien mettre que mettre l'image d'un autre épisode.
/// </summary>
public static partial class NameMatch
{
    /// <summary>En dessous, le résultat est considéré comme un autre jeu.</summary>
    public const double Accept = 0.66;

    private static readonly HashSet<string> StopWords =
        ["the", "of", "and", "a", "an", "le", "la", "les", "l", "de", "des", "du", "d", "et", "un", "une", "edition", "version", "s"];

    private static readonly Dictionary<string, string> Roman = new()
    {
        ["ii"] = "2", ["iii"] = "3", ["iv"] = "4", ["v"] = "5", ["vi"] = "6", ["vii"] = "7", ["viii"] = "8", ["ix"] = "9",
        ["xi"] = "11", ["xii"] = "12", ["xiii"] = "13", ["xiv"] = "14", ["xv"] = "15",
    };

    [GeneratedRegex(@"\s*[\(\[\{][^\)\]\}]*[\)\]\}]")]
    private static partial Regex Tags();

    [GeneratedRegex(@"^(?<title>[^,]+), (?<article>The|A|An|Le|La|Les|Der|Die|Das|El|Los|Il)\b(?<rest>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingArticle();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\b(v|ver|rev)\.?\s?\d+(\.\d+)+\b", RegexOptions.IgnoreCase)]
    private static partial Regex VersionNumber();

    /// <summary>Région ou version écrite sans parenthèses à la fin : « US1.0 », « EUR », « NTSC v1.1 », « 1.0 ». Les codes comptent en majuscules : « The Last of Us » n'en a pas.</summary>
    [GeneratedRegex(@"(?<=\w.*)(?:[\s\-]+(?:(?:USA|US|EUR|EU|PAL|NTSC|JPN|JAP|JP|UK|FRA|FR|GER|ESP|ITA)[\s\-]*(?:[vV]?\d+\.\d+)|(?:USA|EUR|PAL|NTSC|JPN)|[vV]\d+|1\.\d))+\s*$")]
    private static partial Regex TrailingVersion();

    /// <summary>« Legend of Zelda, The - The Minish Cap (USA) (Rev 1) » → « The Legend of Zelda - The Minish Cap ».</summary>
    public static string Clean(string name)
    {
        var text = Tags().Replace(name, " ").Replace('_', ' ');
        text = VersionNumber().Replace(text, " ");
        text = TrailingVersion().Replace(text.TrimEnd(), "");
        text = Spaces().Replace(text, " ").Trim(' ', '-', '.');
        var moved = TrailingArticle().Match(text);
        if (moved.Success) text = $"{moved.Groups["article"].Value} {moved.Groups["title"].Value}{moved.Groups["rest"].Value}";
        return text.Length > 0 ? text : name.Trim();
    }

    // Sigles courants que les moteurs de recherche des sites ne comprennent pas.
    private static readonly Dictionary<string, string> Acronyms = new()
    {
        ["gta"] = "Grand Theft Auto", ["gtavc"] = "Grand Theft Auto Vice City", ["gtasa"] = "Grand Theft Auto San Andreas",
        ["nfs"] = "Need for Speed", ["nfsu"] = "Need for Speed Underground", ["mgs"] = "Metal Gear Solid", ["cod"] = "Call of Duty",
        ["ff"] = "Final Fantasy", ["re"] = "Resident Evil", ["tmnt"] = "Teenage Mutant Ninja Turtles", ["dkc"] = "Donkey Kong Country",
        ["dmc"] = "Devil May Cry", ["kof"] = "The King of Fighters", ["thps"] = "Tony Hawk's Pro Skater", ["mk"] = "Mortal Kombat",
        ["sotn"] = "Symphony of the Night", ["alttp"] = "A Link to the Past", ["oot"] = "Ocarina of Time", ["loz"] = "The Legend of Zelda",
        ["smb"] = "Super Mario Bros", ["smw"] = "Super Mario World", ["dbz"] = "Dragon Ball Z", ["hl"] = "Half-Life", ["ut"] = "Unreal Tournament",
    };

    [GeneratedRegex(@"\b([A-Za-z]{2,6})(\d*)\b")]
    private static partial Regex ShortWord();

    /// <summary>Nom à donner aux moteurs de recherche : nettoyé, avec les sigles écrits en entier (« GTA3 » → « Grand Theft Auto 3 »).</summary>
    public static string SearchTerm(string name) => ShortWord().Replace(Clean(name), m =>
        // Les sigles qui sont aussi des mots (« Re », « UT »…) ne comptent qu'en majuscules.
        Acronyms.TryGetValue(m.Groups[1].Value.ToLowerInvariant(), out var full)
            && (m.Groups[1].Value.Length > 2 || m.Groups[1].Value == m.Groups[1].Value.ToUpperInvariant())
            ? full + (m.Groups[2].Length > 0 ? " " + m.Groups[2].Value : "")
            : m.Value);

    /// <summary>Mots en minuscules sans accents ; « GTA3 » → gta 3, « VII » → 7, « Yoshi's » → yoshis.</summary>
    public static List<string> Words(string text) => Split(text).Select(w => w.Word).ToList();

    /// <summary>Mots du texte, en notant ceux qui sont suivis d'une ponctuation (« : », « - », « ( »…).</summary>
    private static List<(string Word, bool Break)> Split(string text)
    {
        var words = new List<(string Word, bool Break)>();
        var current = new StringBuilder();

        void Flush()
        {
            if (current.Length == 0) return;
            var word = current.ToString();
            words.Add((Roman.GetValueOrDefault(word, word), false));
            current.Clear();
        }

        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c is '\'' or '’' or '`') continue;
            if (!char.IsLetterOrDigit(c))
            {
                Flush();
                if (c != ' ' && words.Count > 0) words[^1] = (words[^1].Word, true);
                continue;
            }
            if (current.Length > 0 && char.IsDigit(current[^1]) != char.IsDigit(c)) Flush();
            current.Append(char.ToLowerInvariant(c));
        }
        Flush();
        return words;
    }

    /// <summary>Ressemblance de 0 à 1. Deux numéros d'épisode différents donnent toujours 0.</summary>
    public static double Score(string game, string candidate)
    {
        var a = Words(Clean(game));
        var b = Words(Clean(candidate));
        if (a.Count == 0 || b.Count == 0) return 0;
        if (string.Concat(a) == string.Concat(b)) return 1;   // « Half-Life » = « HalfLife »

        (a, b) = (Expand(a, b), Expand(b, a));
        var left = Keep(a);
        var right = Keep(b);
        if (left.Count == 0 || right.Count == 0) return 0;
        if (!SameNumbers(left, right)) return 0;

        var common = left.Count(w => right.Any(other => Same(w, other)));
        var union = left.Count + right.Count - common;
        return common / (double)union;
    }

    /// <summary>
    /// Vidéos : les titres sont bavards (« Sonic Advance - GBA commercial 2002 »). Il faut y retrouver tout le nom du jeu,
    /// sans numéro d'épisode en plus, et sans autre mot collé derrière (« Vice City Stories » n'est pas « Vice City »).
    /// </summary>
    public static bool Contains(string game, string title)
    {
        var words = Split(title);
        var wanted = Expand(Words(Clean(game)), words.Select(w => w.Word).ToList());
        var needed = Keep(wanted);
        if (needed.Count == 0 || words.Count > wanted.Count + 10) return false;

        var last = -1;
        foreach (var word in needed)
        {
            var at = words.FindIndex(w => Same(word, w.Word));
            if (at < 0) return false;
            last = Math.Max(last, at);
        }
        if (words.Any(w => IsEpisode(w.Word) && !needed.Contains(w.Word))) return false;
        return words[last].Break || last + 1 >= words.Count || AfterName.Contains(words[last + 1].Word) || IsNumber(words[last + 1].Word);
    }

    /// <summary>
    /// Noms des versions de Pokémon en français, allemand, espagnol et italien. Les sites n'utilisent que l'anglais, et Wikidata
    /// n'a qu'une fiche pour deux versions (« Noire et Blanche »).
    /// </summary>
    private static readonly Dictionary<string, string> PokemonWords = new[]
    {
        "red=rouge rot rote rojo rossa rosso roja", "blue=bleu bleue blau blaue azul blu", "yellow=jaune gelb gelbe amarilla amarillo gialla giallo", "gold=or goldene oro",
        "silver=argent silber silberne plata argento", "crystal=cristal kristall cristallo", "ruby=rubis rubin rubi rubino", "sapphire=saphir zafiro zaffiro", "emerald=emeraude smaragd esmeralda smeraldo",
        "firered=rougefeu feuerrot rojofuego rossofuoco", "leafgreen=vertfeuille blattgrun verdehoja verdefoglia", "diamond=diamant diamante", "pearl=perle perl perla",
        "platinum=platine platin platino", "black=noire noir schwarz schwarze negra negro nera nero", "white=blanche blanc weiss weisse weiß weiße blanca blanco bianca bianco",
        "dungeon=donjon", "mystery=mystere mundo misterioso", "explorers=explorateurs", "time=temps", "darkness=ombre", "sky=ciel", "team=equipe", "rescue=secours",
    }.SelectMany(l => l.Split('=')[1].Split(' ').Select(w => (Word: w, English: l.Split('=')[0]))).ToDictionary(x => x.Word, x => x.English);

    /// <summary>« Pokemon - Version Rouge Feu » → « pokemon firered » ; null si ce n'est pas un Pokémon, ou s'il est déjà en anglais.</summary>
    public static string? EnglishPokemon(string name)
    {
        var words = Words(Clean(name)).Where(w => !StopWords.Contains(w)).ToList();
        if (!words.Contains("pokemon")) return null;
        var joined = string.Join(' ', words);
        foreach (var pair in new[] { "rouge feu", "vert feuille", "rojo fuego", "verde hoja", "rosso fuoco", "verde foglia" }) joined = joined.Replace(pair, pair.Replace(" ", ""));
        // « Or HeartGold » et « Argent SoulSilver » répètent la couleur.
        var english = joined.Split(' ').Select(w => PokemonWords.GetValueOrDefault(w, w)).ToList();
        if (english.Contains("heartgold")) english.Remove("gold");
        if (english.Contains("soulsilver")) english.Remove("silver");
        return english.SequenceEqual(words) ? null : string.Join(' ', english);
    }

    // Mots d'un titre de sauvegarde qui ne font pas partie du nom du jeu.
    private static readonly HashSet<string> SaveWords =
    [
        "save", "saves", "sav", "saved", "savegame", "savegames", "savefile", "file", "files", "data", "game", "all", "full", "complete", "completed", "completo", "completion",
        "perfect", "finished", "beaten", "clear", "cleared", "cleaned", "end", "endgame", "start", "started", "beginning", "everything", "unlocked", "with", "w", "in", "for", "on", "at", "by", "from",
        "my", "best", "good", "nice", "new", "real", "max", "legit", "almost", "nearly", "over", "last", "final", "after", "before", "just", "only", "no", "not", "partially", "some", "raw", "eng", "english",
        "u", "e", "j", "k", "us", "usa", "eu", "eur", "euro", "europe", "european", "jp", "jpn", "japan", "pal", "ntsc", "ds", "nds", "gba", "dsi", "dsiware", "advance", "nintendo", "x", "v", "xd", "sram", "duc", "dsv", "story", "mode", "slot",
    ];

    /// <summary>
    /// Titre écrit par un joueur pour sa sauvegarde (« NFS ProStreet All events/cars », « GTA: Chinatown Wars (90%+ Complete) ») :
    /// tout le nom du jeu doit s'y trouver d'un bloc, sans autre mot collé qui en ferait un autre épisode.
    /// </summary>
    public static bool IsSaveOf(string game, string title)
    {
        var wanted = string.Concat(Words(Clean(game)).Where(w => !StopWords.Contains(w)));
        var words = Words(SearchTerm(title.Replace('_', ' ').Replace(".sav", " sav", StringComparison.OrdinalIgnoreCase))).Where(w => !StopWords.Contains(w)).ToList();
        if (wanted.Length < 3) return false;
        for (var start = 0; start < words.Count; start++)
        {
            var joined = "";
            for (var end = start; end < words.Count && joined.Length < wanted.Length; end++)
            {
                joined += words[end];   // « Pro Street » = « ProStreet »
                if (joined != wanted) continue;
                var next = end + 1 < words.Count ? words[end + 1] : null;
                return next is null || SaveWords.Contains(next) || (IsNumber(next) && !IsEpisode(next));
            }
            if (!SaveWords.Contains(words[start]) && !IsNumber(words[start])) return false;   // autre chose avant le nom : un autre jeu
        }
        return false;
    }

    // Mots qui suivent naturellement un nom de jeu dans un titre de vidéo, sans désigner un autre jeu.
    private static readonly HashSet<string> AfterName =
    [
        "trailer", "teaser", "promo", "commercial", "commercials", "ad", "advert", "intro", "opening", "gameplay", "video", "official", "original",
        "launch", "release", "announcement", "announce", "reveal", "e", "game", "tv", "uk", "us", "usa", "japanese", "european", "french", "bande",
        "publicite", "pub", "spot", "demo", "demonstration", "footage", "movie", "for", "on", "in", "hd", "and", "the", "from",
        "nintendo", "sega", "sony", "playstation", "ps", "psx", "psp", "xbox", "pc", "steam", "gameboy", "gba", "gbc", "gb", "nes", "snes", "wii", "ds", "nds",
        "genesis", "mega", "megadrive", "dreamcast", "saturn", "arcade", "neo", "switch", "gamecube", "super", "famicom", "amiga", "dos",
    ];

    private static HashSet<string> Keep(List<string> words) => words.Where(w => !StopWords.Contains(w) && w != "1").ToHashSet();

    /// <summary>Remplace un sigle par les mots dont il porte les initiales dans l'autre nom : « GTA » → grand theft auto.</summary>
    private static List<string> Expand(List<string> words, List<string> other)
    {
        var result = new List<string>();
        foreach (var word in words)
        {
            var run = word.Length >= 2 && char.IsLetter(word[0]) && !other.Contains(word) ? InitialsRun(word, other) : null;
            if (run is null) result.Add(word); else result.AddRange(run);
        }
        return result;
    }

    private static List<string>? InitialsRun(string initials, List<string> words)
    {
        for (var start = 0; start + initials.Length <= words.Count; start++)
        {
            var match = true;
            for (var i = 0; i < initials.Length && match; i++) match = words[start + i][0] == initials[i];
            if (match) return words.GetRange(start, initials.Length);
        }
        return null;
    }

    private static bool IsNumber(string word) => word.All(char.IsDigit);
    private static bool IsYear(string word) => word.Length == 4 && (word.StartsWith("19") || word.StartsWith("20"));

    /// <summary>Un numéro d'épisode plausible dans un titre de vidéo (pas une année, ni « Nintendo 64 », ni « 16 bits »).</summary>
    private static bool IsEpisode(string word) =>
        IsNumber(word) && word.Length <= 2 && int.Parse(word, CultureInfo.InvariantCulture) is >= 2 and <= 15 and not 8;

    private static bool SameNumbers(HashSet<string> a, HashSet<string> b)
    {
        var left = a.Where(w => IsNumber(w) && !IsYear(w)).ToHashSet();
        var right = b.Where(w => IsNumber(w) && !IsYear(w)).ToHashSet();
        if (!left.SetEquals(right)) return false;
        // Une année d'un seul côté est une précision (« Doom (1993) ») ; deux années différentes, deux jeux (FIFA).
        var leftYears = a.Where(IsYear).ToHashSet();
        var rightYears = b.Where(IsYear).ToHashSet();
        return leftYears.Count == 0 || rightYears.Count == 0 || leftYears.SetEquals(rightYears);
    }

    /// <summary>Mots égaux, à une lettre près pour les longs (« colour » / « color », « streets » / « street »).</summary>
    private static bool Same(string a, string b)
    {
        if (a == b) return true;
        if (Math.Min(a.Length, b.Length) < 5 || Math.Abs(a.Length - b.Length) > 1 || IsNumber(a) || IsNumber(b)) return false;
        int i = 0, j = 0, edits = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j]) { i++; j++; continue; }
            if (++edits > 1) return false;
            if (a.Length > b.Length) i++;
            else if (b.Length > a.Length) j++;
            else { i++; j++; }
        }
        return edits + (a.Length - i) + (b.Length - j) <= 1;
    }
}

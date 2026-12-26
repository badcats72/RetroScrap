namespace RetroScrap;

/// <summary>Avant une copie vers la console : ce qui serait remplacé, et la place libre là où les fichiers vont arriver.</summary>
public static class UploadCheck
{
    /// <param name="dir">Dossier de destination ; <paramref name="paths"/> sont relatifs à lui.</param>
    public static object Run(IConsoleFs fs, string dir, IEnumerable<string>? paths)
    {
        dir = RelPath.Clean(dir);
        var files = (paths ?? []).Select(RelPath.Clean).Where(p => p.Length > 0).Distinct().ToList();
        var existing = files.Where(p => fs.Exists(RelPath.Join(dir, p))).ToList();
        return new { existing, sizes = Sizes(fs, dir, existing), free = files.Count > 0 ? Free(fs, RelPath.Dir(RelPath.Join(dir, files[0]))) : null };
    }

    /// <summary>Taille des fichiers qui seront remplacés : leur place est rendue au fur et à mesure.</summary>
    private static Dictionary<string, long> Sizes(IConsoleFs fs, string dir, List<string> existing)
    {
        var result = new Dictionary<string, long>();
        foreach (var group in existing.GroupBy(RelPath.Dir))
        {
            // Les cartes SD ne distinguent pas les majuscules : « Jeu.gba » remplace « jeu.gba ».
            var there = fs.List(RelPath.Join(dir, group.Key)).Where(e => !e.IsDir).ToLookup(e => e.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var path in group)
                if (there[RelPath.Name(path)] is var found && found.Any()) result[path] = found.OrderByDescending(e => e.Name == RelPath.Name(path)).First().Size;
        }
        return result;
    }

    /// <summary>Null si la console ne le dit pas : la copie est alors tentée, chaque gros fichier étant encore vérifié à son tour.</summary>
    private static long? Free(IConsoleFs fs, string dir)
    {
        try { return fs.Space(dir)?.Free; }
        catch (Exception e) when (e is not OperationCanceledException) { Log.Error("Place libre dans " + dir, e); return null; }
    }
}

using System.Text;
using System.Text.RegularExpressions;

namespace RetroScrap;

public sealed record ExplorerEntry(string Name, bool IsDir, long Size, DateTime Modified);

/// <summary>
/// Explorateur de fichiers de la console (façon FileZilla, une seule colonne). Les chemins sont relatifs à la carte
/// (dossier parent de celui des ROMs) ; rien ne peut sortir de cette racine.
/// </summary>
public sealed partial class FileExplorer(FsManager manager, ConsoleLibrary library)
{
    private const int TextLimit = 2 * 1024 * 1024;

    public object Info(string profileId)
    {
        var (_, roms) = manager.GetSd(profileId);
        return new { roms };
    }

    public List<ExplorerEntry> List(string profileId, string path)
    {
        var (fs, _) = manager.GetSd(profileId);
        return fs.List(RelPath.Clean(path))
            .Where(e => !(e.Name.EndsWith(Partial.Suffix, StringComparison.Ordinal) && fs.IsBeingWritten(RelPath.Join(RelPath.Clean(path), e.Name))))
            .OrderByDescending(e => e.IsDir).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(e => new ExplorerEntry(e.Name, e.IsDir, e.Size, e.Modified))
            .ToList();
    }

    public void Download(string profileId, string path, Stream output, Transfer job)
    {
        var (fs, _) = manager.GetSd(profileId);
        fs.Download(NonEmpty(path), output, job);
    }

    public string ReadText(string profileId, string path)
    {
        var (fs, _) = manager.GetSd(profileId);
        var rel = NonEmpty(path);
        var size = fs.List(RelPath.Dir(rel)).FirstOrDefault(e => e.Name == RelPath.Name(rel)).Size;
        if (size > TextLimit) throw new UserError("Fichier trop gros pour être affiché (2 Mo maximum). Télécharge-le plutôt.");
        var data = fs.Read(rel);
        if (data.AsSpan(0, Math.Min(data.Length, 8000)).Contains((byte)0))
            throw new UserError("Ce fichier n'est pas un fichier texte. Télécharge-le pour l'ouvrir sur le PC.");
        return new UTF8Encoding(false).GetString(data);
    }

    public void WriteText(string profileId, string path, string text)
    {
        var (fs, roms) = manager.GetSd(profileId);
        var rel = NonEmpty(path);
        // Les scripts de la console ne supportent pas les fins de ligne Windows.
        var data = new UTF8Encoding(false).GetBytes(text.Replace("\r\n", "\n"));
        if (IsExecutable(rel, roms)) fs.Upload(rel, new MemoryStream(data), true);
        else fs.Write(rel, data);
        library.ForgetPortCache(profileId);
    }

    public List<string> Existing(string profileId, IEnumerable<string> paths)
    {
        var (fs, _) = manager.GetSd(profileId);
        return paths.Select(RelPath.Clean).Distinct().Where(fs.Exists).ToList();
    }

    public void Upload(string profileId, string path, Stream data, Transfer job)
    {
        var (fs, roms) = manager.GetSd(profileId);
        var rel = NonEmpty(path);
        fs.Upload(rel, data, IsExecutable(rel, roms), job);
        library.ForgetPortCache(profileId);
    }

    public void CreateDir(string profileId, string parent, string name)
    {
        var (fs, _) = manager.GetSd(profileId);
        var rel = RelPath.Join(RelPath.Clean(parent), CheckName(name));
        if (fs.Exists(rel)) throw new UserError("« {0} » existe déjà.", name.Trim());
        fs.CreateDir(rel);
    }

    public string Rename(string profileId, string path, string newName)
    {
        var (fs, _) = manager.GetSd(profileId);
        var rel = NonEmpty(path);
        var target = RelPath.Join(RelPath.Dir(rel), CheckName(newName));
        if (target == rel) return rel;
        if (!string.Equals(target, rel, StringComparison.OrdinalIgnoreCase) && fs.Exists(target))
            throw new UserError("« {0} » existe déjà.", newName.Trim());
        fs.Move(rel, target);
        library.ForgetPortCache(profileId);
        return target;
    }

    public int Delete(string profileId, IEnumerable<string> paths)
    {
        var (fs, roms) = manager.GetSd(profileId);
        var count = 0;
        foreach (var rel in paths.Select(NonEmpty))
        {
            // Le dossier des ROMs lui-même et les dossiers à la racine de la carte (bios, saves…) restent intouchables.
            if (rel == roms || !rel.Contains('/'))
                throw new UserError("« {0} » est un dossier principal de la console : il ne peut pas être supprimé d'ici.", rel);
            var parent = fs.List(RelPath.Dir(rel)).FirstOrDefault(e => e.Name == RelPath.Name(rel));
            if (parent.Name is null) continue;
            if (parent.IsDir) fs.DeleteDir(rel); else fs.Delete(rel);
            count++;
        }
        library.ForgetPortCache(profileId);
        return count;
    }

    /// <summary>Scripts et tout ce qui est dans le dossier des ports : ce sont des programmes Linux.</summary>
    private static bool IsExecutable(string rel, string roms) =>
        rel.EndsWith(".sh", StringComparison.OrdinalIgnoreCase)
        || rel.StartsWith(RelPath.Join(roms, "ports") + "/", StringComparison.OrdinalIgnoreCase);

    private static string NonEmpty(string path)
    {
        var rel = RelPath.Clean(path);
        if (rel.Length == 0) throw new UserError("Choisis un fichier.");
        return rel;
    }

    private static string CheckName(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name is "." or ".." || BadName().IsMatch(name))
            throw new UserError("Ce nom contient des caractères interdits : \\ / : * ? \" < > |");
        return name;
    }

    [GeneratedRegex(@"[\\/:*?""<>|\x00-\x1F]")]
    private static partial Regex BadName();
}

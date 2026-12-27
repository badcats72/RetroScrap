using Android.Content;
using Android.Content.PM;
using Android.Database;
using Android.OS;
using Android.Provider;
using Application = Android.App.Application;
using Uri = Android.Net.Uri;

namespace RetroScrap;

/// <summary>
/// Installation de la nouvelle version. Une application ne se remplace pas elle-même sur Android : elle donne le fichier vérifié au système,
/// qui demande de confirmer, ferme l'ancienne version et propose d'ouvrir la nouvelle. Les réglages sont gardés.
/// Android refuse un fichier signé avec une autre clé que celle de la version installée.
/// </summary>
public static partial class Updater
{
    private const string AssetName = "RetroScrap.apk";
    private const string TagPrefix = "android-v";
    private const string FeedPath = "releases?per_page=30";   // « latest » ne donnerait que la version de Windows
    public const string HomePage = Repository + "/releases";

    private static Context App => Application.Context;
    private static bool CanReplace => true;

    /// <summary>L'utilisateur a déjà autorisé RetroScrap à installer des applications ; sinon, Android le demande au moment d'installer.</summary>
    private static bool Allowed => App.PackageManager!.CanRequestPackageInstalls();

    /// <summary>Au démarrage : le fichier d'une mise à jour terminée ou abandonnée ne sert plus.</summary>
    public static void Opened()
    {
        using var memory = App.GetSharedPreferences("update", FileCreationMode.Private)!;
        var before = memory.GetString("version", null);
        JustUpdated = before is not null && before != AppInfo.Version;
        if (before != AppInfo.Version) memory.Edit()!.PutString("version", AppInfo.Version)!.Apply();
        DeleteDownload();
    }

    /// <summary>Dit clairement ce qu'Android refuserait par un simple « Application non installée ».</summary>
    private static void Accept(string file)
    {
        var packages = App.PackageManager!;
#pragma warning disable CA1422 // les remplaçantes n'existent qu'à partir d'Android 13
        var found = packages.GetPackageArchiveInfo(file, PackageInfoFlags.SigningCertificates);
        var mine = packages.GetPackageInfo(App.PackageName!, PackageInfoFlags.SigningCertificates)!;
#pragma warning restore CA1422
        if (found?.PackageName != mine.PackageName) throw new UserError("Le fichier téléchargé n'est pas RetroScrap : il n'a pas été installé.");
        if (found!.LongVersionCode <= mine.LongVersionCode) throw new UserError("RetroScrap est déjà à jour.");
        // L'historique contient aussi les anciennes clés, si la signature a changé dans les règles.
        var (theirs, ours) = (Signers(found), Signers(mine));
        if (theirs.Count > 0 && ours.Count > 0 && !theirs.Overlaps(ours))
            throw new UserError("Cette version n'est pas signée comme la tienne : Android refuserait de l'installer par-dessus. Désinstalle RetroScrap, puis installe la nouvelle version depuis sa page.");
    }

    private static HashSet<string> Signers(PackageInfo package) => package.SigningInfo is not { } signing ? []
        : (signing.HasMultipleSigners ? signing.GetApkContentsSigners() : signing.GetSigningCertificateHistory())?.Select(s => s.ToCharsString()!).ToHashSet() ?? [];

    private static void Replace()
    {
        // Toujours proposée ensuite : l'utilisateur peut encore refuser dans la fenêtre d'Android.
        Set("ready");
#pragma warning disable CA1422 // la remplaçante installe sans proposer d'ouvrir la nouvelle version
        var install = new Intent(Intent.ActionInstallPackage);
#pragma warning restore CA1422
        install.SetDataAndType(Uri.Parse($"content://{UpdateFile.Authority}/{AssetName}"), UpdateFile.Type).AddFlags(ActivityFlags.GrantReadUriPermission);
        try
        {
            try { Platform.Start(install); }
            catch (ActivityNotFoundException) { Platform.Start(install.SetAction(Intent.ActionView)!); }
        }
        catch (ActivityNotFoundException e)
        {
            Log.Error("Mise à jour", e);
            throw new UserError("Cet appareil ne permet pas d'installer une application depuis RetroScrap. Installe la nouvelle version depuis sa page.");
        }
    }

    /// <summary>Le fichier téléchargé, lisible seulement par l'installateur d'Android le temps de l'installation.</summary>
    [ContentProvider([Authority], Exported = false, GrantUriPermissions = true)]
    public sealed class UpdateFile : ContentProvider
    {
        public const string Authority = "io.github.badcats72.retroscrap.update", Type = "application/vnd.android.package-archive";

        public override bool OnCreate() => true;
        public override string? GetType(Uri uri) => Type;

        public override ParcelFileDescriptor? OpenFile(Uri uri, string mode) => mode == "r" && File.Exists(NewFile)
            ? ParcelFileDescriptor.Open(new Java.IO.File(NewFile), ParcelFileMode.ReadOnly) : throw new Java.IO.FileNotFoundException(uri.ToString());

        public override ICursor? Query(Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder)
        {
            var columns = projection ?? [IOpenableColumns.DisplayName, IOpenableColumns.Size];
            var table = new MatrixCursor(columns, 1);
            table.AddRow([.. columns.Select(c => (Java.Lang.Object)(c switch
            {
                IOpenableColumns.DisplayName => new Java.Lang.String(AssetName),
                IOpenableColumns.Size when File.Exists(NewFile) => Java.Lang.Long.ValueOf(new FileInfo(NewFile).Length),
                _ => null!,
            }))]);
            return table;
        }

        public override Uri? Insert(Uri uri, ContentValues? values) => null;
        public override int Update(Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) => 0;
        public override int Delete(Uri uri, string? selection, string[]? selectionArgs) => 0;
    }
}

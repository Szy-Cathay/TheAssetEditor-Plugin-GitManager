using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Utility;

namespace Editors.GitManager;

// Pack-only exclusions keep Git's control files on disk, visible to AE and tracked by Git.
internal static class PackExclusions
{
#if AE_PROJECT_FILE
    private const string Property = "PackIgnoredPaths";
    private static IList<string> Ignored(IPackFileContainer pack) => ((SystemFolderContainer)pack).ProjectFile.PackIgnoredPaths;
#else
    private const string Property = "IgnoredFilesWhenSerializing";
    private static IList<string> Ignored(IPackFileContainer pack) => pack.PackFileSettings.IgnoredFilesWhenSerializing;
#endif
    internal static string[] Pending(IPackFileContainer pack)
    {
        var ignored = Ignored(pack).Select(PathNormalization.NormalizeFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return pack.GetAllFiles().Keys.Where(path => (path is ".gitignore" or ".gitattributes" or ".gitmodules" or ".lfsconfig"
            || path.StartsWith(@".github\", StringComparison.OrdinalIgnoreCase)) && !ignored.Contains(path))
            .Order(StringComparer.Ordinal).ToArray();
    }

    private static string SettingsFile(IPackFileContainer pack)
    {
        var current = Project.Capture(pack);
        if (current.Kind != ProjectKind.Folder || current.ProjectFile is not string path ||
            !File.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new GitProblem("Stale");
        return path;
    }

    internal static string Fingerprint(IPackFileContainer pack) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(SettingsFile(pack))));

    internal static void Apply(IPackFileContainer pack, string[] files, string expected)
    {
        var path = SettingsFile(pack);
        var pending = Pending(pack);
        if (files.Length == 0 || files.Distinct().Count() != files.Length ||
            files.Any(f => !pending.Contains(f)) || Fingerprint(pack) != expected) throw new GitProblem("Stale");
        // A pull may have replaced settings while AE still has the previous project open.
        // Edit just the ignore array. Never serialize stale output paths or drop unknown keys.
        var doc = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var list = (doc[Property] ??= new JsonArray()).AsArray();
        var ignored = Ignored(pack);
        var disk = list.Select(x => PathNormalization.NormalizeFileName(x!.GetValue<string>())).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!disk.SetEquals(ignored.Select(PathNormalization.NormalizeFileName))) throw new GitProblem("Stale");
        foreach (var file in files) list.Add(file);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, doc.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            if (SettingsFile(pack) != path || Fingerprint(pack) != expected) throw new GitProblem("Stale");
            File.Replace(temp, path, null);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        foreach (var file in files) ignored.Add(file);
    }
}

internal sealed partial class GitPanelModel
{
    public bool HasPackMetadata => _project.MetadataCount > 0;
    public bool CanExcludeMetadata => HasPackMetadata && !Busy && !_unsaved && _changes?.Blocked != true;
    public IAsyncRelayCommand ExcludeMetadataCommand { get; private set; } = null!;

    private Task ExcludeMetadata()
    {
        var pack = _packs.GetEditablePack() ?? throw new GitProblem("Stale");
        var files = PackExclusions.Pending(pack);
        var fingerprint = PackExclusions.Fingerprint(pack);
        if (files.Length == 0 || !Confirm(L("ConfirmExclude", files.Length, _project.ProjectFile!) +
            "\n\n" + string.Join("\n", files.Take(15)) + (files.Length > 15 ? "\n…" : ""))) return Task.CompletedTask;
        CheckProject();
        if (_editors.HasUnsavedChanges()) throw new GitProblem("SaveFirst");
        if (!ReferenceEquals(pack, _packs.GetEditablePack()) || Project.Capture(pack).ProjectFile != _project.ProjectFile)
            throw new GitProblem("Stale");
        PackExclusions.Apply(pack, files, fingerprint);
        _notice = L("ExcludedMetadata");
        return Task.CompletedTask;
    }
}

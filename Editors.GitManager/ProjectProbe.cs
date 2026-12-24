using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;

namespace Editors.GitManager;

internal enum ProjectKind { None, Pack, ReadOnly, Folder, Missing }
internal enum RepoKind { None, Root, Nested, Unavailable, Untrusted }

internal sealed record Project(ProjectKind Kind, string Name, string? Folder, bool GitExcluded = true, int MetadataCount = 0)
{
    internal const string LegacyName = "aeproject.json";
    public string? ProjectFile { get; init; } = Folder == null ? null : Path.Combine(Folder, LegacyName);
    public static bool IsSettings(string name) => name.Equals(LegacyName, StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".aeproj", StringComparison.OrdinalIgnoreCase);

    public static bool ExcludesGit(IPackFileContainer pack)
    {
#if AE_PROJECT_FILE
        return pack is SystemFolderContainer container && container.ProjectFile.IsExcludedFromProject(".git");
#else
        return pack.PackFileSettings.IsExcluded(".git");
#endif
    }

    // Capture AE state only on the UI thread. Never keep a container alive over an async operation.
    public static Project Capture(IPackFileContainer? pack)
    {
        if (pack == null) return new(ProjectKind.None, "", null);
        if (pack.IsCaPackFile || pack.IsReadOnly) return new(ProjectKind.ReadOnly, pack.Name, null);
        if (pack.ContainerType != PackFileContainerType.SystemFolder) return new(ProjectKind.Pack, pack.Name, null);
        if (string.IsNullOrWhiteSpace(pack.SystemFilePath) || !Path.IsPathFullyQualified(pack.SystemFilePath))
            return new(ProjectKind.Missing, pack.Name, null);
        // A folder may have several .aeproj files. Only the one AE opened is the active settings file.
#if AE_PROJECT_FILE
        if (pack is not SystemFolderContainer container) return new(ProjectKind.Missing, pack.Name, null);
        var active = container.ProjectFilePath;
#else
        var active = Path.Combine(pack.SystemFilePath, LegacyName);
#endif
        var metadata = PackExclusions.Pending(pack).Length;
        return new(ProjectKind.Folder, pack.Name, pack.SystemFilePath, ExcludesGit(pack), metadata) { ProjectFile = active };
    }
}

internal sealed record Repository(RepoKind Kind, string? Root = null, string? Branch = null,
    string? Commit = null, int Remotes = 0);

internal sealed class ProjectProbe(IGitProcess process)
{
    internal IGitProcess Process => process;
    internal async Task<Repository> Inspect(string git, string folder, CancellationToken token)
    {
        Task<CommandResult> Query(params string[] args) => process.Read(git, folder, token, args);
        if (!Directory.Exists(folder)) return new(RepoKind.Unavailable);
        var top = await Query("rev-parse", "--show-toplevel");
        if (top.Code != 0)
        {
            if (top.Error.Contains("dubious ownership", StringComparison.OrdinalIgnoreCase)) return new(RepoKind.Untrusted);
            return new(top.Error.Contains("not a git repository (or any", StringComparison.OrdinalIgnoreCase)
                ? RepoKind.None : RepoKind.Unavailable);
        }
        if (!Path.IsPathFullyQualified(top.Output)) return new(RepoKind.Unavailable);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(top.Output));
        var project = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var kind = root.Equals(project, StringComparison.OrdinalIgnoreCase) ? RepoKind.Root : RepoKind.Nested;

        var branch = await Query("symbolic-ref", "--quiet", "--short", "HEAD");
        var commit = await Query("rev-parse", "--verify", "--quiet", "--short", "HEAD");
        var remotes = await Query("remote");
        if ((branch.Code != 0 && commit.Code != 0) || remotes.Code != 0)
            return new(RepoKind.Unavailable);
        return new(kind, root, branch.Code == 0 ? branch.Output : null,
            commit.Code == 0 ? commit.Output : null, remotes.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }
}

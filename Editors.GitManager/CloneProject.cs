using System.Text.RegularExpressions;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Editors.GitManager;

internal sealed record ProjectChoice(string Relative)
{
    public bool Legacy => Path.GetFileName(Relative).Equals(Project.LegacyName, StringComparison.OrdinalIgnoreCase);
#if AE_PROJECT_FILE
    public bool Compatible => true;
#else
    public bool Compatible => Legacy;
#endif
}

internal sealed record CloneResult(string Folder, RemoteEndpoint Remote, ProjectChoice[] Projects, bool Pointers);

internal sealed class CloneProject(IGitProcess process, string git)
{
    internal static string Destination(string parent, string name)
    {
        if (!Path.IsPathFullyQualified(parent) || parent.StartsWith(@"\\") || !Directory.Exists(parent)
            || name is "" or "." or ".." || name != name.Trim() || name.EndsWith('.') || name.StartsWith('-')
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Equals(".git", StringComparison.OrdinalIgnoreCase)
            || Regex.IsMatch(name, @"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase))
            throw new GitProblem("BadDestination");
        var folder = Path.Combine(Path.GetFullPath(parent), name);
        if (Path.Exists(folder)) throw new GitProblem("DestinationExists");
        return folder;
    }

    public async Task<CloneResult> Clone(string input, string parent, string name, CancellationToken token)
    {
        var url = RemoteGit.Canonical(input) ?? throw new GitProblem("InvalidRemoteUrl");
        var folder = Destination(parent, name);
        parent = Path.GetDirectoryName(folder)!;
        for (var dir = new DirectoryInfo(parent); dir != null; dir = dir.Parent)
            if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint) || Path.Exists(Path.Combine(dir.FullName, ".git"))
                || File.Exists(Path.Combine(dir.FullName, Project.LegacyName)) || dir.EnumerateFiles("*.aeproj").Any())
                throw new GitProblem("NestedClone");
        var repo = await process.Read(git, parent, token, "rev-parse", "--git-dir");
        if (repo.Code == 0 || !repo.Error.Contains("not a git repository", StringComparison.OrdinalIgnoreCase))
            throw new GitProblem("NestedClone");
        var check = await process.Read(git, parent, token, "ls-remote", "--get-url", "--", url);
        if (check.Code != 0 || check.Output != url) throw new GitProblem("RemoteUnsafe");
        var push = await process.Read(git, parent, token, "config", "-z", "--get-regexp", @"^url\..*\.pushinsteadof$");
        if (push.Code is not (0 or 1) || push.Truncated || push.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Any(x => url.StartsWith(x[(x.IndexOf('\n') + 1)..], StringComparison.Ordinal))) throw new GitProblem("RemoteUnsafe");
        // Clone only into a new directory. No automatic submodule or LFS transfer, no recursive cleanup on errors.
        Destination(parent, name);
        var clone = await process.Run(git, parent, token, new(["-c", "http.followRedirects=false", "-c", "core.symlinks=false",
            "clone", "--origin", "origin", "--no-local", "--no-recurse-submodules", "--", url, folder],
            Limit: 4096, Network: true, SkipSmudge: true));
        if (clone.Code != 0) throw new GitProblem(Path.Exists(folder) ? "CloneIncomplete" : RemoteGit.FetchError(clone.Error));
        var origin = new RemoteEndpoint("origin", url);
        var remotes = await new RemoteGit(process, git, folder).List(token);
        if (!remotes.Contains(origin)) throw new GitProblem("CloneIncomplete");
        return await Inspect(folder, origin, token);
    }

    internal async Task<CloneResult> Inspect(string folder, RemoteEndpoint origin, CancellationToken token)
    {
        var index = await process.Read(git, folder, token, "ls-files", "--stage", "-z");
        if (index.Code != 0 || index.Truncated) throw new GitProblem("CloneIncomplete");
        var choices = new List<ProjectChoice>();
        foreach (var entry in index.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!entry.StartsWith("100", StringComparison.Ordinal)) continue;
            var path = entry[(entry.IndexOf('\t') + 1)..];
            if (Project.IsSettings(Path.GetFileName(path))) choices.Add(new(ChangeSet.ValidPath(path)));
        }
#if AE_PROJECT_FILE
        var named = choices.Where(x => !x.Legacy).Select(x => Path.GetDirectoryName(x.Relative)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        choices.RemoveAll(x => x.Legacy && named.Contains(Path.GetDirectoryName(x.Relative)));
#endif
        var pointers = await process.Read(git, folder, token, "grep", "-I", "-l", "-z", "-e", "^version https://git-lfs[.]github[.]com/spec/v1", "--");
        if (pointers.Code is not (0 or 1) || pointers.Truncated) throw new GitProblem("CloneIncomplete");
        foreach (var line in pointers.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var file = new FileInfo(Path.Combine(folder, ChangeSet.ValidPath(line)));
            if (!file.Exists || file.Length > 1024 || file.LinkTarget != null) continue;
            var text = await File.ReadAllTextAsync(file.FullName, token);
            if (RemoteGit.IsPointer(text)) return new(folder, origin, choices.ToArray(), true);
        }
        return new(folder, origin, choices.ToArray(), false);
    }

    internal static string SafeFile(CloneResult clone, ProjectChoice choice)
    {
        if (!clone.Projects.Contains(choice) || !choice.Compatible || clone.Pointers) throw new GitProblem("CheckClone");
        var path = clone.Folder;
        if (new DirectoryInfo(path).LinkTarget != null) throw new GitProblem("Stale");
        foreach (var part in ChangeSet.ValidPath(choice.Relative).Split('/'))
        {
            path = Path.Combine(path, part);
            if (!Path.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new GitProblem("Stale");
        }
        if (!File.Exists(path) || !Project.IsSettings(Path.GetFileName(path))) throw new GitProblem("Stale");
        return path;
    }

    internal static string OutputPath(string path)
    {
        var files = new FileSystemAccess();
#if AE_PROJECT_FILE
        if (!AssetEditorProjectFile.IsOld(path))
        {
            var settings = new AssetEditorProjectFileService(files).Load(path);
            if (!settings.IsExcludedFromProject(".git")) throw new GitProblem("Exclusions");
            return settings.OutputPath ?? "";
        }
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        foreach (var prop in new[] { "SaveLocationPath", "OutputPath", "OutputPackFilePath" })
            if (json.RootElement.TryGetProperty(prop, out var value)) return value.GetString() ?? "";
        return "";
#else
        var settings = PackFileSettings.Load(path, files) ?? throw new GitProblem("CheckClone");
        if (!settings.IsExcluded(".git")) throw new GitProblem("Exclusions");
        return settings.SaveLocationPath ?? "";
#endif
    }

    internal static void Open(string path, IPackFileService packs, ISystemFolderContainerFactory factory)
    {
        var folder = Path.GetDirectoryName(path)!;
        if (packs.GetAllPackfileContainers().Any(p => p.SystemFilePath?.Equals(folder, StringComparison.OrdinalIgnoreCase) == true))
            throw new GitProblem("AlreadyOpen");
#if AE_PROJECT_FILE
        if (AssetEditorProjectFile.IsOld(path))
        {
            var service = new AssetEditorProjectFileService(new FileSystemAccess());
            if (service.Find(folder) is not [var only] || !path.Equals(only, StringComparison.OrdinalIgnoreCase))
                throw new GitProblem("Stale");
            path = service.Update(path);
        }
        var container = factory.Create(path);
#else
        var container = factory.Create(folder);
#endif
        if (packs.AddContainer(container) == null)
        {
            (container as IDisposable)?.Dispose();
            throw new GitProblem("OpenFailed");
        }
        packs.SetEditablePack(container);
    }
}

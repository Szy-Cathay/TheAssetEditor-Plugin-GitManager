using System.Text.Json;

namespace Editors.GitManager;

internal sealed partial class LocalGit
{
    // Deltas run from today's HEAD to the requested tree. A means re-creating a file, D means removing it.
    public async Task<List<Change>> Compare(ChangeSet seen, Target target, CancellationToken token)
    {
        CheckId(target.Id);
        if (target.Section == Section.Versions && target.Id == seen.Head)
            return seen.Work.Where(x => x.Actionable && x.Code is "M" or "D" or "T").ToList();
        CheckId(seen.Head);
        var stash = target.Section == Section.Stashes;
        var data = await Query(token, ["diff", "--no-ext-diff", "--no-textconv", "--no-renames", "--no-relative",
            "--name-status", "-z", stash ? target.Id + "^1" : seen.Head, target.Id, "--"]);
        var parts = data.Split('\0');
        var result = new List<Change>();
        var prefix = Path.GetRelativePath(root, folder).Replace('\\', '/');
        void Add(string code, string path)
        {
            ChangeSet.ValidPath(path);
            var outside = prefix != "." && !path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
            result.Add(new(ChangeArea.History, code, path, Outside: outside));
        }
        for (var i = 0; i < parts.Length - 1; i += 2) Add(parts[i], parts[i + 1]);
        if (stash)
        {
            var third = await process.Read(executable, root, token, "rev-parse", "--verify", "--quiet", target.Id + "^3");
            if (third.Code == 0)
            {
                var files = await Query(token, "ls-tree", "--name-only", "-rz", third.Output, "--");
                foreach (var name in files.Split('\0', StringSplitOptions.RemoveEmptyEntries)) Add("?", name);
            }
        }
        return result;
    }

    // Never follow a junction, symlink or a directory pathspec during a path-level recovery.
    private string FilePath(string path)
    {
        var full = root;
        foreach (var segment in ChangeSet.ValidPath(path).Split('/'))
        {
            full = Path.Combine(full, segment);
            if (Path.Exists(full) && File.GetAttributes(full).HasFlag(FileAttributes.ReparsePoint))
                throw new GitProblem("FolderEntry", path);
        }
        if (Directory.Exists(full)) throw new GitProblem("FolderEntry", path);
        return full;
    }

    private async Task RestoreVersion(Request r, CancellationToken token)
    {
        var target = r.Target;
        if (target == null || target.Section is not (Section.Versions or Section.Tags) || target.Id == r.Seen.Head)
            throw new GitProblem("Stale");
        await VerifyRef(target, target.Section, token);
        var files = await Compare(r.Seen, target, token);
        if (r.Op == Operation.RestoreOne)
        {
            if (r.File == null || !files.Contains(r.File) || r.Seen.Files.Any(c => c.Paths().Contains(r.File.Path, StringComparer.OrdinalIgnoreCase)))
                throw new GitProblem("NeedClean");
            files = [r.File];
        }
        if (files.Count == 0) throw new GitProblem("Nothing");
        foreach (var file in files)
        {
            var full = FilePath(file.Path);
            if (file.Code == "A" && Path.Exists(full)) throw new GitProblem("Occupied", file.Path);
        }
        await Recheck(r.Seen, token);
        var input = string.Join('\0', files.Select(x => x.Path)) + '\0';
        await Write(token, input, "restore", "--worktree", "--no-recurse-submodules", "--source=" + target.Id,
            "--pathspec-from-file=-", "--pathspec-file-nul");
    }

    internal static string NewBackup() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AssetEditor", "GitManager", "Recovery", DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);

    private async Task Preserve(Request r, IEnumerable<Change> changes, string? destination, CancellationToken token)
    {
        if (string.IsNullOrEmpty(destination) || Path.Exists(destination) || !Path.IsPathFullyQualified(destination)
            || Path.GetFullPath(destination).StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)) throw new GitProblem("BackupFailed");
        try
        {
            var files = changes.SelectMany(c => c.Paths()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Directory.CreateDirectory(destination);
            await File.WriteAllTextAsync(Path.Combine(destination, "recovery.json"),
                JsonSerializer.Serialize(new { Root, r.Seen.Head, r.Seen.Branch, r.Seen.MergeHead, Paths = files }), token);
            if (r.Edit != null) await File.WriteAllTextAsync(Path.Combine(destination, "resolution.txt"), r.Edit.Text, token);
            foreach (var path in files)
            {
                token.ThrowIfCancellationRequested();
                var source = FilePath(path);
                if (!File.Exists(source)) continue;
                var copy = Path.Combine(destination, "files", path);
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(source, copy, false);
            }
            if (r.Op == Operation.Abort)
            {
                var gitDir = await Query(token, "rev-parse", "--absolute-git-dir");
                File.Copy(Path.Combine(gitDir, "index"), Path.Combine(destination, "index"), false);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new GitProblem("BackupFailed", e.Message);
        }
        await Recheck(r.Seen, token, r.Resolving);
    }

    public ConflictDocument OpenConflict(ChangeSet seen, Change file)
    {
        if (!seen.Files.Contains(file) || file.Area != ChangeArea.Conflict || file.FolderEntry) throw new GitProblem("Stale");
        return ConflictDocument.Read(file, FilePath(file.Path));
    }

    private async Task ResolveOrUndo(Request r, string? backup, CancellationToken token)
    {
        if (r.Op == Operation.Abort)
        {
            if (r.Seen.MergeHead == null) throw new GitProblem("Stale");
            await Preserve(r, r.Seen.Files.Where(x => x.Code != "?"), backup, token);
            await Write(token, null, "merge", "--abort");
            return;
        }
        var item = r.File;
        if (item == null || !r.Seen.Files.Contains(item) || item.FolderEntry) throw new GitProblem("Stale");
        var absolute = FilePath(item.Path);
        if (r.Op == Operation.UndoFile)
        {
            if (item.Area != ChangeArea.Work || item.Code is not ("M" or "D" or "T")) throw new GitProblem("Stale");
            await Preserve(r, [item], backup, token);
            await Write(token, null, "restore", "--worktree", "--no-recurse-submodules", "--", item.Path);
            return;
        }
        if (item.Area != ChangeArea.Conflict || r.Op is not (Operation.Ours or Operation.Theirs or Operation.Resolved or Operation.EditConflict))
            throw new GitProblem("Stale");
        if (r.Op == Operation.EditConflict)
        {
            if (r.Edit == null || r.Edit.File != item) throw new GitProblem("Stale");
            await Preserve(r, [item], backup, token);
            r.Edit.Write(absolute);
        }
        else if (r.Op != Operation.Resolved)
        {
            await Preserve(r, [item], backup, token);
            // An absent stage in a modify/delete conflict means that side chose deletion.
            var ours = r.Op == Operation.Ours;
            var entries = (await Query(token, "ls-files", "-u", "-z", "--", item.Path)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
            if (entries.Length == 0) throw new GitProblem("Stale");
            if (!entries.Any(line => line.Split('\t')[0].EndsWith(ours ? " 2" : " 3", StringComparison.Ordinal)))
            {
                await Write(token, null, "rm", "--", item.Path);
                return;
            }
            await Write(token, null, "restore", "--worktree", ours ? "--ours" : "--theirs", "--", item.Path);
        }
        else if (File.Exists(absolute))
        {
            using var input = File.OpenRead(absolute);
            var sample = new byte[8192];
            var count = await input.ReadAsync(sample, token);
            if (!sample.AsSpan(0, count).Contains((byte)0))
            {
                input.Position = 0;
                using var reader = new StreamReader(input);
                while (await reader.ReadLineAsync(token) is string line)
                    if (ConflictDocument.HasMarker(line)) throw new GitProblem("Markers");
            }
        }
        await Write(token, null, "add", "--", item.Path);
    }
}

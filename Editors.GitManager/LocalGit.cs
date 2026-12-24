using System.Globalization;
using System.Text.RegularExpressions;

namespace Editors.GitManager;

// Each instance is pinned to the project, executable and worktree captured when the user saw the panel.
internal sealed partial class LocalGit(IGitProcess process, string executable, string folder, string root)
{
    public string Root => root;
    public string Folder => folder;
    public string ProjectFile { get; init; } = Path.Combine(folder, Project.LegacyName);
    public const int PageSize = 50;
    private static readonly string[] DiffOptions = ["--no-color", "--no-ext-diff", "--no-textconv", "--no-relative", "-M"];

    private async Task<string> Query(CancellationToken token, params string[] args)
    {
        var result = await process.Read(executable, root, token, args);
        if (result.Code != 0) throw new GitProblem("GitError", result.Error);
        if (result.Truncated) throw new GitProblem("TooMany");
        return result.Output;
    }

    private async Task Write(CancellationToken token, string? input, params string[] args)
    {
        var result = await process.Run(executable, root, token, new(args, input, Write: true));
        if (result.Code != 0) throw new GitProblem("GitError", result.Error.Length > 0 ? result.Error : result.Output);
    }

    internal static async Task Initialize(IGitProcess process, string executable, Project project, CancellationToken token)
    {
        if (project.Kind != ProjectKind.Folder || project.Folder is not string folder || !project.GitExcluded)
            throw new GitProblem("Exclusions");
        var repo = await new ProjectProbe(process).Inspect(executable, folder, token);
        if (repo.Kind != RepoKind.None || Path.Exists(Path.Combine(folder, ".git"))
            || project.ProjectFile is not string file || !Project.IsSettings(Path.GetFileName(file))
            || !string.Equals(Path.GetDirectoryName(file), Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase)
            || !File.Exists(file))
            throw new GitProblem("Stale");
        // Honor init.defaultBranch. Leave both the working files and staging area untouched.
        await new LocalGit(process, executable, folder, folder).Write(token, null, "init", "--quiet");
    }

    public async Task<ChangeSet> Status(CancellationToken token)
    {
        var relative = Path.GetRelativePath(root, folder).Replace('\\', '/');
        if (relative == ".." || relative.StartsWith("../") || Path.IsPathRooted(relative))
            throw new GitProblem("Stale");
        var gitDir = await Query(token, "rev-parse", "--absolute-git-dir");
        string[] operations = ["MERGE_AUTOSTASH", "CHERRY_PICK_HEAD", "REVERT_HEAD", "rebase-merge", "rebase-apply", "sequencer", "BISECT_START"];
        var active = operations.Any(name => Path.Exists(Path.Combine(gitDir, name)));
        var mergeFile = Path.Combine(gitDir, "MERGE_HEAD");
        string? merge = null;
        if (!active && File.Exists(mergeFile))
        {
            active = true;
            var value = (await File.ReadAllTextAsync(mergeFile, token)).Trim();
            if (Regex.IsMatch(value, @"\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z")) merge = value;
        }
        var data = await Query(token, "status", "--porcelain=v2", "--branch", "-z", "--ahead-behind",
            "--untracked-files=all", "--ignore-submodules=dirty", "--renames");
        return ChangeSet.Parse(data, relative == "." ? "" : relative + "/", active) with { MergeHead = merge };
    }

    // A moved repository, external Git client or another AE project can invalidate an open confirmation.
    private async Task Recheck(ChangeSet seen, CancellationToken token, bool resolving = false)
    {
        var actual = await process.Read(executable, folder, token, "rev-parse", "--show-toplevel");
        if (actual.Code != 0 || !Path.GetFullPath(actual.Output).Equals(root, StringComparison.OrdinalIgnoreCase))
            throw new GitProblem("Stale");
        var now = await Status(token);
        if (now.OtherOperation || seen.OtherOperation || (!resolving && (now.Blocked || seen.Blocked))) throw new GitProblem("Conflict");
        if (now.Snapshot != seen.Snapshot || now.MergeHead != seen.MergeHead) throw new GitProblem("Stale");
    }

    public async Task Stage(ChangeSet seen, IReadOnlyList<Change> files, bool undo, CancellationToken token)
    {
        if (files.Count == 0 || files.Any(x => x.Staged != undo || !x.Actionable)) throw new GitProblem("Stale");
        var known = seen.Files.ToHashSet();
        if (files.Any(x => !known.Contains(x))) throw new GitProblem("Stale");
        await Recheck(seen, token);
        var paths = files.SelectMany(x => x.Paths()).Distinct(StringComparer.Ordinal).ToArray();
        if (paths.Any(path => Directory.Exists(Path.Combine(root, path)))) throw new GitProblem("FolderEntry");
        // Literal, NUL-separated names cover unusual filenames and selections longer than the Windows command line.
        // A path-limited mixed reset also works before the first commit and never rewrites the worktree.
        var input = string.Join('\0', paths) + '\0';
        if (undo) await Write(token, input, "reset", "-q", "--pathspec-from-file=-", "--pathspec-file-nul");
        else await Write(token, input, "add", "--pathspec-from-file=-", "--pathspec-file-nul");
    }

    public async Task<Identity> Author(CancellationToken token)
    {
        async Task<string> Value(string key)
        {
            var result = await process.Read(executable, root, token, "config", "--get", key);
            return result.Code == 0 ? result.Output : "";
        }
        return new(await Value("user.name"), await Value("user.email"));
    }

    private static string[] IdentityOptions(Identity author)
    {
        if (!author.Valid) throw new GitProblem("NeedAuthor");
        return ["-c", "author.name=" + author.Name.Trim(), "-c", "author.email=" + author.Email.Trim(),
            "-c", "committer.name=" + author.Name.Trim(), "-c", "committer.email=" + author.Email.Trim(),
            "-c", "i18n.commitEncoding=UTF-8"];
    }

    public async Task Commit(ChangeSet seen, string message, Identity author, CancellationToken token, bool finishMerge = false)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Contains('\0') || (!finishMerge && !seen.Index.Any())) throw new GitProblem("NeedMessage");
        if (finishMerge && (seen.MergeHead == null || seen.Unmerged)) throw new GitProblem("Conflict");
        var options = IdentityOptions(author);
        await Recheck(seen, token, finishMerge);
        await Write(token, message.Trim() + "\n", [..options, "commit", "--quiet", "--file=-", "--cleanup=whitespace"]);
    }

    public async Task<List<CommitItem>> History(string head, int skip, CancellationToken token)
    {
        if (head == "(initial)") return [];
        CheckId(head);
        var data = await Query(token, "log", "--no-show-signature", "--no-decorate", "--no-notes", "--encoding=UTF-8",
            "-z", "--format=%H%x00%an%x00%aI%x00%s", $"--max-count={PageSize + 1}", $"--skip={skip}", head, "--");
        return ParseHistory(data);
    }

    internal static List<CommitItem> ParseHistory(string data)
    {
        var fields = data.Split('\0');
        var items = new List<CommitItem>();
        if (fields.Length % 4 != 1) throw new InvalidDataException();
        for (var i = 0; i < fields.Length - 1; i += 4)
        {
            var date = DateTimeOffset.Parse(fields[i + 2], CultureInfo.InvariantCulture).ToLocalTime();
            items.Add(new(fields[i], fields[i + 1], date.ToString("yyyy-MM-dd HH:mm"), fields[i + 3]));
        }
        return items;
    }

    public async Task Integrate(SyncPlan plan, Identity? author, Action guard, CancellationToken token)
    {
        if (plan.Upload || plan.RemoteHead == null || plan.Local.Files.Count != 0) throw new GitProblem("CleanPull");
        CheckId(plan.RemoteHead);
        await Recheck(plan.Local, token);
        guard();
        var identity = author?.Valid == true ? IdentityOptions(author) : Array.Empty<string>();
        await TryIntegration(token, [..identity, "-c", "rerere.enabled=false", "-c", "submodule.recurse=false",
            "merge", plan.Kind == Transfer.Merge ? "--no-ff" : "--ff-only", "--no-squash", "--no-commit",
            "--no-edit", "--no-overwrite-ignore", "--no-autostash", plan.RemoteHead], skipSmudge: true);
    }

    private static void CheckId(string id)
    {
        if (!Regex.IsMatch(id, @"\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z")) throw new GitProblem("Stale");
    }

    public async Task<(string Message, List<Change> Files)> CommitDetails(string id, CancellationToken token)
    {
        CheckId(id);
        var message = await Query(token, "log", "-1", "--no-show-signature", "--encoding=UTF-8", "--format=%B", id, "--");
        var data = await Query(token, ["show", "--format=", "--no-show-signature", "--no-notes", "--diff-merges=first-parent",
            ..DiffOptions, "--name-status", "-z", id, "--"]);
        var fields = data.Split('\0');
        var files = new List<Change>();
        for (int i = 0; i < fields.Length - 1; i++)
        {
            var code = fields[i][..1];
            var old = code is "R" or "C" ? fields[++i] : null;
            files.Add(new(ChangeArea.History, code, fields[++i], old));
        }
        return (message, files);
    }

    public async Task<Patch> Diff(Change change, string? commit, CancellationToken token, Target? comparison = null)
    {
        string[] args;
        if (comparison != null)
        {
            CheckId(comparison.Id);
            CheckId(commit!);
            if (comparison.Section == Section.Stashes && change.Code == "?")
                args = ["diff-tree", "--root", "-p", "-r", "--no-commit-id", ..DiffOptions, comparison.Id + "^3", "--", change.Path];
            else args = ["diff", ..DiffOptions, "--no-renames", comparison.Section == Section.Stashes ? comparison.Id + "^1" : commit!,
                comparison.Id, "--", change.Path];
        }
        else if (commit != null)
        {
            CheckId(commit);
            args = ["show", "--format=", "--no-show-signature", "--no-notes", "--diff-merges=first-parent",
                ..DiffOptions, commit, "--", ..change.Paths()];
        }
        else if (change.Code == "?")
        {
            if (change.FolderEntry || Directory.Exists(Path.Combine(root, change.Path))) throw new GitProblem("FolderEntry");
            args = ["diff", "--no-index", "--no-color", "--no-ext-diff", "--no-textconv", "--", "/dev/null", change.Path];
        }
        else if (change.Staged)
            args = ["diff", "--cached", ..DiffOptions, "--", ..change.Paths()];
        else
            args = ["diff", ..DiffOptions, "--", ..change.Paths()];
        var result = await process.Run(executable, root, token, new(args, Limit: 512 * 1024));
        if (result.Code != 0 && !(comparison == null && change.Code == "?" && result.Code == 1)) throw new GitProblem("GitError", result.Error);
        return new(result.Output, result.Truncated, result.Output.Contains("\nBinary files ", StringComparison.Ordinal));
    }
}

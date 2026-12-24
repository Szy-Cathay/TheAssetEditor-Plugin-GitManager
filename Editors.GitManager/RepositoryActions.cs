namespace Editors.GitManager;

internal enum Section { Branches, Tags, Stashes, Versions, Conflicts }
internal enum Operation
{
    NewBranch, RenameBranch, DeleteBranch, Switch, Merge, NewTag, DeleteTag,
    Stash, Apply, Pop, Drop, RestoreOne, RestoreAll, UndoFile,
    Ours, Theirs, EditConflict, Resolved, Finish, Abort
}

internal sealed record Target(Section Section, string Name, string Id, string Summary, Change? File = null)
{
    public string ShortId => Id[..Math.Min(Id.Length, 10)];
    public string Label => File?.Label ?? Name;
}

internal sealed record Request(Operation Op, ChangeSet Seen, Target? Target = null, string Input = "",
    Change? File = null, bool IncludeNew = false, bool RestoreIndex = false, Identity? Author = null, ConflictDocument? Edit = null)
{
    public bool WritesFiles => Op is Operation.Switch or Operation.Merge or Operation.Stash or Operation.Apply or Operation.Pop
        or Operation.RestoreOne or Operation.RestoreAll or Operation.UndoFile or Operation.Ours or Operation.Theirs or Operation.EditConflict or Operation.Abort;
    public bool Resolving => Op is Operation.Ours or Operation.Theirs or Operation.EditConflict or Operation.Resolved or Operation.Finish or Operation.Abort;
    public bool NeedsClean => Op is Operation.Switch or Operation.Merge or Operation.Apply or Operation.Pop or Operation.RestoreAll;
    public static bool Dirty(ChangeSet seen) => seen.Files.Any(f => f.Code != "?");
}

// Branch and tag operations use full ref names for lookups. Never interpret text entered in the UI as a revision.
internal sealed partial class LocalGit
{
    internal async Task<List<Target>> Targets(Section section, ChangeSet seen, int skip, CancellationToken token)
    {
        if (section == Section.Conflicts)
            return seen.Files.Where(x => x.Area == ChangeArea.Conflict)
                .Select(x => new Target(section, x.Path, "", x.Code, x)).ToList();
        if (section == Section.Versions)
            return (await History(seen.Head, skip, token)).Select(c => new Target(section, c.Subject, c.Id, c.Byline)).ToList();
        if (section == Section.Stashes)
        {
            var data = await Query(token, "stash", "list", "-z", "--no-show-signature", "--format=%gd%x00%H%x00%gs");
            var parts = data.Split('\0');
            if (parts.Length % 3 != 1) throw new InvalidDataException();
            var items = new List<Target>();
            for (int i = 0; i < parts.Length - 1; i += 3)
            {
                CheckId(parts[i + 1]);
                items.Add(new(section, parts[i], parts[i + 1], parts[i + 2]));
            }
            return items;
        }

        var prefix = section == Section.Branches ? "refs/heads/" : "refs/tags/";
        var refs = await Query(token, "for-each-ref", "--sort=-creatordate", "--format=%(refname)%00%(objectname)%00%(subject)", prefix);
        var result = new List<Target>();
        foreach (var row in refs.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = row.TrimEnd('\r').Split('\0', 3);
            if (fields.Length != 3 || !fields[0].StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidDataException();
            CheckId(fields[1]);
            result.Add(new(section, fields[0][prefix.Length..], fields[1], fields[2]));
        }
        return result;
    }

    private async Task CheckName(string name, bool branch, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(name) || name.StartsWith('-') || name is "HEAD" or "@" || name.Contains('\0')
            || name.Contains('\uFFFD') || name != name.Trim()) throw new GitProblem("BadName");
        var check = await process.Read(executable, root, token, "check-ref-format", (branch ? "refs/heads/" : "refs/tags/") + name);
        if (check.Code != 0) throw new GitProblem("BadName");
    }

    private async Task VerifyRef(Target? target, Section expected, CancellationToken token)
    {
        if (target == null || target.Section != expected) throw new GitProblem("Stale");
        CheckId(target.Id);
        if (expected == Section.Versions) return;
        if (expected == Section.Stashes)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(target.Name, @"\Astash@\{\d+\}\z")) throw new GitProblem("Stale");
        }
        else await CheckName(target.Name, expected == Section.Branches, token);
        var reference = expected switch
        {
            Section.Branches => "refs/heads/" + target.Name,
            Section.Tags => "refs/tags/" + target.Name,
            _ => target.Name
        };
        var current = await process.Read(executable, root, token, "rev-parse", "--verify", "--end-of-options", reference);
        if (current.Code != 0 || current.Output != target.Id) throw new GitProblem("Stale");
    }

    internal async Task Execute(Request r, CancellationToken token, string? backup = null)
    {
        if (r.Seen.Initial) throw new GitProblem("NoHistory");
        if (r.NeedsClean && Request.Dirty(r.Seen)) throw new GitProblem("NeedClean");
        var target = r.Target;
        var text = r.Input.Trim();
        if (r.Op is Operation.NewBranch or Operation.RenameBranch or Operation.NewTag)
            await CheckName(text, r.Op != Operation.NewTag, token);
        if (r.Op is Operation.Switch or Operation.Merge or Operation.DeleteBranch or Operation.RenameBranch)
        {
            await VerifyRef(target, Section.Branches, token);
            if (target!.Name == r.Seen.Branch && r.Op != Operation.RenameBranch) throw new GitProblem("Stale");
        }
        if (r.Op == Operation.DeleteTag) await VerifyRef(target, Section.Tags, token);
        if (r.Op is Operation.Apply or Operation.Pop or Operation.Drop) await VerifyRef(target, Section.Stashes, token);
        if (r.Op == Operation.NewBranch && target != null)
            await VerifyRef(target, target.Section == Section.Tags ? Section.Tags : Section.Versions, token);
        if (r.Op == Operation.Finish)
        {
            await Commit(r.Seen, text, r.Author ?? throw new GitProblem("NeedAuthor"), token, true);
            return;
        }

        await Recheck(r.Seen, token, r.Resolving);
        switch (r.Op)
        {
            case Operation.NewBranch:
                await Write(token, null, "branch", "--no-track", "--", text, target?.Id ?? r.Seen.Head);
                break;
            case Operation.RenameBranch:
                await Write(token, null, "branch", "-m", "--", target!.Name, text);
                break;
            case Operation.DeleteBranch:
                // -d alone can consider a branch merged into its upstream even when it is not in HEAD.
                var ancestor = await process.Read(executable, root, token, "merge-base", "--is-ancestor", target!.Id, r.Seen.Head);
                if (ancestor.Code != 0) throw new GitProblem("NotMerged");
                await Write(token, null, "branch", "-d", "--", target.Name);
                break;
            case Operation.Switch:
                await Write(token, null, "switch", "--no-guess", "--no-overwrite-ignore", "--no-recurse-submodules", "--", target!.Name);
                break;
            case Operation.Merge:
                if (r.Seen.Branch == "(detached)") throw new GitProblem("AttachFirst");
                var identity = r.Author?.Valid == true ? IdentityOptions(r.Author) : Array.Empty<string>();
                await TryIntegration(token, [..identity, "-c", "rerere.enabled=false", "-c", "submodule.recurse=false",
                    "merge", "--ff", "--no-squash", "--no-commit", "--no-edit", "--no-overwrite-ignore", "--no-autostash", "refs/heads/" + target!.Name]);
                break;
            case Operation.NewTag:
                await Write(token, null, "tag", "--no-sign", "--", text, r.Seen.Head);
                break;
            case Operation.DeleteTag:
                await Write(token, null, "tag", "-d", "--", target!.Name);
                break;
            case Operation.Stash:
                if (!Request.Dirty(r.Seen) && !(r.IncludeNew && r.Seen.Files.Count > 0)) throw new GitProblem("Nothing");
                if (r.Seen.Files.Any(x => x.FolderEntry && (r.IncludeNew || x.Code != "?"))) throw new GitProblem("FolderEntry");
                if (text.Contains('\0')) throw new GitProblem("BadName");
                // Git 2.55 uses an internal pathspec for the untracked cleanup. Literal mode silently
                // leaves those files behind. No user-supplied paths are passed to this invocation.
                var pushed = await process.Run(executable, root, token, new([..(r.Author?.Valid == true ? IdentityOptions(r.Author) : Array.Empty<string>()),
                    "-c", "submodule.recurse=false", "stash", "push", ..(r.IncludeNew ? new[] { "--include-untracked" } : Array.Empty<string>()),
                    ..(text.Length == 0 ? Array.Empty<string>() : new[] { "-m", text })], Write: true, LiteralPaths: false));
                if (pushed.Code != 0) throw new GitProblem("GitError", pushed.Error);
                var afterPush = await Status(token);
                if (Request.Dirty(afterPush) || (r.IncludeNew && afterPush.Files.Count > 0)) throw new GitProblem("PartialStash");
                break;
            case Operation.Apply:
            case Operation.Pop:
                // Git can apply the tracked portion before reporting a collision with an untracked
                // stash entry. Detect it up front, including files hidden by .gitignore.
                var incoming = await Compare(r.Seen, target!, token);
                foreach (var change in incoming.Where(f => f.Code is "?" or "A"))
                {
                    if (!File.Exists(FilePath(change.Path))) continue;
                    var tracked = await process.Read(executable, root, token, "ls-files", "--error-unmatch", "--", change.Path);
                    if (change.Code == "?" || tracked.Code != 0) throw new GitProblem("Occupied", change.Path);
                }
                await Recheck(r.Seen, token);
                await TryIntegration(token, ["-c", "rerere.enabled=false", "-c", "submodule.recurse=false", "-c", "stash.index=false",
                    "stash", "apply", ..(r.RestoreIndex ? new[] { "--index" } : Array.Empty<string>()), target!.Id]);
                if (r.Op == Operation.Pop && !(await Status(token)).Blocked)
                {
                    // Never drop an entry on a failed/conflicted apply or if another client shifted the stack.
                    await VerifyRef(target, Section.Stashes, token);
                    await Write(token, null, "stash", "drop", target.Name);
                }
                break;
            case Operation.Drop:
                await Write(token, null, "stash", "drop", target!.Name);
                break;
            case Operation.RestoreOne:
            case Operation.RestoreAll:
                await RestoreVersion(r, token);
                break;
            default:
                await ResolveOrUndo(r, backup, token);
                break;
        }
    }

    private async Task TryIntegration(CancellationToken token, string[] args, bool skipSmudge = false)
    {
        var result = await process.Run(executable, root, token, new(args, Write: true, SkipSmudge: skipSmudge));
        if (result.Code == 0) return;
        // Git reports ordinary merge conflicts via a nonzero status. Keep them available to the resolver.
        if (result.Code == 1 && (await Status(token)).Unmerged) return;
        throw new GitProblem("GitError", result.Error.Length > 0 ? result.Error : result.Output);
    }
}

using System.Text.RegularExpressions;

namespace Editors.GitManager;

internal enum TrackingAction { Track, Untrack, Create }
internal enum Transfer { Pull, Merge, Push, Publish }

internal sealed record SyncPlan(Transfer Kind, RemoteEndpoint Remote, ChangeSet Local, string Branch,
    string? RemoteHead, string BaseId, int Count, CommitItem[] Commits, Change[] Files, bool IncludesSettings, bool Large, bool Lfs)
{
    public bool Upload => Kind is Transfer.Push or Transfer.Publish;
    public string Tracking => Remote.Name + "/" + Branch;
    public string From => Upload ? Local.Branch : Tracking;
    public string To => Upload ? Tracking : Local.Branch;
    public Target Comparison => new(Section.Versions, From, Upload ? Local.Head : RemoteHead!, "");
}

internal sealed partial class RemoteGit
{
    private static void Attached(ChangeSet seen)
    {
        if (seen.Initial) throw new GitProblem("NoHistory");
        if (seen.Branch == "(detached)") throw new GitProblem("BranchRequired");
        if (seen.Blocked) throw new GitProblem("Conflict");
        CheckObject(seen.Head);
    }

    private static void CheckObject(string id)
    {
        if (!Regex.IsMatch(id, @"\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z")) throw new GitProblem("Stale");
    }

    private async Task CheckBranch(string name, CancellationToken token)
    {
        if (name is "" or "HEAD" or "@" || name.StartsWith('-') || name.Contains('\uFFFD')
            || name.Contains('\0') || (await process.Read(git, folder, token, "check-ref-format", "refs/heads/" + name)).Code != 0)
            throw new GitProblem("BadName");
    }

    // Never infer the destination from a selected row or from Git's push.default.
    // Verify both the short label shown in the UI and the actual upstream configuration.
    internal static string? TrackedBranch(ChangeSet status, RemoteEndpoint endpoint)
    {
        var prefix = endpoint.Name + "/";
        return status.Upstream?.StartsWith(prefix, StringComparison.Ordinal) == true
            ? status.Upstream[prefix.Length..] : null;
    }

    private async Task CheckUpstream(ChangeSet seen, CancellationToken token)
    {
        await CheckBranch(seen.Branch, token);
        async Task<string?> Value(string key)
        {
            var r = await process.Read(git, folder, token, "config", "-z", "--get-all", $"branch.{seen.Branch}.{key}");
            if (r.Code == 1) return null;
            if (r.Code != 0 || r.Truncated || r.Output.Split('\0') is not [var value, ""]) throw new GitProblem("RemoteUnsafe");
            return value;
        }
        var remote = await Value("remote");
        var merge = await Value("merge");
        if (remote == null && merge == null && seen.Upstream == null) return;
        if (remote == null || !ValidName(remote) || merge?.StartsWith("refs/heads/", StringComparison.Ordinal) != true
            || seen.Upstream != remote + "/" + merge[11..]) throw new GitProblem("RemoteUnsafe");
    }

    private async Task<ChangeSet> RecheckLocal(LocalGit local, ChangeSet seen, bool afterFetch, CancellationToken token)
    {
        Attached(seen);
        var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (!directory.Equals(local.Root, StringComparison.OrdinalIgnoreCase)
            || !directory.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(local.Folder)), StringComparison.OrdinalIgnoreCase))
            throw new GitProblem("RootOnly");
        var current = await local.Status(token);
        Attached(current);
        // Fetch changes ahead/behind counts. It must not move HEAD or change which branch is tracked.
        if (seen.Head != current.Head || seen.Branch != current.Branch || seen.Upstream != current.Upstream
            || !seen.Files.SequenceEqual(current.Files) || (!afterFetch && seen.Snapshot != current.Snapshot))
            throw new GitProblem("Stale");
        await CheckUpstream(current, token);
        return current;
    }

    private async Task<RemoteBranch?> Find(RemoteEndpoint remote, string name, CancellationToken token)
    {
        await CheckBranch(name, token);
        var matches = (await Branches(remote, token)).Where(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length == 0) return null;
        if (matches.Length != 1 || matches[0].Name != name) throw new GitProblem("RemoteUnsafe");
        CheckObject(matches[0].Id);
        return matches[0];
    }

    public async Task Track(LocalGit local, ChangeSet seen, RemoteEndpoint remote, RemoteBranch? target,
        TrackingAction action, CancellationToken token)
    {
        await Validate(RemoteAction.Fetch, remote, "", token);
        await RecheckLocal(local, seen, false, token);
        string[] args;
        if (action == TrackingAction.Untrack)
        {
            if (TrackedBranch(seen, remote) == null) throw new GitProblem("Stale");
            args = ["branch", "--unset-upstream", "--", seen.Branch];
        }
        else
        {
            if (target == null || await Find(remote, target.Name, token) != target) throw new GitProblem("Stale");
            var reference = $"refs/remotes/{remote.Name}/{target.Name}";
            args = action == TrackingAction.Create
                ? ["branch", "--track=direct", "--", target.Name, reference]
                : ["branch", "--set-upstream-to=" + reference, "--", seen.Branch];
        }
        var result = await process.Run(git, folder, token, new(args, Write: true));
        if (result.Code != 0) throw new GitProblem(action == TrackingAction.Create ? "CreateTrackingFailed" : "RemoteWriteFailed");
    }

    // Always refresh immediately before review. Nothing below this point changes a local branch
    // or sends an object until the user approves the resulting immutable plan.
    public async Task<SyncPlan?> Prepare(LocalGit local, RemoteEndpoint remote, ChangeSet seen, bool upload,
        Action fetched, CancellationToken token)
    {
        Attached(seen);
        var tracked = TrackedBranch(seen, remote);
        if (tracked == null && (!upload || seen.Upstream != null)) throw new GitProblem("ChooseTracking");
        if (!upload && seen.Files.Count != 0) throw new GitProblem("CleanPull");
        await RecheckLocal(local, seen, false, token);
        await Execute(RemoteAction.Fetch, remote, "", token);
        fetched();
        var status = await RecheckLocal(local, seen, true, token);
        return await Inspect(local, remote, status, upload, token);
    }

    // Read only the local object database. The transfer and review have separate lifetimes.
    public async Task<SyncPlan?> Inspect(LocalGit local, RemoteEndpoint remote, ChangeSet status, bool upload, CancellationToken token)
    {
        var tracked = TrackedBranch(status, remote);
        var name = tracked ?? status.Branch;
        var target = await Find(remote, name, token);
        if (tracked == null && target != null) throw new GitProblem("ChooseTracking");
        if (tracked != null && target == null) throw new GitProblem("UpstreamGone");
        if (target?.Id == status.Head) return null;
        var kind = upload ? target == null ? Transfer.Publish : Transfer.Push : Transfer.Pull;
        string? start = target?.Id;
        var end = status.Head;
        if (target != null)
        {
            var common = await process.Read(git, folder, token, "merge-base", status.Head, target.Id);
            if (common.Code != 0) throw new GitProblem("Unrelated");
            if (upload && common.Output != target.Id) throw new GitProblem("PullFirst");
            if (!upload)
            {
                if (common.Output == target.Id) return null;
                if (common.Output != status.Head) kind = Transfer.Merge;
                start = common.Output;
                end = target.Id;
            }
        }

        var range = start == null ? end : start + ".." + end;
        // A merge review lists commits absent from the local history, and incoming file changes since the fork.
        var commits = kind == Transfer.Merge ? status.Head + ".." + end : range;
        var count = int.Parse(await Read(token, "rev-list", "--count", commits, "--"));
        var log = await Read(token, "log", "--no-show-signature", "--no-notes", "--encoding=UTF-8", "-z",
            "--format=%H%x00%an%x00%aI%x00%s", "--max-count=100", commits, "--");
        var items = LocalGit.ParseHistory(log);
        var files = start == null
            ? (await Read(token, "ls-tree", "--name-only", "-rz", end, "--")).Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => new Change(ChangeArea.History, "A", ChangeSet.ValidPath(p))).ToArray()
            : (await local.Compare(status with { Head = start }, new(Section.Versions, name, end, ""), token)).ToArray();
        var settings = files.Any(f => Project.IsSettings(Path.GetFileName(f.Path)));
        var large = false;
        var lfs = await HasPointerChanges(commits, token);
        if (upload)
        {
            await CheckPushLfs(lfs, token);
            var audit = await CheckOutgoing(range, token);
            settings |= audit.Settings;
            large = audit.Large;
        }
        else
        {
            foreach (var file in files)
            {
                var full = Path.Combine(folder, file.Path);
                if (file.Code is "D" or "T" && full.Equals(local.ProjectFile, StringComparison.OrdinalIgnoreCase))
                    throw new GitProblem("ProjectRemoved");
                if (file.Code == "A" && Path.Exists(full)) throw new GitProblem("PullOccupied");
            }
        }
        // The empty tree represents a new branch in the file review. Ask Git for its ID
        // without writing anything so repositories using either object format work.
        var baseId = start ?? await Read(token, "hash-object", "-t", "tree", "--stdin");
        CheckObject(baseId);
        return new(kind, remote, status, name, target?.Id, baseId, count, items.ToArray(), files, settings, large, lfs);
    }

    // Include blobs introduced and then deleted in earlier commits, not just the final tree.
    private async Task<(bool Settings, bool Large)> CheckOutgoing(string range, CancellationToken token)
    {
        var objects = await Read(token, "rev-list", "--objects", "--no-object-names", range, "--");
        var check = await process.Run(git, folder, token, new(["cat-file", "--batch-check=%(objecttype) %(objectsize)"], objects + "\n"));
        if (check.Code != 0 || check.Truncated) throw new GitProblem("AuditFailed");
        bool large = false;
        foreach (var row in check.Output.Split('\n'))
        {
            if (row.Split(' ') is not [var type, var raw] || !long.TryParse(raw, out var size)) throw new GitProblem("AuditFailed");
            if (type != "blob") continue;
            if (size > 100L * 1024 * 1024) throw new GitProblem("BlobLimit");
            large |= size >= 50L * 1024 * 1024;
        }
        var settings = await process.Run(git, folder, token, new(["log", "-1", "--format=%H", "--full-history", range, "--",
            ":(icase,glob)**/aeproject.json", ":(icase,glob)**/*.aeproj"], LiteralPaths: false));
        if (settings.Code != 0) throw new GitProblem("AuditFailed");
        return (settings.Output.Length != 0, large);
    }

    public async Task Apply(LocalGit local, SyncPlan plan, Action guard, Identity? author, CancellationToken token)
    {
        var endpoint = plan.Remote;
        var status = plan.Local;
        await Validate(RemoteAction.Fetch, endpoint, "", token);
        await RecheckLocal(local, status, false, token);
        var tracked = TrackedBranch(status, endpoint);
        if (plan.Kind == Transfer.Publish
            ? status.Upstream != null || plan.Branch != status.Branch || plan.RemoteHead != null
            : tracked != plan.Branch || plan.RemoteHead == null) throw new GitProblem("Stale");
        if ((await Find(endpoint, plan.Branch, token))?.Id != plan.RemoteHead) throw new GitProblem("Stale");
        guard();
        if (!plan.Upload)
        {
            await local.Integrate(plan, author, guard, token);
            return;
        }

        // The user may leave the review open for a long time. Check the exact destination again.
        // An ordinary (non-forced) push still lets the server reject concurrent non-fast-forward changes.
        var dest = "refs/heads/" + plan.Branch;
        var url = endpoint.Url!;
        var server = await process.Run(git, folder, token, new(["-c", "http.followRedirects=false",
            "ls-remote", "--refs", "--heads", "--", url, dest], Network: true));
        if (server.Code != 0) throw new GitProblem(FetchError(server.Error));
        if (server.Truncated || server.Output != (plan.RemoteHead == null ? "" : plan.RemoteHead + "\t" + dest))
            throw new GitProblem("RemoteMoved");
        await Validate(RemoteAction.Fetch, endpoint, "", token);
        await RecheckLocal(local, status, false, token);
        await CheckPushLfs(plan.Lfs, token);
        guard();
        CommandResult push;
        try
        {
            string[] lfsOptions = plan.Lfs ? ["-c", "lfs.url=" + url + "/info/lfs", "-c", "lfs.pushurl=" + url + "/info/lfs",
                "-c", "lfs.allowincompletepush=false"] : [];
            push = await process.Run(git, folder, token, new([..lfsOptions, "-c", "http.followRedirects=false",
                "-c", "push.autoSetupRemote=false", "-c", "push.pushOption=", "push", "--porcelain",
                "--no-follow-tags", "--recurse-submodules=no", "--no-signed", "--", url, status.Head + ":" + dest
            ], Network: true));
        }
        catch (Exception error) when (error is TimeoutException or IOException or OperationCanceledException)
        {
            throw new GitProblem("PushUnknown");
        }
        if (push.Code != 0)
        {
            var rejected = push.Output.Contains("!\t") || push.Error.Contains("rejected", StringComparison.OrdinalIgnoreCase);
            throw new GitProblem(rejected ? "PushRejected" : FetchError(push.Error) == "RemoteDenied" ? "RemoteDenied" : "PushUnknown");
        }
        // An explicit URL + object ID prevents Git from expanding named remote defaults. Update
        // only this tracking ref, comparing its old value atomically, after the server accepted it.
        try
        {
            guard();
            await Validate(RemoteAction.Fetch, endpoint, "", token);
            var update = await process.Run(git, folder, token, new(["update-ref", "--no-deref", "refs/remotes/" + plan.Tracking,
                status.Head, plan.RemoteHead ?? new string('0', status.Head.Length)], Write: true));
            if (update.Code != 0) throw new GitProblem("PushTrackingFailed");
            if (plan.Kind == Transfer.Publish)
                await Track(local, status, endpoint, new(plan.Branch, status.Head), TrackingAction.Track, token);
        }
        catch (Exception) { throw new GitProblem("PushTrackingFailed"); }
    }
}

namespace Editors.GitManager;

internal sealed partial class RemoteModel
{
    private readonly Func<bool>? _unsaved;
    private readonly Identity? _author;
    private RemoteBranch? _branch;

    public RemoteBranch? Branch
    {
        get => _branch;
        set
        {
            if (Busy || value == null || _branch == value || _selected?.Branches.Contains(value) != true) return;
            _branch = value;
            OnPropertyChanged(string.Empty);
        }
    }

    private void SelectBranch(string? previous)
    {
        var branches = _selected?.Branches ?? [];
        _branch = branches.FirstOrDefault(b => b.Name == previous)
            ?? branches.FirstOrDefault(b => b.Name == Tracked)
            ?? branches.FirstOrDefault(b => b.Name == CurrentBranch) ?? branches.FirstOrDefault();
    }

    private string? Tracked => _selected != null && _changes != null ? RemoteGit.TrackedBranch(_changes, _selected.Endpoint) : null;
    private bool Attached => Overview && Manageable && _changes is { Initial: false, Blocked: false, Branch: not "(detached)" };
    public bool CanCreate => Attached && HasBranches && Branch != null && Branch.Name != _changes!.Branch;
    public bool CanTrack => Attached && HasBranches && Branch != null && Branch.Name != Tracked;
    public bool CanUntrack => Attached && Tracked != null;
    public bool CanPull => CanUntrack && !AddressChanged;
    public bool CanPush => Attached && !AddressChanged && (Tracked != null || _changes!.Upstream == null);
    public string PushLabel => L(_changes?.Upstream == null ? "Publish" : "Push");
    public string TrackingHint => _changes?.Blocked == true ? L("Conflict") :
        _changes?.Branch == "(detached)" ? L("BranchRequired") :
        AddressChanged ? L("RefreshRemote") :
        _changes?.Upstream is string upstream && Tracked == null ? L("OtherUpstream", upstream) : Comparison;

    public bool SettingsChanged { get; private set; }
    public System.Windows.Window? Owner { get; set; }
    public Change? ReviewFile { get; set; }
    public SyncPlan? Plan { get; private set; }
    public bool Reviewing => _page == "review" && Plan != null;
    public string ReviewTitle => Plan == null ? "" : L("Review" + Plan.Kind);
    public string Direction => Plan == null ? "" : Plan.From + "   →   " + Plan.To;
    public string CommitCount => Plan == null ? "" : L("SyncCommits", Plan.Commits.Length, Plan.Count);
    public string FileCount => Plan == null ? "" : L("SyncFiles", Plan.Files.Length);
    public string ApplyLabel => Plan == null ? "" : L("Apply" + Plan.Kind);
    public string SyncNote => Plan == null ? "" : string.Join("\n", new[]
    {
        L("Note" + Plan.Kind),
        Plan.Lfs ? L(Plan.Upload ? "UploadAssets" : "GetAssets") : null,
        Plan.IncludesSettings ? L(Plan.Upload ? "PathWarn" : "PullSettings") : null,
        Plan.Large ? L("LargeBlob") : null
    }.Where(s => s != null));

    private async Task SetTracking(TrackingAction op, CancellationToken token)
    {
        var remote = Selected!.Endpoint;
        var name = op == TrackingAction.Untrack ? Tracked : Branch!.Name;
        var detail = L("Confirm" + op, CurrentBranch, remote.Name + "/" + name, name!);
        if (op == TrackingAction.Track && _changes!.Upstream != null) detail += "\n" + L("ReplaceUpstream", _changes.Upstream);
        _guard();
        if (!_confirm(detail + "\n" + remote.Url + "\n\n" + Folder)) return;
        _guard();
        try
        {
            await _remote!.Track(_local!, _changes!, remote, Branch, op, token);
            _result = L(op == TrackingAction.Create ? "TrackingCreated" : "TrackingSaved");
        }
        finally { if (!_disposed) await Reload(remote.Name, _life.Token); }
    }

    private void CheckProject(bool writing)
    {
        _guard();
        if (writing && _unsaved?.Invoke() == true) throw new GitProblem("SaveFirst");
    }

    private async Task PrepareSync(bool upload, CancellationToken token)
    {
        var remote = Selected!.Endpoint;
        var seen = _changes!;
        CheckProject(!upload);
        if (!upload && seen.Files.Count != 0) throw new GitProblem("CleanPull");
        if (!_confirm(L("ConfirmPrepare", remote.Name, remote.Url!) + "\n\n" + Folder)) return;
        CheckProject(!upload);
        SyncPlan? plan;
        try
        {
            plan = await _remote!.Prepare(_local!, remote, seen, upload,
                () => _session.Record(_local!.Root, remote, DateTime.Now), token);
        }
        finally { if (!_disposed) await Reload(remote.Name, _life.Token); }
        token.ThrowIfCancellationRequested();
        if (plan == null) { _result = L("NoIncoming"); return; }
        ShowReview(plan);
    }

    internal void ShowReview(SyncPlan plan)
    {
        if (plan.Remote != Selected?.Endpoint || plan.Local.Snapshot != _changes?.Snapshot) throw new GitProblem("Stale");
        Plan = plan;
        ReviewFile = plan.Files.FirstOrDefault();
        _page = "review";
        OnPropertyChanged(string.Empty);
    }

    private void ShowDiff()
    {
        if (Plan == null || ReviewFile == null || !Plan.Files.Contains(ReviewFile)) return;
        using var viewer = new DiffModel(_local!, Plan.BaseId, _text, ReviewFile)
        {
            Comparison = Plan.Comparison,
            ReviewContext = Direction + "    " + Plan.BaseId[..10] + " → " + Plan.Comparison.ShortId
        };
        var window = GitWindows.Create(new DiffView { DataContext = viewer }, L("Diff"), 980, 640);
        if (Owner != null) window.Owner = Owner;
        window.Loaded += (_, _) => viewer.Start();
        window.ShowDialog();
    }

    private async Task ApplySync(CancellationToken token)
    {
        var plan = Plan!;
        CheckProject(!plan.Upload);
        var local = plan.Local.Branch + "  " + plan.Local.Head[..10];
        var remote = plan.Tracking + (plan.RemoteHead == null ? "" : "  " + plan.RemoteHead[..10]);
        var detail = (plan.Upload ? local + " → " + remote : remote + " → " + local)
            + "\n" + plan.Remote.Url + "\n" + CommitCount + "    " + FileCount;
        if (!_confirm(ApplyLabel + "\n\n" + detail + "\n" + Folder + "\n\n" + SyncNote)) return;
        var stamp = File.GetLastWriteTimeUtc(_local!.ProjectFile);
        try
        {
            await _remote!.Apply(_local, plan, () => CheckProject(!plan.Upload), _author, token);
            _result = L(plan.Upload ? "PushDone" : plan.Kind == Transfer.Merge ? "MergeReview" : "PullDone");
        }
        finally
        {
            _page = "list";
            Plan = null;
            if (!plan.Upload && stamp != File.GetLastWriteTimeUtc(_local.ProjectFile)) SettingsChanged = true;
            if (!_disposed) await Reload(plan.Remote.Name, _life.Token);
        }
        if (!plan.Upload && _changes?.Unmerged == true) _result = L("ResolveRemote");
        if (!plan.Upload && SettingsChanged) _result += "\n" + L("Reopen");
        if (!plan.Upload && plan.Lfs)
        {
            var missing = HasLfs ? await _remote!.PendingAssets(token) : null;
            if (missing == null) _result += "\n" + L("GetAssets");
            else if (missing > 0) _result += "\n" + L("MissingAssets", missing.Value);
        }
    }
}

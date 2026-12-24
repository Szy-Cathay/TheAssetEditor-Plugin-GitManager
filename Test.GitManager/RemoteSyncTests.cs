using Editors.GitManager;
using Shared.Core.Services;

namespace Test.GitManager;

public partial class LocalGitTests
{
    // Local fixture only. Any new network command or destination must be handled explicitly.
    private sealed class SyncTransport(string bare) : IGitProcess
    {
        private readonly GitProcess _runner = new();
        public int Uploads, Downloads;
        public bool Reject;
        public Task<CommandResult> Read(string exe, string? dir, CancellationToken token, params string[] args) =>
            _runner.Read(exe, dir, token, args);
        public Task<CommandResult> Run(string exe, string? dir, CancellationToken token, GitRequest request)
        {
            if (request.Network)
            {
                var args = request.Arguments.ToArray();
                Assert.That(args[^2], Is.EqualTo(Sample));
                args[^2] = bare;
                if (args.Contains("push"))
                {
                    Assert.That(args, Does.Not.Contain("--force").And.Not.Contain("--all").And.Not.Contain("--mirror"));
                    Assert.That(args[^1], Does.Match("^[a-f0-9]{40}:refs/heads/"));
                    Assert.That(args, Does.Contain("--no-follow-tags").And.Contain("--recurse-submodules=no"));
                    Uploads++;
                    if (Reject) return Task.FromResult(new CommandResult(1, "!\trejected", "fake-private-value"));
                }
                else if (args.Contains("fetch")) Downloads++;
                else Assert.That(args, Does.Contain("ls-remote"));
                request = request with { Arguments = args, Network = false };
            }
            return _runner.Run(exe, dir, token, request);
        }
    }

    private async Task<(RemoteGit Api, SyncTransport Wire, string Bare)> SyncRepo()
    {
        var bare = Directory.CreateTempSubdirectory("AE GitHub 本地 ").FullName;
        await Git("init", "--bare", "-q", bare);
        var wire = new SyncTransport(bare);
        var api = new RemoteGit(wire, _exe, _folder);
        await api.Execute(RemoteAction.Add, Origin, Sample, default);
        return (api, wire, bare);
    }

    private RemoteModel SyncWindow(RemoteGit api, Func<string, bool>? confirm = null, Func<bool>? unsaved = null) =>
        new(new(_exe, "2.55", false, false), api, _git, new(), new GitHubTools(_process),
            new LocalizationManager(), () => { }, confirm ?? (_ => true), default, unsaved, Writer);

    private static async Task RunStep(RemoteModel vm, string action)
    {
        await vm.Execute(action);
        Assert.That(vm.Error, Is.False, action + " " + vm.Feedback);
    }

    [Test]
    public async Task Sync_PublishAndPushOnlyReviewedCommit()
    {
        var (api, wire, bare) = await SyncRepo();
        await Git("symbolic-ref", "HEAD", "refs/heads/平衡/jade");
        var first = await Save("only the initial commit");
        await Git("tag", "local-only");
        await Git("config", "push.followTags", "true");
        await Git("config", "push.default", "matching");
        Write("left.txt", "staged");
        await Git("add", "left.txt");
        Write("left.txt", "uncommitted");
        bool allow = true;
        using var vm = SyncWindow(api, _ => allow);
        await RunStep(vm, "Refresh");
        await RunStep(vm, "Push");
        Assert.That(vm.Plan?.Kind, Is.EqualTo(Transfer.Publish));
        Assert.That(vm.Plan!.IncludesSettings, Is.True);
        Assert.That(vm.Plan.Files.Select(f => f.Path), Is.EqualTo(new[] { "aeproject.json" }));
        var patch = await _git.Diff(vm.ReviewFile!, vm.Plan.BaseId, default, vm.Plan.Comparison);
        Assert.That(patch.Text, Does.Contain("+{}"));
        allow = false;
        await RunStep(vm, "ApplySync");
        Assert.That(vm.Reviewing && wire.Uploads == 0);
        allow = true;
        await RunStep(vm, "ApplySync");
        Assert.That(await Git("--git-dir=" + bare, "for-each-ref", "--format=%(refname) %(objectname)"),
            Is.EqualTo("refs/heads/平衡/jade " + first));
        Assert.That((await Status()).Upstream, Is.EqualTo("origin/平衡/jade"));
        Assert.That((await Status()).Counts, Is.EqualTo((0, 0)));
        Assert.That(await Git("show", ":left.txt"), Is.EqualTo("staged"));
        Assert.That(File.ReadAllText(FileAt("left.txt")), Is.EqualTo("uncommitted"));
        var next = await Save("push #2");
        await RunStep(vm, "Refresh");
        await RunStep(vm, "Push");
        Assert.That(vm.Plan!.Kind, Is.EqualTo(Transfer.Push));
        Assert.That(vm.Plan.Count, Is.EqualTo(1));
        Assert.That(vm.Plan.IncludesSettings, Is.False);
        await RunStep(vm, "ApplySync");
        Assert.That(await Git("--git-dir=" + bare, "rev-parse", "refs/heads/平衡/jade"), Is.EqualTo(next));
        Assert.That((await Status()).Counts, Is.EqualTo((0, 0)));
        Assert.That(wire.Uploads, Is.EqualTo(2));
        await RunStep(vm, "Push");
        Assert.That(vm.Reviewing, Is.False);
    }

    [Test]
    public async Task Sync_TrackAndFastForwardPreservesUnsavedAndDirtyFiles()
    {
        var (api, wire, bare) = await SyncRepo();
        var first = await Save("base");
        var branch = (await Status()).Branch;
        await Git("switch", "-qc", "fixture");
        Write("护甲.txt", "updated");
        var next = await Save("incoming");
        await Git("push", "-q", bare, "HEAD:refs/heads/upstream/jade");
        await Git("switch", "-q", branch);
        bool unsaved = false;
        using var vm = SyncWindow(api, unsaved: () => unsaved);
        await RunStep(vm, "Refresh");
        await RunStep(vm, "Fetch");
        Assert.That(vm.CanTrack && vm.CanCreate, Is.True);
        await RunStep(vm, "Create");
        Assert.That((await Status()).Branch, Is.EqualTo(branch));
        Assert.That(await Git("rev-parse", "upstream/jade"), Is.EqualTo(next));
        await RunStep(vm, "Track");
        Assert.That((await Status()).Upstream, Is.EqualTo("origin/upstream/jade"));
        unsaved = true;
        await vm.Execute("Pull");
        Assert.That(vm.Error && wire.Downloads == 1, Is.True);
        unsaved = false;
        Write("护甲.txt", "mine");
        await RunStep(vm, "Refresh");
        await vm.Execute("Pull");
        Assert.That(vm.Error && wire.Downloads == 1, Is.True);
        Assert.That(File.ReadAllText(FileAt("护甲.txt")), Is.EqualTo("mine"));
        File.Move(FileAt("护甲.txt"), bare + ".user-backup");
        await RunStep(vm, "Refresh");
        await RunStep(vm, "Pull");
        Assert.That(vm.Plan?.Kind, Is.EqualTo(Transfer.Pull));
        Assert.That((await Status()).Head, Is.EqualTo(first));
        unsaved = true;
        await vm.Execute("ApplySync");
        Assert.That(vm.Error && vm.Reviewing);
        Assert.That((await Status()).Head, Is.EqualTo(first));
        unsaved = false;
        await RunStep(vm, "ApplySync");
        Assert.That((await Status()).Head, Is.EqualTo(next));
        Assert.That(File.ReadAllText(FileAt("护甲.txt")), Is.EqualTo("updated"));
        await RunStep(vm, "Untrack");
        Assert.That((await Status()).Upstream, Is.Null);
        Assert.That(await Git("rev-parse", "refs/remotes/origin/upstream/jade"), Is.EqualTo(next));
        Assert.That(wire.Uploads, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Sync_DivergenceRequiresSeparateConsentAndLeavesMergeForLocalManager(bool conflict)
    {
        var (api, wire, bare) = await SyncRepo();
        Write("armour.lua", "70");
        await Save("base");
        var local = (await Status()).Branch;
        await Git("switch", "-qc", "other-side");
        Write("armour.lua", "85");
        var incoming = await Save("remote");
        await Git("push", "-q", bare, "HEAD:refs/heads/main");
        await Git("switch", "-q", local);
        Write(conflict ? "armour.lua" : "script.lua", "100");
        var mine = await Save("local");
        using var vm = SyncWindow(api);
        await RunStep(vm, "Refresh");
        await RunStep(vm, "Fetch");
        await RunStep(vm, "Track");
        await vm.Execute("Push");
        Assert.That(vm.Error && wire.Uploads == 0 && !vm.Reviewing);
        await RunStep(vm, "Pull");
        Assert.That(vm.Plan?.Kind, Is.EqualTo(Transfer.Merge));
        Assert.That(vm.Plan!.Commits.Single().Id, Is.EqualTo(incoming));
        Assert.That(vm.Plan.Files.Single().Path, Is.EqualTo("armour.lua"));
        var patch = await _git.Diff(vm.ReviewFile!, vm.Plan.BaseId, default, vm.Plan.Comparison);
        Assert.That(patch.Text, Does.Contain("-70").And.Contain("+85").And.Not.Contain("-100"));
        Assert.That((await Status()).Blocked, Is.False);
        await RunStep(vm, "ApplySync");
        var pending = await Status();
        Assert.That(pending.Head, Is.EqualTo(mine));
        Assert.That(pending.MergeHead, Is.EqualTo(incoming));
        Assert.That(pending.Unmerged, Is.EqualTo(conflict));
        Assert.That(vm.CanPull || vm.CanPush, Is.False);
        if (conflict)
        {
            await _git.Execute(new(Operation.Abort, pending), default, LocalGit.NewBackup());
            Assert.That((await Status()).Blocked, Is.False);
            Assert.That(File.ReadAllText(FileAt("armour.lua")), Is.EqualTo("100"));
        }
        else
        {
            await _git.Commit(pending, "Merge reviewed", Writer, default, true);
            Assert.That(await Git("log", "-1", "--format=%P"), Is.EqualTo(mine + " " + incoming));
        }
    }

    [Test]
    public async Task Sync_PushRechecksRemoteRefLocalHeadAndUrlAndHandlesRejection()
    {
        var (api, wire, bare) = await SyncRepo();
        var first = await Save("base");
        var branch = (await Status()).Branch;
        using var vm = SyncWindow(api);
        await RunStep(vm, "Refresh");
        await RunStep(vm, "Push");
        await Git("push", "-q", bare, "HEAD:refs/heads/" + branch);
        await vm.Execute("ApplySync");
        Assert.That(vm.Error && wire.Uploads == 0, Is.True);
        await vm.Execute("Push");
        Assert.That(vm.Error && !vm.Reviewing, Is.True, "Explicit tracking required before updating an existing remote branch");
        await RunStep(vm, "Track");
        Write("jade.txt", "changed");
        await Save("second");
        await RunStep(vm, "Refresh");
        await RunStep(vm, "Push");
        Write("jade.txt", "different");
        await Save("third");
        await vm.Execute("ApplySync");
        Assert.That(vm.Error && wire.Uploads == 0);
        await RunStep(vm, "Push");
        await Git("remote", "set-url", "origin", "https://github.com/example/wrong.git");
        await vm.Execute("ApplySync");
        Assert.That(vm.Error && wire.Uploads == 0);
        await Git("remote", "set-url", "origin", Sample);
        await RunStep(vm, "Refresh");
        await RunStep(vm, "Push");
        wire.Reject = true;
        await vm.Execute("ApplySync");
        Assert.That(vm.Error && wire.Uploads == 1);
        Assert.That(vm.Feedback, Does.Contain("PushRejected").And.Not.Contain("fake-private-value"));
        Assert.That(await Git("rev-parse", "refs/remotes/origin/" + branch), Is.EqualTo(first));
    }

    [Test]
    public async Task Sync_RejectDeletedProjectAndIgnoredCollision()
    {
        var (api, _, bare) = await SyncRepo();
        Write(".gitignore", "out/\n");
        var original = await Save("base");
        var branch = (await Status()).Branch;
        await Git("switch", "-qc", "other-side");
        await Git("mv", "aeproject.json", "renamed.json");
        await _git.Commit(await Status(), "removed project", Writer, default);
        await Git("push", "-q", bare, "HEAD:refs/heads/main");
        await Git("mv", "renamed.json", "aeproject.json");
        Directory.CreateDirectory(FileAt("out"));
        Write("out/pack", "remote");
        await Git("add", "-f", "out/pack");
        await _git.Commit(await Status(), "collision", Writer, default);
        await Git("push", "-q", bare, "HEAD:refs/heads/other");
        await Git("switch", "-q", branch);
        Directory.CreateDirectory(FileAt("out"));
        Write("out/pack", "mine");
        using var vm = SyncWindow(api);
        await RunStep(vm, "Refresh");
        await RunStep(vm, "Fetch");
        foreach (var name in new[] { "main", "other" })
        {
            vm.Branch = vm.Selected!.Branches.Single(b => b.Name == name);
            await RunStep(vm, "Track");
            await vm.Execute("Pull");
            Assert.That(vm.Error && !vm.Reviewing);
            Assert.That(vm.Feedback, Does.Contain(name == "main" ? "ProjectRemoved" : "PullOccupied"));
            Assert.That((await Status()).Head, Is.EqualTo(original));
            Assert.That(File.ReadAllText(FileAt("out/pack")), Is.EqualTo("mine"));
        }
    }

    [Test]
    public async Task Sync_DetachedHeadAndMissingUpstreamDoNotPublish()
    {
        var (api, wire, bare) = await SyncRepo();
        await Save("base");
        var branch = (await Status()).Branch;
        await Git("push", "-q", bare, "HEAD:refs/heads/to-remove", "HEAD:refs/heads/keep");
        await Git("switch", "--detach", "-q");
        using var vm = SyncWindow(api);
        await RunStep(vm, "Refresh");
        await RunStep(vm, "Fetch");
        Assert.That(vm.CanPull || vm.CanPush || vm.CanTrack, Is.False);
        await Git("switch", "-q", branch);
        await RunStep(vm, "Refresh");
        vm.Branch = vm.Selected!.Branches.Single(b => b.Name == "to-remove");
        await RunStep(vm, "Track");
        await Git("push", "-q", bare, ":refs/heads/to-remove");
        await vm.Execute("Push");
        Assert.That(vm.Error && !vm.Reviewing && wire.Uploads == 0, Is.True);
        Assert.That(vm.Feedback, Does.Contain("UpstreamGone"));
        Assert.That(vm.CanUntrack, Is.True);
        await RunStep(vm, "Untrack");
        Assert.That((await Status()).Upstream, Is.Null);
    }

    [Test]
    public async Task Sync_BlockOversizeBlobInEarlierCommit()
    {
        var (api, wire, _) = await SyncRepo();
        using (var stream = File.Create(FileAt("large.bin"))) stream.SetLength(100L * 1024 * 1024 + 1);
        await Save("old large file");
        // Only the old Git object should be large. Leave a tiny fixture on disk after the test.
        Write("large.bin", "small replacement");
        await Save("small file in the current tree");
        using var vm = SyncWindow(api);
        await RunStep(vm, "Refresh");
        await vm.Execute("Push");
        Assert.That(vm.Error && !vm.Reviewing && wire.Uploads == 0);
        Assert.That(vm.Feedback, Does.Contain("BlobLimit"));
    }
}

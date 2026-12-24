using Editors.GitManager;

namespace Test.GitManager;

public partial class LocalGitTests
{
    private const string Sample = "https://github.com/AE-Example/JadeGuard.git";
    private static readonly RemoteEndpoint Origin = new("origin", Sample);

    // All production checks, arguments and Git operations stay in place. Substitute only
    // the approved endpoint and transport for a real local bare repository in this test.
    private sealed class OfflineTransport(string bare) : IGitProcess
    {
        private readonly GitProcess _process = new();
        public int Transfers;
        public Task<CommandResult> Read(string exe, string? dir, CancellationToken token, params string[] args)
            => _process.Read(exe, dir, token, args);
        public Task<CommandResult> Run(string exe, string? dir, CancellationToken token, GitRequest request)
        {
            if (request.Network)
            {
                Assert.That(request.Arguments, Does.Contain("fetch"));
                Assert.That(request.Arguments[^2], Is.EqualTo(Sample));
                Assert.That(request.Arguments[^1], Is.EqualTo("+refs/heads/*:refs/remotes/origin/*"));
                Assert.That(request.Arguments, Does.Contain("--atomic").And.Contain("--no-recurse-submodules"));
                var args = request.Arguments.ToArray();
                args[^2] = bare;
                request = request with { Arguments = args, Network = false };
                Transfers++;
            }
            return _process.Run(exe, dir, token, request);
        }
    }

    [Test]
    public async Task FetchUpdatesOnlyTrackingRefsAndCountsBothSides()
    {
        var before = await Save("initial");
        var branch = (await Status()).Branch;
        var bare = Directory.CreateTempSubdirectory("AE bare 远程 ").FullName;
        await Git("init", "--bare", "-q", bare);
        await Git("push", "-q", bare, "HEAD:refs/heads/main", "HEAD:refs/heads/审阅", "HEAD:refs/tags/ignore");
        var network = new OfflineTransport(bare);
        var remote = new RemoteGit(network, _exe, _folder);
        await remote.Execute(RemoteAction.Add, Origin, Sample, default);
        Assert.That(await remote.List(default), Is.EqualTo(new[] { Origin }));
        Assert.That(await remote.Branches(Origin, default), Is.Empty);
        Assert.That(network.Transfers, Is.Zero);
        await remote.Execute(RemoteAction.Fetch, Origin, "", default);
        Assert.That((await remote.Branches(Origin, default)).Select(b => b.Name), Is.EquivalentTo(new[] { "main", "审阅" }));
        Assert.That(await Git("tag"), Is.Empty);
        Assert.That(File.Exists(FileAt(".git/FETCH_HEAD")), Is.False);
        await Git("branch", "--set-upstream-to=origin/main", branch);
        Assert.That((await Status()).Counts, Is.EqualTo((0, 0)));
        await Git("switch", "-qc", "fixture-other");
        Write("armour.lua", "90");
        await Save("new remote");
        await Git("push", "-q", bare, "HEAD:refs/heads/main", ":refs/heads/审阅");
        await Git("switch", "-q", branch);
        Write("local.txt", "local");
        await Save("new local");
        Write("staged.lua", "80");
        await Git("add", "staged.lua");
        Write("staged.lua", "unsaved on disk");
        var index = await Git("ls-files", "--stage");
        var snapshot = await Status();
        Assert.That(snapshot.Counts, Is.EqualTo((1, 0)));
        await remote.Execute(RemoteAction.Fetch, Origin, "", default);
        var now = await Status();
        Assert.That(now.Upstream, Is.EqualTo("origin/main"));
        Assert.That(now.Counts, Is.EqualTo((1, 1)));
        Assert.That(now.Head, Is.EqualTo(snapshot.Head));
        Assert.That(await Git("ls-files", "--stage"), Is.EqualTo(index));
        Assert.That(File.ReadAllText(FileAt("staged.lua")), Is.EqualTo("unsaved on disk"));
        Assert.That(File.Exists(FileAt("armour.lua")), Is.False);
        Assert.That((await remote.Branches(Origin, default)).Single().Name, Is.EqualTo("main"));
        Assert.That(network.Transfers, Is.EqualTo(2));
        Assert.That(await Git("merge-base", "HEAD", "origin/main"), Is.EqualTo(before));
        await remote.Execute(RemoteAction.Remove, Origin, "", default);
        Assert.That(await remote.List(default), Is.Empty);
        Assert.That((await Status()).Head, Is.EqualTo(snapshot.Head));
        Assert.That((await Status()).Upstream, Is.Null);
    }

    [Test]
    public async Task RemoteAddressesAreRevalidatedAndSecretsStayHidden()
    {
        var transport = new OfflineTransport("unused");
        var api = new RemoteGit(transport, _exe, _folder);
        await api.Execute(RemoteAction.Add, Origin, Sample[..^4], default);
        Assert.That((await api.List(default)).Single(), Is.EqualTo(Origin));
        Assert.ThrowsAsync<GitProblem>(() => api.Execute(RemoteAction.Add, Origin, Sample, default));
        var changed = "https://github.com/example/Other.git";
        await api.Execute(RemoteAction.Change, Origin, changed, default);
        Assert.That((await api.List(default)).Single().Url, Is.EqualTo(changed));
        foreach (var op in new[] { RemoteAction.Change, RemoteAction.Remove, RemoteAction.Fetch })
            Assert.That(Assert.ThrowsAsync<GitProblem>(() => api.Execute(op, Origin, Sample, default))!.Key, Is.EqualTo("Stale"));
        await Git("remote", "set-url", "origin", "https://fake-secret@github.com/example/Other.git");
        var row = (await api.List(default)).Single();
        Assert.That(row.Url, Is.Null);
        Assert.That(row.ToString(), Does.Not.Contain("fake-secret"));
        await Git("remote", "set-url", "origin", Sample);
        await Git("config", "remote.origin.pushurl", "https://other.invalid/project.git");
        Assert.That((await api.List(default)).Single().Supported, Is.False);
        await Git("config", "--unset", "remote.origin.pushurl");
        await Git("config", "url.https://rewrite.invalid/.pushInsteadOf", "https://github.com/");
        Assert.ThrowsAsync<GitProblem>(() => api.Execute(RemoteAction.Add, new("other", null), changed, default));
        await Git("config", "--unset", "url.https://rewrite.invalid/.pushInsteadOf");
        await Git("config", "url.https://rewrite.invalid/.insteadOf", "https://github.com/");
        Assert.That((await api.List(default)).Single().Supported, Is.False);
        Assert.ThrowsAsync<GitProblem>(() => api.Execute(RemoteAction.Fetch, Origin, "", default));
        Assert.ThrowsAsync<GitProblem>(() => api.Execute(RemoteAction.Add, new("other", null), changed, default));
        Assert.That(transport.Transfers, Is.Zero);
    }

    [Test]
    public async Task CustomMappingsAndParentReposAreNotModified()
    {
        var remote = new RemoteGit(_process, _exe, _folder);
        await remote.Execute(RemoteAction.Add, Origin, Sample, default);
        await Git("config", "remote.origin.fetch", "+refs/*:refs/*");
        Assert.That((await remote.List(default)).Single().Supported, Is.False);
        Assert.ThrowsAsync<GitProblem>(() => remote.Execute(RemoteAction.Remove, Origin, "", default));
        var child = Directory.CreateDirectory(FileAt("nested")).FullName;
        var nested = new RemoteGit(_process, _exe, child);
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => nested.Execute(RemoteAction.Add, new("other", null), Sample, default))!.Key, Is.EqualTo("RootOnly"));
        Assert.That(await Git("remote"), Is.EqualTo("origin"));
    }

    [TestCase("http://github.com/owner/repo")]
    [TestCase("https://github.com.example.invalid/o/r")]
    [TestCase("https://user:password@github.com/o/r")]
    [TestCase("https://github.com/o/r?token=xyz")]
    [TestCase("https://github.com/o/../r")]
    [TestCase("https://github.com/o/%2f")]
    [TestCase("https://github.com/o/r\nhttps://other.invalid")]
    [TestCase("file:///C:/git")]
    [TestCase("git@github.com:org/repo.git")]
    public void OnlyAcceptCleanGitHubHttps(string value) => Assert.That(RemoteGit.Canonical(value), Is.Null);

    [TestCase("-f")]
    [TestCase("local/other")]
    [TestCase("branch.lock")]
    [TestCase("..")]
    [TestCase("upstream\n")]
    public void RejectInvalidRemoteNames(string value) => Assert.That(RemoteGit.ValidName(value), Is.False);

    [Test]
    public async Task ProjectFileInUseIsCheckedBeforeInit()
    {
        var folder = Directory.CreateTempSubdirectory("named-project").FullName;
        var config = Path.Combine(folder, "JadeGuard.aeproj");
        var project = new Project(ProjectKind.Folder, "JadeGuard", folder) { ProjectFile = config };
        Assert.ThrowsAsync<GitProblem>(() => LocalGit.Initialize(_process, _exe, project, default));
        File.WriteAllText(config, "{}");
        await LocalGit.Initialize(_process, _exe, project, default);
        Assert.That(Directory.Exists(Path.Combine(folder, ".git")), Is.True);
        Assert.That(File.ReadAllText(config), Is.EqualTo("{}"));
    }

    [Test]
    public async Task ChangingTheRemoteHidesOldCacheUntilFetch()
    {
        var session = new RemoteSession();
        var api = new RemoteGit(_process, _exe, _folder);
        await api.Execute(RemoteAction.Add, Origin, Sample, default);
        await Save("project");
        await Git("update-ref", "refs/remotes/origin/main", "HEAD");
        await Git("branch", "--set-upstream-to=origin/main", (await Status()).Branch);
        session.Record(_folder, Origin, DateTime.Now);
        var allowed = false;
        var installation = new GitInstallation(_exe, "2.55", false, false);
        using var view = new RemoteModel(installation, api, _git, session, new GitHubTools(_process),
            new Shared.Core.Services.LocalizationManager(), () => { }, _ => allowed, default);
        await view.Start();
        Assert.That(view.HasBranches, Is.True);
        await view.Execute("Edit");
        view.Address = "https://github.com/example/other";
        await view.Execute("Save");
        Assert.That(view.Editing && view.HasBranches, Is.True);
        Assert.That((await api.List(default)).Single(), Is.EqualTo(Origin));
        allowed = true;
        await view.Execute("Save");
        Assert.That(view.Overview && !view.HasBranches && !view.Error, Is.True);
        Assert.That(session.NeedsFetch(_folder, "origin/main"), Is.True);
        Assert.That(view.Selected!.Endpoint.Url, Is.EqualTo("https://github.com/example/other.git"));
    }

    [Test]
    public async Task RealAnonymousFetchFromTemplate()
    {
        if (Environment.GetEnvironmentVariable("AE_GM_TEST_PUBLIC_FETCH") != "1")
        {
            Assert.Ignore("Set AE_GM_TEST_PUBLIC_FETCH=1 to opt in to an anonymous GitHub integration check.");
            return;
        }
        const string url = "https://github.com/TheAssetEditorGroup/TheAssetEditor-PluginTemplate.git";
        var remote = new RemoteGit(_process, _exe, _folder);
        await Git("config", "--local", "credential.helper", "");
        await remote.Execute(RemoteAction.Add, Origin, url, default);
        var endpoint = (await remote.List(default)).Single();
        await remote.Execute(RemoteAction.Fetch, endpoint, "", default);
        Assert.That(await remote.Branches(endpoint, default), Is.Not.Empty);
        Assert.That((await Status()).Initial, Is.True);
    }
}

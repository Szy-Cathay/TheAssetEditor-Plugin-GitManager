using Editors.GitManager;
using System.Text.Json;
using Shared.Core.Services;

namespace Test.GitManager;

public partial class LocalGitTests
{
    private sealed class PublicTemplate : IGitProcess
    {
        public const string Url = "https://github.com/TheAssetEditorGroup/TheAssetEditor-PluginTemplate.git";
        private readonly GitProcess _runner = new();
        public Task<CommandResult> Read(string exe, string? dir, CancellationToken token, params string[] args) =>
            _runner.Read(exe, dir, token, args);
        public Task<CommandResult> Run(string exe, string? dir, CancellationToken token, GitRequest request)
        {
            Assert.That(request.Network && request.SkipSmudge);
            Assert.That(request.Arguments, Does.Contain("clone"));
            Assert.That(request.Arguments[^2], Is.EqualTo(Url));
            return _runner.Run(exe, dir, token, request with { Arguments = ["-c", "credential.helper=", ..request.Arguments] });
        }
    }

    [Test]
    public async Task Setup6_PublicAnonymousClone()
    {
        if (Environment.GetEnvironmentVariable("AE_GM_TEST_PUBLIC_FETCH") != "1")
        {
            Assert.Ignore("Anonymous clone requires AE_GM_TEST_PUBLIC_FETCH=1.");
            return;
        }
        var parent = Directory.CreateTempSubdirectory("AE-clone-template").FullName;
        var result = await new CloneProject(new PublicTemplate(), _exe).Clone(PublicTemplate.Url, parent, "模板", default);
        Assert.That(result.Remote.Url, Is.EqualTo(PublicTemplate.Url));
        Assert.That(File.Exists(Path.Combine(result.Folder, "README.md")));
        Assert.That(result.Pointers, Is.False);
    }

    private sealed class CloneTransport(string bare) : IGitProcess
    {
        private readonly GitProcess _runner = new();
        public int Clones, Downloads;

        public Task<CommandResult> Read(string exe, string? dir, CancellationToken token, params string[] args) =>
            _runner.Read(exe, dir, token, args);

        public async Task<CommandResult> Run(string exe, string? dir, CancellationToken token, GitRequest request)
        {
            if (!request.Network) return await _runner.Run(exe, dir, token, request);
            var args = request.Arguments.ToArray();
            if (args.Contains("clone"))
            {
                Assert.That(request.SkipSmudge && args.Contains("--no-recurse-submodules"));
                Assert.That(args[^2], Is.EqualTo(Sample));
                args[^2] = bare;
                var result = await _runner.Run(exe, dir, token, request with { Arguments = args, Network = false });
                if (result.Code == 0)
                {
                    Clones++;
                    Assert.That((await _runner.Read(exe, args[^1], token, "remote", "set-url", "origin", Sample)).Code, Is.Zero);
                }
                return result;
            }
            if (!args.Contains("lfs"))
            {
                Assert.That(args[^2], Is.EqualTo(Sample));
                args[^2] = new Uri(bare).AbsoluteUri;
                if (args.Contains("push"))
                {
                    foreach (var config in new[] { "lfs.url=", "lfs.pushurl=" })
                    {
                        var index = Array.IndexOf(args, config + Sample + "/info/lfs");
                        Assert.That(index, Is.Positive);
                        args[index] = config + new Uri(bare).AbsoluteUri;
                    }
                }
                else Assert.That(args.Contains("fetch") || args.Contains("ls-remote"), Is.True);
                return await _runner.Run(exe, dir, token, request with { Arguments = args, Network = false });
            }
            Assert.That(args, Does.Contain("lfs").And.Contain("fetch"));
            var i = Array.IndexOf(args, "lfs.url=" + Sample + "/info/lfs");
            Assert.That(i, Is.Positive);
            args[i] = "lfs.url=" + new Uri(bare).AbsoluteUri;
            Downloads++;
            return await _runner.Run(exe, dir, token, request with { Arguments = args, Network = false });
        }
    }

    [Test]
    public async Task Setup6_CloneDoesNotOverwriteAndFindsProjects()
    {
        Write("New.aeproj", "{}");
        Directory.CreateDirectory(FileAt("child"));
        Write("child/aeproject.json", "{}");
        await Save("projects");
        var bare = Directory.CreateTempSubdirectory("empty-裸仓库").FullName;
        await Git("clone", "-q", "--bare", _folder, bare);
        var parent = Directory.CreateTempSubdirectory("clone-target").FullName;
        var wire = new CloneTransport(bare);
        var api = new CloneProject(wire, _exe);
        var result = await api.Clone(Sample, parent, "玉龙卫", default);
        Assert.That(result.Pointers, Is.False);
        Assert.That(result.Projects.Single(p => p.Compatible && !p.Relative.Contains('/')).Relative,
#if AE_PROJECT_FILE
            Is.EqualTo("New.aeproj"));
#else
            Is.EqualTo("aeproject.json"));
#endif
        var choice = result.Projects.Single(x => x.Relative.StartsWith("child/"));
        Assert.That(File.Exists(CloneProject.SafeFile(result, choice)), Is.True);
        Assert.That(CloneProject.OutputPath(CloneProject.SafeFile(result, choice)), Is.Empty);
        Assert.ThrowsAsync<GitProblem>(() => api.Clone(Sample, parent, "玉龙卫", default));
        Assert.ThrowsAsync<GitProblem>(() => api.Clone(Sample, _folder, "nested", default));
        Assert.ThrowsAsync<GitProblem>(() => api.Clone("https://user:secret@github.com/u/r", parent, "other", default));
        foreach (var bad in new[] { "..", "a/b", "C:\\new", ".git", "nul", "name.", "CON.txt" })
            Assert.Throws<GitProblem>(() => CloneProject.Destination(parent, bad));
        Assert.That(wire.Clones, Is.EqualTo(1));
    }

    [Test]
    public async Task Setup6_LfsRulesRealPointersAndRestore()
    {
        await Git("config", "--unset", "core.hooksPath");
        var api = new RemoteGit(_process, _exe, _folder);
        await api.ConfigureLfs(await api.LfsInfo(default), null, false, default);
        var enabled = await api.LfsInfo(default);
        Assert.That(enabled.Installed, Is.True);
        await api.ConfigureLfs(enabled, "dds", false, default);
        var state = await api.LfsInfo(default);
        Assert.That(state.Patterns, Is.EqualTo(new[] { "*.dds" }));
        Assert.ThrowsAsync<GitProblem>(() => api.ConfigureLfs(enabled, "*.lua", false, default));
        await api.ConfigureLfs(state, "*.dds", true, default);
        Assert.That((await api.LfsInfo(default)).Patterns, Is.Empty);
        await api.ConfigureLfs(await api.LfsInfo(default), "dds", false, default);
        Write("盔甲.dds", "test pixels");
        await Save("asset");
        Assert.That(await Git("show", "HEAD:盔甲.dds"), Does.StartWith("version https://git-lfs.github.com/"));
        var asset = (await api.LfsInfo(default)).Files.Single();
        Assert.That(asset.Name, Is.EqualTo("盔甲.dds"));
        Assert.That(asset.Ready, Is.True);
        var bare = Directory.CreateTempSubdirectory("asset-store").FullName;
        await Git("init", "--bare", "-q", "-b", (await Status()).Branch, bare);
        var wire = new CloneTransport(bare);
        var publishing = new RemoteGit(wire, _exe, _folder);
        await publishing.Execute(RemoteAction.Add, Origin, Sample, default);
        var plan = await publishing.Prepare(_git, Origin, await Status(), true, () => { }, default);
        Assert.That(plan!.Lfs);
        await publishing.Apply(_git, plan, () => { }, Writer, default);
        var copy = await new CloneProject(wire, _exe).Clone(Sample, Directory.CreateTempSubdirectory("checkout").FullName, "copy", default);
        Assert.That(copy.Pointers, Is.True);
        Assert.Throws<GitProblem>(() => CloneProject.SafeFile(copy, copy.Projects.Single()));
        var remote = new RemoteGit(wire, _exe, copy.Folder);
        Assert.That((await remote.LfsInfo(default)).Files.Single().Ready, Is.False);
        await remote.DownloadLfs(copy.Remote, () => { }, default);
        Assert.That(wire.Downloads, Is.EqualTo(1));
        Assert.That(File.ReadAllText(Path.Combine(copy.Folder, "盔甲.dds")), Is.EqualTo("test pixels"));
        Assert.That((await new CloneProject(wire, _exe).Inspect(copy.Folder, copy.Remote, default)).Pointers, Is.False);
        var other = new LocalGit(wire, _exe, copy.Folder, copy.Folder);
        foreach (var content in new[] { "next pixels", "a longer asset with new pixels" })
        {
            Write("盔甲.dds", content);
            await Save("update existing asset");
            var push = await publishing.Prepare(_git, Origin, await Status(), true, () => { }, default);
            Assert.That(push!.Lfs);
            await publishing.Apply(_git, push, () => { }, Writer, default);
            var pull = await remote.Prepare(other, copy.Remote, await other.Status(default), false, () => { }, default);
            Assert.That(pull!.Lfs);
            await remote.Apply(other, pull, () => { }, Writer, default);
            Assert.That(await remote.PendingAssets(default), Is.EqualTo(1));
            await remote.DownloadLfs(copy.Remote, () => { }, default);
            Assert.That(File.ReadAllText(Path.Combine(copy.Folder, "盔甲.dds")), Is.EqualTo(content));
        }
    }

    [Test]
    public async Task LfsAuditValidatesWholePointersAndIntermediateCommits()
    {
        var api = new RemoteGit(_process, _exe, _folder);
        var text = "version https://git-lfs.github.com/spec/v1\noid sha256:" + new string('a',64) + "\nsize 12\n";
        Write("readme.md", "example\n" + text);
        File.WriteAllBytes(FileAt("a.bin"), Enumerable.Repeat((byte)0x80, 256).ToArray());
        await Save("unrelated blobs");
        Assert.That(await api.HasPointerChanges("HEAD", default), Is.False);
        Write("sample.txt", text);
        await Save("pointer");
        Write("sample.txt", "replaced");
        await Save("regular file");
        Assert.That(await api.HasPointerChanges("HEAD~2..HEAD", default), Is.True);
        Assert.That(await api.HasPointerChanges("HEAD~1..HEAD", default), Is.False);
    }

    [Test]
    public async Task Setup6_LfsGuards()
    {
        var api = new RemoteGit(_process, _exe, _folder);
        var state = await api.LfsInfo(default);
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => api.ConfigureLfs(state, null, false, default))!.Key, Is.EqualTo("CustomHooks"));
        foreach (var bad in new[] { "*", "--global", "*.json", ".aeproj", "a b", "../pack", "*.dds\n*.lua" })
            Assert.Throws<GitProblem>(() => RemoteGit.LfsPattern(bad));
        Write(".lfsconfig", "[lfs]\nurl = https://example.invalid");
        Assert.ThrowsAsync<GitProblem>(() => api.CheckLfsEndpoint(default));
    }

    private sealed class FakeCreator : IGitProcess
    {
        public string Login = "example-user";
        public bool Public;
        public int Posts;
        public bool WrongResponse;
        public Task<CommandResult> Read(string exe, string? dir, CancellationToken token, params string[] args) =>
            throw new InvalidOperationException();
        public Task<CommandResult> Run(string exe, string? dir, CancellationToken token, GitRequest request)
        {
            Assert.That(dir, Is.Null);
            Assert.That(request.Network);
            var args = request.Arguments;
            if (!args.Contains("POST")) return Task.FromResult(new CommandResult(0, Login, ""));
            Posts++;
            Assert.That(args, Does.Contain("user/repos").And.Contain("--input").And.Not.Contain("--push"));
            using var body = JsonDocument.Parse(request.Input!);
            var name = body.RootElement.GetProperty("name").GetString();
            Assert.That(body.RootElement.GetProperty("private").GetBoolean(), Is.EqualTo(!Public));
            Assert.That(body.RootElement.GetProperty("auto_init").GetBoolean(), Is.False);
            return Task.FromResult(new CommandResult(0, WrongResponse ? "bad" :
                $"https://github.com/{Login}/{name}.git\t{(!Public).ToString().ToLowerInvariant()}", ""));
        }
    }

    [Test]
    public async Task Setup6_CloneAndNewRepoThroughView()
    {
        var (api, _, bare) = await SyncRepo();
        var first = await Save("demo");
        await Git("push", "-q", bare, "HEAD:refs/heads/demo");
        await Git("--git-dir=" + bare, "symbolic-ref", "HEAD", "refs/heads/demo");
        var target = Directory.CreateTempSubdirectory("AE-clone").FullName;
        var wire = new CloneTransport(bare);
        var allow = false;
        string opened = "";
        using var view = new RemoteModel(new(_exe, "2", true, false), null, null, new(), new GitHubTools(_process),
            new LocalizationManager(), () => Assert.Fail(), _ => allow, default, runner: wire, openClone: path => opened = path);
        await RunStep(view, "Clone");
        view.SourceUrl = Sample;
        view.ParentFolder = target;
        await RunStep(view, "CloneNow");
        Assert.That(wire.Clones, Is.Zero);
        allow = true;
        await RunStep(view, "CloneNow");
        Assert.That(view.CanOpenCopy && view.CloneDone, Is.True);
        await RunStep(view, "OpenClone");
        Assert.That(opened, Is.EqualTo(Path.Combine(target, "JadeGuard", "aeproject.json")));
        Assert.That((await Status()).Head, Is.EqualTo(first));
        var fake = new FakeCreator();
        var tools = new FakeTools(new GitHubTools(fake));
        using var create = new RemoteModel(new(_exe, "2", true, false), api, _git, new(), tools,
            new LocalizationManager(), () => { }, _ => allow, default);
        await RunStep(create, "Refresh");
        await RunStep(create, "NewRepo");
        Assert.That(!create.PublicRepo && create.LinkCreated);
        create.RepositoryName = "NewDemo";
        create.RepoAlias = "origin";
        await create.Execute("CreateRepo");
        Assert.That(create.Error && fake.Posts == 0);
        create.RepoAlias = "github";
        allow = false;
        await RunStep(create, "CreateRepo");
        Assert.That(fake.Posts, Is.Zero);
        allow = true;
        await RunStep(create, "CreateRepo");
        Assert.That(fake.Posts, Is.EqualTo(1));
        Assert.That(create.Selected!.Endpoint.Url, Is.EqualTo("https://github.com/example-user/NewDemo.git"));
        Assert.That(await Git("remote", "get-url", "origin"), Is.EqualTo(Sample));
        Assert.That((await Status()).Upstream, Is.Null);
    }

    private sealed class FakeTools(GitHubTools github) : IGitHubTools
    {
        public bool HasWinGet => false;
        public Task<CliInstallation?> Detect(CancellationToken token) => Task.FromResult<CliInstallation?>(new("gh", "2"));
        public Task Install(CancellationToken token) => throw new InvalidOperationException();
        public void Website() => throw new InvalidOperationException();
        public Task<string> GitAccounts(string git, bool login, CancellationToken token) => throw new InvalidOperationException();
        public Task<string> CliAccount(string cli, bool login, CancellationToken token) => github.CliAccount(cli, login, token);
        public Task CreateRepository(string cli, string account, string name, bool isPublic, CancellationToken token)
            => github.CreateRepository(cli, account, name, isPublic, token);
    }

    [Test]
    public async Task Setup6_ApiCreatesOnlyAsReviewedUser()
    {
        var fake = new FakeCreator();
        var api = new GitHubTools(fake);
        foreach (var bad in new[] { "a/b", "..", "-project.git", "repo?x", "bad\n" })
            Assert.Throws<GitProblem>(() => GitHubTools.RepositoryUrl(fake.Login, bad));
        Assert.ThrowsAsync<GitProblem>(() => api.CreateRepository("gh", "other", "JadeGuard", false, default));
        Assert.That(fake.Posts, Is.Zero);
        await api.CreateRepository("gh", fake.Login, "JadeGuard", false, default);
        fake.Public = true;
        await api.CreateRepository("gh", fake.Login, "JadeGuard", true, default);
        fake.WrongResponse = true;
        Assert.ThrowsAsync<GitProblem>(() => api.CreateRepository("gh", fake.Login, "JadeGuard", true, default));
        Assert.That(fake.Posts, Is.EqualTo(3));
    }
}

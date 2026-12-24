using System.Diagnostics;
using Editors.GitManager;
using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.Services;

namespace Test.GitManager;

[TestFixture, NonParallelizable]
public class RepositoryTests
{
    private readonly GitProcess _runner = new();
    private GitInstallation _git = null!;
    private string _root = null!;

    [OneTimeSetUp]
    public async Task Locate()
    {
        _git = await new GitDiscovery(_runner).Find("", default) ?? throw new Exception("Integration tests need Git for Windows");
        _root = Path.Combine(TestContext.CurrentContext.WorkDirectory, "projects", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    private void Git(string folder, params string[] args)
    {
        var info = new ProcessStartInfo(_git.Path)
        {
            WorkingDirectory = folder, CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true,
            ArgumentList = { "-c", "user.name=AE test", "-c", "user.email=ae@example.invalid", "-c", "commit.gpgsign=false" }
        };
        foreach (var name in info.Environment.Keys.Where(x => x.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray())
            info.Environment.Remove(name);
        info.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        info.Environment["GIT_CONFIG_GLOBAL"] = "NUL";
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.That(process.ExitCode, Is.Zero, error);
    }

    [Test]
    public async Task RealGit_UnicodePathsNestedRepoDetachedAndWorktree()
    {
        var root = Directory.CreateDirectory(Path.Combine(_root, "Mod 仓库 & [A]")).FullName;
        var project = Directory.CreateDirectory(Path.Combine(root, "天舟")).FullName;
        var probe = new ProjectProbe(_runner);
        Git(root, "init", "-q", "-b", "开发");
        var repository = await probe.Inspect(_git.Path, root, default);
        Assert.That(repository, Is.EqualTo(new Repository(RepoKind.Root, root, "开发")));
        Git(root, "remote", "add", "origin", "https://example.invalid/never-connect.git");
        Git(root, "commit", "--allow-empty", "-qm", "fixture");
        var before = Directory.GetFiles(Path.Combine(root, ".git"), "*", SearchOption.AllDirectories)
            .ToDictionary(x => x, File.GetLastWriteTimeUtc);
        var nested = await probe.Inspect(_git.Path, project, default);
        Assert.That(nested.Root, Is.EqualTo(root));
        Assert.That(nested.Kind, Is.EqualTo(RepoKind.Nested));
        Assert.That(nested.Remotes, Is.EqualTo(1));
        Assert.That(nested.Commit, Does.Match("^[a-f0-9]+$"));
        var after = Directory.GetFiles(Path.Combine(root, ".git"), "*", SearchOption.AllDirectories)
            .ToDictionary(x => x, File.GetLastWriteTimeUtc);
        Assert.That(after, Is.EquivalentTo(before));
        var tree = Path.Combine(_root, "worktree");
        Git(root, "worktree", "add", "--detach", "-q", tree);
        Assert.That(File.Exists(Path.Combine(tree, ".git")), Is.True);
        var detached = await probe.Inspect(_git.Path, tree, default);
        Assert.That(detached, Is.EqualTo(new Repository(RepoKind.Root, tree, null, nested.Commit, 1)));
    }

    [Test]
    public async Task BrokenGitFileIsNotARequestToInitialize()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "broken")).FullName;
        File.WriteAllText(Path.Combine(folder, ".git"), "bad marker");
        var probe = new ProjectProbe(_runner);
        Assert.That((await probe.Inspect(_git.Path, folder, default)).Kind, Is.EqualTo(RepoKind.Unavailable));
        Assert.That((await probe.Inspect(_git.Path, Path.Combine(folder, "not-found"), default)).Kind, Is.EqualTo(RepoKind.Unavailable));
    }

    private class ErrorGit(string error) : IGitProcess
    {
        public Task<CommandResult> Read(string executable, string? folder, CancellationToken token, params string[] arguments)
            => Task.FromResult(new CommandResult(128, "", error));
    }

    [TestCase("fatal: not a git repository (or any of the parent directories): .git", "None")]
    [TestCase("fatal: not a git repository: .git/modules/missing", "Unavailable")]
    [TestCase("fatal: detected dubious ownership in repository at", "Untrusted")]
    [TestCase("fatal: permission denied", "Unavailable")]
    public async Task Diagnose(string error, string expected)
    {
        var result = await new ProjectProbe(new ErrorGit(error)).Inspect(_git.Path, _root, default);
        Assert.That(result.Kind.ToString(), Is.EqualTo(expected));
    }

    [Test]
    public async Task DiscoverySkipsInvalidRelativeAndUnknownExecutables()
    {
        var finder = new GitDiscovery(_runner);
        Assert.That(await finder.Find("git.exe", ["git.exe", @"..\git.exe", Environment.ProcessPath!, @"Z:\unknown\git.exe"], default), Is.Null);
        Assert.That(await finder.Find(@"Z:\unknown\git.exe", [_git.Path], default), Is.EqualTo(_git));
        Assert.That(await finder.Find(_git.Path, [], default), Is.EqualTo(_git));
        Assert.ThrowsAsync<OperationCanceledException>(async () => await finder.Find(_git.Path, [], new CancellationToken(true)));
    }

    [Test]
    public void TruncatedPathsKeepTheProjectEnd()
    {
        var path = @"D:\Project\Example\TotalWar\Mods\AnExampleWithALongName\Cathay\玉龙卫";
        Assert.That(GitPanelModel.CompactPath(path), Does.EndWith(@"\Cathay\玉龙卫"));
        Assert.That(GitPanelModel.CompactPath(@"D:\Project"), Is.EqualTo(@"D:\Project"));
    }

    [Test]
    public void OnlyEditableFolderProjectsAreEligible()
    {
        Assert.That(Project.Capture(null).Kind, Is.EqualTo(ProjectKind.None));
        var container = new Mock<IPackFileContainer>();
        container.SetupGet(p => p.ContainerType).Returns(PackFileContainerType.Normal);
        Assert.That(Project.Capture(container.Object).Kind, Is.EqualTo(ProjectKind.Pack));
        container.SetupGet(p => p.ContainerType).Returns(PackFileContainerType.SystemFolder);
        container.SetupGet(p => p.IsReadOnly).Returns(true);
        Assert.That(Project.Capture(container.Object).Kind, Is.EqualTo(ProjectKind.ReadOnly));
        container.SetupGet(p => p.IsReadOnly).Returns(false);
        Assert.That(Project.Capture(container.Object).Kind, Is.EqualTo(ProjectKind.Missing));
        container.SetupGet(p => p.IsCaPackFile).Returns(true);
        Assert.That(Project.Capture(container.Object).Kind, Is.EqualTo(ProjectKind.ReadOnly));
    }

    [Test]
    public void PackExclusionsAreScopedVerifiedAndPersisted()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "pack-ignores")).FullName;
        File.WriteAllText(Path.Combine(folder, ".gitattributes"), "*.dds filter=lfs");
        File.WriteAllText(Path.Combine(folder, "armour.lua"), "unchanged");
        Directory.CreateDirectory(Path.Combine(folder,".github"));
        File.WriteAllText(Path.Combine(folder, ".github", "check.yml"), "ci");
#if AE_PROJECT_FILE
        var config = Path.Combine(folder,"jade.aeproj");
        using var pack = new SystemFolderContainer(config, Game.Warhammer3, new FileSystemAccess());
#else
        var config = Path.Combine(folder,"aeproject.json");
        using var pack = new SystemFolderContainer(folder, Game.Warhammer3, new FileSystemAccess());
#endif
        var pending = PackExclusions.Pending(pack);
        Assert.That(pending, Is.EquivalentTo(new[]{".gitattributes", @".github\check.yml"}));
        var old = PackExclusions.Fingerprint(pack);
        Assert.Throws<GitProblem>(()=>PackExclusions.Apply(pack,["armour.lua"],old));
        File.AppendAllText(config, "\n");
        Assert.Throws<GitProblem>(()=>PackExclusions.Apply(pack,pending,old));
        PackExclusions.Apply(pack,pending,PackExclusions.Fingerprint(pack));
        Assert.That(PackExclusions.Pending(pack), Is.Empty);
        Assert.That(File.ReadAllText(Path.Combine(folder,".gitattributes")), Is.EqualTo("*.dds filter=lfs"));
#if AE_PROJECT_FILE
        using var reopened = new SystemFolderContainer(config, Game.Warhammer3, new FileSystemAccess());
#else
        using var reopened = new SystemFolderContainer(folder, Game.Warhammer3, new FileSystemAccess());
#endif
        Assert.That(Project.Capture(reopened).MetadataCount, Is.Zero);
        Assert.That(reopened.GetAllFiles().ContainsKey(".gitattributes"));
    }

    [Test]
    public void PackMetadataChecksHonorExistingExclusionsAndLeaveSettingsAlone()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "rules")).FullName;
        File.WriteAllText(Path.Combine(folder, ".gitignore"), "*.tmp");
        File.WriteAllText(Path.Combine(folder, ".gitattributes"), "*.dds binary");
        File.WriteAllText(Path.Combine(folder, "other.txt"), "data");
#if AE_PROJECT_FILE
        var config = Path.Combine(folder, "custom.aeproj");
        using var pack = new SystemFolderContainer(config, Game.Warhammer3, new FileSystemAccess());
#else
        using var pack = new SystemFolderContainer(folder, Game.Warhammer3, new FileSystemAccess());
        var config = Path.Combine(folder, "aeproject.json");
#endif
        var original = File.ReadAllBytes(config);
        Assert.That(Project.Capture(pack).ProjectFile, Is.EqualTo(config));
        Assert.That(Project.Capture(pack).MetadataCount, Is.EqualTo(2));
#if AE_PROJECT_FILE
        pack.ProjectFile.PackIgnoredPaths.Add(".gitignore");
        pack.ProjectFile.ProjectExcludedPaths.Clear();
#else
        pack.PackFileSettings.IgnoredFilesWhenSerializing.Add(".gitignore");
        pack.PackFileSettings.ExcludedPaths.Clear();
#endif
        var snapshot = Project.Capture(pack);
        Assert.That(snapshot.MetadataCount, Is.EqualTo(1));
        Assert.That(snapshot.GitExcluded, Is.False);
        Assert.That(File.ReadAllBytes(config), Is.EqualTo(original));
    }
}

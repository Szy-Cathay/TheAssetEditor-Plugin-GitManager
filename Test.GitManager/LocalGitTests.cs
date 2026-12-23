using Editors.GitManager;
using System.Text;

namespace Test.GitManager;

[TestFixture, NonParallelizable]
public partial class LocalGitTests
{
    private readonly GitProcess _process = new();
    private string _exe = null!, _folder = null!;
    private LocalGit _git = null!;
    private Project _project = null!;
    private static readonly Identity Writer = new("测试作者", "test@example.invalid");

    [OneTimeSetUp]
    public async Task Detect() => _exe = (await new GitDiscovery(_process).Find("", default))!.Path;

    [SetUp]
    public async Task Repo()
    {
        _folder = Directory.CreateTempSubdirectory("AE Git 测试 ").FullName;
        _project = new(ProjectKind.Folder, "Demo", _folder);
        File.WriteAllText(Path.Combine(_folder, "aeproject.json"), "{}");
        await LocalGit.Initialize(_process, _exe, _project, default);
        _git = new(_process, _exe, _folder, _folder);
        await Git("config", "core.hooksPath", ".git/unused-hooks");
        await Git("config", "commit.gpgsign", "false");
        await Git("config", "core.autocrlf", "false");
    }

    private async Task<string> Git(params string[] args)
    {
        var result = await _process.Read(_exe, _folder, default, args);
        Assert.That(result.Code, Is.Zero, result.Error);
        return result.Output;
    }

    private string FileAt(string name) => Path.Combine(_folder, name);
    private Task<ChangeSet> Status() => _git.Status(default);
    private void Write(string name, string value) => File.WriteAllText(FileAt(name), value, new UTF8Encoding(false));
    private async Task<string> Save(string subject)
    {
        var before = await Status();
        await _git.Stage(before, before.Work.ToList(), false, default);
        await _git.Commit(await Status(), subject, Writer, default);
        return (await Status()).Head;
    }

    [Test]
    public async Task InitialIndexLiteralNamesAndUndoDoNotTouchFiles()
    {
        const string file = "-玉 [甲] &.lua";
        Write(file, "第一行\n");
        Write("-玉 甲 &.lua", "unrelated");
        var start = await Status();
        Assert.That(start.Initial && start.Work.Count() == 3 && !start.Index.Any());
        var change = start.Work.Single(x => x.Path == file);
        Assert.That((await _git.Diff(change, null, default)).Text, Does.Contain("+第一行"));
        await _git.Stage(start, [change], false, default);
        var added = await Status();
        Assert.That(added.Index.Single().Path, Is.EqualTo(file));
        Assert.That((await _git.Diff(added.Index.Single(), null, default)).Text, Does.Contain("+第一行"));
        await _git.Stage(added, added.Index.ToList(), true, default);
        Assert.That((await Status()).Snapshot, Is.EqualTo(start.Snapshot));
        Assert.That(File.ReadAllText(FileAt(file)), Is.EqualTo("第一行\n"));
    }

    [Test]
    public async Task CommitOnlyTheIndexAndReadBothSides()
    {
        Write("db.tsv", "one\n");
        var first = await Save("首版\n\n详细说明");
        var details = await _git.CommitDetails(first, default);
        Assert.That(details.Message, Is.EqualTo("首版\n\n详细说明"));
        Assert.That(details.Files.Count, Is.EqualTo(2));
        Write("db.tsv", "two\n");
        var before = await Status();
        await _git.Stage(before, before.Work.ToList(), false, default);
        Write("db.tsv", "three\n");
        var split = await Status();
        Assert.That(split.Files.Count, Is.EqualTo(2));
        Assert.That((await _git.Diff(split.Index.Single(), null, default)).Text, Does.Contain("+two"));
        Assert.That((await _git.Diff(split.Work.Single(), null, default)).Text, Does.Contain("+three"));
        const string message = "改动 ② & [demo]\n\n# 保留正文";
        await _git.Commit(split, message, Writer, default);
        var after = await Status();
        Assert.That(after.Work.Single().Path, Is.EqualTo("db.tsv"));
        Assert.That(await Git("show", "HEAD:db.tsv"), Is.EqualTo("two"));
        Assert.That(File.ReadAllText(FileAt("db.tsv")), Is.EqualTo("three\n"));
        var log = await _git.History(after.Head, 0, default);
        Assert.That(log.Select(x => x.Author), Is.EqualTo(new[] { "测试作者", "测试作者" }));
        Assert.That(log.Last().Id, Is.EqualTo(first));
        Assert.That((await _git.History(after.Head, 1, default)).Single().Id, Is.EqualTo(first));
        var second = await _git.CommitDetails(log[0].Id, default);
        Assert.That(second.Message, Is.EqualTo(message));
        Assert.That((await _git.Diff(second.Files.Single(), log[0].Id, default)).Text, Does.Contain("-one"));
    }

    [Test]
    public async Task RenamesAndDeletions()
    {
        Write("old.txt", "keep");
        await Save("initial");
        File.Move(FileAt("old.txt"), FileAt("new.txt"));
        var before = await Status();
        await _git.Stage(before, before.Work.ToList(), false, default);
        var renamed = await Status();
        Assert.That(renamed.Index.Single().Original, Is.EqualTo("old.txt"));
        Assert.That((await _git.Diff(renamed.Index.Single(), null, default)).Text, Does.Contain("rename from old.txt"));
        await _git.Stage(renamed, renamed.Index.ToList(), true, default);
        Assert.That((await Status()).Snapshot, Is.EqualTo(before.Snapshot));
        Assert.That(File.ReadAllText(FileAt("new.txt")), Is.EqualTo("keep"));
        var id = await Save("rename");
        Assert.That((await _git.CommitDetails(id, default)).Files.Single().Label, Is.EqualTo("old.txt → new.txt"));
    }

    [Test]
    public async Task SharedIndexAndChangedSnapshot()
    {
        var child = Directory.CreateDirectory(FileAt("sub")).FullName;
        Directory.CreateDirectory(FileAt("sub-extra"));
        Write("sub/a", "one");
        Write("sub-extra/b", "two");
        var nested = new LocalGit(_process, _exe, child, _folder);
        var before = await nested.Status(default);
        var inside = before.Work.Single(c => !c.Outside);
        Assert.That(inside.Path, Is.EqualTo("sub/a"));
        await nested.Stage(before, [inside], false, default);
        var seen = await nested.Status(default);
        await Git("add", "--", "sub-extra/b");
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => nested.Commit(seen, "stale", Writer, default))!.Key, Is.EqualTo("Stale"));
        var status = await nested.Status(default);
        Assert.That(status.Index.Single(c => c.Outside).Path, Is.EqualTo("sub-extra/b"));
        Assert.That(status.Initial);
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => LocalGit.Initialize(_process, _exe, _project with { Folder = child }, default))!.Key, Is.EqualTo("Stale"));
        Assert.That(Directory.Exists(Path.Combine(child, ".git")), Is.False);
    }

    [Test]
    public async Task ConflictAndSafetyChecks()
    {
        var status = await Status();
        await _git.Stage(status, status.Work.ToList(), false, default);
        var staged = await Status();
        Assert.ThrowsAsync<GitProblem>(() => _git.Commit(staged, " ", Writer, default));
        Assert.ThrowsAsync<GitProblem>(() => _git.Commit(staged, "test", Writer with { Email = "" }, default));
        Assert.ThrowsAsync<GitProblem>(() => _git.Stage(staged, [new(ChangeArea.Work, "?", "../outside")], false, default));
        Assert.ThrowsAsync<GitProblem>(() => LocalGit.Initialize(_process, _exe, _project with { GitExcluded = false }, default));
        Write(".git/MERGE_HEAD", new string('0', 40));
        Assert.That((await Status()).Blocked);
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => _git.Commit(staged, "blocked", Writer, default))!.Key, Is.EqualTo("Conflict"));
        Assert.That((await Status()).Initial);
    }

    [Test]
    public async Task BinaryPreviewAndBoundedOutput()
    {
        File.WriteAllBytes(FileAt("test.dds"), [0, 1, 2, 3, 255]);
        Write("big.txt", new string('x', 600000));
        var files = (await Status()).Work;
        Assert.That((await _git.Diff(files.Single(x => x.Path == "test.dds"), null, default)).Binary);
        Assert.That((await _git.Diff(files.Single(x => x.Path == "big.txt"), null, default)).Truncated);
        var head = await Save("big");
        var history = await _git.CommitDetails(head, default);
        Assert.That((await _git.Diff(history.Files.Single(x => x.Path == "test.dds"), head, default)).Binary);
    }

    [Test]
    public async Task SkipNestedRepositoriesAndIgnoredFiles()
    {
        Write(".gitignore", "build/\n");
        Directory.CreateDirectory(FileAt("build"));
        Write("build/mod.pack", "do not stage");
        await Git("init", "-q", "child");
        Write("child/file.tsv", "another project");
        var changes = await Status();
        var folder = changes.Work.Single(x => x.FolderEntry);
        Assert.That(folder.Path, Is.EqualTo("child"));
        Assert.That(folder.Actionable, Is.False);
        Assert.ThrowsAsync<GitProblem>(() => _git.Stage(changes, [folder], false, default));
        Assert.ThrowsAsync<GitProblem>(() => _git.Diff(folder, null, default));
        await _git.Stage(changes, changes.Work.Where(x => x.Actionable).ToList(), false, default);
        var after = await Status();
        Assert.That(after.Index.Select(x => x.Path), Is.EquivalentTo(new[] { "aeproject.json", ".gitignore" }));
        Assert.That(after.Work.Single().Path, Is.EqualTo("child"));
    }

    [Test]
    public async Task CheckBranchAndKeepRepositoryIdentity()
    {
        await Git("config", "author.name", "Original");
        await Git("config", "committer.email", "original@example.invalid");
        var initial = await Save("first");
        Assert.That(await Git("log", "-1", "--format=%an %ce"), Is.EqualTo("测试作者 test@example.invalid"));
        Assert.That(await Git("config", "--get", "author.name"), Is.EqualTo("Original"));
        Assert.That(await Git("config", "--get", "committer.email"), Is.EqualTo("original@example.invalid"));
        Write("new.txt", "staged");
        var before = await Status();
        await _git.Stage(before, before.Work.ToList(), false, default);
        var staged = await Status();
        await Git("switch", "-c", "other-branch");
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => _git.Commit(staged, "stale", Writer, default))!.Key, Is.EqualTo("Stale"));
        Assert.That((await Status()).Head, Is.EqualTo(initial));
        Assert.That((await Status()).Index.Single().Path, Is.EqualTo("new.txt"));
    }

    [Test]
    public async Task MoreThanOnePageOfHistoryAndEmptyCommit()
    {
        var input = new StringBuilder();
        for (int i = 0; i <= LocalGit.PageSize; i++)
        {
            var title = $"revision {i}";
            input.Append($"commit refs/heads/history-fixture\ncommitter Test <test@example.invalid> {1700000000 + i} +0000\ndata {title.Length}\n{title}\n\n");
        }
        var result = await _process.Run(_exe, _folder, default, new(["fast-import", "--quiet"], input.ToString(), Write: true));
        Assert.That(result.Code, Is.Zero, result.Error);
        var head = await Git("rev-parse", "refs/heads/history-fixture");
        var first = await _git.History(head, 0, default);
        var last = await _git.History(head, LocalGit.PageSize, default);
        Assert.That(first.Count, Is.EqualTo(LocalGit.PageSize + 1));
        Assert.That(first[0].Subject, Is.EqualTo($"revision {LocalGit.PageSize}"));
        Assert.That(first[^1], Is.EqualTo(last.Single()));
        Assert.That(last[0].Subject, Is.EqualTo("revision 0"));
        Assert.That((await _git.CommitDetails(head, default)).Files, Is.Empty);
    }

    [Test]
    public void ParseUnmergedAndRejectMalformedRecords()
    {
        const string headers = "# branch.oid (initial)\0# branch.head main\0";
        var parsed = ChangeSet.Parse(headers + "u UU N... 1 1 1 1 a b c 冲突 文件.lua\0", "", false);
        Assert.That(parsed.Blocked && !parsed.Files.Single().Actionable);
        Assert.Throws<InvalidDataException>(() => ChangeSet.Parse(headers + "? ../unsafe\0", "", false));
        Assert.Throws<InvalidDataException>(() => ChangeSet.Parse(headers + "? incomplete", "", false));
    }
}

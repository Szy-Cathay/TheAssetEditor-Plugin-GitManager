using Editors.GitManager;

namespace Test.GitManager;

public partial class LocalGitTests
{
    private async Task<List<Target>> Items(Section section) => await _git.Targets(section, await Status(), 0, default);
    private async Task<Target> Branch(string name) => (await Items(Section.Branches)).Single(x => x.Name == name);
    private async Task Run(Operation op, Target? target = null, string input = "", Change? file = null,
        string? backup = null, bool include = false, bool index = false)
    {
        var request = new Request(op, await Status(), target, input, file, include, index, Writer);
        await _git.Execute(request, default, backup);
    }

    private static string Backup() => Path.Combine(Directory.CreateTempSubdirectory("AE-Recovery-").FullName, "snapshot");
    private async Task<string> Fork()
    {
        Write("unit.tsv", "initial\n");
        await Save("first");
        var original = (await Status()).Branch;
        await Run(Operation.NewBranch, input: "试验/护甲");
        await Run(Operation.Switch, await Branch("试验/护甲"));
        return original;
    }

    [Test]
    public async Task LocalBranchesTagsAndFastForward()
    {
        var original = await Fork();
        await Run(Operation.NewTag, input: "初版");
        var label = (await Items(Section.Tags)).Single();
        Assert.That(label.Name, Is.EqualTo("初版"));
        await Run(Operation.RenameBranch, await Branch("试验/护甲"), "平衡");
        Assert.That((await Status()).Branch, Is.EqualTo("平衡"));
        Write("unit.tsv", "new\n");
        var before = await Branch(original);
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => Run(Operation.Switch, before))!.Key, Is.EqualTo("NeedClean"));
        var later = await Save("change");
        await Run(Operation.Switch, before);
        var side = await Branch("平衡");
        Assert.That(File.ReadAllText(FileAt("unit.tsv")), Is.EqualTo("initial\n"));
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => Run(Operation.DeleteBranch, side))!.Key, Is.EqualTo("NotMerged"));
        await Run(Operation.Merge, side);
        Assert.That((await Status()).Head, Is.EqualTo(later));
        await Run(Operation.DeleteBranch, side);
        await Run(Operation.NewBranch, label, "recover");
        Assert.That((await Branch("recover")).Id, Is.EqualTo(label.Id));
        await Run(Operation.DeleteTag, label);
        Assert.That(await Items(Section.Tags), Is.Empty);
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => Run(Operation.NewTag, input: "-f"))!.Key, Is.EqualTo("BadName"));
        Assert.ThrowsAsync<GitProblem>(() => Run(Operation.NewBranch, input: "bad..name"));
    }

    [Test]
    public async Task RejectRefChangedWhileReviewingAndProtectIgnoredFiles()
    {
        var original = await Fork();
        Write("protected.tmp", "tracked");
        var newer = await Save("new");
        await Run(Operation.Switch, await Branch(original));
        var old = await Branch("试验/护甲");
        Write(".git/info/exclude", "protected.tmp\n");
        Write("protected.tmp", "local only");
        Assert.ThrowsAsync<GitProblem>(() => Run(Operation.Switch, old));
        Assert.That(File.ReadAllText(FileAt("protected.tmp")), Is.EqualTo("local only"));
        Assert.That((await Status()).Head, Is.Not.EqualTo(newer));
        await Git("branch", "-f", "试验/护甲", "HEAD");
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => Run(Operation.Switch, old))!.Key, Is.EqualTo("Stale"));
        Assert.That((await Status()).Branch, Is.EqualTo(original));
    }

    [Test]
    public async Task MergeStartsAReviewBeforeCommittingBothParents()
    {
        var original = await Fork();
        Write("only-side", "side");
        var incoming = await Save("side");
        await Run(Operation.Switch, await Branch(original));
        Write("only-here", "here");
        var previous = await Save("here");
        await Run(Operation.Merge, await Branch("试验/护甲"));
        var pending = await Status();
        Assert.That(pending.MergeHead, Is.EqualTo(incoming));
        Assert.That(pending.Head, Is.EqualTo(previous));
        Assert.That(pending.Unmerged, Is.False);
        await Run(Operation.Finish, input: "合并护甲试验");
        Assert.That(await Git("log", "-1", "--format=%P"), Is.EqualTo(previous + " " + incoming));
        Assert.That((await Status()).Blocked, Is.False);
        Assert.That((await _git.CommitDetails((await Status()).Head, default)).Files.Single().Path, Is.EqualTo("only-side"));
    }

    private async Task<Change> Conflict(bool deleted = false)
    {
        var original = await Fork();
        if (deleted) File.Move(FileAt("unit.tsv"), FileAt("retired.tsv"));
        else Write("unit.tsv", "side\n");
        if (deleted) Write("retired.tsv", "different file\n");
        await Save("side");
        await Run(Operation.Switch, await Branch(original));
        Write("unit.tsv", "here\n");
        await Save("here");
        await Run(Operation.Merge, await Branch("试验/护甲"));
        return (await Items(Section.Conflicts)).Single().File!;
    }

    [TestCase("Ours")]
    [TestCase("Theirs")]
    [TestCase("Resolved")]
    public async Task ChooseConflictSideOrEditedContent(string action)
    {
        var file = await Conflict();
        var backup = Backup();
        var op = Enum.Parse<Operation>(action);
        Assert.ThrowsAsync<GitProblem>(() => Run(Operation.Finish, input: "premature"));
        if (op == Operation.Resolved)
        {
            Assert.That(Assert.ThrowsAsync<GitProblem>(() => Run(op, file: file))!.Key, Is.EqualTo("Markers"));
            Write("unit.tsv", "manual\n");
        }
        await Run(op, file: file, backup: backup);
        Assert.That((await Status()).Unmerged, Is.False);
        if (op != Operation.Resolved)
            Assert.That(File.ReadAllText(Path.Combine(backup, "files/unit.tsv")), Does.Contain("<<<<<<<"));
        await Run(Operation.Finish, input: "resolve");
        Assert.That(await Git("show", "HEAD:unit.tsv"), Is.EqualTo(op == Operation.Ours ? "here" : op == Operation.Theirs ? "side" : "manual"));
    }

    [Test]
    public async Task ConflictEditorRejectsMarkersAndStaleInputAndPreservesUtf8Bom()
    {
        var file = await Conflict();
        var seen = await Status();
        var doc = _git.OpenConflict(seen, file);
        var request = new Request(Operation.EditConflict, seen, File: file, Edit: doc);
        Assert.That(doc.HasMarkers);
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => _git.Execute(request, default, Backup()))!.Key, Is.EqualTo("Markers"));
        doc.Text = "解决\n";
        File.WriteAllText(FileAt("unit.tsv"), "外部修改\r\n", new System.Text.UTF8Encoding(true));
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => _git.Execute(request, default, Backup()))!.Key, Is.EqualTo("Stale"));
        Assert.That(File.ReadAllText(FileAt("unit.tsv")), Is.EqualTo("外部修改\r\n"));
        var fresh = _git.OpenConflict(seen, file);
        fresh.Text = "保留两项\n";
        var backup = Backup();
        await _git.Execute(request with { Edit = fresh }, default, backup);
        Assert.That(File.ReadAllBytes(FileAt("unit.tsv")).AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble));
        Assert.That(File.ReadAllText(FileAt("unit.tsv")), Is.EqualTo("保留两项\r\n"));
        Assert.That(File.ReadAllText(Path.Combine(backup, "files", "unit.tsv")), Is.EqualTo("外部修改\r\n"));
        Assert.That((await Status()).Unmerged, Is.False);
    }

    [Test]
    public void ConflictEditorDoesNotConvertBinaryOrLargeFiles()
    {
        var item = new Change(ChangeArea.Conflict, "UU", "item.bin");
        var path = FileAt(item.Path);
        foreach (var bytes in new[] { new byte[] { 0, 1, 2 }, new byte[] { 0xff, 0xfe, 0xfd }, new byte[1024 * 1024 + 1] })
        {
            File.WriteAllBytes(path, bytes);
            Assert.That(Assert.Throws<GitProblem>(() => ConflictDocument.Read(item, path))!.Key, Is.EqualTo("ExternalEdit"));
            Assert.That(File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes));
        }
    }

    [Test]
    public async Task AcceptDeletionAndAbortMerge()
    {
        var file = await Conflict(true);
        await Run(Operation.Theirs, file: file, backup: Backup());
        Assert.That(File.Exists(FileAt("unit.tsv")), Is.False);
        var backup = Backup();
        await Run(Operation.Abort, backup: backup);
        Assert.That((await Status()).Blocked, Is.False);
        Assert.That(File.ReadAllText(FileAt("unit.tsv")), Is.EqualTo("here\n"));
        Assert.That(File.Exists(Path.Combine(backup, "index")));
    }

    [Test]
    public async Task StashTrackedAndUntrackedRestoreIndexAndCheckStack()
    {
        Write("unit.tsv", "first\n");
        await Save("first");
        Write("unit.tsv", "second\n");
        await Git("add", "--", "unit.tsv");
        Write("unit.tsv", "third\n");
        Write("new.tsv", "new");
        await Run(Operation.Stash, input: "中文贮藏", include: true);
        var one = (await Items(Section.Stashes)).Single();
        Assert.That(one.Summary, Does.Contain("中文贮藏"));
        var stashFiles = await _git.Compare(await Status(), one, default);
        Assert.That(stashFiles.Count, Is.EqualTo(2));
        Assert.That((await _git.Diff(stashFiles.Single(x => x.Code == "?"), (await Status()).Head, default, one)).Text, Does.Contain("+new"));
        Assert.That((await Status()).Files, Is.Empty);
        await Run(Operation.Apply, one, index: true);
        Assert.That(await Git("show", ":unit.tsv"), Is.EqualTo("second"));
        Assert.That(File.ReadAllText(FileAt("unit.tsv")), Is.EqualTo("third\n"));
        Assert.That(File.ReadAllText(FileAt("new.tsv")), Is.EqualTo("new"));
        await Run(Operation.Stash, input: "下一条");
        Assert.That((await Status()).Work.Single().Path, Is.EqualTo("new.tsv"));
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => Run(Operation.Drop, one))!.Key, Is.EqualTo("Stale"));
        await Run(Operation.Pop, (await Items(Section.Stashes)).First());
        Assert.That((await Items(Section.Stashes)).Single().Id, Is.EqualTo(one.Id));
        await Run(Operation.Drop, one);
        Assert.That(await Items(Section.Stashes), Is.Empty);
    }

    [Test]
    public async Task OccupiedUntrackedStashPathStopsBeforeApplyingTrackedFiles()
    {
        Write("balance.tsv", "original\n");
        await Save("base");
        Write("balance.tsv", "different\n");
        Write("preview.dds", "stashed");
        await Run(Operation.Stash, input: "candidate", include: true);
        var stash = (await Items(Section.Stashes)).Single();
        Write(".git/info/exclude", "preview.dds\n");
        Write("preview.dds", "local");
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => Run(Operation.Pop, stash))!.Key, Is.EqualTo("Occupied"));
        Assert.That(File.ReadAllText(FileAt("preview.dds")), Is.EqualTo("local"));
        Assert.That(File.ReadAllText(FileAt("balance.tsv")), Is.EqualTo("original\n"));
        Assert.That((await Items(Section.Stashes)).Single().Id, Is.EqualTo(stash.Id));
    }

    [Test]
    public async Task RestoreDeletedFileFromTagAndRejectOccupiedDestination()
    {
        Write("balance.tsv", "previous\n");
        await Save("version before rename");
        await Run(Operation.NewTag, input: "before");
        var tag = (await Items(Section.Tags)).Single();
        File.Move(FileAt("balance.tsv"), FileAt("update.tsv"));
        var head = await Save("rename");
        var files = await _git.Compare(await Status(), tag, default);
        var path = files.Single(x => x.Path == "balance.tsv");
        Assert.That(path.Code, Is.EqualTo("A"));
        Assert.That((await _git.Diff(path, head, default, tag)).Text, Does.Contain("+previous"));
        await Run(Operation.RestoreOne, tag, file: path);
        Assert.That(File.ReadAllText(FileAt("balance.tsv")), Is.EqualTo("previous\n"));
        Write("balance.tsv", "my revision");
        Write(".git/info/exclude", "balance.tsv\n");
        Assert.That(Assert.ThrowsAsync<GitProblem>(() => Run(Operation.RestoreAll, tag))!.Key, Is.EqualTo("Occupied"));
        Assert.That(File.ReadAllText(FileAt("balance.tsv")), Is.EqualTo("my revision"));
        Assert.That(File.Exists(FileAt("update.tsv")));
    }

    [Test]
    public async Task ConflictingPopKeepsStashAndCanBeResolved()
    {
        Write("unit.tsv", "first\n");
        await Save("first");
        Write("unit.tsv", "second\n");
        await Run(Operation.Stash);
        Write("unit.tsv", "third\n");
        await Save("third");
        var stash = (await Items(Section.Stashes)).Single();
        await Run(Operation.Pop, stash);
        Assert.That((await Items(Section.Stashes)).Single().Id, Is.EqualTo(stash.Id));
        var conflict = (await Items(Section.Conflicts)).Single().File;
        await Run(Operation.Theirs, file: conflict, backup: Backup());
        Assert.That((await Status()).Blocked, Is.False);
        Assert.That(await Git("show", ":unit.tsv"), Is.EqualTo("second"));
    }

    [Test]
    public async Task RestorePastVersionAndUndoWithoutChangingHistory()
    {
        Write("unit.tsv", "one\n");
        var origin = await Save("one");
        Write("unit.tsv", "two\n");
        Write("added", "later");
        var current = await Save("two");
        var old = (await Items(Section.Versions)).Single(x => x.Id == origin);
        var files = await _git.Compare(await Status(), old, default);
        await Run(Operation.RestoreOne, old, file: files.Single(x => x.Path == "unit.tsv"));
        Assert.That(File.ReadAllText(FileAt("unit.tsv")), Is.EqualTo("one\n"));
        Assert.That(File.Exists(FileAt("added")));
        Assert.ThrowsAsync<GitProblem>(() => Run(Operation.RestoreAll, old));
        var backup = Backup();
        await Run(Operation.UndoFile, file: (await Status()).Work.Single(), backup: backup);
        Assert.That(File.ReadAllText(Path.Combine(backup, "files/unit.tsv")), Is.EqualTo("one\n"));
        Assert.That(File.ReadAllText(FileAt("unit.tsv")), Is.EqualTo("two\n"));
        Write("untouched", "local");
        await Run(Operation.RestoreAll, old);
        Assert.That(File.Exists(FileAt("added")), Is.False);
        Assert.That(File.ReadAllText(FileAt("untouched")), Is.EqualTo("local"));
        Assert.That((await Status()).Head, Is.EqualTo(current));
        Assert.That((await Status()).Index, Is.Empty);
    }
}

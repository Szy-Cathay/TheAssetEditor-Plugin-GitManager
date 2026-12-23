using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Services;

namespace Editors.GitManager;

internal sealed class PageChoice(Section id, string text, Func<Section> active) : ObservableObject
{
    public Section Id { get; } = id;
    public string Text { get; } = text;
    public bool Active => active() == Id;
    internal void UpdateHighlight() => OnPropertyChanged(nameof(Active));
}
internal sealed record ActionChoice(Operation Id, string Text, bool Enabled, bool Primary, bool Danger)
{
    public bool UsesInput => Id is Operation.NewBranch or Operation.RenameBranch or Operation.NewTag or Operation.Stash or Operation.Finish;
}

internal sealed class RepositoryModel : ObservableObject, IDisposable
{
    private readonly LocalGit _git;
    private readonly LocalizationManager _text;
    private readonly Action<bool> _guard;
    private readonly Func<string, bool> _confirm;
    private readonly Func<Exception, string> _error;
    private readonly CancellationTokenSource _life;
    private ChangeSet _seen;
    private Section _section;
    private Section _highlight;
    private Target? _selected;
    private Change? _file;
    private int _skip;
    private bool _next, _started, _closed, _loaded;
    private readonly Dictionary<Section, string> _inputs = [];
    private string _feedback = "";

    public RepositoryModel(LocalGit git, ChangeSet status, Identity? identity, LocalizationManager text, Action<bool> guard,
        Func<string, bool> confirm, Func<Exception, string> error, CancellationToken token)
    {
        (_git, _seen, SavedIdentity, _text, _guard, _confirm, _error) = (git, status, identity, text, guard, confirm, error);
        _life = CancellationTokenSource.CreateLinkedTokenSource(token);
        _section = status.Blocked ? Section.Conflicts : Section.Branches;
        _highlight = _section;
        Pages = Enum.GetValues<Section>().Select(s => new PageChoice(s, L(s.ToString()), () => _highlight)).ToArray();
        RefreshCommand = new AsyncRelayCommand(() => Load(_section, _skip, true));
        // Run already rejects re-entry. Let the shared command stay enabled so all five
        // tab labels don't switch to disabled text while waiting for the next page.
        PageCommand = new AsyncRelayCommand<PageChoice>(p => p == null ? Task.CompletedTask : Load(p.Id, 0, false),
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
        ActionCommand = new AsyncRelayCommand<ActionChoice>(a => a == null ? Task.CompletedTask : Act(a.Id));
        PreviousCommand = new AsyncRelayCommand(() => Load(_section, _skip - LocalGit.PageSize, false));
        NextCommand = new AsyncRelayCommand(() => Load(_section, _skip + LocalGit.PageSize, false));
        DiffCommand = new RelayCommand(() => ShowDiff(File));
        ConflictDiffCommand = new RelayCommand(() => ShowDiff(_selected?.File));
    }

    private string L(string key, params object[] args) => string.Format(_text.Get("GitManager." + key), args);
    public Window? Owner { get; set; }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IAsyncRelayCommand<PageChoice> PageCommand { get; }
    public IAsyncRelayCommand<ActionChoice> ActionCommand { get; }
    public IAsyncRelayCommand PreviousCommand { get; }
    public IAsyncRelayCommand NextCommand { get; }
    public IRelayCommand DiffCommand { get; }
    public IRelayCommand ConflictDiffCommand { get; }
    public bool HasConflictFile => _selected?.File != null;
    public bool Writing { get; private set; }
    public bool SettingsChanged { get; private set; }
    public Identity? SavedIdentity { get; private set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public bool IncludeNew { get; set; }
    public bool RestoreIndex { get; set; }
    public bool Busy { get; private set; }
    public bool Ready => !Busy;
    public string Root => _git.Root;
    public string RepositoryName => Path.GetFileName(Path.TrimEndingDirectorySeparator(Root)) is { Length: > 0 } name ? name : Root;
    public Target? CurrentBranch => _section == Section.Branches ? Targets.FirstOrDefault(t => t.Name == _seen.Branch) : null;
    public bool ViewingCurrentBranch => Selected != null && Selected == CurrentBranch;
    public bool HasFiles => Files.Count != 0;
    public bool HasGuidance => _section != Section.Conflicts || _seen.Blocked;
    public bool HasChanges => _seen.Files.Count != 0;
    public string EmptyFilesText => L(_section switch
    {
        Section.Conflicts when !_seen.Blocked => "NoConflict",
        Section.Conflicts => "NoStagedFiles",
        Section.Versions when IsCurrent => "NoUndo",
        _ when Empty => "EmptyList",
        _ when ViewingCurrentBranch => "OnCurrentBranch",
        _ => "SameTree"
    });
    public string Branch => _seen.Branch == "(detached)" ? L("Detached") : _seen.Branch;
    public string Revision => _seen.Head[..Math.Min(10, _seen.Head.Length)];
    public string Feedback => _feedback;
    public bool HasFeedback => Feedback.Length > 0;
    public bool Failed { get; private set; }
    public string BackupPath { get; private set; } = "";
    public bool HasBackup => BackupPath.Length > 0;
    public string State => _seen.OtherOperation ? L("Conflict") : _seen.Unmerged ? L("ConflictCount", _seen.Files.Count(f => f.Area == ChangeArea.Conflict)) :
        _seen.MergeHead != null ? L("MergePending") : _seen.Files.Count == 0 ? L("Clean") : L("Work", _seen.Files.Count);
    public bool Alert => _seen.Blocked;
    public bool Stashes => _section == Section.Stashes;
    public bool Versions => _section == Section.Versions;
    public bool CanNext => _next;
    public bool CanPrevious => _skip > 0;
    public string PageNumber => (_skip / LocalGit.PageSize + 1).ToString();
    public string PageTitle => L(_section.ToString());
    public string Info => L(_seen.OtherOperation ? "Conflict" : _section switch
    {
        Section.Versions when IsCurrent => "UndoHint",
        Section.Conflicts when _seen.MergeHead != null && !_seen.Unmerged => "AwaitMerge",
        Section.Conflicts when _seen.MergeHead == null && !_seen.Unmerged => "NoConflict",
        _ => _section + "Hint"
    });
    public string InputTitle => L(_section switch
    {
        Section.Tags => "TagName", Section.Stashes => "StashNote", Section.Conflicts => "Draft",
        Section.Branches => "NameActions",
        _ => "BranchName"
    });
    public bool ShowInput => !_seen.OtherOperation && (_section != Section.Conflicts || _seen.MergeHead != null);
    public bool NeedIdentity => (_section == Section.Branches || Stashes) && _needsIdentity;
    private bool _needsIdentity;
    public string Input
    {
        get => _inputs.GetValueOrDefault(_section, "");
        set
        {
            if (Input == value) return;
            _inputs[_section] = value;
            OnPropertyChanged();
            NotifyActions();
        }
    }
    public IReadOnlyList<PageChoice> Pages { get; }
    public IReadOnlyList<Target> Targets { get; private set; } = [];
    public bool Empty => Targets.Count == 0;
    public Target? Selected
    {
        get => _selected;
        set
        {
            if (value == null || Busy || value == _selected || !Targets.Contains(value)) return;
            _ = Run(async token =>
            {
                _loaded = false;
                var files = await Details(_section, _seen, value, token);
                SetSelection(value, files);
            });
        }
    }
    public string Caption => ViewingCurrentBranch && !string.IsNullOrWhiteSpace(_selected?.Summary)
        ? _selected.Summary : _selected?.Label ?? PageTitle;
    public string Subtitle => _selected == null || ViewingCurrentBranch ? "" : _section == Section.Versions
        ? _selected.Summary : (_selected.ShortId + "   " + _selected.Summary).Trim();
    public bool HasDetails => _selected != null;
    private bool IsCurrent => Versions && _selected?.Id == _seen.Head;
    public IReadOnlyList<Change> Files { get; private set; } = [];
    public string FilesTitle => L(_section == Section.Conflicts ? "Staged" : "Affected", Files.Count);
    public Change? File
    {
        get => _file;
        set
        {
            if (!Busy && value != null && Files.Contains(value) && SetProperty(ref _file, value))
            {
                NotifyActions();
                OnPropertyChanged(nameof(CanDiff));
            }
        }
    }
    public bool CanDiff => _loaded && File != null;
    // These are two presentations of the same commands. Only the input group reads the text box.
    public IEnumerable<ActionChoice> InputActions => Actions.Where(a => a.UsesInput);
    public IEnumerable<ActionChoice> TargetActions => Actions.Where(a => !a.UsesInput && !ViewingCurrentBranch && (!Empty || a.Id == Operation.Abort));

    private void NotifyActions()
    {
        OnPropertyChanged(nameof(Actions));
        OnPropertyChanged(nameof(InputActions));
        OnPropertyChanged(nameof(TargetActions));
    }

    public List<ActionChoice> Actions
    {
        get
        {
            var actions = new List<ActionChoice>();
            void Add(Operation op, bool enabled, bool primary = false, bool danger = false) =>
                actions.Add(new(op, L(op.ToString()), enabled && _loaded && !_seen.OtherOperation &&
                    (_section == Section.Conflicts || !_seen.Blocked), primary, danger));
            bool named = !string.IsNullOrWhiteSpace(Input);
            bool selected = _selected != null;
            switch (_section)
            {
                case Section.Branches:
                    bool different = selected && _selected!.Name != _seen.Branch;
                    Add(Operation.NewBranch, named, true);
                    Add(Operation.Switch, different);
                    Add(Operation.Merge, different);
                    Add(Operation.RenameBranch, selected && named);
                    Add(Operation.DeleteBranch, different, danger: true);
                    break;
                case Section.Tags:
                    Add(Operation.NewTag, named, true);
                    Add(Operation.NewBranch, named && selected);
                    Add(Operation.RestoreOne, File != null);
                    Add(Operation.RestoreAll, Files.Count > 0, danger: true);
                    Add(Operation.DeleteTag, selected, danger: true);
                    break;
                case Section.Stashes:
                    Add(Operation.Stash, _seen.Files.Count > 0, true);
                    Add(Operation.Apply, selected);
                    Add(Operation.Pop, selected);
                    Add(Operation.Drop, selected, danger: true);
                    break;
                case Section.Versions:
                    if (IsCurrent) Add(Operation.UndoFile, File != null, danger: true);
                    else
                    {
                        Add(Operation.RestoreOne, File != null, true);
                        Add(Operation.RestoreAll, Files.Count > 0, danger: true);
                    }
                    Add(Operation.NewBranch, named && selected);
                    break;
                case Section.Conflicts:
                    if (_seen.Unmerged)
                    {
                        bool normal = _selected?.File?.FolderEntry == false;
                        Add(Operation.EditConflict, normal, true);
                        Add(Operation.Resolved, normal);
                        Add(Operation.Ours, normal);
                        Add(Operation.Theirs, normal);
                    }
                    if (_seen.MergeHead != null)
                    {
                        Add(Operation.Finish, !_seen.Unmerged && named, !_seen.Unmerged);
                        Add(Operation.Abort, true, danger: true);
                    }
                    break;
            }
            return actions;
        }
    }

    public void Start()
    {
        if (_started) return;
        _started = true;
        _ = Load(_section, 0, true);
    }

    // One source of truth for all headers. Paint the destination before releasing
    // the old highlight, even when the clicked button loses hover during the read.
    private void Highlight(Section section)
    {
        if (_highlight == section) return;
        var previous = _highlight;
        _highlight = section;
        Pages.First(p => p.Id == section).UpdateHighlight();
        Pages.First(p => p.Id == previous).UpdateHighlight();
    }

    private async Task Run(Func<CancellationToken, Task> action, Section? requested = null)
    {
        if (Busy || _closed) return;
        Busy = true;
        if (requested.HasValue) Highlight(requested.Value);
        _feedback = "";
        Failed = false;
        // Keep the last complete view and its selection on screen during the Git queries.
        OnPropertyChanged(nameof(Busy));
        OnPropertyChanged(nameof(Ready));
        try { await action(_life.Token); }
        catch (OperationCanceledException) when (_closed) { }
        catch (Exception ex)
        {
            _feedback = _error(ex);
            Failed = true;
        }
        finally
        {
            Busy = false;
            Writing = false;
            if (!_closed)
            {
                // Also restores the previous tab if the guarded read failed.
                Highlight(_section);
                // Replace item sources before restoring the selection after a tab switch.
                OnPropertyChanged(nameof(Targets));
                OnPropertyChanged(nameof(Files));
                OnPropertyChanged(string.Empty);
                OnPropertyChanged(nameof(Selected));
                OnPropertyChanged(nameof(File));
            }
        }
    }

    private Task Load(Section section, int skip, bool refresh) => Run(async token =>
    {
        if (skip < 0) return;
        _guard(false);
        if (refresh)
        {
            var author = SavedIdentity ?? await _git.Author(token);
            _needsIdentity = !author.Valid;
            if (Name == "") Name = author.Name;
            if (Email == "") Email = author.Email;
        }
        await Reload(section, skip, token);
    }, section);

    private async Task Reload(Section section, int skip, CancellationToken token)
    {
        _loaded = false;
        var seen = await _git.Status(token);
        if (seen.Initial) throw new GitProblem("NoHistory");
        if (Writing && seen.Blocked) section = Section.Conflicts;
        var previous = section == _section ? _selected?.Name : null;
        var versions = section == Section.Versions;
        var offset = versions ? skip : 0;
        var targets = await _git.Targets(section, seen, offset, token);
        var next = versions && targets.Count > LocalGit.PageSize;
        if (next) targets.RemoveRange(LocalGit.PageSize, targets.Count - LocalGit.PageSize);
        var selected = targets.FirstOrDefault(x => x.Name == previous && !versions)
            ?? targets.FirstOrDefault(x => section == Section.Branches && x.Name == seen.Branch)
            ?? targets.FirstOrDefault();
        var files = await Details(section, seen, selected, token);

        // Only publish the new body when the section, list and details are ready together.
        if (seen.MergeHead != _seen.MergeHead) _inputs.Remove(Section.Conflicts);
        _seen = seen;
        if (seen.MergeHead != null && !_inputs.ContainsKey(Section.Conflicts))
            _inputs[Section.Conflicts] = L("MergeNote", seen.MergeHead[..10], Branch);
        _section = section;
        _skip = offset;
        _next = next;
        Targets = targets;
        SetSelection(selected, files);
    }

    private async Task<IReadOnlyList<Change>> Details(Section section, ChangeSet seen, Target? selected, CancellationToken token)
    {
        if (section == Section.Conflicts) return seen.Index.ToArray();
        return selected == null ? [] : await _git.Compare(seen, selected, token);
    }

    private void SetSelection(Target? selected, IReadOnlyList<Change> files)
    {
        _selected = selected;
        Files = files;
        _file = Files.FirstOrDefault();
        _loaded = true;
    }

    private void ShowDiff(Change? change)
    {
        if (Busy || !_loaded || change == null) return;
        var comparison = _section == Section.Conflicts || IsCurrent ? null : _selected;
        using var viewer = new DiffModel(_git, _seen.Head, _text, change) { Comparison = comparison };
        var window = GitWindows.Create(new DiffView { DataContext = viewer }, L("Diff"), 980, 640);
        if (Owner != null) window.Owner = Owner;
        window.Loaded += (_, _) => viewer.Start();
        window.ShowDialog();
    }

    private string Prompt(Request r, string? backup)
    {
        var lines = new List<string> { L(r.Op.ToString()) + "  ·  " + Branch + "  (" + Revision + ")", Root };
        if (r.Target != null && r.Target.File == null) lines.Add(r.Target.Label + "   " + r.Target.ShortId);
        if (r.Input.Length > 0) lines.Add(r.Input);
        if (r.File != null) lines.Add(r.File.Code + "   " + r.File.Label);
        if (r.Op == Operation.Stash && r.IncludeNew) lines.Add(L("IncludeNew"));
        if (r.Op == Operation.Stash)
        {
            var candidates = r.Seen.Files.Where(c => c.Code != "?" || r.IncludeNew).Select(c => c.Path).Distinct().ToArray();
            if (candidates.Length == 0) throw new GitProblem("Nothing");
            lines.Add(L("Affected", candidates.Length) + "\n" + string.Join("\n", candidates.Take(8)) + (candidates.Length > 8 ? "\n…" : ""));
        }
        if (r.Op is Operation.Pop or Operation.Apply && r.RestoreIndex) lines.Add(L("RestoreIndex"));
        if (r.Op == Operation.RestoreAll) lines.Add(FilesTitle + "   " + L("Deletions", Files.Count(c => c.Code == "D")));
        if (r.WritesFiles || r.Op == Operation.Resolved)
            lines.Add(L(r.File != null ? "FileConfirm" : "TreeConfirm"));
        if (r.Op is Operation.DeleteBranch or Operation.DeleteTag or Operation.Drop) lines.Add(L("DeleteConfirm"));
        if (backup != null) lines.Add(L("Backup", backup));
        return string.Join("\n\n", lines);
    }

    private Task Act(Operation op) => Run(async token =>
    {
        if (!Actions.Any(a => a.Id == op && a.Enabled)) return;
        var target = op is Operation.NewTag or Operation.Stash or Operation.Finish or Operation.Abort ||
            (op == Operation.NewBranch && _section == Section.Branches) ? null : _selected;
        var file = op is Operation.UndoFile or Operation.RestoreOne ? _file : target?.File;
        var text = op is Operation.NewBranch or Operation.NewTag or Operation.RenameBranch or Operation.Stash or Operation.Finish ? Input.Trim() : "";
        var author = new Identity(Name, Email);
        var request = new Request(op, _seen, target, text, file, IncludeNew, RestoreIndex, author);
        _guard(request.WritesFiles || request.Resolving);
        if (request.NeedsClean && Request.Dirty(_seen)) throw new GitProblem("NeedClean");
        var backup = op is Operation.Abort or Operation.Ours or Operation.Theirs or Operation.UndoFile or Operation.EditConflict ? LocalGit.NewBackup() : null;
        if (op == Operation.Finish)
        {
            var review = new CommitReviewModel(_git, _seen, text, author, false, _text);
            var dialog = GitWindows.Create(new CommitReviewView { DataContext = review }, L("Finish"), 620, 610);
            if (Owner != null) dialog.Owner = Owner;
            if (dialog.ShowDialog() != true) return;
            request = request with { Author = new(review.Name, review.Email) };
        }
        else if (op == Operation.EditConflict)
        {
            var document = await Task.Run(() => _git.OpenConflict(_seen, file!), token);
            var editor = GitWindows.Create(new ConflictView { DataContext = document }, L("EditConflict"), 910, 625);
            if (Owner != null) editor.Owner = Owner;
            editor.Closing += (_, e) =>
            {
                if (editor.DialogResult != true && document.Edited && !_confirm(L("DiscardDraft"))) e.Cancel = true;
            };
            if (editor.ShowDialog() != true) return;
            request = request with { Edit = document };
        }
        else if (!_confirm(Prompt(request, backup))) return;
        _guard(request.WritesFiles || request.Resolving);
        Writing = true;
        var settings = Path.Combine(_git.Folder, "aeproject.json");
        var stamp = System.IO.File.GetLastWriteTimeUtc(settings);
        try
        {
            await Task.Run(() => _git.Execute(request, token, backup), token);
            if (op is Operation.Finish or Operation.Merge or Operation.Stash && request.Author?.Valid == true)
            {
                SavedIdentity = request.Author;
                Name = request.Author.Name;
                Email = request.Author.Email;
                _needsIdentity = false;
            }
            if (text.Length > 0) _inputs.Remove(_section);
            _feedback = L("Done", L(op.ToString()));
        }
        finally
        {
            if (backup != null && Directory.Exists(backup)) BackupPath = backup;
            if (stamp != System.IO.File.GetLastWriteTimeUtc(settings)) SettingsChanged = true;
            await Reload(_section, _skip, token);
        }
        if (_seen.Unmerged && op is Operation.Apply or Operation.Pop) _feedback = L("StashConflict");
        else if (op == Operation.Merge && _seen.Blocked) _feedback = _seen.Unmerged ? L("ResolveFirst") : L("MergePending");
    });

    public void Dispose()
    {
        _closed = true;
        _life.Cancel();
        _life.Dispose();
    }
}

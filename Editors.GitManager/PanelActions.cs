using System.Windows;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Services;

namespace Editors.GitManager;

internal sealed partial class GitPanelModel
{
    private LocalGit? _local;
    private ChangeSet? _changes;
    private bool _working, _entire;
    private string? _operationError, _notice;
    private string _message = "";
    private Identity? _author;
    private readonly Dictionary<string, string> _drafts = new(StringComparer.OrdinalIgnoreCase);
    private readonly RemoteSession _remoteSession = new();
    public IRelayCommand OpenRemoteCommand { get; }
    private IReadOnlyList<Change> _allWork = [], _projectWork = [];

    public IAsyncRelayCommand InitializeCommand { get; private set; } = null!;
    public IAsyncRelayCommand<Change> ToggleCommand { get; private set; } = null!;
    public IAsyncRelayCommand StageVisibleCommand { get; private set; } = null!;
    public IAsyncRelayCommand UnstageCommand { get; private set; } = null!;
    public IAsyncRelayCommand CommitCommand { get; private set; } = null!;
    public IRelayCommand<Change> DiffCommand { get; private set; } = null!;
    public IRelayCommand HistoryCommand { get; private set; } = null!;
    public IRelayCommand ManageCommand { get; private set; } = null!;
    public int ConflictCount { get; private set; }
    public bool HasConflicts => ConflictCount > 0;
    public string? ConflictHint => HasConflicts ? L("ConflictCount", ConflictCount) : null;
    public bool CanInitialize => _repository?.Kind == RepoKind.None && _project.GitExcluded && !Busy;
    public bool HasChangesView => _changes != null;
    public bool CanWrite => !Busy && _changes?.Blocked == false;
    public bool CanRead => !Busy && _changes != null;
    public bool Writing => _working;
    public bool CanHistory => CanRead && _changes?.Initial == false;
    public bool CanStage => CanWrite && Work.Any(c => c.Actionable);
    public bool CanUnstage => CanWrite && Staged.Count > 0 && Staged.All(c => c.Actionable);
    public bool CanCommit => CanWrite && Staged.Count > 0 && !string.IsNullOrWhiteSpace(Message);
    public string? Notice => _notice;
    public bool HasNotice => !string.IsNullOrEmpty(_notice);
    public string Message
    {
        get => _message;
        set { if (SetProperty(ref _message, value)) OnPropertyChanged(nameof(CanCommit)); }
    }
    public bool Entire
    {
        get => _entire;
        set { if (SetProperty(ref _entire, value)) OnPropertyChanged(string.Empty); }
    }
    public IReadOnlyList<Change> Staged { get; private set; } = [];
    public IReadOnlyList<Change> Work => Entire ? _allWork : _projectWork;
    public string StagedTitle => L("Staged", Staged.Count);
    public string WorkTitle => L("Work", Work.Count);
    public string Scope => L("AllRepos", _allWork.Count - _projectWork.Count);
    public bool Clean => _changes != null && Work.Count == 0 && Staged.Count == 0;
    public string CleanText => L((_changes?.Files.Count ?? 0) > 0 ? "CleanProject" : "Clean");
    public bool HasOutside => Staged.Any(s => s.Outside);

    private void BindLocalCommands()
    {
        InitializeCommand = new AsyncRelayCommand(() => Perform(Init));
        ExcludeMetadataCommand = new AsyncRelayCommand(() => CanExcludeMetadata ? Perform(ExcludeMetadata) : Task.CompletedTask);
        ToggleCommand = new AsyncRelayCommand<Change>(file => file is { Actionable: true } &&
            (file.Staged ? Staged : Work).Contains(file)
            ? Perform(() => Toggle([file], file.Staged)) : Task.CompletedTask);
        StageVisibleCommand = new AsyncRelayCommand(() => Perform(() => Toggle(Work.Where(c => c.Actionable).ToArray(), false)));
        UnstageCommand = new AsyncRelayCommand(() => Perform(() => Toggle(Staged, true)));
        CommitCommand = new AsyncRelayCommand(() => Perform(Review));
        HistoryCommand = new RelayCommand(OpenHistory);
        ManageCommand = new RelayCommand(OpenManager);
        DiffCommand = new RelayCommand<Change>(file => { if (file != null && CanRead) ShowViewer(file); });
    }

    private void SetChanges(ChangeSet? changes)
    {
        if (_changes?.Snapshot == changes?.Snapshot && _changes?.InProgress == changes?.InProgress && _changes?.MergeHead == changes?.MergeHead) return;
        _changes = changes;
        Staged = changes?.Index.ToArray() ?? [];
        _allWork = changes?.Work.ToArray() ?? [];
        // The manager covers the whole repository, regardless of the sidebar's project filter.
        ConflictCount = _allWork.Count(c => c.Area == ChangeArea.Conflict);
        _projectWork = _allWork.Any(c => c.Outside) ? _allWork.Where(c => !c.Outside).ToArray() : _allWork;
    }

    private void ResetLocal(string? nextFolder)
    {
        if (_project.Folder is string previous)
        {
            if (_message.Length > 0) _drafts[previous] = _message;
            else _drafts.Remove(previous);
        }
        _message = nextFolder != null && _drafts.Remove(nextFolder, out var draft) ? draft : "";
        SetChanges(null);
        _local = null;
        _notice = _operationError = null;
        _entire = false;
        _author = null;
    }

    private string Problem(Exception error)
    {
        if (error is not GitProblem problem) return L(error is TimeoutException ? "Timeout" : "CheckFailed");
        return L(problem.Key) + (problem.Message.Length > 0 ? "\n" + problem.Message[..Math.Min(problem.Message.Length, 800)] : "");
    }

    private void CheckProject()
    {
        var current = _packs.GetEditablePack();
        if (_disposed || current == null || current.SystemFilePath != _project.Folder || current.IsReadOnly || current.IsCaPackFile)
            throw new GitProblem("Stale");
    }

    private async Task Perform(Func<Task> action)
    {
        if (Busy || _disposed || _confirming) return;
        _working = true;
        _delay.Stop();
        _operationError = _notice = null;
        OnPropertyChanged(string.Empty);
        try
        {
            CheckProject();
            await action();
        }
        catch (OperationCanceledException) when (_disposed) { }
        catch (Exception ex) { _operationError = Problem(ex); }
        finally
        {
            _working = false;
            if (!_disposed) await RefreshAsync();
        }
    }

    private bool Confirm(string content) => _dialogs.ShowYesNoBox(content, L("Title")) == ShowMessageBoxResult.OK;

    private async Task Init()
    {
        if (_repository?.Kind != RepoKind.None || _git == null || !Confirm(L("InitConfirm") + "\n\n" + ProjectPath)) return;
        CheckProject();
        var current = Project.Capture(_packs.GetEditablePack());
        var token = _lifetime.Token;
        await Task.Run(() => LocalGit.Initialize(_probe.Process, _git.Path, current, token), token);
        _notice = L("Initialized");
    }

    private async Task Toggle(IReadOnlyList<Change> files, bool undo)
    {
        if (_local is not { } local || _changes is not { Blocked: false } seen) return;
        if (files.Count == 0) return;
        if (files.Any(x => x.Outside) && !Confirm(L("OutsideConfirm", files.Count) + "\n\n" + local.Root)) return;
        CheckProject();
        var token = _lifetime.Token;
        await Task.Run(() => local.Stage(seen, files, undo, token), token);
    }

    internal async Task<CommitReviewModel> CreateReview()
    {
        if (_local is not { } local || _changes is not { Blocked: false } seen || !seen.Index.Any())
            throw new GitProblem("Stale");
        var token = _lifetime.Token;
        var author = _author ?? await Task.Run(() => local.Author(token), token);
        CheckProject();
        return new(local, seen, Message, author, _editors.HasUnsavedChanges(), _text);
    }

    private async Task Review()
    {
        var review = await CreateReview();
        var dialog = GitWindows.Create(new CommitReviewView { DataContext = review }, L("Review"), 620, 610);
        if (dialog.ShowDialog() != true) return;
        await Submit(review);
    }

    internal async Task Submit(CommitReviewModel review)
    {
        CheckProject();
        if (_local != review.Git || _changes != review.Seen) throw new GitProblem("Stale");
        var author = new Identity(review.Name, review.Email);
        var token = _lifetime.Token;
        await Task.Run(() => review.Git.Commit(review.Seen, review.Message, author, token), token);
        _author = author;
        Message = "";
        _notice = L("Committed");
    }

    public void OpenHistory()
    {
        if (CanHistory) ShowViewer(null);
        else _dialogs.ShowDialogBox(L(Busy ? "Detecting" : "NoHistory"), L("Title"));
    }

    internal RepositoryModel CreateManager()
    {
        if (_local == null || _changes == null || _changes.Initial) throw new GitProblem("NoHistory");
        var original = _packs.GetEditablePack();
        void Guard(bool writesFiles)
        {
            CheckProject();
            if (original == null || !ReferenceEquals(original, _packs.GetEditablePack())) throw new GitProblem("Stale");
            if (!writesFiles) return;
            if (_editors.HasUnsavedChanges()) throw new GitProblem("SaveFirst");
            if (!Project.ExcludesGit(original)) throw new GitProblem("Exclusions");
        }
        return new(_local, _changes, _author, _text, Guard, Confirm, Problem, _lifetime.Token);
    }

    public void OpenManager()
    {
        if (!CanHistory) { _dialogs.ShowDialogBox(L(Busy ? "Detecting" : "NoHistory"), L("Title")); return; }
        _ = Perform(() =>
        {
            using var model = CreateManager();
            var window = GitWindows.Create(new RepositoryView { DataContext = model }, L("Manage"), 960, 680);
            window.MinWidth = Math.Min(725, window.Width);
            model.Owner = window;
            window.Loaded += (_, _) => model.Start();
            window.Closing += (_, e) => e.Cancel = model.Writing;
            window.ShowDialog();
            if (model.SettingsChanged) _notice = L("Reopen");
            if (model.SavedIdentity != null) _author = model.SavedIdentity;
            return Task.CompletedTask;
        });
    }

    internal RemoteModel CreateRemote()
    {
        var original = _packs.GetEditablePack();
        var repo = _repository?.Kind == RepoKind.Root && _local != null && _git != null
            ? new RemoteGit(_probe.Process, _git.Path, _local.Folder) : null;
        void Guard()
        {
            CheckProject();
            if (original == null || !ReferenceEquals(original, _packs.GetEditablePack()) ||
                Project.Capture(original).ProjectFile != _project.ProjectFile)
                throw new GitProblem("Stale");
            if (!Project.ExcludesGit(original)) throw new GitProblem("Exclusions");
        }
        void OpenClone(string path)
        {
            if (_disposed || _folders == null) throw new GitProblem("OpenFailed");
            if (_editors.HasUnsavedChanges()) throw new GitProblem("SaveFirst");
            CloneProject.Open(path, _packs, _folders);
        }
        return new(_git, repo, _local, _remoteSession, new GitHubTools(_probe.Process), _text, Guard, Confirm,
            _lifetime.Token, () => _editors.HasUnsavedChanges(), _author, _probe.Process, OpenClone);
    }

    public void OpenRemote()
    {
        // Account setup is available even before the first editable project is open.
        if (_disposed || _working || _confirming || _installing) return;
        if (_pending != null) { _dialogs.ShowDialogBox(L("Detecting"), L("Title")); return; }
        _working = true;
        _delay.Stop();
        OnPropertyChanged(string.Empty);
        try
        {
            using var model = CreateRemote();
            var window = GitWindows.Create(new RemoteView { DataContext = model }, L("RemoteTitle"), 960, 660);
            window.MinWidth = Math.Min(680, window.Width);
            model.Owner = window;
            window.Loaded += async (_, _) => await model.Start();
            window.Closing += (_, e) => e.Cancel = !model.CanClose;
            window.ShowDialog();
            if (model.SettingsChanged) _notice = L("Reopen");
        }
        catch (Exception ex) { _operationError = Problem(ex); }
        finally
        {
            _working = false;
            if (!_disposed) _ = RefreshAsync();
        }
    }

    private void ShowViewer(Change? change)
    {
        if (_local == null || _changes == null) return;
        using var viewer = new DiffModel(_local, _changes.Head, _text, change);
        var window = GitWindows.Create(new DiffView { DataContext = viewer }, L(change == null ? "History" : "Diff"), 1050, 680);
        window.Loaded += (_, _) => viewer.Start();
        window.ShowDialog();
    }
}

internal static class GitWindows
{
    public static Window Create(FrameworkElement view, string title, double width, double height)
    {
        var area = SystemParameters.WorkArea;
        var window = new Window
        {
            Title = title + "   ·   Git Manager", Owner = Application.Current.MainWindow is { IsLoaded: true } main ? main : null,
            Content = view,
            Width = Math.Min(width, area.Width), Height = Math.Min(height, area.Height),
            MinWidth = 485, MinHeight = Math.Min(525, area.Height), WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        // The host's template provides the titlebar and caption buttons that BetterUI themes.
        window.SetResourceReference(Window.StyleProperty, "CustomWindowStyle");
        window.SetResourceReference(Window.BackgroundProperty, "App.Background");
        window.SetResourceReference(Window.ForegroundProperty, "Window.Static.Foreground");
        window.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) window.Close(); };
        return window;
    }
}

internal sealed class CommitReviewModel(LocalGit git, ChangeSet seen, string message, Identity identity,
    bool unsaved, LocalizationManager text)
{
    public LocalGit Git => git;
    public ChangeSet Seen => seen;
    public string Message => message;
    public string Name { get; set; } = identity.Name;
    public string Email { get; set; } = identity.Email;
    public string Title => string.Format(text.Get("GitManager.ReviewCount"), seen.Index.Count(), seen.Branch);
    public IEnumerable<Change> Files => seen.Index;
    public string Alert => string.Join("\n", new[]
    {
        seen.Index.Any(x => x.Outside) ? text.Get("GitManager.Outside") : null,
        unsaved ? text.Get("GitManager.Unsaved") : null,
        seen.Branch == "(detached)" ? text.Get("GitManager.DetachedWarn") : null,
        seen.Index.Any(x => Project.IsSettings(x.ShortPath)) ? text.Get("GitManager.PathWarn") : null
    }.Where(x => x != null));
    public bool HasAlert => Alert.Length > 0;
}

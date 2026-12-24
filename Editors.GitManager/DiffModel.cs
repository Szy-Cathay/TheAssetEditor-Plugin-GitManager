using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Services;

namespace Editors.GitManager;

internal record PatchLine(string Kind, string Text);

internal sealed class DiffModel : ObservableObject, IDisposable
{
    private readonly LocalGit _git;
    private readonly string _head;
    private readonly LocalizationManager _strings;
    private readonly Change? _initial;
    private CancellationTokenSource? _pending;
    private int _skip;
    private bool _next, _closed;
    private CommitItem? _commit;
    private Change? _file;
    private string _message = "", _summary = "";
    private IReadOnlyList<CommitItem> _commits = [];
    private IReadOnlyList<Change> _files = [];
    private IReadOnlyList<PatchLine> _lines = [];

    public DiffModel(LocalGit git, string head, LocalizationManager strings, Change? initial)
    {
        (_git, _head, _strings, _initial) = (git, head, strings, initial);
        PreviousCommand = new RelayCommand(() => LoadPage(_skip - LocalGit.PageSize), () => _skip > 0);
        NextCommand = new RelayCommand(() => LoadPage(_skip + LocalGit.PageSize), () => _next);
    }

    private string L(string key) => _strings.Get("GitManager." + key);
    public bool History => _initial == null;
    public string Root => _git.Root;
    public string Page => $"{_skip / LocalGit.PageSize + 1}";
    public IRelayCommand PreviousCommand { get; }
    public IRelayCommand NextCommand { get; }
    public IReadOnlyList<CommitItem> Commits { get => _commits; private set => SetProperty(ref _commits, value); }
    public IReadOnlyList<Change> Files { get => _files; private set => SetProperty(ref _files, value); }
    public IReadOnlyList<PatchLine> Lines { get => _lines; private set => SetProperty(ref _lines, value); }
    public string Message { get => _message; private set => SetProperty(ref _message, value); }
    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }
    public bool Busy => _pending != null;
    public string Title => _file?.Label ?? L("Diff");
    public Target? Comparison { get; init; }
    public string? ReviewContext { get; init; }
    public string Context => ReviewContext ?? (Comparison != null ? (Comparison.Section == Section.Stashes ? L("Stashes") : "HEAD") + " → " + Comparison.Label :
        History ? _commit?.Byline ?? "" : _initial!.Area == ChangeArea.Conflict ? L("Conflicts") : L(_initial.Staged ? "IndexDiff" : "WorkDiff"));

    public CommitItem? SelectedCommit
    {
        get => _commit;
        set
        {
            if (value == null || !SetProperty(ref _commit, value)) return;
            _file = null;
            Files = [];
            Message = "";
            Lines = [];
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(Context));
            Run(async token =>
            {
                var (message, files) = await _git.CommitDetails(value.Id, token);
                token.ThrowIfCancellationRequested();
                Message = message;
                Files = files;
                if (files.Count == 0) Summary = L("EmptyCommit");
                else SelectedFile = files[0];
            });
        }
    }

    public Change? SelectedFile
    {
        get => _file;
        set
        {
            if (value == null || !SetProperty(ref _file, value)) return;
            OnPropertyChanged(nameof(Title));
            Lines = [];
            var id = _commit?.Id;
            Run(async token =>
            {
                var patch = await _git.Diff(value, Comparison == null ? id : _head, token, Comparison);
                token.ThrowIfCancellationRequested();
                if (patch.Binary) { Summary = L("Binary"); return; }
                if (patch.Text.Length == 0) { Summary = L("NoPatch"); return; }
                var rows = new List<PatchLine>();
                int plus = 0, minus = 0;
                bool body = false;
                foreach (var line in patch.Text.Split('\n'))
                {
                    if (line.StartsWith("diff --")) body = false;
                    if (line.StartsWith("@@")) body = true;
                    var kind = body && line.StartsWith('+') ? "+" : body && line.StartsWith('-') ? "-" :
                        line.StartsWith("@@") ? "@" : body ? " " : "info";
                    if (kind == "+") plus++;
                    if (kind == "-") minus++;
                    rows.Add(new(kind, line.TrimEnd('\r')));
                    if (rows.Count == 10000) break;
                }
                Lines = rows;
                Summary = $"+{plus}   −{minus}" + (patch.Truncated || rows.Count == 10000 ? "     " + L("Clipped") : "");
            });
        }
    }

    public void Start()
    {
        if (_initial != null) SelectedFile = _initial;
        else LoadPage(0);
    }

    private void LoadPage(int skip) => Run(async token =>
    {
        var page = await _git.History(_head, skip, token);
        token.ThrowIfCancellationRequested();
        _skip = skip;
        _next = page.Count > LocalGit.PageSize;
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(Page));
        Commits = page.Take(LocalGit.PageSize).ToList();
        SelectedCommit = Commits.FirstOrDefault();
    });

    // All continuations rejoin the WPF dispatcher. A superseded query must not paint over the new selection.
    private async void Run(Func<CancellationToken, Task> action)
    {
        if (_closed) return;
        _pending?.Cancel();
        using var pending = new CancellationTokenSource();
        _pending = pending;
        OnPropertyChanged(nameof(Busy));
        Summary = L("Loading");
        try { await action(pending.Token); }
        catch (OperationCanceledException) when (pending.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (!pending.IsCancellationRequested) Summary = L(e is GitProblem p ? p.Key : "CheckFailed");
        }
        finally
        {
            if (_pending == pending)
            {
                _pending = null;
                OnPropertyChanged(nameof(Busy));
            }
        }
    }

    public void Dispose()
    {
        _closed = true;
        _pending?.Cancel();
    }
}

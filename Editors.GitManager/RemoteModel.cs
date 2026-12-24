using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Services;

namespace Editors.GitManager;

internal sealed record RemoteRow(RemoteEndpoint Endpoint, RemoteBranch[] Branches, string Label)
{
    public string Name => RemoteGit.ValidName(Endpoint.Name) ? Endpoint.Name : "—";
}

// Session-local only. Opening a project or pressing the ordinary Refresh button never contacts GitHub.
internal sealed class RemoteSession
{
    private readonly Dictionary<(string Root, string Name), (string Url, DateTime? Checked)> _checks = new();
    public void Record(string root, RemoteEndpoint remote, DateTime? time) =>
        _checks[(root, remote.Name)] = (remote.Url!, time);
    public DateTime? LastFetch(string root, RemoteEndpoint remote) =>
        _checks.TryGetValue((root, remote.Name), out var entry) && entry.Url == remote.Url ? entry.Checked : null;
    public bool Changed(string root, RemoteEndpoint remote) =>
        _checks.TryGetValue((root, remote.Name), out var entry) && (entry.Url != remote.Url || entry.Checked == null);
    public bool NeedsFetch(string root, string tracking) => _checks.Any(pair =>
        pair.Key.Root == root && pair.Value.Checked == null && tracking.StartsWith(pair.Key.Name + "/", StringComparison.Ordinal));
}

internal sealed partial class RemoteModel : ObservableObject, IDisposable
{
    private readonly IGitHubTools _tools;
    private readonly GitInstallation? _git;
    private readonly RemoteGit? _remote;
    private readonly LocalGit? _local;
    private readonly RemoteSession _session;
    private readonly Action _guard;
    private readonly Func<string, bool> _confirm;
    private readonly LocalizationManager _text;
    private readonly CancellationTokenSource _life;
    private CancellationTokenSource? _pending;
    private ChangeSet? _changes;
    private RemoteRow? _selected;
    private CliInstallation? _cli;
    private string _page = "list", _name = "", _url = "";
    private string? _gcmAccount, _cliAccount;
    private bool _disposed;

    public RemoteModel(GitInstallation? git, RemoteGit? remote, LocalGit? local, RemoteSession session,
        IGitHubTools tools, LocalizationManager text, Action guard, Func<string, bool> confirm, CancellationToken token,
        Func<bool>? unsaved = null, Identity? author = null, IGitProcess? runner = null, Action<string>? openClone = null)
    {
        _runner = runner ?? new GitProcess();
        _openClone = openClone;
        (_unsaved, _author) = (unsaved, author);
        (_git, _remote, _local, _session, _tools, _text, _guard, _confirm) =
            (git, remote, local, session, tools, text, guard, confirm);
        _life = CancellationTokenSource.CreateLinkedTokenSource(token);
        ActionCommand = new AsyncRelayCommand<string>(Execute, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        CancelCommand = new RelayCommand(() => { if (CanCancel) _pending?.Cancel(); });
        if (local == null) _page = "account";
    }

    private string L(string key, params object[] args) => string.Format(_text.Get("GitManager." + key), args);
    public IAsyncRelayCommand<string> ActionCommand { get; }
    public IRelayCommand CancelCommand { get; }
    public bool Busy => _pending != null;
    public bool Idle => !Busy;
    public bool CanCancel { get; private set; }
    public bool CanClose => !Busy;
    public string Feedback { get; private set; } = "";
    public bool Error { get; private set; }
    public string Folder => _local?.Folder ?? L("NoProject");
    public string Header => Root ? CurrentBranch : L("RemoteTitle");
    public string Footer => L(Account ? "AccountPrivacy" : Cloning ? "CloneFooter" : Creating ? "CreateFooter" :
        LargeFiles ? "LfsFooter" : "RemoteFooter");
    public string EmptyMessage => L(Nested ? "RootOnly" : HasRepo ? "RemoteEmpty" : "Open");
    public bool HasRepo => _local != null;
    public bool Root => _remote != null;
    public bool Nested => HasRepo && !Root;
    public bool Account => _page == "account";
    public bool Editing => _page is "edit" or "add";
    public bool Adding => _page == "add";
    public bool Overview => _page == "list" && _selected != null;
    public bool Empty => _page == "list" && _selected == null;
    public bool Manageable => Root && _selected?.Endpoint.Supported == true;
    public string FormTitle => L(Adding ? "AddRemote" : "ChangeRemote");
    public string Alias { get => _name; set => SetProperty(ref _name, value); }
    public string Address { get => _url; set => SetProperty(ref _url, value); }
    public RemoteRow[] Remotes { get; private set; } = [];
    public RemoteRow? Selected
    {
        get => _selected;
        set
        {
            if (Busy || value == null || !Remotes.Contains(value) || (_selected == value && Overview)) return;
            _selected = value;
            SelectBranch(null);
            Navigate("list");
        }
    }
    public RemoteRow? Highlight { get => Overview ? Selected : null; set => Selected = value; }
    public bool HasBranches => _selected?.Branches.Length > 0 && !AddressChanged;
    public bool NoBranches => !HasBranches;
    private bool AddressChanged => _selected != null && _local != null && _session.Changed(_local.Root, _selected.Endpoint);
    public string EmptyBranches => L(AddressChanged ? "RefreshRemote" : "BranchesEmpty");
    public string CurrentBranch => _changes?.Branch == "(detached)" ? L("Detached") : _changes?.Branch ?? L("RemoteTitle");
    public string Comparison
    {
        get
        {
            if (_changes?.Initial == true) return L("Unborn");
            if (AddressChanged || _changes?.Upstream is not string upstream || _selected == null ||
                !upstream.StartsWith(_selected.Name + "/", StringComparison.Ordinal)) return L("NoTracking");
            return upstream + "    " + FormatCounts(_changes, _text);
        }
    }

    internal static string FormatCounts(ChangeSet status, LocalizationManager text) => status.Counts switch
    {
        null => text.Get("GitManager.UnknownTracking"),
        (0, 0) => text.Get("GitManager.Even"),
        var (a, b) => string.Format(text.Get("GitManager.Counts"), a, b)
    };

    public string LastFetch => _selected != null && _local != null && _session.LastFetch(_local.Root, _selected.Endpoint) is DateTime stamp
        ? L("LastFetch", stamp.ToString("g")) : L("CacheOnly");
    public bool HasManager => _git?.HasManager == true;
    public bool HasCli => _cli != null;
    public bool NoCli => !HasCli;
    public bool CanInstall => NoCli && _tools.HasWinGet;
    public string CliTitle => "GitHub CLI    " + (_cli?.Version ?? L("NotDetected"));
    public string GitAccount => !HasManager ? L("NotDetected") : _gcmAccount == null ? L("Unchecked")
        : _gcmAccount.Length == 0 ? L("NoAccounts") : L("KnownAccounts", _gcmAccount);
    public string CliAccount => _cliAccount == null ? L("Unchecked") : L("VerifiedAccount", _cliAccount);
    public string AccountNote => _cliAccount != null && _gcmAccount?.Length > 0 &&
        !_gcmAccount.Split(", ").Contains(_cliAccount, StringComparer.OrdinalIgnoreCase) ? L("DifferentAccounts") : L("SeparateAccounts");

    private void Navigate(string page)
    {
        Plan = null;
        _page = page;
        Error = false;
        Feedback = "";
        OnPropertyChanged(string.Empty);
    }

    public Task Start() => Execute("Refresh");
    private async Task Reload(string? preferred, CancellationToken token)
    {
        if (_local == null || _remote == null) return;
        _guard();
        var changes = await _local.Status(token);
        var remotes = await _remote.List(token);
        var rows = new List<RemoteRow>();
        foreach (var item in remotes)
            rows.Add(new(item, await _remote.Branches(item, token), item.Slug ?? L("RemoteUnsafe")));
        _guard();
        _changes = changes;
        Remotes = rows.ToArray();
        _selected = rows.FirstOrDefault(r => r.Name == preferred)
            ?? rows.FirstOrDefault(r => changes.Upstream?.StartsWith(r.Name + "/", StringComparison.Ordinal) == true)
            ?? rows.FirstOrDefault(r => r.Name == "origin") ?? rows.FirstOrDefault();
        SelectBranch(_branch?.Name);
    }

    private async Task Manage(RemoteAction op, CancellationToken token)
    {
        if (_remote == null || _local == null) return;
        var seen = op == RemoteAction.Add ? new RemoteEndpoint(Alias.Trim(), null) : Selected?.Endpoint;
        if (seen == null || (op != RemoteAction.Add && !seen.Supported)) return;
        if (!RemoteGit.ValidName(seen.Name)) throw new GitProblem("InvalidRemoteName");
        var url = op is RemoteAction.Add or RemoteAction.Change ? RemoteGit.Canonical(Address.Trim()) : seen.Url;
        if (url == null) throw new GitProblem("InvalidRemoteUrl");
        var detail = op == RemoteAction.Change ? seen.Url + "\n→ " + url : url;
        _guard();
        if (!_confirm(L("Confirm" + op, seen.Name, detail) + "\n\n" + Folder)) return;
        _guard();
        var next = new RemoteEndpoint(seen.Name, url);
        try
        {
            await _remote.Execute(op, seen, url, token);
            if (op != RemoteAction.Add) _session.Record(_local.Root, next, op == RemoteAction.Fetch ? DateTime.Now : null);
            _result = L(op == RemoteAction.Fetch ? "Fetched" : "AddressSaved");
            _page = "list";
        }
        finally
        {
            // Even a cancelled transfer may have completed an atomic ref transaction.
            if (!_disposed) await Reload(seen.Name, _life.Token);
        }
    }

    private string _result = "";
    public async Task Execute(string? action)
    {
        if (_disposed || Busy || action == null) return;
        switch (action)
        {
            case "Account": Navigate("account"); return;
            case "Clone": Navigate("clone"); return;
            case "Browse": Browse(); return;
            case "NewRepo":
                RepoAlias = Remotes.Any(r => r.Name.Equals("origin", StringComparison.OrdinalIgnoreCase)) ? "github" : "origin";
                LinkCreated = Root;
                PublicRepo = false;
                Navigate("newRepo"); return;
            case "Diff" when Reviewing: ShowDiff(); return;
            case "List": Navigate("list"); return;
            case "Add" when Root:
                _name = Remotes.Any(r => r.Name == "origin") ? "" : "origin";
                _url = "";
                Navigate("add"); return;
            case "Edit" when Manageable:
                _name = Selected!.Name;
                _url = Selected.Endpoint.Url!;
                Navigate("edit"); return;
        }
        using var pending = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
        _pending = pending;
        _result = "";
        var token = pending.Token;
        Error = false;
        CanCancel = action is "Fetch" or "GitLogin" or "CliCheck" or "Pull" or "Push" or "CloneNow" or "Download" or "Hydrate";
        Feedback = L(action == "Fetch" ? "Fetching" : action == "InstallCli" ? "InstallingCli" :
            action == "CloneNow" ? "CloneBusy" : action == "CreateRepo" ? "CreatingRepo" :
            action is "Download" or "Hydrate" ? "LfsBusy" :
            action is "Pull" or "Push" ? "PreparingSync" : action == "ApplySync" ? "SyncBusy" :
            action is "GitLogin" or "CliLogin" ? "LoginBusy" : "Detecting");
        OnPropertyChanged(string.Empty);
        try
        {
            switch (action)
            {
                case "Refresh":
                    if (Reviewing) Navigate("list");
                    var installed = await _tools.Detect(token);
                    if (installed != _cli) _cliAccount = null;
                    _cli = installed;
                    await Reload(Selected?.Name, token);
                    if (LargeFiles) await ReadLfs(token);
                    break;
                case "CloneNow" when CloneForm && HasGit: await CloneNow(token); break;
                case "ResetClone": Copy = null; Navigate("clone"); break;
                case "OpenClone" when CanOpenCopy: OpenCopy(); break;
                case "Hydrate" when Copy?.Pointers == true && HasLfs: await Hydrate(token); break;
                case "CreateRepo" when Creating && HasCli: await CreateRepo(token); break;
                case "Lfs" when Root: Navigate("lfs"); await ReadLfs(token); break;
                case "EnableLfs" or "TrackType" or "UntrackType" or "Download" when LargeFiles && HasLfs:
                    await LfsAction(action, token); break;
                case "Save" when Editing: await Manage(Adding ? RemoteAction.Add : RemoteAction.Change, token); break;
                case "Remove" when Manageable: await Manage(RemoteAction.Remove, token); break;
                case "Fetch" when Manageable: await Manage(RemoteAction.Fetch, token); break;
                case "Track" when CanTrack: await SetTracking(TrackingAction.Track, token); break;
                case "Untrack" when CanUntrack: await SetTracking(TrackingAction.Untrack, token); break;
                case "Create" when CanCreate: await SetTracking(TrackingAction.Create, token); break;
                case "Pull" when CanPull: await PrepareSync(false, token); break;
                case "Push" when CanPush: await PrepareSync(true, token); break;
                case "ApplySync" when Reviewing: await ApplySync(token); break;
                case "GitCheck" or "GitLogin" when HasManager:
                    if (action == "GitLogin" && !_confirm(L("GitConsent"))) break;
                    _gcmAccount = null;
                    _gcmAccount = await _tools.GitAccounts(_git!.Path, action == "GitLogin", token);
                    break;
                case "CliCheck" or "CliLogin" when _cli != null:
                    if (!_confirm(L(action == "CliLogin" ? "CliConsent" : "CliCheckConsent"))) break;
                    _cliAccount = null;
                    _cliAccount = await _tools.CliAccount(_cli.Path, action == "CliLogin", token);
                    break;
                case "InstallCli" when CanInstall:
                    if (!_confirm(L("InstallCliConsent"))) break;
                    await _tools.Install(token);
                    _cli = await _tools.Detect(token);
                    if (_cli == null) throw new GitProblem("CliSetupFailed");
                    break;
                case "Website" when NoCli:
                    if (_confirm(L("WebsiteConsent", GitHubTools.Download))) _tools.Website();
                    break;
            }
            Feedback = _result;
        }
        catch (Exception e)
        {
            Error = true;
            Feedback = L(e switch
            {
                GitProblem problem => problem.Key == "GitError" ? "SyncFailed" : problem.Key,
                OperationCanceledException when pending.IsCancellationRequested => "Cancelled",
                TimeoutException or OperationCanceledException => "Timeout",
                _ => "RemoteReadFailed"
            });
        }
        finally
        {
            _pending = null;
            CanCancel = false;
            if (!_disposed) OnPropertyChanged(string.Empty);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _life.Cancel();
        _life.Dispose();
    }
}

using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
#if AE_PROJECT_FILE
using Shared.Core.Editors;
#else
using Shared.Core.ToolCreation;
#endif

namespace Editors.GitManager;

internal sealed partial class GitPanelModel : ObservableObject, IDisposable
{
    private readonly IPackFileService _packs;
    private readonly IEditorManager _editors;
    private readonly IGlobalEventHub _events;
    private readonly GitSettings _settings;
    private readonly LocalizationManager _text;
    private readonly IMessageDialogs _dialogs;
    private readonly IGitDiscovery _discovery;
    private readonly ProjectProbe _probe;
    private readonly IGitInstaller _installer;
    private readonly ISystemFolderContainerFactory? _folders;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _delay = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _pending;
    private bool _started, _checked, _confirming, _installing, _showFallback, _unsaved, _disposed;
    private string? _error, _installError;
    private Project _project = new(ProjectKind.None, "", null);
    private GitInstallation? _git;
    private Repository? _repository;

    public GitPanelModel(IPackFileService packs, IEditorManager editors, IGlobalEventHub events, GitSettings settings,
        LocalizationManager text, IMessageDialogs dialogs, IGitDiscovery discovery, ProjectProbe probe, IGitInstaller installer,
        ISystemFolderContainerFactory? folders = null)
    {
        _folders = folders;
        (_packs, _editors, _events, _settings, _text, _dialogs, _discovery, _probe, _installer) =
            (packs, editors, events, settings, text, dialogs, discovery, probe, installer);
        RefreshCommand = new RelayCommand(Refresh);
        OpenRemoteCommand = new RelayCommand(OpenRemote);
        InstallCommand = new AsyncRelayCommand(() => Install(false));
        SetupCommand = new AsyncRelayCommand(() => Install(true));
        BindLocalCommands();
        _delay.Tick += OnDelay;
    }

    public IRelayCommand RefreshCommand { get; }
    public IAsyncRelayCommand InstallCommand { get; }
    public IAsyncRelayCommand SetupCommand { get; }
    private string L(string key, params object[] args) => string.Format(_text.Get("GitManager." + key), args);
    public bool Busy => _installing || _working || _pending != null;
    public bool CanRefresh => !_installing && !_working;
    public bool Ready => _git != null;
    public bool CanInstall => _checked && !Busy && !Ready && _error == null;
    public bool CanUseSetup => CanInstall && _showFallback && _installer.HasWinGet;
    public string InstallText => L(_installer.HasWinGet ? "Install" : "Setup");
    public string GitTitle => _installing ? L("Installing") : _git != null ? "Git " + _git.Version :
        Busy || !_checked ? L("Detecting") : L(_error == null ? "NotFound" : "Failed");
    public string? GitPath => _git?.Path;
    public string Lfs => L(_git?.HasLfs == true ? "Detected" : "NotDetected");
    public string Manager => L(_git?.HasManager == true ? "Detected" : "NotDetected");
    public string ProjectName => _project.Kind == ProjectKind.None ? L("NoProject") : _project.Name;
    public string? ProjectPath => _project.Folder;
    public string? ProjectLabel => CompactPath(ProjectPath);
    public string? RepoLabel => CompactPath(RepoPath);
    public bool ShowRepoPath => _repository?.Kind == RepoKind.Nested;
    internal static string? CompactPath(string? path)
    {
        if (path == null || path.Length <= 33) return path;
        var end = Path.TrimEndingDirectorySeparator(path);
        var root = Path.GetPathRoot(end) ?? "";
        var tail = end[Math.Max(root.Length, end.Length - 27)..];
        var separator = tail.IndexOf(Path.DirectorySeparatorChar);
        return separator >= 0 ? root + "…" + tail[separator..] : root + "…" + tail;
    }
    public bool HasProject => _project.Kind == ProjectKind.Folder;
    public bool HasRepo => _repository?.Root != null;
    public string? RepoPath => _repository?.Root;
    public string Branch => _changes?.Branch == "(detached)" ? L("Detached") : _changes?.Branch ?? _repository?.Branch ?? L("Detached");
    public string Revision => _changes is { } status
        ? status.Initial ? L("Unborn") : status.Head[..Math.Min(status.Head.Length, 10)]
        : _repository?.Commit ?? L("Unborn");
    public string RemoteInfo => _repository?.Remotes is > 0 and var n
        ? _changes?.Upstream is string tracking && _changes.Branch != "(detached)"
            ? _remoteSession.NeedsFetch(_repository.Root!, tracking) ? L("RefreshRemote") :
                tracking + "    " + RemoteModel.FormatCounts(_changes, _text)
            : L("Remotes", n)
        : L("Local");
    public string Hint => _project.Kind switch
    {
        ProjectKind.None => L("Open"),
        ProjectKind.Pack => L("Pack"),
        ProjectKind.ReadOnly => L("ReadOnly"),
        ProjectKind.Missing => L("Missing"),
        _ when _repository == null => Busy ? L("Detecting") : L("NeedGit"),
        _ => L(_repository.Kind.ToString())
    };
    public string Warning
    {
        get
        {
            var lines = new List<string>();
            if (_installError != null && !Ready) lines.Add(_installError);
            if (_error != null) lines.Add(_error);
            if (_operationError != null) lines.Add(_operationError);
            if (_changes?.Blocked == true) lines.Add(L(_changes.OtherOperation ? "Conflict" : "ResolveFirst"));
            if (Work.Any(x => x.FolderEntry) || Staged.Any(x => x.FolderEntry)) lines.Add(L("Embedded"));
            if (_git != null && _settings.PreferredGit.Length > 0 &&
                !_settings.PreferredGit.Equals(_git.Path, StringComparison.OrdinalIgnoreCase)) lines.Add(L("Fallback"));
            if (_unsaved) lines.Add(L("Unsaved"));
            if (!_project.GitExcluded) lines.Add(L("Exclusions"));
            if (_project.MetadataCount > 0) lines.Add(L("Metadata", _project.MetadataCount));
            if (PendingLfs > 0) lines.Add(L("MissingAssets", PendingLfs));
            return string.Join("\n", lines);
        }
    }
    public bool HasWarning => Warning.Length > 0;
    public int PendingLfs { get; private set; }

    public void Start()
    {
        if (_started || _disposed) return;
        _started = true;
        _settings.PropertyChanged += SettingsChanged;
        _events.Register<PackFileContainerSetAsMainEditableEvent>(this, _ => Queue(true));
        _events.Register<PackFileContainerManipulationEvent>(this, _ => Queue(false));
        _events.Register<PackFileContainerSavedEvent>(this, _ => Queue(false));
        Refresh();
    }

    private void SettingsChanged(object? sender, PropertyChangedEventArgs e) => Queue(true);

    private void Queue(bool immediate)
    {
        if (!_ui.CheckAccess()) { _ui.BeginInvoke(() => Queue(immediate)); return; }
        if (_disposed || _installing || _confirming || _working) return;
        _delay.Stop();
        if (immediate) Refresh();
        else _delay.Start();
    }

    private void OnDelay(object? sender, EventArgs e) => Refresh();
    public void Refresh()
    {
        if (!Busy) _operationError = _notice = null;
        _ = RefreshAsync();
    }

    public void UpdateEditorState()
    {
        if (_disposed || !_started) return;
        var unsaved = _editors.HasUnsavedChanges();
        if (_unsaved == unsaved) return;
        _unsaved = unsaved;
        OnPropertyChanged(nameof(HasWarning));
        OnPropertyChanged(nameof(Warning));
        OnPropertyChanged(nameof(CanExcludeMetadata));
    }

    internal async Task RefreshAsync()
    {
        if (_disposed || _installing || _confirming || _working) return;
        _delay.Stop();
        _pending?.Cancel();
        using var pending = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _pending = pending;
        var token = pending.Token;
        _error = null;
        try
        {
            var current = Project.Capture(_packs.GetEditablePack());
            if (current.Folder != _project.Folder || current.ProjectFile != _project.ProjectFile)
            {
                _repository = null;
                ResetLocal(current.Folder);
            }
            _project = current;
            PendingLfs = 0;
            _unsaved = _editors.HasUnsavedChanges();
            var preferred = _settings.PreferredGit;
            OnPropertyChanged(string.Empty);
            var git = await Task.Run(() => _discovery.Find(preferred, token), token);
            token.ThrowIfCancellationRequested();
            _git = git;
            _checked = true;
            if (git != null) { _installError = null; _showFallback = false; }
            var repository = git != null && current.Folder is string folder
                ? await Task.Run(() => _probe.Inspect(git.Path, folder, token), token) : null;
            token.ThrowIfCancellationRequested();
            _repository = repository;
            var local = repository?.Root is { } root ? new LocalGit(_probe.Process, git!.Path, current.Folder!, root) { ProjectFile = current.ProjectFile! } : null;
            var changes = local == null ? null : await Task.Run(() => local.Status(token), token);
            int? missing = null;
            if (local != null && repository?.Kind == RepoKind.Root && git!.HasLfs &&
                File.Exists(Path.Combine(local.Root, ".gitattributes")))
                missing = await Task.Run(() => new RemoteGit(_probe.Process, git.Path, local.Root).PendingAssets(token), token);
            token.ThrowIfCancellationRequested();
            PendingLfs = missing ?? 0;
            if (_local?.Root != local?.Root && _local != null) ResetLocal(current.Folder);
            _local = local;
            SetChanges(changes);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (token.IsCancellationRequested) return;
            _checked = true;
            _repository = null;
            SetChanges(null);
            _author = null;
            _local = null;
            _error = Problem(ex);
        }
        finally
        {
            if (_pending == pending)
            {
                _pending = null;
                if (!_disposed) OnPropertyChanged(string.Empty);
            }
        }
    }

    private async Task Install(bool website)
    {
        if (_disposed || _confirming || !CanInstall) return;
        var winget = !website && _installer.HasWinGet;
        _confirming = true;
        _delay.Stop();
        try
        {
            var prompt = winget ? L("Consent") : L("ConsentSetup", GitInstaller.DownloadUrl);
            if (_dialogs.ShowYesNoBox(prompt, L("Title")) != ShowMessageBoxResult.OK) return;
        }
        finally { _confirming = false; }
        if (_disposed || !CanInstall) return;
        if (!winget)
        {
            try
            {
                _installer.OpenDownloadPage();
                _installError = L("ManualSetup");
            }
            catch (Exception) { _installError = L("BrowserError", GitInstaller.DownloadUrl); }
            OnPropertyChanged(string.Empty);
            return;
        }
        _installing = true;
        _installError = null;
        _delay.Stop();
        OnPropertyChanged(string.Empty);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            deadline.CancelAfter(TimeSpan.FromMinutes(15));
            var code = await Task.Run(() => _installer.InstallWithWinGet(deadline.Token));
            _installError = code == 0 ? L("Retry") : L("InstallFailed", $"0x{code:X8}");
        }
        catch (OperationCanceledException) { _installError = L("TimedOut"); }
        catch (Exception) { _installError = L("SetupError"); }
        finally
        {
            _installing = false;
            _showFallback = true;
            if (!_disposed) await RefreshAsync();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _delay.Stop();
        _delay.Tick -= OnDelay;
        _settings.PropertyChanged -= SettingsChanged;
        _events.UnRegister(this);
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}

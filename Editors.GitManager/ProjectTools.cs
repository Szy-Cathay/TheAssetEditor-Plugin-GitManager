using Microsoft.Win32;

namespace Editors.GitManager;

internal sealed partial class RemoteModel
{
    private readonly IGitProcess _runner;
    private readonly Action<string>? _openClone;

    public bool HasGit => _git != null;
    public string HeaderPath => Cloning && !Root ? "github.com" : Folder;
    public bool Cloning => _page == "clone";
    public bool Creating => _page == "newRepo";
    public bool LargeFiles => _page == "lfs";
    public bool CloneForm => Cloning && Copy == null;
    public bool CloneDone => Cloning && Copy != null;
    public bool HasLfs => _git?.HasLfs == true;
    public bool NoLfs => !HasLfs;
    public string SourceUrl { get; set; } = "";
    private string _parent = "";
    public string ParentFolder { get => _parent; set => SetProperty(ref _parent, value); }
    public string NewFolder { get; set; } = "";
    public CloneResult? Copy { get; private set; }
    private ProjectChoice? _choice;
    public ProjectChoice? Choice
    {
        get => _choice;
        set
        {
            if (value == null || Copy?.Projects.Contains(value) != true || !SetProperty(ref _choice, value)) return;
            OnPropertyChanged(nameof(CanOpenCopy));
            OnPropertyChanged(nameof(CopyHint));
        }
    }
    public bool CanOpenCopy => CloneDone && Choice?.Compatible == true && Copy?.Pointers == false && _openClone != null;
    public bool CanHydrate => CloneDone && HasLfs && Copy?.Pointers == true;
    public string CopyHint => L(Copy?.Pointers == true ? HasLfs ? "GetAssets" : "MissingLfs" :
        Choice == null ? "NoProjectFiles" : Choice.Compatible ? "CheckOutput" : "NewerFormat");
    public string RepositoryName { get; set; } = "";
    public bool PublicRepo { get; set; }
    public bool LinkCreated { get; set; }
    public string RepoAlias { get; set; } = "origin";
    public string CreatedUrl { get; private set; } = "";
    public bool HasCreated => CreatedUrl.Length != 0;
    public LfsState? Assets { get; private set; }
    public bool LfsActive => Assets?.Installed == true;
    public bool NeedEnable => HasLfs && !LfsActive;
    public bool CanDownload => Manageable && Assets?.Files.Any(f => !f.Ready) == true;
    public string FileType { get; set; } = "";
    public string Patterns => Assets?.Patterns.Length > 0 ? string.Join("   ", Assets.Patterns) : L("NoPatterns");
    public string FileStats => L("FileStats", Assets?.Files.Length ?? 0, Assets?.Files.Count(f => !f.Ready) ?? 0);
    public string DownloadLabel => Manageable ? L("DownloadFrom", Selected!.Name) : L("DownloadLfs");

    private void Browse()
    {
        var dialog = new OpenFolderDialog { Title = L("ParentFolder") };
        if ((Owner == null ? dialog.ShowDialog() : dialog.ShowDialog(Owner)) == true) ParentFolder = dialog.FolderName;
    }

    private async Task CloneNow(CancellationToken token)
    {
        var url = RemoteGit.Canonical(SourceUrl.Trim()) ?? throw new GitProblem("InvalidRemoteUrl");
        var name = string.IsNullOrWhiteSpace(NewFolder) ? url[(url.LastIndexOf('/') + 1)..^4] : NewFolder.Trim();
        var parent = ParentFolder.Trim();
        var path = CloneProject.Destination(parent, name);
        if (!_confirm(L("ConfirmClone", url, path))) return;
        Copy = await new CloneProject(_runner, _git!.Path).Clone(url, parent, name, token);
        _choice = Copy.Projects.FirstOrDefault(x => x.Compatible) ?? Copy.Projects.FirstOrDefault();
        _result = L("Cloned");
    }

    private async Task Hydrate(CancellationToken token)
    {
        var copy = Copy!;
        if (!_confirm(L("ConfirmDownload", copy.Remote.Url!, copy.Folder))) return;
        var git = new RemoteGit(_runner, _git!.Path, copy.Folder);
        await git.DownloadLfs(copy.Remote, () => { }, token);
        Copy = await new CloneProject(_runner, _git.Path).Inspect(copy.Folder, copy.Remote, token);
        _choice = Copy.Projects.FirstOrDefault(x => x == Choice) ?? Copy.Projects.FirstOrDefault(x => x.Compatible);
        _result = L("LfsDone");
    }

    private void OpenCopy()
    {
        try
        {
            if (_unsaved?.Invoke() == true) throw new GitProblem("SaveFirst");
            var path = CloneProject.SafeFile(Copy!, Choice!);
            var output = CloneProject.OutputPath(path);
            if (!_confirm(L("ConfirmOpen", path, string.IsNullOrEmpty(output) ? "—" : output))) return;
            if (CloneProject.SafeFile(Copy!, Choice!) != path || CloneProject.OutputPath(path) != output)
                throw new GitProblem("Stale");
            _openClone!(path);
            _result = L("Opened");
            Owner?.Dispatcher.InvokeAsync(() => Owner.Close());
        }
        catch (GitProblem) { throw; }
        catch (Exception) { throw new GitProblem("OpenFailed"); }
    }

    private async Task CreateRepo(CancellationToken token)
    {
        var alias = RepoAlias.Trim();
        var name = RepositoryName.Trim();
        var link = Root && LinkCreated;
        var publish = PublicRepo;
        var cli = _cli!.Path;
        GitHubTools.RepositoryUrl("example", name);
        if (link && !RemoteGit.ValidName(alias)) throw new GitProblem("InvalidRemoteName");
        if (!_confirm(L("CliCheckConsent"))) return;
        var account = await _tools.CliAccount(cli, false, token);
        _cliAccount = account;
        var url = GitHubTools.RepositoryUrl(account, name);
        if (link)
        {
            _guard();
            await _remote!.ValidateNew(alias, url, token);
        }
        var consent = L(publish ? "ConfirmPublic" : "ConfirmPrivate", account, name);
        if (link) consent += "\n" + L("LinkTo", alias, Folder);
        if (!_confirm(consent)) return;
        if (link) _guard();
        await _tools.CreateRepository(cli, account, name, publish, token);
        CreatedUrl = url;
        RepositoryName = "";
        PublicRepo = false;
        _result = L("Created", url);
        if (!link) return;
        try
        {
            _guard();
            await _remote!.Execute(RemoteAction.Add, new(alias, null), url, token);
            await Reload(alias, token);
            _page = "list";
        }
        catch (Exception) { throw new GitProblem("LinkFailed"); }
    }

    private async Task ReadLfs(CancellationToken token)
    {
        _guard();
        Assets = null;
        if (HasLfs) Assets = await _remote!.LfsInfo(token);
    }

    private async Task LfsAction(string action, CancellationToken token)
    {
        if (Assets == null) throw new GitProblem("LfsReadFailed");
        CheckProject(true);
        try
        {
            if (action == "Download")
            {
                if (!CanDownload) return;
                var endpoint = Selected!.Endpoint;
                if (!_confirm(L("ConfirmDownload", endpoint.Url!, Folder))) return;
                await _remote!.DownloadLfs(endpoint, () => CheckProject(true), token);
                _result = L("LfsDone");
                return;
            }
            var pattern = action == "EnableLfs" ? null : RemoteGit.LfsPattern(FileType);
            if (!_confirm(L("Confirm" + action, pattern ?? "") + "\n\n" + Folder)) return;
            CheckProject(true);
            await _remote!.ConfigureLfs(Assets, pattern, action == "UntrackType", token);
            _result = L(pattern == null ? "LfsEnabled" : "RulesChanged");
        }
        finally
        {
            if (!_disposed)
            {
                await ReadLfs(_life.Token);
                await Reload(Selected?.Name, _life.Token);
            }
        }
    }
}

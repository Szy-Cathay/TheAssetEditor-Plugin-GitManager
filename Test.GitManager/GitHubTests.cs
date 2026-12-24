using Editors.GitManager;
using Shared.Core.Services;

namespace Test.GitManager;

[TestFixture]
public class GitHubTests
{
    private sealed class Tools : IGitHubTools
    {
        public int Detects, Actions;
        public bool HasWinGet { get; set; } = true;
        public bool Installed, Failed;
        public bool WaitForCancel;
        public Task<CliInstallation?> Detect(CancellationToken token)
        {
            Detects++;
            return Task.FromResult(Installed ? new CliInstallation("gh.exe", "2.0.0") : null);
        }
        public Task Install(CancellationToken token)
        {
            Actions++;
            if (Failed) throw new IOException("fake-private-value");
            Installed = true;
            return Task.CompletedTask;
        }
        public void Website() => Actions++;
        public Task CreateRepository(string cli, string account, string name, bool isPublic, CancellationToken token)
        {
            Actions++;
            return Task.CompletedTask;
        }
        public async Task<string> GitAccounts(string git, bool login, CancellationToken token)
        {
            Actions++;
            if (WaitForCancel) await Task.Delay(Timeout.Infinite, token);
            return "git-user";
        }
        public Task<string> CliAccount(string cli, bool login, CancellationToken token)
        {
            Actions++;
            return Task.FromResult("cli-user");
        }
    }

    private static RemoteModel Model(Tools tools, bool confirm) => new(new("git.exe", "2.55", false, true),
        null, null, new(), tools, new LocalizationManager(), () => Assert.Fail(), _ => confirm, default);

    [Test]
    public async Task OfflineStartAndDeclinedLoginNeverContactServices()
    {
        var tools = new Tools();
        using var model = Model(tools, false);
        await model.Start();
        Assert.That(model.Account && model.CanInstall && !model.HasRepo, Is.True);
        foreach (var action in new[] { "InstallCli", "Website", "GitLogin", "Fetch", "Refresh" })
            await model.Execute(action);
        tools.Installed = true;
        await model.Start();
        await model.Execute("CliCheck");
        await model.Execute("CliLogin");
        Assert.That(tools.Actions, Is.Zero);
        Assert.That(model.HasCli && model.Idle, Is.True);
    }

    [Test]
    public async Task InstallationRedetectsAndAccountsStaySeparate()
    {
        var tools = new Tools { Failed = true };
        using var model = Model(tools, true);
        await model.Start();
        await model.Execute("InstallCli");
        Assert.That(model.Error && model.NoCli, Is.True);
        Assert.That(model.Feedback, Does.Not.Contain("fake-private-value"));
        Assert.That(tools.Actions, Is.EqualTo(1));
        await model.Execute("Website");
        tools.Failed = false;
        await model.Execute("InstallCli");
        Assert.That(model.HasCli && !model.Error, Is.True);
        Assert.That(tools.Detects, Is.EqualTo(2));
        await model.Execute("GitLogin");
        await model.Execute("CliLogin");
        Assert.That(tools.Actions, Is.EqualTo(5));
        Assert.That(model.AccountNote, Does.Contain("DifferentAccounts"));
    }

    [Test]
    public async Task PendingLoginCanBeCancelledAndCannotBeStartedTwice()
    {
        var tools = new Tools { WaitForCancel = true };
        using var view = Model(tools, true);
        var login = view.Execute("GitLogin");
        Assert.That(view.Busy && view.CanCancel && !view.CanClose, Is.True);
        await view.Execute("GitLogin");
        view.CancelCommand.Execute(null);
        await login;
        Assert.That(view.Idle && view.CanClose && view.Error, Is.True);
        Assert.That(tools.Actions, Is.EqualTo(1));
    }

    [Test]
    public void InstallAndBrowserCommandsUseFixedTargets()
    {
        var cmd = GitInstaller.WingetCommand(true);
        Assert.That(cmd.ArgumentList.Take(6), Is.EqualTo(new[] { "install", "--id", "GitHub.cli", "--exact", "--source", "winget" }));
        Assert.That(cmd.CreateNoWindow && !cmd.UseShellExecute, Is.True);
        Assert.That(GitHubTools.Download, Is.EqualTo("https://cli.github.com/"));
        var login = GitHubTools.CliLogin("gh.exe");
        Assert.That(login.ArgumentList, Is.EqualTo(new[] { "auth", "login", "--web", "--hostname", "github.com", "--git-protocol", "https" }));
        Assert.That(login.RedirectStandardInput || login.RedirectStandardError || login.RedirectStandardOutput, Is.False);
    }

    private sealed class AccountCommands : IGitProcess
    {
        public Task<CommandResult> Run(string exe, string? dir, CancellationToken token, GitRequest request)
        {
            Assert.That(request.Network, Is.True);
            Assert.That(request.Arguments, Is.EqualTo(exe == "gh.exe"
                ? new[] { "api", "--hostname", "github.com", "user", "--jq", ".login" }
                : new[] { "credential-manager", "github", "login", "--browser", "--url", "https://github.com" }));
            return Task.FromResult(new CommandResult(0, "example-user", ""));
        }
        public Task<CommandResult> Read(string exe, string? dir, CancellationToken token, params string[] args)
        {
            Assert.That(args, Is.EqualTo(new[] { "credential-manager", "github", "list", "--url", "https://github.com", "--no-ui" }));
            return Task.FromResult(new CommandResult(0, "user-name\nspurious://fake-private-value", ""));
        }
    }

    [Test]
    public async Task CheckRequestsOnlyLoginAndNeverReturnsRawToolErrors()
    {
        var tool = new GitHubTools(new AccountCommands());
        Assert.That(await tool.CliAccount("gh.exe", false, default), Is.EqualTo("example-user"));
        var error = Assert.ThrowsAsync<GitProblem>(() => tool.GitAccounts("git.exe", true, default));
        Assert.That(error!.Message, Does.Not.Contain("fake-private-value"));
        Assert.That(RemoteGit.FetchError("fatal: Authentication failed for fake-private-value"), Is.EqualTo("RemoteDenied"));
        Assert.That(RemoteGit.FetchError("Could not resolve host"), Is.EqualTo("RemoteNetwork"));
    }
}

using Editors.GitManager;
using Moq;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;
#if AE_PROJECT_FILE
using Shared.Core.Editors;
#else
using Shared.Core.ToolCreation;
#endif
using System.Text.Json;

namespace Test.GitManager;

public class InstallTests
{
    [Test]
    public void ManualSetupUsesTheOfficialGitPage() =>
        Assert.That(GitInstaller.DownloadUrl, Is.EqualTo("https://git-scm.com/install/windows"));

    [Test]
    public void WingetHasAnExactPackageAndSource()
    {
        var cmd = GitInstaller.WingetCommand();
        Assert.That(cmd.FileName, Does.EndWith(@"\Microsoft\WindowsApps\winget.exe"));
        Assert.That(cmd.ArgumentList.Take(6), Is.EqualTo(new[] { "install", "--id", "Git.Git", "--exact", "--source", "winget" }));
        Assert.That(cmd.UseShellExecute, Is.False);
        Assert.That(cmd.CreateNoWindow, Is.True);
    }

    private sealed class Machine(bool hasWinGet) : IGitInstaller, IGitDiscovery
    {
        public bool HasWinGet => hasWinGet;
        public int WingetCalls, PageOpens;
        public bool BrowserUnavailable;
        public int Code;
        public bool Available;
        public void OpenDownloadPage()
        {
            PageOpens++;
            if (BrowserUnavailable) throw new IOException();
        }
        public Task<int> InstallWithWinGet(CancellationToken token)
        {
            WingetCalls++;
            Available = Code == 0;
            return Task.FromResult(Code);
        }
        public Task<GitInstallation?> Find(string preferred, CancellationToken token) =>
            Task.FromResult<GitInstallation?>(Available ? new(@"D:\Test\git.exe", "2.55.0", true, true) : null);
    }

    private static GitPanelModel Model(Machine machine, ShowMessageBoxResult answer)
    {
        var dialogs = new Mock<IMessageDialogs>();
        dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(answer);
        return new(new Mock<IPackFileService>().Object, new Mock<IEditorManager>().Object, new Mock<IGlobalEventHub>().Object,
            new GitSettings(), new LocalizationManager(), dialogs.Object, machine, new ProjectProbe(new GitProcess()), machine);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OnlyInstallOnRequestAndRedetect(bool winget)
    {
        var machine = new Machine(winget);
        using var panel = Model(machine, ShowMessageBoxResult.OK);
        await panel.RefreshAsync();
        Assert.That((machine.WingetCalls, machine.PageOpens), Is.EqualTo((0, 0)));
        Assert.That(panel.CanInstall, Is.True);
        await panel.InstallCommand.ExecuteAsync(null);
        var expected = winget ? (1, 0) : (0, 1);
        Assert.That((machine.WingetCalls, machine.PageOpens), Is.EqualTo(expected));
        if (!winget)
        {
            Assert.That(panel.Ready || panel.Busy, Is.False);
            Assert.That(panel.CanRefresh && panel.HasWarning, Is.True);
            machine.Available = true; // The user completed setup outside AE.
            await panel.RefreshAsync();
        }
        Assert.That(panel.Ready, Is.True);
        Assert.That(panel.CanInstall, Is.False);
        await panel.InstallCommand.ExecuteAsync(null);
        Assert.That((machine.WingetCalls, machine.PageOpens), Is.EqualTo(expected));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task DeclineNeverExecutesSetup(bool winget)
    {
        var machine = new Machine(winget);
        using var panel = Model(machine, ShowMessageBoxResult.Cancel);
        await panel.RefreshAsync();
        await panel.InstallCommand.ExecuteAsync(null);
        Assert.That((machine.WingetCalls, machine.PageOpens), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task BrowserErrorLeavesManualInstallAvailable()
    {
        var machine = new Machine(false) { BrowserUnavailable = true };
        using var panel = Model(machine, ShowMessageBoxResult.OK);
        await panel.RefreshAsync();
        await panel.InstallCommand.ExecuteAsync(null);
        Assert.That((machine.WingetCalls, machine.PageOpens), Is.EqualTo((0, 1)));
        Assert.That(panel.CanInstall && panel.HasWarning && panel.CanRefresh, Is.True);
    }

    [Test]
    public async Task FailedWinGetOffersSeparateSetupWithoutAutomaticRelaunch()
    {
        var machine = new Machine(true) { Code = -1 };
        using var panel = Model(machine, ShowMessageBoxResult.OK);
        await panel.RefreshAsync();
        await panel.InstallCommand.ExecuteAsync(null);
        Assert.That((machine.WingetCalls, machine.PageOpens), Is.EqualTo((1, 0)));
        Assert.That(panel.HasWarning && panel.CanUseSetup, Is.True);
        await panel.SetupCommand.ExecuteAsync(null);
        Assert.That((machine.WingetCalls, machine.PageOpens), Is.EqualTo((1, 1)));
        Assert.That(panel.Ready || panel.Busy, Is.False);
        machine.Available = true;
        await panel.RefreshAsync();
        Assert.That(panel.HasWarning || panel.CanInstall || panel.Busy, Is.False);
    }

    [Test]
    public void LanguagesHaveTheSameKeysAndPlaceholders()
    {
        var resources = new LanguageResources("git-manager", typeof(GitManagerPlugin).Assembly);
        Dictionary<string, string> Strings(string lang)
        {
            using var stream = resources.Open(lang)!;
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        }
        var english = Strings("en");
        foreach (var language in new[] { "en", "cn", "fr", "ru" })
        {
            var translated = Strings(language);
            Assert.That(translated.Keys, Is.EquivalentTo(english.Keys));
            foreach (var (key, text) in translated)
            {
                Assert.That(text, Is.Not.Empty);
                var formatted = string.Format(text, "FIRST", "SECOND", "THIRD");
                Assert.That(formatted.Contains("FIRST"), Is.EqualTo(english[key].Contains("{0}")), key);
                Assert.That(formatted.Contains("SECOND"), Is.EqualTo(english[key].Contains("{1}")), key);
                Assert.That(formatted.Contains("THIRD"), Is.EqualTo(english[key].Contains("{2}")), key);
            }
        }
    }
}

using System.Diagnostics;

namespace Editors.GitManager;

internal interface IGitInstaller
{
    bool HasWinGet { get; }
    Task<int> InstallWithWinGet(CancellationToken token);
    void OpenDownloadPage();
}

internal sealed class GitInstaller : IGitInstaller
{
    internal const string DownloadUrl = "https://git-scm.com/install/windows";
    private static readonly string Winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Microsoft", "WindowsApps", "winget.exe");
    public bool HasWinGet => File.Exists(Winget);

    internal static ProcessStartInfo WingetCommand(bool cli = false)
    {
        var info = new ProcessStartInfo(Winget) { UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = Environment.SystemDirectory };
        foreach (var arg in new[] { "install", "--id", cli ? "GitHub.cli" : "Git.Git", "--exact", "--source", "winget",
                    "--disable-interactivity", "--accept-package-agreements", "--accept-source-agreements" })
            info.ArgumentList.Add(arg);
        return info;
    }

    public void OpenDownloadPage()
    {
        // The default browser handles the page. Git Manager never fetches or launches an installer.
        using var browser = Process.Start(new ProcessStartInfo(DownloadUrl) { UseShellExecute = true });
    }

    public Task<int> InstallWithWinGet(CancellationToken token) => RunWinGet(false, token);

    internal static async Task<int> RunWinGet(bool cli, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var process = Process.Start(WingetCommand(cli)) ?? throw new IOException();
        // Once Windows has started setup, never terminate it half way through an installation.
        await process.WaitForExitAsync(token);
        return process.ExitCode;
    }
}

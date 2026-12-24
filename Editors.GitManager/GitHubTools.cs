using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Editors.GitManager;

internal record CliInstallation(string Path, string Version);

internal interface IGitHubTools
{
    bool HasWinGet { get; }
    Task<CliInstallation?> Detect(CancellationToken token);
    Task Install(CancellationToken token);
    void Website();
    Task<string> GitAccounts(string git, bool login, CancellationToken token);
    Task<string> CliAccount(string cli, bool login, CancellationToken token);
    Task CreateRepository(string cli, string account, string name, bool isPublic, CancellationToken token);
}

internal sealed class GitHubTools(IGitProcess process) : IGitHubTools
{
    public const string Download = "https://cli.github.com/";
    public bool HasWinGet => new GitInstaller().HasWinGet;

    public Task<CliInstallation?> Detect(CancellationToken token) => Detect(Candidates(), token);

    private static IEnumerable<string> Candidates()
    {
        foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs") })
            yield return Path.Combine(root, "GitHub CLI", "gh.exe");
        foreach (var file in GitDiscovery.OnPath("gh.exe")) yield return file;
    }

    internal async Task<CliInstallation?> Detect(IEnumerable<string> candidates, CancellationToken token)
    {
        foreach (var path in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || !File.Exists(path) ||
                !Path.GetFileName(path).Equals("gh.exe", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var r = await process.Read(path, null, token, "--version");
                var match = Regex.Match(r.Output, @"\Agh version (\d+\.\d+\.\d+)\b");
                if (r.Code == 0 && match.Success) return new(Path.GetFullPath(path), match.Groups[1].Value);
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or TimeoutException or UnauthorizedAccessException) { }
        }
        return null;
    }

    public async Task Install(CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(15));
        if (await GitInstaller.RunWinGet(true, deadline.Token) != 0) throw new GitProblem("CliSetupFailed");
    }

    public void Website()
    {
        using var browser = Process.Start(new ProcessStartInfo(Download) { UseShellExecute = true });
    }

    private static bool AccountName(string name) => Regex.IsMatch(name, @"\A[a-zA-Z0-9][a-zA-Z0-9_-]{0,99}\z");

    // The system helper owns the OAuth flow. Never use credential fill/get, gh auth token,
    // a shell script, or a plugin-managed credential store.
    public async Task<string> GitAccounts(string git, bool login, CancellationToken token)
    {
        if (login)
        {
            var result = await process.Run(git, null, token,
                new(["credential-manager", "github", "login", "--browser", "--url", "https://github.com"], Network: true));
            if (result.Code != 0) throw new GitProblem("LoginFailed");
        }
        var list = await process.Read(git, null, token, "credential-manager", "github", "list", "--url", "https://github.com", "--no-ui");
        if (list.Code != 0 || list.Truncated) throw new GitProblem("AccountCheckFailed");
        var names = list.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (names.Any(n => !AccountName(n))) throw new GitProblem("AccountCheckFailed");
        return string.Join(", ", names);
    }

    // gh may ask for device confirmation or whether to integrate with Git. Keep that
    // interaction entirely in gh's own terminal, only after the user requests it.
    internal static ProcessStartInfo CliLogin(string path)
    {
        var info = new ProcessStartInfo(path)
        {
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = false, CreateNoWindow = false,
            ArgumentList = { "auth", "login", "--web", "--hostname", "github.com", "--git-protocol", "https" }
        };
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)
            || k.StartsWith("GH_", StringComparison.OrdinalIgnoreCase) || k.Equals("GITHUB_TOKEN", StringComparison.OrdinalIgnoreCase)).ToList())
            info.Environment.Remove(key);
        info.Environment["GH_NO_UPDATE_NOTIFIER"] = "1";
        return info;
    }

    public async Task<string> CliAccount(string cli, bool login, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (login)
        {
            using var prompt = Process.Start(CliLogin(cli)) ?? throw new GitProblem("LoginFailed");
            await prompt.WaitForExitAsync(token);
            if (prompt.ExitCode != 0) throw new GitProblem("LoginFailed");
        }
        var result = await process.Run(cli, null, token,
            new(["api", "--hostname", "github.com", "user", "--jq", ".login"], Limit: 128, Network: true));
        if (result.Code != 0 || result.Truncated || !AccountName(result.Output)) throw new GitProblem("AccountCheckFailed");
        return result.Output;
    }

    internal static string RepositoryUrl(string account, string name)
    {
        var url = RemoteGit.Canonical($"https://github.com/{account}/{name}");
        if (!AccountName(account) || url == null || !Regex.IsMatch(name, @"\A[A-Za-z0-9_.-]{1,100}\z")
            || name.EndsWith(".git", StringComparison.OrdinalIgnoreCase) || name.EndsWith('.'))
            throw new GitProblem("InvalidRepoName");
        return url;
    }

    public async Task CreateRepository(string cli, string account, string name, bool isPublic, CancellationToken token)
    {
        var url = RepositoryUrl(account, name);
        if (await CliAccount(cli, false, token) != account) throw new GitProblem("AccountChanged");
        // Create an empty personal repository. No source folder, auto-init, remote mutation or implicit push.
        var input = JsonSerializer.Serialize(new { name, @private = !isPublic, auto_init = false });
        try
        {
            var r = await process.Run(cli, null, token, new(["api", "--hostname", "github.com", "--method", "POST",
                "user/repos", "--input", "-", "--jq", "[.clone_url, .private] | @tsv"], input, Network: true, Limit: 512));
            if (r.Code != 0 && (r.Error.Contains("HTTP 422") || r.Error.Contains("HTTP 403")))
                throw new GitProblem("CreateRejected");
            if (r.Code != 0 || r.Truncated || r.Output.Split('\t') is not [var actual, var visibility]
                || !url.Equals(actual, StringComparison.OrdinalIgnoreCase) || visibility != (isPublic ? "false" : "true"))
                throw new GitProblem("CreationUnknown");
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or OperationCanceledException)
        {
            throw new GitProblem("CreationUnknown");
        }
    }
}

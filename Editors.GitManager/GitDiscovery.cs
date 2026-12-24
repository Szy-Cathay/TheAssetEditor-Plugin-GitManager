using System.ComponentModel;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Editors.GitManager;

internal sealed record GitInstallation(string Path, string Version, bool HasLfs, bool HasManager);

internal interface IGitDiscovery
{
    Task<GitInstallation?> Find(string preferred, CancellationToken token);
}

internal sealed class GitDiscovery(IGitProcess process) : IGitDiscovery
{
    public Task<GitInstallation?> Find(string preferred, CancellationToken token) =>
        Find(preferred, SystemCandidates(), token);

    internal async Task<GitInstallation?> Find(string preferred, IEnumerable<string> candidates, CancellationToken token)
    {
        // Never try a relative executable (in particular, one in the current project).
        foreach (var item in candidates.Prepend(preferred).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var raw = item.Trim().Trim('"');
                if (!Path.IsPathFullyQualified(raw) || raw.StartsWith(@"\\") ||
                    !string.Equals(Path.GetFileName(raw), "git.exe", StringComparison.OrdinalIgnoreCase)) continue;
                var file = Path.GetFullPath(raw);
                if (!File.Exists(file)) continue;
                var result = await process.Read(file, null, token, "--version");
                var match = Regex.Match(result.Output, @"^git version (\d+\.\d+[\w.\-+]*)\b");
                if (result.Code != 0 || !match.Success) continue;

                var bin = Path.GetDirectoryName(file)!;
                var root = Path.GetDirectoryName(bin) ?? bin;
                bool Has(string name) => new[] { bin, Path.Combine(root, "cmd"), Path.Combine(root, "mingw64", "bin"),
                    Path.Combine(root, "mingw32", "bin"), Path.Combine(root, "clangarm64", "bin") }
                    .Any(dir => File.Exists(Path.Combine(dir, name)));
                return new(file, match.Groups[1].Value, Has("git-lfs.exe"),
                    Has("git-credential-manager.exe") || Has("git-credential-manager-core.exe"));
            }
            catch (Exception e) when (e is Win32Exception or IOException or ArgumentException or UnauthorizedAccessException or TimeoutException)
            {
                // A stale portable installation must not hide the next usable Git.
            }
        }
        return null;
    }

    internal static IEnumerable<string> OnPath(string file)
    {
        foreach (var target in new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
        {
            var value = Environment.GetEnvironmentVariable("PATH", target) ?? "";
            foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                yield return Path.Combine(Environment.ExpandEnvironmentVariables(part.Trim('"')), file);
        }
    }
    private static IEnumerable<string> SystemCandidates()
    {
        foreach (var file in OnPath("git.exe")) yield return file;
        foreach (var key in new[] { @"HKEY_CURRENT_USER\SOFTWARE\GitForWindows", @"HKEY_LOCAL_MACHINE\SOFTWARE\GitForWindows",
                                     @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\GitForWindows" })
        {
            string? directory;
            try { directory = Registry.GetValue(key, "InstallPath", null) as string; }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { continue; }
            if (!string.IsNullOrEmpty(directory)) yield return Path.Combine(directory, "cmd", "git.exe");
        }
        foreach (var dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                   Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                   Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs") })
            yield return Path.Combine(dir, "Git", "cmd", "git.exe");
    }
}

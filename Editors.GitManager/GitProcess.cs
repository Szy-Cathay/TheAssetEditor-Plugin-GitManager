using System.Diagnostics;
using System.Text;

namespace Editors.GitManager;

internal record CommandResult(int Code, string Output, string Error, bool Truncated = false);
internal record GitRequest(string[] Arguments, string? Input = null, bool Write = false, int Limit = 32 * 1024 * 1024,
    bool LiteralPaths = true, bool Network = false, bool SkipSmudge = false)
{
    // cat-file --batch prefixes arbitrary blob data with a byte count. Keep one char per byte.
    public bool ByteOutput { get; init; }
}

internal interface IGitProcess
{
    Task<CommandResult> Read(string executable, string? folder, CancellationToken token, params string[] arguments);
    Task<CommandResult> Run(string executable, string? folder, CancellationToken token, GitRequest request)
        => throw new NotSupportedException();
}

internal sealed class GitProcess : IGitProcess
{
    public Task<CommandResult> Read(string executable, string? folder, CancellationToken token, params string[] arguments)
        => Run(executable, folder, token, new(arguments));

    // Keep draining both pipes even after the display limit. Otherwise a large patch can block Git.
    private static async Task<(string Text, bool Truncated)> Drain(StreamReader reader, int limit, CancellationToken token)
    {
        var buffer = new char[8192];
        var result = new StringBuilder();
        bool clipped = false;
        while (await reader.ReadAsync(buffer.AsMemory(), token) is > 0 and var length)
        {
            var take = Math.Min(length, limit - result.Length);
            result.Append(buffer, 0, take);
            clipped |= take != length;
        }
        return (result.ToString(), clipped);
    }

    public async Task<CommandResult> Run(string executable, string? folder, CancellationToken token, GitRequest request)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(executable)
        {
            CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(executable)!,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = request.ByteOutput ? Encoding.Latin1 : Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)
            || (request.Network || folder == null) && (k.StartsWith("GH_", StringComparison.OrdinalIgnoreCase)
            || k.StartsWith("GCM_TRACE", StringComparison.OrdinalIgnoreCase)
            || k.Equals("GITHUB_TOKEN", StringComparison.OrdinalIgnoreCase))).ToList())
            info.Environment.Remove(key);
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.Environment["GIT_NO_LAZY_FETCH"] = "1";
        if (request.SkipSmudge) info.Environment["GIT_LFS_SKIP_SMUDGE"] = "1";
        info.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        info.Environment["LC_ALL"] = "C";
        if (folder == null || request.Network) info.Environment["GH_NO_UPDATE_NOTIFIER"] = "1";
        if (request.Network)
        {
            info.Environment["GIT_ALLOW_PROTOCOL"] = "https";
            info.Environment["GH_PROMPT_DISABLED"] = "1";
        }
        if (folder != null)
        {
            if (request.LiteralPaths) info.ArgumentList.Add("--literal-pathspecs");
            foreach (var arg in new[] { "--no-pager", "-c", "core.fsmonitor=false", "-c", "core.quotePath=false", "-C", folder })
                info.ArgumentList.Add(arg);
        }
        foreach (var arg in request.Arguments) info.ArgumentList.Add(arg);
        // A tab switch can cancel reads, never kill a Git writer holding the index lock.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(request.Write ? CancellationToken.None : token);
        if (!request.Write) timeout.CancelAfter(request.Network ? TimeSpan.FromMinutes(10) : TimeSpan.FromSeconds(folder == null ? 8 : 60));
        token.ThrowIfCancellationRequested();
        using var process = Process.Start(info) ?? throw new IOException("Cannot start Git");
        try
        {
            var output = Drain(process.StandardOutput, request.Limit, timeout.Token);
            var error = Drain(process.StandardError, 16384, timeout.Token);
            IOException? pipeError = null;
            try
            {
                using var stdin = process.StandardInput;
                if (request.Input != null) await stdin.WriteAsync(request.Input);
            }
            catch (IOException e) { pipeError = e; }
            await process.WaitForExitAsync(timeout.Token);
            var stdout = await output;
            var stderr = await error;
            if (process.ExitCode == 0 && pipeError != null) throw pipeError;
            return new(process.ExitCode, request.ByteOutput ? stdout.Text : stdout.Text.TrimEnd('\n', '\r'), stderr.Text.Trim(), stdout.Truncated);
        }
        catch (OperationCanceledException) when (!request.Write)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("Git");
        }
    }
}

using System.Text.RegularExpressions;

namespace Editors.GitManager;

// Only complete GitHub HTTPS endpoints are actionable. Unsupported URLs (including
// userinfo, query strings and rewritten destinations) never reach a view, prompt or log.
internal sealed record RemoteEndpoint(string Name, string? Url)
{
    public string? Slug => Url?["https://github.com/".Length..^4];
    public bool Supported => Url != null;
}

internal sealed record RemoteBranch(string Name, string Id)
{
    public string Revision => Id[..10];
}

internal enum RemoteAction { Add, Change, Remove, Fetch }

internal sealed partial class RemoteGit(IGitProcess process, string git, string folder)
{
    internal static bool ValidName(string name) => Regex.IsMatch(name, @"\A[A-Za-z0-9_][A-Za-z0-9_.-]{0,63}\z")
        && !name.Contains("..") && !name.EndsWith('.') && !name.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)
        && !name.Equals("HEAD", StringComparison.OrdinalIgnoreCase);

    internal static string? Canonical(string url)
    {
        var m = Regex.Match(url, @"\Ahttps://github\.com/([A-Za-z0-9-]{1,39})/([A-Za-z0-9_.-]{1,104})/?\z",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        var owner = m.Groups[1].Value;
        var name = m.Groups[2].Value;
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (owner.StartsWith('-') || owner.EndsWith('-') || name is "" or "." or ".." || name.Length > 100) return null;
        return $"https://github.com/{owner}/{name}.git";
    }

    private async Task<string> Read(CancellationToken token, params string[] args)
    {
        var r = await process.Read(git, folder, token, args);
        if (r.Code != 0 || r.Truncated) throw new GitProblem("RemoteReadFailed");
        return r.Output;
    }

    private static string Map(string name) => $"+refs/heads/*:refs/remotes/{name}/*";

    private async Task<string?> SafeUrl(string name, CancellationToken token)
    {
        if (!ValidName(name)) return null;
        // -z preserves embedded newlines. Never offer mutation of a mirror, a remote with
        // several push URLs or a custom refspec, which could affect other refs on removal.
        var value = await process.Read(git, folder, token, "config", "-z", "--get-all", $"remote.{name}.url");
        if (value.Code != 0 || value.Truncated || !value.Output.EndsWith('\0')) return null;
        var url = Canonical(value.Output[..^1]);
        if (url == null) return null;
        var specs = await process.Read(git, folder, token, "config", "-z", "--get-all", $"remote.{name}.fetch");
        if (specs.Code != 0 || specs.Output != Map(name) + "\0") return null;
        var special = await process.Read(git, folder, token, "config", "--name-only", "--get-regexp",
            @"^remote\." + Regex.Escape(name) + @"\.(mirror|pushurl|uploadpack|receivepack|promisor|vcs)$");
        if (special.Code != 1) return null;
        foreach (var args in new string[][] { ["remote", "get-url", "--all", name], ["remote", "get-url", "--push", "--all", name] })
        {
            var result = await process.Read(git, folder, token, args);
            if (result.Code != 0 || result.Truncated || Canonical(result.Output) != url) return null;
        }
        return url;
    }

    public async Task<RemoteEndpoint[]> List(CancellationToken token)
    {
        var names = (await Read(token, "remote")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var result = new List<RemoteEndpoint>();
        foreach (var name in names)
            result.Add(new(name, await SafeUrl(name, token)));
        return result.ToArray();
    }

    public async Task<RemoteBranch[]> Branches(RemoteEndpoint remote, CancellationToken token)
    {
        if (!remote.Supported || !ValidName(remote.Name)) return [];
        var prefix = "refs/remotes/" + remote.Name + "/";
        var raw = await Read(token, "for-each-ref", "--format=%(refname)%00%(objectname)%00%(symref)", prefix);
        var rows = new List<RemoteBranch>();
        foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Split('\0') is [var full, var id, ""] && full.StartsWith(prefix, StringComparison.Ordinal)
                && id.Length is 40 or 64) rows.Add(new(full[prefix.Length..], id));
        }
        return rows.ToArray();
    }

    // All mutation requests are bound to the root and endpoint the user approved.
    private async Task<string> Validate(RemoteAction action, RemoteEndpoint seen, string input, CancellationToken token)
    {
        var name = seen.Name;
        if (!ValidName(name)) throw new GitProblem("InvalidRemoteName");
        var root = await Read(token, "rev-parse", "--show-toplevel");
        if (!Path.GetFullPath(root).Equals(Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase))
            throw new GitProblem("RootOnly");
        var names = (await Read(token, "remote")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (action == RemoteAction.Add)
        {
            if (names.Contains(name, StringComparer.OrdinalIgnoreCase)) throw new GitProblem("RemoteExists");
        }
        else if (!seen.Supported || !names.Contains(name) || await SafeUrl(name, token) != seen.Url)
            throw new GitProblem("Stale");

        var url = action is RemoteAction.Add or RemoteAction.Change ? Canonical(input) : seen.Url;
        if (url == null) throw new GitProblem("InvalidRemoteUrl");
        if (action != RemoteAction.Remove)
        {
            // --get-url resolves insteadOf without starting a transport.
            if (await Read(token, "ls-remote", "--get-url", "--", url) != url) throw new GitProblem("RemoteUnsafe");
            // A new URL can have a different push-only rewrite even if fetch is unmodified.
            var rules = await process.Read(git, folder, token, "config", "-z", "--get-regexp", @"^url\..*\.pushinsteadof$");
            if (rules.Code is not (0 or 1) || rules.Truncated || rules.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Any(rule => url.StartsWith(rule[(rule.IndexOf('\n') + 1)..], StringComparison.Ordinal)))
                throw new GitProblem("RemoteUnsafe");
        }
        return url;
    }

    internal Task<string> ValidateNew(string name, string url, CancellationToken token) =>
        Validate(RemoteAction.Add, new(name, null), url, token);

    public async Task Execute(RemoteAction action, RemoteEndpoint seen, string input, CancellationToken token)
    {
        var name = seen.Name;
        var url = await Validate(action, seen, input, token);
        if (action == RemoteAction.Fetch)
        {
            // Never run pull, touch the index, update tags or recurse into other repositories.
            // Only remote-tracking refs are writable. A cancelled transfer is re-read by the caller.
            var r = await process.Run(git, folder, token, new([
                "-c", "http.followRedirects=false", "-c", "fetch.writeCommitGraph=false",
                "fetch", "--atomic", "--no-tags", "--no-recurse-submodules", "--no-write-fetch-head",
                "--no-auto-maintenance", "--prune", "--no-prune-tags", "--refmap=", "--", url, Map(name)
            ], Limit: 4096, Network: true));
            if (r.Code != 0) throw new GitProblem(FetchError(r.Error));
            return;
        }
        string[] args = action switch
        {
            RemoteAction.Add => ["remote", "add", "--", name, url],
            RemoteAction.Change => ["remote", "set-url", "--", name, url],
            RemoteAction.Remove => ["remote", "remove", "--", name],
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
        var write = await process.Run(git, folder, token, new(args, Write: true));
        if (write.Code != 0) throw new GitProblem("RemoteWriteFailed");
    }

    internal static string FetchError(string message)
    {
        bool Has(string text) => message.Contains(text, StringComparison.OrdinalIgnoreCase);
        if (Has("authentication") || Has("could not read Username") || Has("could not read Password") || Has("401") ||
            Has("403") || Has("repository not found") || Has("denied")) return "RemoteDenied";
        if (Has("resolve host") || Has("connect") || Has("timed out") || Has("SSL")) return "RemoteNetwork";
        return "FetchFailed";
    }
}

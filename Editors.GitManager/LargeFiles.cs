using System.Text.Json;
using System.Text.RegularExpressions;

namespace Editors.GitManager;

internal sealed record LfsItem(string Name, long Size, bool Ready)
{
    public string DisplaySize => Size < 1024 ? $"{Size} B" : Size < 1048576 ? $"{Size / 1024d:N1} KiB" : $"{Size / 1048576d:N1} MiB";
}

internal sealed record LfsState(bool Installed, string[] Patterns, LfsItem[] Files, string Attributes);

internal sealed partial class RemoteGit
{
    internal static bool IsPointer(string text) => text.Length <= 1024 && Regex.IsMatch(text,
        @"\Aversion https://git-lfs\.github\.com/spec/v1\r?\n(?:ext-[^\r\n]+\r?\n)*oid sha256:[0-9a-f]{64}\r?\nsize [0-9]+\s*\z",
        RegexOptions.CultureInvariant);

    // Updating a tracked asset often changes only its oid. Inspect actual post-images, including
    // intermediate commits, merge resolutions and blobs restored from older history.
    internal async Task<bool> HasPointerChanges(string revisions, CancellationToken token)
    {
        var raw = await Read(token, "log", "--raw", "--no-abbrev", "--no-renames", "--no-ext-diff",
            "--no-textconv", "--no-show-signature", "--no-notes", "--format=", "-m", "-z", "--diff-filter=AMT", revisions, "--");
        var fields = raw.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length % 2 != 0) throw new GitProblem("AuditFailed");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < fields.Length; i += 2)
        {
            if (fields[i].Split(' ') is not [_, var mode, _, var id, _]) throw new GitProblem("AuditFailed");
            if (!mode.StartsWith("100", StringComparison.Ordinal)) continue;
            CheckObject(id);
            ids.Add(id);
        }
        foreach (var batch in ids.Chunk(4096))
        {
            var sizes = await process.Run(git, folder, token, new(["cat-file","--batch-check"], string.Join('\n', batch) + "\n"));
            var rows = sizes.Output.Split('\n');
            if (sizes.Code != 0 || sizes.Truncated || rows.Length != batch.Length) throw new GitProblem("AuditFailed");
            var small = new List<(string Id, int Size)>();
            for (var i = 0; i < batch.Length; i++)
            {
                if (rows[i].Split(' ') is not [var id, "blob", var length] || id != batch[i] ||
                    !long.TryParse(length, out var n)) throw new GitProblem("AuditFailed");
                if (n is >= 120 and <= 1024) small.Add((id, (int)n));
            }
            if (small.Count == 0) continue;
            var data = await process.Run(git, folder, token, new(["cat-file","--batch"],
                string.Join('\n', small.Select(s => s.Id)) + "\n") { ByteOutput = true });
            if (data.Code != 0 || data.Truncated) throw new GitProblem("AuditFailed");
            var offset = 0;
            foreach (var (id, size) in small)
            {
                var header = $"{id} blob {size}\n";
                if (!data.Output.AsSpan(offset).StartsWith(header, StringComparison.Ordinal)) throw new GitProblem("AuditFailed");
                offset += header.Length;
                if (offset + size >= data.Output.Length || data.Output[offset + size] != '\n') throw new GitProblem("AuditFailed");
                if (IsPointer(data.Output.Substring(offset, size))) return true;
                offset += size + 1;
            }
        }
        return false;
    }

    private string AttributesPath => Path.Combine(folder, ".gitattributes");

    // A failed follow-up check must not turn a completed pull into a failed one.
    internal async Task<int?> PendingAssets(CancellationToken token)
    {
        try { return (await LfsInfo(token)).Files.Count(file => !file.Ready); }
        catch (Exception ex) when (ex is GitProblem or IOException or TimeoutException or JsonException
            or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException or OperationCanceledException)
        { return null; }
    }
    private static bool ValidExtension(string value) => Regex.IsMatch(value, @"\A\*\.[a-zA-Z0-9][a-zA-Z0-9_.-]{0,30}\z")
        && !value.EndsWith('.') && !value.Contains("..") && !value.Equals("*.aeproj", StringComparison.OrdinalIgnoreCase)
        && !value.Equals("*.json", StringComparison.OrdinalIgnoreCase);

    public static string LfsPattern(string input)
    {
        var ext = input.Trim();
        var pattern = ext.StartsWith("*.") ? ext : "*." + ext.TrimStart('.');
        return ValidExtension(pattern) ? pattern : throw new GitProblem("InvalidPattern");
    }

    private async Task CheckRoot(CancellationToken token)
    {
        var actual = await Read(token, "rev-parse", "--show-toplevel");
        if (!Path.GetFullPath(actual).Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), StringComparison.OrdinalIgnoreCase))
            throw new GitProblem("RootOnly");
    }

    private async Task<string> ReadRules(CancellationToken token)
    {
        var info = new FileInfo(AttributesPath);
        if (info.LinkTarget != null || info.Exists && info.Length > 1024 * 1024) throw new GitProblem("CustomRules");
        return info.Exists ? await File.ReadAllTextAsync(info.FullName, token) : "";
    }

    private async Task<string> Hooks(CancellationToken token)
    {
        var root = Path.GetFullPath(await Read(token, "rev-parse", "--path-format=absolute", "--git-common-dir"));
        var hooks = Path.Combine(root, "hooks");
        var configured = Path.GetFullPath(await Read(token, "rev-parse", "--path-format=absolute", "--git-path", "hooks"));
        if (!hooks.Equals(configured, StringComparison.OrdinalIgnoreCase) || new DirectoryInfo(hooks).LinkTarget != null)
            throw new GitProblem("CustomHooks");
        return hooks;
    }

    public async Task<LfsState> LfsInfo(CancellationToken token)
    {
        await CheckRoot(token);
        var attrs = await ReadRules(token);
        var patterns = attrs.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(s => !s.StartsWith('#') && s.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Contains("filter=lfs"))
            .Select(s => s.Split([' ', '\t'], 2)[0]).Distinct().ToArray();
        var path = Path.GetFullPath(await Read(token, "rev-parse", "--path-format=absolute", "--git-path", "hooks/pre-push"));
        var hook = new FileInfo(path);
        var active = hook.Exists && hook.LinkTarget == null && hook.Length < 65536
            && (await File.ReadAllTextAsync(path, token)).Contains("git lfs pre-push", StringComparison.Ordinal);
        var filter = await process.Read(git, folder, token, "config", "--get", "filter.lfs.process");
        var listing = await process.Read(git, folder, token, "lfs", "ls-files", "--json");
        if (listing.Code != 0 || listing.Truncated) throw new GitProblem("LfsReadFailed");
        using var json = JsonDocument.Parse(listing.Output);
        var files = new List<LfsItem>();
        if (json.RootElement.GetProperty("files") is { ValueKind: JsonValueKind.Array } entries)
            foreach (var item in entries.EnumerateArray())
                files.Add(new(item.GetProperty("name").GetString()!, item.GetProperty("size").GetInt64(), item.GetProperty("checkout").GetBoolean()));
        return new(active && filter.Code == 0 && filter.Output.StartsWith("git-lfs filter-process", StringComparison.Ordinal),
            patterns, files.ToArray(), attrs);
    }

    public async Task ConfigureLfs(LfsState seen, string? input, bool remove, CancellationToken token)
    {
        await CheckRoot(token);
        var hooks = await Hooks(token);
        if ((await new LocalGit(process, git, folder, folder).Status(token)).Blocked) throw new GitProblem("Conflict");
        if (input == null)
        {
            // Never replace a custom hook or use a shared global hooks directory.
            foreach (var name in new[] { "pre-push", "post-merge", "post-checkout", "post-commit" })
            {
                var file = new FileInfo(Path.Combine(hooks, name));
                if (file.LinkTarget != null || file.Exists && (file.Length > 65536 ||
                    !(await File.ReadAllTextAsync(file.FullName, token)).Contains("git lfs " + name, StringComparison.Ordinal)))
                    throw new GitProblem("CustomHooks");
            }
            var installed = await process.Run(git, folder, token, new(["lfs", "install", "--local"], Write: true));
            if (installed.Code != 0) throw new GitProblem("LfsSetupFailed");
            return;
        }
        var pattern = LfsPattern(input);
        var current = await LfsInfo(token);
        if (!current.Installed) throw new GitProblem("LfsSetupFailed");
        if (current.Attributes != seen.Attributes) throw new GitProblem("Stale");
        var rules = current.Attributes.Split('\n', StringSplitOptions.TrimEntries)
            .Where(line => line.Split([' ', '\t'], 2)[0] == pattern).ToArray();
        if (remove ? rules.Length != 1 || rules[0] != pattern + " filter=lfs diff=lfs merge=lfs -text" : rules.Length != 0)
            throw new GitProblem("CustomRules");
        var result = await process.Run(git, folder, token, new(["lfs", remove ? "untrack" : "track", pattern], Write: true, LiteralPaths: false));
        if (result.Code != 0) throw new GitProblem("LfsSetupFailed");
    }

    internal async Task CheckLfsEndpoint(CancellationToken token)
    {
        if (File.Exists(Path.Combine(folder, ".lfsconfig"))) throw new GitProblem("CustomLfs");
        var custom = await process.Read(git, folder, token, "config", "--name-only", "--get-regexp",
            @"^(lfs\.(url|pushurl|storage|standalonetransferagent|customtransfer\..*|remote\.autodetect|remote\.searchall)|remote\..*\.lfs(push)?url)$");
        if (custom.Code != 1) throw new GitProblem("CustomLfs");
    }

    private async Task CheckPushLfs(bool hasPointers, CancellationToken token)
    {
        if (!hasPointers) return;
        await CheckLfsEndpoint(token);
        if (!(await LfsInfo(token)).Installed) throw new GitProblem("LfsSetupFailed");
    }

    public async Task DownloadLfs(RemoteEndpoint endpoint, Action guard, CancellationToken token)
    {
        var local = new LocalGit(process, git, folder, folder);
        var seen = await local.Status(token);
        if (seen.Initial || seen.Blocked || seen.Files.Count > 0) throw new GitProblem("CleanPull");
        await Validate(RemoteAction.Fetch, endpoint, "", token);
        await CheckLfsEndpoint(token);
        guard();
        var url = endpoint.Url + "/info/lfs";
        var result = await process.Run(git, folder, token, new(["-c", "lfs.url=" + url, "-c", "lfs.fetchrecentalways=false",
            "-c", "lfs.skipdownloaderrors=false", "lfs", "fetch", "--include=", "--exclude=", endpoint.Name, seen.Head],
            Network: true, Limit: 4096, LiteralPaths: false));
        if (result.Code != 0) throw new GitProblem("LfsDownloadFailed");
        await Validate(RemoteAction.Fetch, endpoint, "", token);
        var status = await local.Status(token);
        if (seen.Snapshot != status.Snapshot || status.Blocked) throw new GitProblem("Stale");
        guard();
        // checkout only uses the local LFS cache. Do not terminate the writer mid-file.
        // LFS uses its own pathspec to locate pointers. Git's literal mode silently matches none.
        var write = await process.Run(git, folder, token, new(["lfs", "checkout"], Write: true, LiteralPaths: false));
        if (write.Code != 0 || (await LfsInfo(token)).Files.Any(f => !f.Ready)) throw new GitProblem("LfsDownloadFailed");
    }
}

namespace Editors.GitManager;

internal enum ChangeArea { Work, Index, Conflict, History }
internal sealed record Change(ChangeArea Area, string Code, string Path, string? Original = null, bool Outside = false, bool FolderEntry = false)
{
    public bool Staged => Area == ChangeArea.Index;
    public bool Actionable => !FolderEntry && Area is ChangeArea.Index or ChangeArea.Work;
    public string Label => Original == null ? Path : Original + " → " + Path;
    public string ShortPath => System.IO.Path.GetFileName(Path);
    public string Directory => Path.Contains('/') ? Path[..Path.LastIndexOf('/')] : "";
    public string Action => Staged ? "−" : "+";
    public IEnumerable<string> Paths()
    {
        yield return Path;
        if (Original != null && Code == "R") yield return Original;
    }
}

internal sealed record ChangeSet(string Snapshot, string Head, string Branch, IReadOnlyList<Change> Files, bool InProgress)
{
    public string? MergeHead { get; init; }
    public string? Upstream { get; init; }
    public (int Ahead, int Behind)? Counts { get; init; }
    public bool OtherOperation => InProgress && MergeHead == null;
    public bool Unmerged => Files.Any(c => c.Area == ChangeArea.Conflict);
    public bool Blocked => InProgress || Unmerged;
    public bool Initial => Head == "(initial)";
    public IEnumerable<Change> Index => Files.Where(c => c.Staged);
    public IEnumerable<Change> Work => Files.Where(c => !c.Staged);

    // Porcelain v2 -z: only split the fixed fields. A rename has a separate NUL-terminated source.
    public static ChangeSet Parse(string data, string prefix, bool inProgress)
    {
        var entries = data.Split('\0');
        if (entries[^1].Length != 0) throw new InvalidDataException();
        string? head = null, branch = null, upstream = null;
        (int, int)? counts = null;
        var files = new List<Change>();
        bool Outside(string path) => !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        for (var i = 0; i < entries.Length - 1; i++)
        {
            var line = entries[i];
            if (line.StartsWith("# "))
            {
                if (line.StartsWith("# branch.oid ")) head = line[13..];
                if (line.StartsWith("# branch.head ")) branch = line[14..];
                if (line.StartsWith("# branch.upstream ")) upstream = line["# branch.upstream ".Length..];
                if (line.StartsWith("# branch.ab ") && line.Split(' ') is [_, _, var plus, var minus]
                    && plus.StartsWith('+') && minus.StartsWith('-') && int.TryParse(plus[1..], out var a)
                    && int.TryParse(minus[1..], out var b) && a >= 0 && b >= 0) counts = (a, b);
                continue;
            }
            if (line.StartsWith("? "))
            {
                // An embedded repository can appear as "? name/" even with --untracked-files=all.
                var directory = line.EndsWith('/');
                var path = ValidPath(directory ? line[2..^1] : line[2..]);
                files.Add(new(ChangeArea.Work, "?", path, null, Outside(path), directory));
                continue;
            }
            var count = line.FirstOrDefault() switch { '1' => 9, '2' => 10, 'u' => 11, _ => throw new InvalidDataException() };
            var fields = line.Split(' ', count);
            if (fields.Length != count || fields[1].Length != 2) throw new InvalidDataException();
            var name = ValidPath(fields[^1]);
            var xy = fields[1];
            if (count == 11)
            {
                files.Add(new(ChangeArea.Conflict, xy, name, null, Outside(name), fields[2].StartsWith('S') || fields[3..6].Contains("160000")));
                continue;
            }
            var old = count == 10 ? ValidPath(entries[++i]) : null;
            void Add(ChangeArea area, char status)
            {
                if (status == '.') return;
                var source = status is 'R' or 'C' ? old : null;
                var gitlink = fields[2].StartsWith('S') || fields[3] == "160000" || fields[4] == "160000";
                files.Add(new(area, status.ToString(), name, source, Outside(name) || (source != null && Outside(source)), gitlink));
            }
            Add(ChangeArea.Index, xy[0]);
            Add(ChangeArea.Work, xy[1]);
        }
        if (head == null || branch == null) throw new InvalidDataException();
        return new(data, head, branch, files, inProgress) { Upstream = upstream, Counts = counts };
    }

    internal static string ValidPath(string path)
    {
        // A directory pathspec could include unseen descendants. Reject malformed or lossy path decoding.
        if (path.Length == 0 || path.Contains('\uFFFD') || path.Contains('\\') || path.Contains(':')
            || path.Split('/').Any(x => x is "" or "." or ".." || x.Equals(".git", StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException();
        return path;
    }
}

internal sealed record CommitItem(string Id, string Author, string Date, string Subject)
{
    public string ShortId => Id[..Math.Min(10, Id.Length)];
    public string Byline => $"{ShortId}   {Author}   {Date}";
}

internal sealed record Patch(string Text, bool Truncated, bool Binary);
internal sealed record Identity(string Name, string Email)
{
    public bool Valid => new[] { Name, Email }.All(x => !string.IsNullOrWhiteSpace(x) && x.IndexOfAny(['\r','\n','\0','<','>']) < 0);
}

internal sealed class GitProblem(string key, string detail = "") : Exception(detail)
{
    public string Key => key;
}

using System.Text;

namespace Editors.GitManager;

// Keep the exact starting bytes. Porcelain alone cannot detect an external edit to an already-conflicted file.
internal sealed class ConflictDocument
{
    private static readonly UTF8Encoding Strict = new(false, true);
    private const int Limit = 1024 * 1024;
    private readonly byte[] _before;
    private readonly string _newline;
    private readonly bool _bom;
    private readonly string _original;
    public Change File { get; }
    public string Text { get; set; }
    public string Format => (_bom ? "UTF-8 BOM" : "UTF-8") + "  ·  " + (_newline == "\n" ? "LF" : "CRLF");
    public bool Edited => Text.ReplaceLineEndings("\n") != _original;
    public bool HasMarkers => Text.ReplaceLineEndings("\n").Split('\n').Any(HasMarker);
    internal static bool HasMarker(string line) => line.StartsWith("<<<<<<<", StringComparison.Ordinal)
        || line.StartsWith(">>>>>>>", StringComparison.Ordinal) || line.StartsWith("||||||| ", StringComparison.Ordinal) || line == "=======";

    private ConflictDocument(Change file, byte[] bytes)
    {
        File = file;
        _before = bytes;
        _bom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        var content = Strict.GetString(bytes.AsSpan(_bom ? 3 : 0));
        _newline = content.Contains("\r\n") ? "\r\n" : "\n";
        _original = content.ReplaceLineEndings("\n");
        Text = _original.ReplaceLineEndings("\r\n");
    }

    internal static ConflictDocument Read(Change file, string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > Limit) throw new GitProblem("ExternalEdit");
        using var stream = info.OpenRead();
        if (stream.Length > Limit) throw new GitProblem("ExternalEdit");
        var source = new byte[(int)stream.Length];
        stream.ReadExactly(source);
        if (source.Contains((byte)0)) throw new GitProblem("ExternalEdit");
        try { return new(file, source); }
        catch (DecoderFallbackException) { throw new GitProblem("ExternalEdit"); }
    }

    internal void Write(string path)
    {
        if (HasMarkers || Text.Contains('\0')) throw new GitProblem("Markers");
        var output = Strict.GetBytes(Text.ReplaceLineEndings(_newline));
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        if (stream.Length != _before.Length) throw new GitProblem("Stale");
        var actual = new byte[_before.Length];
        stream.ReadExactly(actual);
        if (!actual.AsSpan().SequenceEqual(_before)) throw new GitProblem("Stale");
        stream.Position = 0;
        if (_bom) stream.Write(Encoding.UTF8.Preamble);
        stream.Write(output);
        stream.SetLength(stream.Position);
        stream.Flush(true);
    }
}

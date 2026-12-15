namespace cp.Models;

/// <summary>A file that differs between the current branch (HEAD) and a source branch.</summary>
public record DiffFile(string Status, string Path)
{
    /// <summary>Human readable meaning of the git status letter, seen from HEAD → source.</summary>
    public string StatusLabel =>
        Status switch
        {
            "A" => "new on source",
            "D" => "deleted on source",
            "M" => "modified",
            "T" => "type changed",
            _ => Status,
        };

    public override string ToString() => $"{Status} {Path}";
}

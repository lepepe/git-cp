namespace cp;

/// <summary>Command line options for a single run.</summary>
public record CliOptions(bool PatchMode, bool DryRun, string? SourceBranch, string[] Paths);

public static class CliParser
{
    /// <summary>
    /// Parses the command line. Everything after a bare <c>--</c> is treated as a path.
    /// Returns false and sets <paramref name="error"/> on malformed input.
    /// </summary>
    public static bool TryParse(string[] args, out CliOptions options, out string? error)
    {
        var patchMode = false;
        var dryRun = false;
        string? sourceBranch = null;
        var paths = new List<string>();
        var afterSeparator = false;
        error = null;

        foreach (var arg in args)
        {
            if (afterSeparator)
            {
                paths.Add(arg);
                continue;
            }

            switch (arg)
            {
                case "--":
                    afterSeparator = true;
                    continue;
                case "-p":
                case "--patch":
                    patchMode = true;
                    continue;
                case "--dry-run":
                    dryRun = true;
                    continue;
                // Handled before parsing, accepted here so they never look unknown.
                case "-u":
                case "--update":
                case "-h":
                case "--help":
                    continue;
            }

            if (arg.StartsWith('-'))
            {
                options = Empty;
                error = $"Unknown option '{arg}'. Run 'git cp --help' to see the available options.";
                return false;
            }

            if (sourceBranch is not null)
            {
                options = Empty;
                error =
                    $"Unexpected argument '{arg}'. Only one source branch is accepted — "
                    + "put file paths after a '--' separator.";
                return false;
            }

            sourceBranch = arg;
        }

        if (!patchMode && dryRun)
        {
            options = Empty;
            error = "'--dry-run' only applies to patch mode. Use 'git cp -p --dry-run'.";
            return false;
        }

        if (!patchMode && (sourceBranch is not null || paths.Count > 0))
        {
            options = Empty;
            error =
                "A source branch and paths are only accepted in patch mode. "
                + "Use 'git cp -p <source-branch> [-- <path>...]', or run 'git cp' with no arguments.";
            return false;
        }

        options = new CliOptions(patchMode, dryRun, sourceBranch, [.. paths]);
        return true;
    }

    private static CliOptions Empty => new(false, false, null, []);
}

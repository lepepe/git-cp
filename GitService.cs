using System.Diagnostics;
using System.Text;
using cp.Models;

namespace cp;

public class GitService
{
    public string RepoPath { get; }

    public GitService(string repoPath)
    {
        RepoPath = repoPath;
    }

    // ── Basic checks ────────────────────────────────────────────────────────

    public bool IsGitRepo()
    {
        var result = Run("rev-parse", "--is-inside-work-tree");
        return result.Success && result.Output.Trim() == "true";
    }

    public string CurrentBranch()
    {
        var result = Run("branch", "--show-current");
        return result.Success ? result.Output.Trim() : "HEAD";
    }

    public string[] AllBranches()
    {
        var result = Run("branch", "-a", "--format=%(refname:short)");
        if (!result.Success)
            return [];
        return result
            .Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(b => b.Trim().TrimStart('*').Trim())
            .Where(b => b.Length > 0)
            .Distinct()
            .ToArray();
    }

    // ── Commits ──────────────────────────────────────────────────────────────

    public List<CommitInfo> GetCommits(string branch, int limit = 50)
    {
        // format: <hash>|<short>|<author>|<date>|<subject>
        var result = Run(
            "log",
            branch,
            $"--max-count={limit}",
            "--pretty=format:%H|%h|%an|%ad|%s",
            "--date=short"
        );

        if (!result.Success || string.IsNullOrWhiteSpace(result.Output))
            return [];

        var commits = new List<CommitInfo>();
        foreach (var line in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('|', 5);
            if (parts.Length == 5)
                commits.Add(new CommitInfo(parts[0], parts[1], parts[2], parts[3], parts[4]));
        }
        return commits;
    }

    // ── Branch operations ────────────────────────────────────────────────────

    public bool BranchExists(string branch)
    {
        var result = Run("branch", "--list", branch);
        return result.Success && !string.IsNullOrWhiteSpace(result.Output);
    }

    public GitResult CheckoutExisting(string branch) => Run("checkout", branch);

    public GitResult CheckoutNew(string branch) => Run("checkout", "-b", branch);

    // ── Cherry-pick ──────────────────────────────────────────────────────────

    public GitResult CherryPick(string hash) => Run("cherry-pick", hash);

    public GitResult CherryPickContinue() => Run("cherry-pick", "--continue");

    public GitResult CherryPickAbort() => Run("cherry-pick", "--abort");

    public GitResult CherryPickSkip() => Run("cherry-pick", "--skip");

    public string[] ConflictedFiles()
    {
        var result = Run("diff", "--name-only", "--diff-filter=U");
        if (!result.Success || string.IsNullOrWhiteSpace(result.Output))
            return [];
        return result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    public string GetConflictDiff(string file)
    {
        var result = Run("diff", "--", file);
        return result.Output;
    }

    public GitResult StageFiles(IEnumerable<string> files) =>
        Run(["add", "--", .. files]);

    /// <summary>Paths of all modified, staged, or untracked files in the working tree.</summary>
    public string[] DirtyFiles()
    {
        var result = Run("status", "--porcelain");
        if (!result.Success || string.IsNullOrWhiteSpace(result.Output))
            return [];
        return result
            .Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Length > 3 ? l[3..].Trim() : "")
            .Where(p => p.Length > 0)
            .ToArray();
    }

    // ── Patch mode ───────────────────────────────────────────────────────────

    /// <summary>True when the ref resolves to a commit (local branch, remote branch, tag or sha).</summary>
    public bool RefExists(string rev)
    {
        var result = Run("rev-parse", "--verify", "--quiet", $"{rev}^{{commit}}");
        return result.Success && !string.IsNullOrWhiteSpace(result.Output);
    }

    /// <summary>Porcelain status lines for tracked files with staged or unstaged changes. Untracked files are ignored.</summary>
    public string[] UncommittedChanges()
    {
        var result = Run("status", "--porcelain", "--untracked-files=no");
        if (!result.Success || string.IsNullOrWhiteSpace(result.Output))
            return [];
        return result
            .Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.TrimEnd('\r'))
            .Where(l => l.Length > 0)
            .ToArray();
    }

    /// <summary>Files that differ between HEAD and the source branch, optionally limited to paths.</summary>
    public List<DiffFile> DiffFiles(string sourceBranch, IEnumerable<string>? paths = null)
    {
        // --no-renames keeps renames as an add + a delete, both of which
        // `git checkout -p` can apply one at a time.
        var args = new List<string>
        {
            "diff",
            "--name-status",
            "--no-renames",
            "HEAD",
            sourceBranch,
        };

        var pathList = paths?.ToArray() ?? [];
        if (pathList.Length > 0)
        {
            args.Add("--");
            args.AddRange(pathList);
        }

        var result = Run([.. args]);
        if (!result.Success || string.IsNullOrWhiteSpace(result.Output))
            return [];

        var files = new List<DiffFile>();
        foreach (var line in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.TrimEnd('\r').Split('\t', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
                continue;
            // Status letters can carry a score (e.g. "M100"); only the letter matters.
            files.Add(new DiffFile(parts[0][..1], parts[^1]));
        }
        return files;
    }

    /// <summary>
    /// Runs <c>git checkout -p &lt;source&gt; -- &lt;file&gt;</c> attached to the terminal so the
    /// user can accept or skip each hunk. Accepted hunks land in the index and the working tree.
    /// </summary>
    public GitResult CheckoutPatch(string sourceBranch, string file) =>
        RunInteractive("checkout", "-p", sourceBranch, "--", file);

    /// <summary><c>git status --short</c>, optionally limited to paths.</summary>
    public string StatusShort(IEnumerable<string>? paths = null)
    {
        var args = new List<string> { "status", "--short" };
        var pathList = paths?.ToArray() ?? [];
        if (pathList.Length > 0)
        {
            args.Add("--");
            args.AddRange(pathList);
        }
        var result = Run([.. args]);
        return result.Success ? result.Output.TrimEnd() : "";
    }

    /// <summary>True when the path has staged or unstaged changes in the working tree.</summary>
    public bool HasChanges(string path) => !string.IsNullOrWhiteSpace(StatusShort([path]));

    // ── Editor ───────────────────────────────────────────────────────────────

    public string ResolveEditor()
    {
        return Environment.GetEnvironmentVariable("VISUAL")
            ?? Environment.GetEnvironmentVariable("EDITOR")
            ?? (OperatingSystem.IsWindows() ? "notepad" : "vi");
    }

    public void OpenInEditor(string file)
    {
        var editor = ResolveEditor();

        ResetTerminal();

        var psi = new ProcessStartInfo(editor)
        {
            WorkingDirectory = RepoPath,
            UseShellExecute  = false,
            // No stream redirection — the editor must own the terminal
        };
        psi.ArgumentList.Add(file);

        using var proc = Process.Start(psi)!;
        proc.WaitForExit();
    }

    /// <summary>Returns true for known GUI editors that need --wait to block.</summary>
    public static bool IsGuiEditor(string editor) =>
        editor.StartsWith("code") || editor.StartsWith("subl") ||
        editor.StartsWith("atom") || editor.StartsWith("gedit") ||
        editor.StartsWith("kate");

    // ── Remote ───────────────────────────────────────────────────────────────

    public GitResult Push(string remote, string branch) => Run("push", remote, branch);

    public GitResult PushSetUpstream(string remote, string branch) =>
        Run("push", "--set-upstream", remote, branch);

    public bool RemoteExists(string remote = "origin")
    {
        var result = Run("remote", "get-url", remote);
        return result.Success;
    }

    /// <summary>
    /// Spectre.Console leaves the terminal in raw/no-echo mode after interactive
    /// prompts. Reset it so child processes that own the terminal (editors,
    /// <c>git checkout -p</c>) can initialise properly.
    /// </summary>
    private static void ResetTerminal()
    {
        if (OperatingSystem.IsWindows())
            return;

        using var stty = Process.Start(new ProcessStartInfo("stty", "sane")
        {
            UseShellExecute = false,
        });
        stty?.WaitForExit();
    }

    // ── Runner ───────────────────────────────────────────────────────────────

    public GitResult Run(params string[] args)
    {
        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = RepoPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        // git cherry-pick --continue needs a terminal for the editor; skip the
        // editor by passing GIT_EDITOR=true (a no-op command that returns 0).
        psi.EnvironmentVariables["GIT_EDITOR"] = "true";

        foreach (var a in args)
            psi.ArgumentList.Add(a);

        using var proc = Process.Start(psi)!;

        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();
        proc.WaitForExit();

        var stdout = stdoutTask.Result;
        var stderr = stderrTask.Result;

        return new GitResult(proc.ExitCode == 0, stdout, stderr, proc.ExitCode);
    }

    /// <summary>
    /// Runs git with the terminal attached so interactive commands can prompt the user.
    /// Nothing is captured, and GIT_EDITOR is left alone so that hunk editing works.
    /// </summary>
    public GitResult RunInteractive(params string[] args)
    {
        ResetTerminal();

        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = RepoPath,
            UseShellExecute = false,
            // No stream redirection — git must own the terminal
        };

        foreach (var a in args)
            psi.ArgumentList.Add(a);

        using var proc = Process.Start(psi)!;
        proc.WaitForExit();

        return new GitResult(proc.ExitCode == 0, "", "", proc.ExitCode);
    }
}

public record GitResult(bool Success, string Output, string Error, int ExitCode)
{
    public string CombinedOutput =>
        string.IsNullOrWhiteSpace(Error) ? Output
        : string.IsNullOrWhiteSpace(Output) ? Error
        : $"{Output}\n{Error}";
}

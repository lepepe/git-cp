using cp.Models;
using Spectre.Console;

namespace cp;

/// <summary>
/// Interactive patch mode: pick individual changes from a source branch into the
/// current branch with <c>git checkout -p</c>. Never commits anything.
/// </summary>
public static class PatchFlow
{
    public static int Run(GitService git, CliOptions options)
    {
        AnsiConsole.Write(new Rule("[cornflowerblue]Patch mode[/]").RuleStyle("grey"));

        var currentBranch = git.CurrentBranch();
        if (string.IsNullOrWhiteSpace(currentBranch))
        {
            Ui.PrintError(
                "You are not on a branch (detached HEAD). Check out a branch before using patch mode."
            );
            return 1;
        }

        AnsiConsole.MarkupLine(
            $"[grey]Target branch (current):[/] [bold]{Markup.Escape(currentBranch)}[/]"
        );

        // ── Source branch ────────────────────────────────────────────────────

        var sourceBranch = options.SourceBranch;

        if (sourceBranch is null)
        {
            var branches = git.AllBranches().Where(b => b != currentBranch).ToArray();
            if (branches.Length == 0)
            {
                Ui.PrintError("No other branches found to patch from.");
                return 1;
            }

            var branchPrompt = new SelectionPrompt<string>()
                .Title("Pick the [cornflowerblue]source branch[/] to take changes from:")
                .PageSize(12)
                .EnableSearch()
                .SearchPlaceholderText("Type to search source branch...")
                .HighlightStyle(new Style(foreground: Color.CornflowerBlue))
                .AddChoices(branches);

            branchPrompt.SearchHighlightStyle = new Style(
                foreground: Color.Green,
                decoration: Decoration.Bold
            );

            sourceBranch = AnsiConsole.Prompt(branchPrompt);
        }
        else if (!git.RefExists(sourceBranch))
        {
            Ui.PrintError(
                $"Branch '{sourceBranch}' doesn't exist. Run 'git branch -a' to see the branches you have, "
                    + "or 'git fetch' if you expected a remote one."
            );
            return 1;
        }

        if (sourceBranch == currentBranch)
        {
            Ui.PrintError("The source branch is the branch you're on — there is nothing to copy.");
            return 1;
        }

        AnsiConsole.MarkupLine($"[grey]Source branch:[/] [bold]{Markup.Escape(sourceBranch)}[/]");

        // ── Clean working tree guard ─────────────────────────────────────────

        // Accepted hunks are written straight to the index and the working tree,
        // so they can only be told apart from pre-existing edits if we start clean.
        if (!options.DryRun)
        {
            var dirty = git.UncommittedChanges();
            if (dirty.Length > 0)
            {
                AnsiConsole.WriteLine();
                Ui.PrintError(
                    "Your working tree has uncommitted changes. Commit or stash them first — "
                        + "patch mode stages what you accept, and mixing it with existing edits "
                        + "would make them impossible to tell apart."
                );
                AnsiConsole.Write(
                    new Panel(string.Join('\n', dirty.Select(Markup.Escape)))
                        .Header("[yellow] Uncommitted changes [/]")
                        .Border(BoxBorder.Rounded)
                        .BorderColor(Color.Yellow)
                );
                return 1;
            }
        }

        // ── Files that differ ────────────────────────────────────────────────

        List<DiffFile> files = [];

        AnsiConsole
            .Status()
            .Start(
                "Comparing branches…",
                ctx =>
                {
                    ctx.Spinner(Spinner.Known.Dots);
                    files = git.DiffFiles(sourceBranch, options.Paths);
                }
            );

        if (files.Count == 0)
        {
            var scope =
                options.Paths.Length > 0
                    ? " for the given path(s)"
                    : "";
            AnsiConsole.MarkupLine(
                $"[yellow]No differences{scope} between [bold]{Markup.Escape(currentBranch)}[/] "
                    + $"and [bold]{Markup.Escape(sourceBranch)}[/].[/]"
            );
            return 0;
        }

        AnsiConsole.WriteLine();
        AnsiConsole.Write(BuildFileTable(files, currentBranch, sourceBranch));

        if (options.DryRun)
        {
            AnsiConsole.MarkupLine(
                $"\n[grey]--dry-run:[/] {files.Count} file(s) differ. Nothing was changed."
            );
            return 0;
        }

        // ── Select the files to review ───────────────────────────────────────

        var selected = AnsiConsole.Prompt(
            new MultiSelectionPrompt<DiffFile>()
                .Title(
                    "\nSelect [cornflowerblue]files[/] to review [grey](Space = toggle, Enter = confirm)[/]:"
                )
                .PageSize(15)
                .NotRequired()
                .UseConverter(f =>
                    $"[{StatusColor(f.Status)}]{Markup.Escape(f.Status)}[/] {Markup.Escape(f.Path)} [grey]({f.StatusLabel})[/]"
                )
                .AddChoices(files)
        );

        if (selected.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No files selected. Exiting.[/]");
            return 0;
        }

        AnsiConsole.MarkupLine($"\n[green]{selected.Count}[/] file(s) selected.\n");

        // ── Patch loop ───────────────────────────────────────────────────────

        List<string> changed = [];
        List<string> untouched = [];
        List<string> failed = [];

        for (var i = 0; i < selected.Count; i++)
        {
            var file = selected[i];

            AnsiConsole.Write(
                new Rule(
                    $"[grey]({i + 1}/{selected.Count})[/] [cornflowerblue]{Markup.Escape(file.Path)}[/] [grey]— {file.StatusLabel}[/]"
                ).RuleStyle("grey")
            );
            AnsiConsole.MarkupLine(
                "[grey]y = take this change · n = skip it · s = split it · e = edit it · q = stop with this file · ? = help[/]\n"
            );

            var result = git.CheckoutPatch(sourceBranch, file.Path);
            AnsiConsole.WriteLine();

            if (!result.Success)
            {
                Ui.PrintError($"git checkout -p failed for {file.Path}", result);
                failed.Add(file.Path);
            }
            else if (git.HasChanges(file.Path))
            {
                AnsiConsole.MarkupLine($"[green]✓[/] Changes taken from [bold]{Markup.Escape(sourceBranch)}[/].");
                changed.Add(file.Path);
            }
            else
            {
                AnsiConsole.MarkupLine("[yellow]⊘[/] No changes taken.");
                untouched.Add(file.Path);
            }

            // Offer a way out while files are still pending.
            if (i < selected.Count - 1)
            {
                AnsiConsole.WriteLine();
                if (
                    !AnsiConsole.Confirm(
                        $"Continue with the next file [grey]({selected.Count - i - 1} left)[/]?",
                        defaultValue: true
                    )
                )
                {
                    untouched.AddRange(selected.Skip(i + 1).Select(f => f.Path));
                    break;
                }
                AnsiConsole.WriteLine();
            }
        }

        // ── Summary ──────────────────────────────────────────────────────────

        PrintSummary(git, changed, untouched, failed, currentBranch);

        return failed.Count > 0 ? 1 : 0;
    }

    private static Table BuildFileTable(
        List<DiffFile> files,
        string currentBranch,
        string sourceBranch
    )
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Grey)
            .Title(
                $"[grey]Files that differ between[/] [bold]{Markup.Escape(currentBranch)}[/] [grey]and[/] [bold]{Markup.Escape(sourceBranch)}[/]"
            )
            .AddColumn(new TableColumn("[grey]Status[/]").Centered())
            .AddColumn(new TableColumn("[grey]File[/]"))
            .AddColumn(new TableColumn("[grey]Change[/]"));

        foreach (var f in files)
            table.AddRow(
                $"[{StatusColor(f.Status)}]{Markup.Escape(f.Status)}[/]",
                Markup.Escape(f.Path),
                $"[grey]{f.StatusLabel}[/]"
            );

        return table;
    }

    private static void PrintSummary(
        GitService git,
        List<string> changed,
        List<string> untouched,
        List<string> failed,
        string currentBranch
    )
    {
        AnsiConsole.WriteLine();
        AnsiConsole.Write(new Rule("[cornflowerblue]Summary[/]").RuleStyle("grey"));

        var summary = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Grey)
            .AddColumn("Result")
            .AddColumn("Count");

        summary.AddRow("[green]Files with changes taken[/]", $"[green]{changed.Count}[/]");
        summary.AddRow("[yellow]Files left untouched[/]", $"[yellow]{untouched.Count}[/]");
        if (failed.Count > 0)
            summary.AddRow("[red]Failed[/]", $"[red]{failed.Count}[/]");

        AnsiConsole.Write(summary);

        if (changed.Count > 0)
        {
            AnsiConsole.MarkupLine("\n[grey]Changed files:[/]");
            foreach (var f in changed)
                AnsiConsole.MarkupLine($"  [green]•[/] {Markup.Escape(f)}");
        }

        if (failed.Count > 0)
        {
            AnsiConsole.MarkupLine("\n[grey]Failed files:[/]");
            foreach (var f in failed)
                AnsiConsole.MarkupLine($"  [red]•[/] {Markup.Escape(f)}");
        }

        var status = git.StatusShort();
        if (!string.IsNullOrWhiteSpace(status))
        {
            AnsiConsole.WriteLine();
            AnsiConsole.Write(
                new Panel(string.Join('\n', status.Split('\n').Select(l => Markup.Escape(l.TrimEnd()))))
                    .Header("[cornflowerblue] git status --short [/]")
                    .Border(BoxBorder.Rounded)
                    .BorderColor(Color.Grey)
                    .Expand()
            );
        }

        AnsiConsole.MarkupLine($"\n[grey]Branch:[/] [bold]{Markup.Escape(currentBranch)}[/]");

        if (changed.Count > 0)
            AnsiConsole.MarkupLine(
                "[grey]Nothing was committed. The accepted changes are staged — review them with "
                    + "'git diff --staged' and commit when you're happy.[/]"
            );
    }

    private static string StatusColor(string status) =>
        status switch
        {
            "A" => "green",
            "D" => "red",
            "M" => "yellow",
            _ => "grey",
        };
}

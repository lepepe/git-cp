using Spectre.Console;

namespace cp;

/// <summary>Shared console output helpers.</summary>
public static class Ui
{
    public static void PrintError(string title, GitResult r)
    {
        var body = r.CombinedOutput.Trim();
        if (string.IsNullOrWhiteSpace(body))
            body = $"git exited with code {r.ExitCode}.";

        AnsiConsole.Write(
            new Panel($"[red]{Markup.Escape(body)}[/]")
                .Header($"[red] {Markup.Escape(title)} [/]")
                .Border(BoxBorder.Rounded)
                .BorderColor(Color.Red)
        );
    }

    public static void PrintError(string message)
    {
        AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(message)}");
    }

    public static void PrintColoredDiff(string diff)
    {
        if (string.IsNullOrWhiteSpace(diff))
        {
            AnsiConsole.MarkupLine("[grey](empty diff)[/]");
            return;
        }

        foreach (var line in diff.Split('\n'))
        {
            var escaped = Markup.Escape(line);
            if (line.StartsWith('+'))
                AnsiConsole.MarkupLine($"[green]{escaped}[/]");
            else if (line.StartsWith('-'))
                AnsiConsole.MarkupLine($"[red]{escaped}[/]");
            else if (line.StartsWith('@'))
                AnsiConsole.MarkupLine($"[cornflowerblue]{escaped}[/]");
            else
                AnsiConsole.WriteLine(line);
        }
    }

    public static void PrintHelp()
    {
        AnsiConsole.MarkupLine("[bold]Usage[/]");
        AnsiConsole.MarkupLine("  [cornflowerblue]git cp[/]                                  Interactive cherry-pick");
        AnsiConsole.MarkupLine("  [cornflowerblue]git cp -p[/] [grey][[source-branch]][/] [grey][[-- path...]][/]  Interactive patch mode");
        AnsiConsole.MarkupLine("  [cornflowerblue]git cp --update[/]                         Update git-cp in place");
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[bold]Options[/]");
        AnsiConsole.MarkupLine("  [cornflowerblue]-p, --patch[/]    Pick individual changes from a source branch into the current one");
        AnsiConsole.MarkupLine("  [cornflowerblue]    --dry-run[/]  With -p: only list the files that differ, change nothing");
        AnsiConsole.MarkupLine("  [cornflowerblue]-u, --update[/]   Check GitHub Releases and update the binary");
        AnsiConsole.MarkupLine("  [cornflowerblue]-h, --help[/]     Show this help");
    }
}

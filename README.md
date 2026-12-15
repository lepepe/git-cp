# git-cp — Interactive Git Cherry-Pick Helper

A C# CLI tool that makes `git cherry-pick` simple and visual. Browse commits,
select one or many with a checkbox list, choose a target branch, and handle
conflicts — all without leaving your terminal.

Built with [Spectre.Console](https://spectreconsole.net/) on .NET 10.

---

## Features

- **Branch picker** — select any local or remote branch as the source
- **Commit table** — view the last 60 commits with hash, date, author, and message
- **Multi-select** — toggle commits with `Space`, confirm with `Enter`
- **Target branch** — type a new branch name (creates it) or an existing one (checks it out)
- **Conflict handling**
  - Lists every conflicted file
  - Shows a colour-coded diff per file (`+` green, `-` red, `@@` blue)
  - Lets you fix conflicts in your editor, then stage & continue
  - Or skip the commit, or abort the entire session
- **Summary** — applied / skipped count at the end
- **Patch mode** (`-p`) — pick individual changes out of a branch instead of whole
  commits, hunk by hunk, with `git checkout -p`
- **Self-update** — checks GitHub Releases for a newer version and lets you update in place with `git cp --update`

---

## Installation

> No .NET SDK needed on the target machine — the binaries are self-contained.

**Linux / macOS**

```bash
curl -fsSL https://raw.githubusercontent.com/lepepe/git-cp/main/install.sh | bash
```

**Windows** (PowerShell)

```powershell
irm https://raw.githubusercontent.com/lepepe/git-cp/main/install.ps1 | iex
```

Both scripts download the latest release binary from GitHub, place it in a
user-local directory, and add that directory to your `PATH` automatically.

After installation, restart your terminal and run `git cp` from inside any git repository.

---

## Prerequisites (for building from source)

| Requirement | Version  |
|-------------|----------|
| .NET SDK    | 10.0+    |
| git         | any      |

---

## Build & Run

```bash
# Clone or enter the project directory
cd git-cp

# Run directly (development)
dotnet run

# Build a Release binary
dotnet build -c Release
./bin/Release/net10.0/git-cp
```

### Single-file executables

**Linux (x64)**

```bash
# Build and install to ~/.local/bin in one step
make install
```

Or manually:

```bash
dotnet publish -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -o bin/publish/linux

cp bin/publish/linux/git-cp ~/.local/bin/git-cp
```

**Windows (x64)**

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -o bin/publish/win

# Optionally put it on your PATH (run as Administrator)
copy bin\publish\win\git-cp.exe "C:\Windows\System32\git-cp.exe"
```

> Run `git-cp` or `git cp` from inside any git repository.

---

## Usage

```
$ git-cp
# or
$ git cp
```

The tool walks you through each step interactively:

```
Step 1  Pick the source branch to cherry-pick from
Step 2  A table shows the last 60 commits on that branch
Step 3  Select one or more commits (Space toggles, Enter confirms)
Step 4  Enter the name of the target/promotion branch
Step 5  The branch is created or checked out automatically
Step 6  Each commit is cherry-picked in chronological order
        On conflict → view diffs, fix, continue / skip / abort
Step 7  A summary shows how many commits were applied or skipped
```

### Patch mode (`-p`)

Sometimes a file on the source branch mixes changes that are ready to promote with
changes that aren't. Patch mode copies only the parts you pick — no commits involved.

```bash
git cp -p                      # pick the source branch interactively
git cp -p develop              # take changes from develop into the current branch
git cp -p develop -- src/ app.js   # only review those files/folders
git cp -p develop --dry-run    # just list the files that differ
```

The target is always the branch you're on, so `develop` → `staging` means checking
out `staging` first.

```
Step 1  Pick the source branch (or pass it as an argument)
Step 2  A table shows every file that differs from the source branch
Step 3  Select one or more files (Space toggles, Enter confirms)
Step 4  For each file, git checkout -p walks you through its hunks
        y = take it · n = skip it · s = split it · e = edit it · q = stop on this file
Step 5  A summary lists the files that changed, plus git status --short
```

Accepted hunks land in **both the index and the working tree** — they are staged,
never committed, so you can review with `git diff --staged` and commit yourself.

Patch mode refuses to start when the working tree has uncommitted changes, so that
what it stages is never mixed up with edits you already had. Untracked files are
ignored.

### Conflict resolution options

| Choice | What happens |
|--------|-------------|
| I fixed it manually — stage & continue | Stages the conflicted files, then `git cherry-pick --continue`. If other unrelated files are dirty in your working tree, you're prompted to opt in to including them — nothing unrelated is swept in by default. |
| Skip this commit | Runs `git cherry-pick --skip` |
| Abort all remaining cherry-picks | Runs `git cherry-pick --abort` and exits |

---

## Updating

```bash
git cp --update
# or
git cp -u
```

Checks GitHub Releases for a newer version and, if found, asks for confirmation
before downloading and replacing the current binary in place. A normal `git cp`
run also checks passively in the background (at most once every 24h) and prints
a one-line notice if an update is available — it never downloads or applies
anything on its own.

---

## Releasing a new version

Push a semver tag — the Actions workflow builds both binaries and publishes a
GitHub Release automatically.

```bash
git tag v1.0.0
git push origin v1.0.0
```

The release will contain:

- `git-cp-linux-x64` — self-contained Linux binary
- `git-cp-win-x64.exe` — self-contained Windows binary
- `git-cp-osx-arm64` / `git-cp-osx-x64` — self-contained macOS binaries
- `checksums.txt` — SHA-256 checksums for all of the above, used by `git cp --update` to verify downloads

---

## Project Structure

```
git-cp/
├── .github/
│   └── workflows/
│       └── release.yml    # CI: build & publish binaries on tag push
├── cp.csproj              # Project file (.NET 10, Spectre.Console 0.54)
├── Makefile               # build + install to ~/.local/bin (Linux)
├── Program.cs             # App entry point — UI flow and cherry-pick loop
├── PatchFlow.cs           # Interactive patch mode (git cp -p)
├── CliOptions.cs          # Command line parsing
├── Ui.cs                  # Shared console output helpers
├── GitService.cs          # Thin wrapper around git CLI commands
├── UpdateService.cs       # GitHub release checks, caching, and self-update
├── install.sh             # One-liner installer for Linux/macOS
├── install.ps1            # One-liner installer for Windows
└── Models/
    ├── CommitInfo.cs      # Record representing a single commit
    ├── DiffFile.cs        # A file that differs between two branches
    ├── GitHubRelease.cs   # DTOs for the GitHub releases API
    └── UpdateCache.cs     # On-disk cache for the last update check
```

---

## License

MIT

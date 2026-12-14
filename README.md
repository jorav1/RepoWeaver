# RepoWeaver

An open-source **autonomous software development orchestrator**: a .NET/Avalonia desktop app that drives [Pi](https://pi.dev) coding agents through the full issue lifecycle — fetch a ticket, plan, implement, review, document, merge — with the human developer in control at every gate. It is not an IDE assistant; it is the orchestration layer *around* coding: workflows, repositories, issues, prompts, project knowledge, and agent runs.

Every run is transparent: prompts sent, Git operations, reviewer verdicts and agent streams are recorded under the workflow run for replay and audit.

## How a run works

For each selected issue, RepoWeaver walks a per-project workflow (default: Planner → Worker → Reviewer → Documenter):

1. **Issue intake** — the run works on the project's issue list, which you fill either by creating issues locally in RepoWeaver or by pulling them from a configured source (**Gitea implemented**; GitHub/Jira/GitLab/Azure DevOps are stubs). No external tracker is required. With documentation enabled, attachments are downloaded into the project's context folders so agents can read them.
2. **Branch creation** — with *Auto-fetch* on, the default branch is fetched from origin and fast-forwarded first (a diverged local branch fails the run instead of being merged); then `feature/{issue title}` is cut from it (LibGit2Sharp).
3. **Planning** — a one-shot Planner agent produces an implementation plan.
4. **Worker / Reviewer loop** — the worker implements and commits inside **one persistent Pi session** that stays open across retry attempts; a fresh reviewer pass gates each attempt, and `REJECTED` verdicts feed back as rework rounds up to the retry cap. A stuck agent is caught by [doom-loop protection](RepoWeaverWiki/Features/Doom%20Loop%20Protection.md): the turn is aborted and recovered *in the same session* before the retry cap is ever consulted.
5. **Optional documentation step** — gated by both the project flag and an enabled Documenter step; doc updates commit before merge.
6. **Merge & history** — approved work merges back to the default branch and, with *Auto-push* on, is pushed to origin (a rejected push fails the run) — or, with *Auto Pull Request* on, the whole session commits onto one shared batch branch and is delivered as a pull request instead ([details below](#pull-request-delivery)); every stage is logged as a workflow event under the run.

Issues are processed **sequentially by design** so agent edits never conflict.

## Requirements

| Dependency | Why | Notes |
| --- | --- | --- |
| [.NET 10 SDK](https://dotnet.microsoft.com/download) | builds and runs the app | `net10.0` target |
| Node.js ≥ 22.19 | runs Pi | Pi's installer can bring its own |
| **[Pi](https://pi.dev) CLI — hard dependency** | *every* agent stage is a `pi` process | the app probes `pi --version` at startup and shows detection in the title bar; without it no workflow can run |
| A local git repository | the work happens in your working tree | must be a clean checkout of the project you want automated |
| A Gitea instance *(optional)* | remote issue source | you can also create issues locally in RepoWeaver; Gitea is the only implemented external provider |

## Install Pi (required)

RepoWeaver launches `pi` from your `PATH` — one short-lived process per one-shot stage (`--model {Model} --mode rpc --no-session`) and one persistent RPC session for the worker loop. If `pi` is missing, workflows fail at launch.

```bash
# macOS / Linux
curl -fsSL https://pi.dev/install.sh | sh

# Windows (PowerShell)
powershell -c "irm https://pi.dev/install.ps1 | iex"

# or via npm
npm install -g --ignore-scripts @earendil-works/pi-coding-agent
```

Verify and configure a model provider:

```bash
pi --version        # must print a version
pi                  # interactive session — log in / configure your provider once
```

RepoWeaver passes each project's **Default Model Name** to Pi as `--model` — unless a workflow step sets its own model name, which takes precedence for that step (see [Custom workflows](#custom-workflows-prompts-and-variables)) — so every model name you store must be one your Pi installation already knows about.

### Recommended: give your Pi agent CodeGraph

The built-in worker and reviewer prompts instruct the agent to *"use CodeGraph proactively if available"* for definitions, references, callers and impact analysis. Without it the agent falls back to grep-and-read, which is slower and noisier on large codebases. To get the full experience:

1. Install the [CodeGraph CLI](https://github.com/colbymchenry/codegraph) and make sure `codegraph` is on your `PATH`.
2. Install the Pi extension that exposes it as an agent tool:

   ```bash
   pi install npm:@bopstack/pi-codegraph
   ```

3. Index each repository you want RepoWeaver to work on:

   ```bash
   cd /path/to/target/repo
   codegraph init
   ```

The agent then navigates by symbol and dependency instead of raw text search — plan quality and review depth both improve, especially in unfamiliar codebases.
An alternative worth considering is **`pi install npm:@estebanforge/pi-codegraph-enhanced`** — a fork of the same eight CodeGraph tools that auto-creates and resyncs the index on every session start (incremental sync of drift, rebuild on corruption, clean skip when the CLI is absent or another process holds the lock). With it, step 3 becomes optional: the index maintains itself while RepoWeaver runs.

### Optional: other useful Pi packages

These are not required, but they change how the agents RepoWeaver spawns behave:

- **`pi install npm:@dietrichgebert/ponytail`** — "lazy senior dev" mode: the smallest complete change that solves the task, no over-engineering. Keeps worker commits tight.
- **`pi install npm:bigpowers`** — a skill collection (planning, TDD, review, release workflows) the agent can pick up mid-task for structured multi-step work.
- **`pi install npm:pi-hashline-edit-pro`** — hash-anchored file editing: every line gets a stable 5-character anchor, stale or ambiguous anchors are rejected instead of fuzzy-matched, and undo survives restarts. Makes agent edits far more reliable on long autonomous sessions.

Install anything else you like with `pi install npm:<package>`; RepoWeaver inherits whatever your Pi configuration provides.

## Quick start

```bash
git clone <this-repo> RepoWeaver
cd RepoWeaver
dotnet run --project src/RepoWeaver.csproj
```

1. **Create a project** — Projects → *New Project*. Pick the local folder of the repository to work on, name the project, and configure the issue source: Gitea base URL, owner/org, repository, and filters (key=value expressions like `state=open`, `label=bug`).
2. **Set the model** — in project settings, set the **Default Model Name** to a model your Pi installation is configured for. Optionally configure the OpenAI-compatible endpoint fields for [vision and issue enhancement](#vision-and-issue-enhancement).
3. **Fill the issue list** — all issues live in RepoWeaver's local database. Create them directly in the app (title, description, author, state), or press *Fetch Remote Issues* to pull open tickets from a configured source (Gitea) — fetched issues are saved into the local database, so they survive without network access afterwards. The *Fetch Issues* button simply reloads the list from that local database. With documentation enabled, remote attachments land in `{ProjectFolder}/{DocumentationFolder}/issues/{issue title}/context/`.
4. **Run the workflow** — order the list first: the up/down buttons on each row change execution order (top of the list runs first). Then press **Process All** — there is no per-issue run button; one run walks every issue in the list, top to bottom. The execution window opens in Idle; press **Start**. Watch live agent output, stage transitions and reviewer verdicts. **Cancel** stops at the next checkpoint; **Retry** resumes a cancelled/failed run at the first non-completed issue.
5. **Result** — on approval the feature branch merges to `main` and the run lands in History with its full event log. Rejected runs fail without merging; nothing is ever force-pushed.

### Project settings that matter

| Setting | Effect |
| --- | --- |
| `EnableGit` | off = no branches/commits/merge, agents work in place |
| `EnableDocumentation` | attachment download + knowledge-base vault + Documenter step eligibility |
| `EnableImageContext` | vision captioning of issue images via the configured endpoint |
| `EnableRemoteIssues` | pull from the Gitea source instead of local-only issues |
| `AutoPullRequest` | deliver the run as a pull request instead of merging locally — see [Pull request delivery](#pull-request-delivery) |
| `RetryCount` | worker/reviewer retry cap per issue |
| Doom-loop protection | master switch, intervention budget and per-signal penalties — see [Doom Loop Protection](RepoWeaverWiki/Features/Doom%20Loop%20Protection.md) |

## Pull request delivery

With **Auto Pull Request** enabled in a project's repository settings, a run no longer merges into your local default branch. Instead every issue commits onto one shared batch branch (`{prefix}/batch-{timestamp}`), and when the run finishes RepoWeaver pushes that branch and opens a pull request listing each completed issue — the `Closes #N` lines auto-close the remote tickets on merge (Gitea and GitHub).

- **Partial by design** — failed or cancelled issues don't block delivery: the PR carries only the issues that completed. A retry that finishes the rest refreshes the same PR; an open PR for the branch is updated, never duplicated.
- **Nothing completed, no PR** — the work stays on the local batch branch for you to inspect.
- **Cancelled runs never open a PR** — an explicit stop keeps its work local.
- **Best-effort finalization** — a push or API failure is reported in the run's progress log but never rewrites issue outcomes.
- Gitea and GitHub are implemented; GitLab, Bitbucket and Azure DevOps are extension points in `PullRequestService`. See [the wiki note](RepoWeaverWiki/Features/Pull%20Request%20Automation.md) for the reasoning.


## Custom workflows, prompts and variables

Workflows are per-project and fully editable in the **Workflow Setup** view: enable/disable or reorder the built-in steps (Planner, Worker, Reviewer, Documenter), or add your own **custom step** — a name and description is all it takes. RepoWeaver creates the step together with its own prompt template and registers an output variable for it. Each step can also carry its own **model name**: when set, it overrides the project's Default Model Name for that step's Pi launch (one-shot steps and worker session turns alike); leave it empty to use the project default. If neither is set, the run fails with "No model specified for agent!".

Every step's prompt is plain markdown you can edit in the **Prompts** view (or via the edit button next to any step): select the workflow, select the step, edit, save. Prompts support `{{variables}}`:

- **Built-ins** — `IssueTitle`, `IssueBody`, `WikiFolder`, `ProjectId`, `IssueId`, `AttachmentList`, `BaseCommitSha`, `CommitSha`, `ProjectName`.
- **Step outputs** — a custom step named `Architect` makes its raw output available to later steps as `{{ArchitectOutput}}`; this is how you chain custom stages into the pipeline.
- **Project variables** — define your own in the editor's variables pane (add/edit/delete, click to insert at the caret, hover for tooltips).

After substitution, values stay wrapped in single braces (`{the actual value}`) so recorded prompts show exactly what was injected. A step's optional *condition* gates it on a variable name, and a *required string* check can gate a fork on exact output text.

## Vision and issue enhancement

Both features call **OpenAI-compatible endpoints** configured per project — any server that speaks the chat-completions API (LM Studio, Ollama, vLLM, a hosted key, …). They are independent of Pi: no agent session is involved, RepoWeaver talks to the endpoint directly.

### Image context (vision)

With `EnableImageContext` on and a vision-capable model configured (endpoint URL, token, vision model name), images attached to issues become text the agents can read:

1. Image attachments are processed when issues are fetched from a remote source (each image is downloaded into `{ProjectFolder}/{DocumentationFolder}/issues/{issue title}/context/`) and again in a best-effort context pass right before each workflow run.
2. Each image is sent to the configured vision endpoint; the returned description is written next to it as markdown (`screenshot.png` → `screenshot.md`).
3. That markdown file becomes the issue's context item instead of the binary — so Planner/Worker prompts receive a textual description of the image rather than the file itself.

An unreachable endpoint or a failed call skips that one image and keeps going; the rest of the fetch is unaffected.

### Issue body enhancement

The *Enhance* button on any issue opens a dialog with the original body on the left and an AI-enhanced version on the right. The enhancement prompt turns informal tickets into clear, implementation-ready specifications for the planning agent — it does not implement or plan anything itself. You pick which text to keep ("Use this" under either pane); nothing is saved until you choose.

Enhancement uses the project's dedicated **issue enhancement** endpoint (its own URL/token/model in the create-project form and in project settings). Leave that URL empty and it falls back to the vision endpoint, so one OpenAI-compatible server can serve both features.


## Secret protection

Stored secrets — LLM tokens and repository credentials — are always encrypted at rest with machine-bound keys under `~/.repoweaver/keys`, so a copied database file is not readable on another machine.

An optional **master password** adds a second layer: with it set, secrets stay unreadable even to someone who has both the database *and* the keyring. Manage it in Settings → **Security**:

- **Set Master Password** — encrypts all currently stored secrets under your password (PBKDF2 → AES-256-GCM). Forgetting it makes those secrets unrecoverable; there is no recovery path by design.
- **Unlock** — prompted automatically when the app starts while locked. *Continue locked* keeps the app usable with secrets hidden; saving a secret while locked is refused until you unlock.
- **Change Password** — re-encrypts everything under the new password, all-or-nothing.
- **Reset Protection** — destructive: wipes all stored secrets and removes the password. You re-enter credentials afterwards.

## Building the desktop app

All builds are `dotnet publish` with `--self-contained true` — end users need no .NET installation. Run the commands from the repo root; cross-publishing works from any OS (verified: win-x64 and osx-arm64 published from Linux). Output goes to `dist/`, which is gitignored.

### Linux — AppImage

```bash
# 1. Publish
dotnet publish src/RepoWeaver.csproj -c Release -r linux-x64 --self-contained true -o /tmp/rw-publish

# 2. Assemble the AppDir
APPDIR=/tmp/RepoWeaver.AppDir
rm -rf "$APPDIR" && mkdir -p "$APPDIR/usr/bin"
cp -r /tmp/rw-publish/. "$APPDIR/usr/bin/"
cp src/Assets/repoweaver_transparent.png "$APPDIR/repoweaver.png"

cat > "$APPDIR/RepoWeaver.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=RepoWeaver
Comment=AI-assisted issue-to-PR workflow orchestrator
Exec=RepoWeaver
Icon=repoweaver
Terminal=false
Categories=Development;ProjectManagement;
EOF

cat > "$APPDIR/AppRun" <<'EOF'
#!/bin/sh
SELF=$(readlink -f "$0")
HERE=${SELF%/*}
exec "${HERE}/usr/bin/RepoWeaver" "$@"
EOF
chmod +x "$APPDIR/AppRun"
chmod -R a+rX "$APPDIR"    # AppImages run for other users too — fix file modes

# 3. Package (appimagetool is a one-time download)
curl -fsSL -o /tmp/appimagetool https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage
chmod +x /tmp/appimagetool
mkdir -p dist
ARCH=x86_64 /tmp/appimagetool "$APPDIR" dist/RepoWeaver-x86_64.AppImage
```

Result: `dist/RepoWeaver-x86_64.AppImage` (~56 MB). Running it needs FUSE (`/dev/fuse` + the user in the `fuse` group); without FUSE, launch with `--appimage-extract-and-run`.

### Windows — .exe

```powershell
dotnet publish src/RepoWeaver.csproj -c Release -r win-x64 --self-contained true -o dist\publish-win
```

Result: `dist\publish-win\RepoWeaver.exe` — zip the folder to distribute. The project already carries the application icon (`Assets/Rw_v1_ico.ico`) and manifest, so the exe is branded out of the box. An installer (Inno Setup / MSIX / Squirrel) is not automated — the portable exe is the build artifact.

### macOS

```bash
# Apple Silicon
dotnet publish src/RepoWeaver.csproj -c Release -r osx-arm64 --self-contained true -o dist/publish-mac-arm64

# Intel
dotnet publish src/RepoWeaver.csproj -c Release -r osx-x64 --self-contained true -o dist/publish-mac-x64
```

Result: a self-contained `RepoWeaver` Mach-O binary per architecture — runnable directly from a terminal. A Finder-integrated `.app` bundle / `.dmg` is not automated; to wrap it, place the binary at `RepoWeaver.app/Contents/MacOS/RepoWeaver` inside a bundle with an `Info.plist`. Unsigned binaries trigger Gatekeeper on first run (`xattr -dr com.apple.quarantine RepoWeaver` or right-click → Open).

## Repository layout

```
RepoWeaver.sln
src/RepoWeaver.csproj          # single app project (Avalonia, net10.0)
  Data/Entities/               # EF Core entities (SQLite)
  Interfaces/                  # I...Service abstractions
  Mappings/                    # explicit ToModel / ToEntity mappers
  Models/                      # UI/orchestration models
  Services/                    # business logic (Ai/, DoomLoop/, Git/, Issues/, ...)
  ViewModels/  Views/          # strict MVVM — no business logic in the UI layer
  Themes/  SyntaxHighlighting/ # visual identity + markdown editor support
src/RepoWeaver.Tests/          # test project
RepoWeaverWiki/                # Obsidian vault — the project's knowledge base
```

## Documentation

`RepoWeaverWiki/` is an [Obsidian](https://obsidian.md) vault documenting architecture, services, database schema and features — start at [`RepoWeaverWiki/index.md`](RepoWeaverWiki/index.md). It explains *why* the system works the way it does; this README explains how to get running.

## Tech stack

C# / .NET 10 · Avalonia UI · EF Core + SQLite · LibGit2Sharp · [Pi](https://pi.dev) agent CLI (JSON-RPC over stdio) · Obsidian vault for project memory

## Third-party licenses

RepoWeaver bundles the following open-source libraries:

| Library | License |
| --- | --- |
| [Avalonia UI](https://github.com/AvaloniaUI/Avalonia) (+ Desktop, Fluent theme, AvaloniaEdit) | MIT |
| [Inter font](https://github.com/rsms/inter) (via `Avalonia.Fonts.Inter`) | SIL Open Font License 1.1 |
| [LibGit2Sharp](https://github.com/libgit2/libgit2sharp) | MIT |
| [Entity Framework Core](https://github.com/dotnet/efcore) + SQLite provider | MIT |
| [SQLite](https://www.sqlite.org/) (via `SQLitePCLRaw.lib.e_sqlite3`) | Public domain |
| [Microsoft.AspNetCore.DataProtection](https://github.com/dotnet/aspnetcore) | Apache-2.0 |
| [Microsoft.Extensions.*](https://github.com/dotnet/extensions) (DI, Http, Caching.Memory) | MIT |
| [System.Security.Cryptography.Xml](https://github.com/dotnet/runtime) | MIT |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | MIT |

Test-only dependencies (xunit and coverlet.collector — Apache-2.0; Moq and Microsoft.NET.Test.Sdk — MIT) are not shipped. [Pi](https://pi.dev) and CodeGraph are external tools you install yourself — not bundled, governed by their own licenses.

## License

[GNU Affero General Public License v3.0](LICENSE) — see [AGPL-3.0](https://www.gnu.org/licenses/agpl-3.0.html) for the full text. Substantially modified versions must be licensed under the AGPL when offered over a network.

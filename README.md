![Solo .NET Harness](Brand/logo3_horizontal_banner.jpg)

![How Solo .NET Harness works: tasks, worktrees, git branches and one Serena MCP Proxy for every task tree](assets/layout.svg)

# Solo .NET Harness

[![version](https://img.shields.io/github/v/release/usikpavel/solo-dotnet-harness?label=version&color=orange)](https://github.com/usikpavel/solo-dotnet-harness/releases)
![OS](https://img.shields.io/badge/OS-Windows%2010%2F11-blue)
[![license](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![serena-mcp-proxy](https://img.shields.io/badge/serena--mcp--proxy-0.1.6-blueviolet)](https://github.com/usikpavel/serena-mcp-proxy)
[![issues-mcp](https://img.shields.io/badge/issues--mcp-0.1.5-blueviolet)](https://github.com/usikpavel/issues-mcp)
[![sshjobs](https://img.shields.io/badge/sshjobs-0.1.5-blueviolet)](https://github.com/usikpavel/sshjobs)
[![issue-worktree](https://img.shields.io/badge/issue--worktree-0.1.3-blueviolet)](https://github.com/usikpavel/issue-worktree)
[![textkit](https://img.shields.io/badge/textkit-0.1.1-blueviolet)](https://github.com/usikpavel/textkit)

[English](README.md) | [Русский](README.ru.md)

**A repository as a workplace for an AI coding agent, built for a solo .NET developer.**

Solo .NET Harness is a package of rules, skills, C# tools and a git workflow that turns a repository
into a predictable agent workplace. It is not a prompt collection: a task has a number and a branch,
a branch has its own worktree, "done" has a green check, and a release has a tag and a clean export.

## What is Solo .NET Harness?

Solo .NET Harness is a repository-level kit: `AGENTS.md` rules, agent skills, C# tools and the
`Issues/` workflow live in the repository and move with it.

An agent writes code confidently, but the process around the code usually runs on trust. It forgets
which task is in progress, edits the wrong branch, runs a stale binary, silently corrupts non-ASCII
text in the console, and breaks relative links in documentation. The more of these small failures,
the less you trust the result and the more time you spend checking.

## Key Features

- **The agent saves tokens:** Serena navigates the code instead of grep, repeated commands are collected
  into tools, and the agent's memory and documentation stay tidy.

- **Knowledge lives in the repository.** Rules, memory, tasks and decisions are files in git, not chat
  history or external storage: they are not lost when the agent changes.

- **A task is a file, not a chat message.** Number, queue, acceptance criteria, subtasks, review gate.
- **One task — one branch and one worktree.** Parallel work does not interfere; "wrong branch" becomes
  a tool error, not a surprise.
- **"Done" is a command.** `Tools\check` runs the repository checks, `Tools\status` reports state,
  `Tools\ctx` meters the cost of the rules in the agent's context.
- **Tools cannot go stale.** Every C# tool rebuilds when its sources are newer than its binary.
- **Text does not get corrupted silently.** Cyrillic, CJK and pages in national encodings go through
  tools that make the encoding visible.
- **Documentation does not drift.** Relative links, `%20` in paths, line endings and diagrams are
  checked by commands.

## When not to use it

- **You need a shared tracker for people outside the repository.** The queue lives in the repository
  and has no server; for people who never open the code, use GitHub Issues, Jira or a similar service.
- **You have a team running many agents in parallel on one repository.** The default is one owner and
  one active agent loop; contributors join individual task branches.
- **You work on Linux or macOS.** The harness is Windows-oriented: launchers are batch files, and
  onboarding stops with a clear blocker. Use a Windows VM; native support is not available yet.
- **You do not use git.** Tasks, branches and worktrees are built on git; without it the workflow
  does not work.

## Quick start

Requirements: Windows 10/11, .NET 10 SDK. The harness is Windows-oriented: launchers are batch files
and some tools rely on Windows console behavior.

**First run.** Open the folder in your agent and say:

```text
Run onboarding.md
```

The agent asks for the project and working language, detects the platform, creates a `main`/`dev`
repository, adapts the harness, checks the tools and creates the first task. The procedure is
[`onboarding.md`](onboarding.md); the rulebook is [`AGENTS.md`](AGENTS.md).

Verify that everything works:

```cmd
Tools\check\run.cmd
Tools\status\run.cmd
```

## Workflow: task → branch → worktree → review → dev

### Tasks: `Issues/` and the `issues` tool

A task is a markdown file `Issues/<queue>/NNN. <Category> - <name>.md`. Queues: `Immediately`,
`Backlog`, `In Progress`, `Review`, `Delayed`, `Declined`, `Done`. Subtasks are `NNN.M` with their own
subdirectory. Only `issues counter reserve` issues a number: the counter is shared by all worktrees,
`COUNTER.md` is written by the tool and committed to `dev`.

The `issues` tool is the global `IssuesMcp` .NET tool; `Tools/issues/run.cmd` is a thin wrapper that
sets `ISSUES_REPO`. Install: `dotnet tool install -g IssuesMcp`. It can:

- `show <NNN>` / `find <NNN>` — read a task or locate it across all worktrees, without manual search
  through directories with non-ASCII names;
- `resume <NNN>` — a task passport: worktree, branch, ahead/behind, commits, subtasks, file;
- `move` / `review` — move the file to another queue or submit it to `Review` in one command, with a
  hash check;
- `status --strict` — the review gate: a ready file cannot stay in `In Progress`;
- `ui` — a local read-only viewer of all tasks and worktrees at `http://127.0.0.1:9181`;
- `mcp` — a stdio MCP server `project` with `issues_*` and `project_*` tools.

Why it helps: work state is visible in git history instead of agent memory; a task is found by number
from any worktree; submitting for review is a command with an exit code, not an agreement.

[![Issues viewer](assets/issues-ui.png)](assets/issues-ui.png)

### Branches and worktrees: `Tools/worktree`

Branches: `main` is the stable line and only receives `dev`; `dev` is development; a task is a branch
`issue/{NNN}-{slug}` from `dev`. Every task gets its own worktree **outside the repository**, in
`.<repo> worktrees` (the root is configurable). One task — one worktree and one branch.

The tool is the global `IssueWorktree` .NET tool; `Tools\worktree\run.cmd` is a thin wrapper that
sets `WORKTREE_REPO`. Install: `dotnet tool install -g IssueWorktree`. The tool lives in its own
repository: [usikpavel/issue-worktree](https://github.com/usikpavel/issue-worktree).

```cmd
Tools\worktree\run.cmd start NNN --slug readme-value   :: branch + worktree + task file in In Progress
Tools\worktree\run.cmd sync 38                        :: merge fresh dev into the task branch
Tools\worktree\run.cmd status                         :: worktrees, branches, ahead/behind, Serena
Tools\worktree\run.cmd accept NNN --done               :: after review: merge --no-ff, remove worktree, file to Done
Tools\worktree\run.cmd close 38                       :: remove the worktree and branch without merging
```

The tool checks preconditions itself: dirty worktree, another task's branch in the worktree, a branch
behind `dev`, non-empty `Temp/`, an unfinished merge. Failures are stable exit codes, not text to
parse. Before removing a worktree it stops that root's Serena instance.

The cycle:

```mermaid
flowchart TD
    A[Task: file in Issues/] --> B[worktree start NNN]
    B --> C[branch issue/NNN-slug<br/>worktree NNN-slug]
    C --> D[work + Tools/check]
    D --> E[issues review NNN]
    E --> F[author review]
    F --> G[worktree accept NNN --done]
    G --> H[merge --no-ff into dev<br/>file to Issues/Done]
```

## Checks, state and context

| Tool | What it gives you |
|---|---|
| `Tools/check` | All repository checks in one command: diff whitespace, relative links and `%20`, EOL, license notices, tool freshness, banned scripts. Exit code `1` means findings. |
| `Tools/status` | State in one command: issue queues and counter, worktrees and branches, Serena instances, warnings (stale worktree, oversized `Temp`, task without commits). |
| `Tools/ctx` | Meters the agent's permanent context: bytes and ~tokens of `AGENTS.md`, `.comate/rules/*.mdr`, `Skills/*/SKILL.md`, `MEMORY.md`; finds duplicate lines. `--check --budget N` sets a byte budget. |
| `Tools/tool-run` | Launcher and builder: checks freshness via `mtime`, `ProjectReference`, `Content` and `<ToolDependency>`, builds when behind. The check is ~0.07–0.09 s versus a 3–4.5 s build; a stale binary is impossible. |
| `Tools/dotnet-build` | Solution build and tests: `build`, `test`, `all`; cost order, long and legacy parameter names. It refuses `Tools/` projects with code `2` — those need the tool's `run.cmd`. |
| `Tools/play-done` | A completion sound: you do not have to watch the agent to know it finished. |

The `build` skill describes what to build first, which tests to run and in what scope.

## Documentation without drift

| Tool | What it gives you |
|---|---|
| `Tools/md` | `links check` finds broken relative links to `.md` and `%20` in paths; `links fix` repairs them. Documentation links are live symbols, not URL encoding. |
| `Tools/uml` | PlantUML: `ensure` downloads a pinned native build and verifies SHA-256, `render` turns `.puml` into `.svg`/`.png`, `check` validates syntax. Mermaid is for tasks and notes; PlantUML is for architecture. |
| `Tools/text-eol` | Normalizes line endings: working copy CRLF, repository LF; encoding and BOM are untouched. Removes "file changed although the content is the same". |
| `Tools/text` | One entry point for text tools: `eol`, `bom`, `decode`, `suspect`, `md`, `fetch`, `run` — a thin wrapper over the global `TextKit` tool. |
| `Tools/ps-utf8-bom` | Rewrites a `.ps1` file as UTF-8 with BOM: otherwise PowerShell 5.1 reads it as ANSI and corrupts Cyrillic. |

Link rules live in `AGENTS.md`: relative links from the file itself, a single index at
`Docs/README.md`, `%20` in a path is an error. `Tools/check` includes link validation, so drift is
caught before a commit.

## Non-ASCII text and external sources

The Windows console and agent transport silently corrupt non-ASCII: CP866, ANSI in PowerShell 5.1,
UTF-16 from `>`, stdout decoded as GBK. These tools make the problem visible and fixable:

| Tool | What it gives you |
|---|---|
| `Tools/console-utf8` | Runs a command and writes stdout/stderr to UTF-8 files; `@file` passes non-ASCII arguments safely; `suspect` looks for corruption signs by language profile (CJK, CP866 box drawing, `U+FFFD`), exit code `1` means suspicions. |
| `Tools/fetch-source` | Downloads a primary source, unwraps gzip/deflate, detects the charset from BOM, `meta`, a profile or `--charset`; outputs UTF-8 and marks `[!] encoding guessed` when the charset was guessed rather than confirmed. |

The text utilities are collected into one public package, `TextKit`: `eol`, `bom`, `decode`, `suspect`,
`md links`, `fetch` and MCP tools. Repository: [usikpavel/textkit](https://github.com/usikpavel/textkit).
The harness wrappers (`Tools/md`, `Tools/text`, `Tools/text-eol`, `Tools/ps-utf8-bom`, `Tools/console-utf8`,
`Tools/fetch-source`) are thin: they call the global tool and pass harness conventions (`--root` and
archive excludes for `md`, `.out` for `fetch` and `console-utf8`). Install: `dotnet tool install -g TextKit`.

A short check — a Japanese page in Shift_JIS:

```cmd
dotnet run Examples\encoding\serve.cs
Tools\fetch-source\run.cmd http://127.0.0.1:8099/shift_jis.html -o Temp\shift_jis.txt
```

`fetch-source` takes `shift_jis` from `<meta charset="Shift_JIS">` and writes UTF-8; `console-utf8
suspect` returns code `1` on `cjk-cp866.txt`. Fixtures and the second scenario are in
[`Examples/encoding`](Examples/encoding/README.md).

## MCP: code navigation and tasks for the agent

The package ships with a preconfigured MCP server:

- **`serena`** — `.comate/mcp.json`, `streamableHttp` transport, `http://localhost:9182/mcp`. It is
  `Tools/serena-proxy`, a thin wrapper around the global `SerenaMcpProxy` package: a pool of Serena
  instances per root, warm-up, `GET /health` and the `serena_health` tool, plus `status`, `ensure`,
  `stop`, `prune`. One proxy serves many roots, including task worktrees; each project has its own
  port. `root` is required in every call.
  Install: `dotnet tool install -g SerenaMcpProxy`. The Serena.DotNet 0.7.2 backend is
  embedded in the package; the harness does not vendor its sources. The proxy lives in its own
  repository: [usikpavel/serena-mcp-proxy](https://github.com/usikpavel/serena-mcp-proxy).

A second server is the `issues` tool: `issues mcp` (or `Tools\issues\run.cmd mcp`) starts a stdio MCP
server `project` with `issues_*` and `project_*` (`status`, `worktree_status`, `check`, `build`, `test`).
It sees tasks from all worktrees and uses an inter-process lock; the CLI remains for humans and
operations outside MCP. It is not enabled in `.comate/mcp.json` by default — add a line if you want to
manage tasks from the agent.

The tool lives in its own repository: [usikpavel/issues-mcp](https://github.com/usikpavel/issues-mcp).

**Optional: `sshjobs`.** An MCP server, CLI and dashboard for long-running SSH jobs: a command runs on a
remote machine and survives a dropped connection, and an agent starts it, reads the log and waits for a
line in separate calls. The tool is not part of the default set — install it with
`dotnet tool install -g SshJobs`. The harness can deliver a thin `Tools/sshjobs` wrapper to a project
that works with remote hosts; a project without SSH jobs leaves it out (`excludeTools` in
`.solodotnetharness/project.json`). Repository: [usikpavel/sshjobs](https://github.com/usikpavel/sshjobs).

The `code-navigation` skill explains how to search and edit code through Serena, why `root` is
required on every call, and what to do when the client refuses.

## Agent skills

A skill is a procedure in `Skills/<name>/SKILL.md`. Only its description and trigger enter the agent's
context; the body loads when the topic is actually needed. `.comate/skills/` contains thin pointers —
Comate scans only that directory.

| Skill | When and what it gives you |
|---|---|
| `issues` | A task is mentioned by number or by "create a task", "read task NNN" — find, read, create, take into work, submit to Review. |
| `worktree` | A task is taken into work, a branch starts, a task must be closed or accepted — create a worktree, sync `dev`, merge the branch. |
| `build` | A build, tests or a post-edit check is needed — what to build first, which tests to run, where results go. |
| `harness-update` | A harness copy must be installed or updated in a project — `plan` shows changes, `apply` performs them; project files are not overwritten. |
| `bb` | Work runs in bb, a task thread, project or provider is needed — the thread lives in the existing task worktree; finish through `issues review` and `worktree accept`. |
| `code-navigation` | Search and edits through Serena MCP; `root` on every call, reading a fragment, client refusal. |
| `subagent-review-loop` | A dedicated reviewer subagent is needed: critical review of code, a plan or a fix, with an iterative dialogue until explicit approval. |
| `analysis-diagnostics` | Data diverges: parser, DB or UI; lost rows, duplicates, a wrong field — find the first point of loss. |
| `analysis-presentation` | A found problem must be explained: one-sentence conclusion, three values, first divergence, annotated fragment, then options. |
| `ux-best-practices` | A UX review, accessibility (WCAG 2.2 AA), flows, states, UX copy or usability check is requested; findings are separated from risks and hypotheses. |
| `deslop-ui` | A UI is built, restyled, reviewed or cleaned up — rules that remove AI slop: less text, fewer borders, better layout. |

## Updating a harness copy

`Tools/harness-update` installs and updates a project's harness copy: `plan` shows additions, updates and
deletions, `apply` performs them. The source is a GitHub Release zip or a public export directory. Project
files that are not part of the snapshot are left alone; the author commits the result.

## Rules, memory and context cost

- `AGENTS.md` is the single authority on agent behavior.
- `.comate/rules/*.mdr` are always-on extracts for prohibitions that must fire without reading the
  whole file.
- `MEMORY.md` is a memory index, not content; `Docs/` holds facts (index `Docs/README.md`);
  `Issues/` holds work state; `Tools/README.md` is the tool catalog.
- `Tools/ctx` measures how much all of this occupies in permanent context and finds duplicate lines.
  A rule written twice is not insurance; it is a divergence at the first edit.

## Documentation map

Internal docs are in Russian; the full index is [`Docs/README.md`](Docs/README.md).

| Document | What it covers |
|---|---|
| [Standard for tools (Tools)](<Docs/Разработка/Стандарт разработки инструментов (Tools).md>) | layers, DTO/entity, EF Core, logging, tests |
| [Task and doc style](<Docs/Разработка/Стиль задач и документации.md>) | file skeleton, acceptance criteria, status marks, links |
| [Testing](<Docs/Разработка/Тестирование.md>) | unit/integration/external tests, fixtures, run commands |
| [Architecture tests (ArchUnitNET)](<Docs/Разработка/Архитектурные тесты (ArchUnitNET).md>) | namespace/attribute/transitive rules, baseline |
| [Code style](<Docs/Разработка/Стиль кода.md>) | formatting, declarations, EF Core/JSON, external sources |
| [Serena practice](<Docs/Разработка/Serena — наш стек и практика работы.md>) | MCP navigation, root, warm-up |
| [Harness principles](<Docs/Разработка/Принципы харнесса.md>) | why the rules and tools are designed this way; what to change when adapting |

## Status

Status: pre-1.0. English is the default README; the Russian version is
[`README.ru.md`](README.ru.md). License — MIT, see below.

## License

MIT — see [LICENSE](LICENSE). Third-party packages and tools are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

One component needs a note:

- The `TextKit` package (the harness text wrappers call it) includes `UTF.Unknown` under MPL-1.1: weak
  copyleft — the obligations apply only to the library's own files, which are used unmodified. The
  notice and source link are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

The dependencies of the `SerenaMcpProxy` package (including Serena.DotNet 0.7.2) are listed in its
own `THIRD-PARTY-NOTICES.md`.

There are no AGPL components in this repository.

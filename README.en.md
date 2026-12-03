# Solo .NET Harness

[Русский](README.md) | [English](README.en.md)

**A solo-first .NET harness for AI coding agents.**

Solo .NET Harness turns a repository into a workplace for an AI coding agent: the rules it must follow, the
skills it loads on demand, the C# tools it runs, the task queue it works through, and the checks that
tell both of you whether the work is done.

Most agent setups are prompt collections. This one is executable: every rule has a command behind it,
and every tool rebuilds itself from source before it runs. The harness was extracted from a private
.NET project and generalized for solo use.

## Three properties

| Property | What it means | Where it lives |
|----------|---------------|----------------|
| **Declarative** | rules, skills and process are plain files the agent reads and edits | `AGENTS.md`, `.comate/rules/*.mdr`, `Skills/*/SKILL.md` |
| **Self-building** | a C# tool is rebuilt on demand when its sources are newer than its binary — a stale binary is impossible | `Tools/tool-run` |
| **Self-checking** | one command runs every repository check, one reports state, one meters the agent's permanent context | `Tools/check`, `Tools/status`, `Tools/ctx` |

## Solo-first, not solo-only

The harness assumes one owner and one active agent loop. That is a deliberate default:
no server, no shared database, no per-task assignments. Tasks, worktrees, the counter
and the review gate live in git.

Other developers can join as contributors on separate task branches: pick a task, create
a worktree, implement, run `Tools\check`, move the task to Review and push the branch.
The owner remains the integrator.

It is not a team-ready issue tracker yet. If you need one, these are the extension points:

| Solo limitation | Extension point |
|---|---|
| No task owner | `Owner` field in the task file + `issues claim` |
| In Progress/Review are branch-local | push the task branch at start, or index `origin/issue/*` |
| Counter is local | `CounterReserver` push-and-retry, or hosted issue numbers |
| Review is one integrator | reviewer/approval in `IssueReviewer` + CODEOWNERS/PR review |
| No CI | `.github` + `Tools\check` and `issues status --strict` on PRs |

Pick one path: extend the Git-native model or move the queue to a hosted tracker. Do not run both.

## What is inside

| Component | What it does |
|-----------|--------------|
| `AGENTS.md` + `.comate/rules/` | the single authority on how the agent behaves; always-on extracts for things that must fire without reading the full file |
| `Skills/` | procedures (`issues`, `worktree`, `build`, `code-navigation`, `subagent-review-loop`, `analysis-diagnostics`, `analysis-presentation`, `ux-best-practices`); only the description sits in context, the body loads on trigger |
| `Tools/` | 20+ C# tools behind a single launcher; `tool-run` checks freshness and builds when needed |
| `Issues/` | tasks as markdown files: queues, a counter, subtasks, a Review gate enforced by `issues status --strict` |
| `Tools/worktree` | one branch and one git worktree per task: `start`, `sync`, `merge`, `accept`, `close` |
| `Docs/` | standards: code style, task and doc style, tool development, testing, architecture tests, Serena practice |
| `Tools/serena-proxy` | an MCP proxy that keeps one Serena instance per repository root, with warm-up and health checks |

## Safe for non-ASCII languages

Agents on Windows silently corrupt non-ASCII text: the console is CP866, PowerShell 5.1 reads ANSI,
`>` writes UTF-16, and the agent transport decodes child stdout as GBK. Solo .NET Harness ships tools that make
this visible and fixable:

| Tool | Problem it solves |
|------|-------------------|
| `Tools/console-utf8` | runs a command and writes stdout/stderr as UTF-8 files; `suspect` checks text against a profile of expected scripts; `@file` passes non-ASCII arguments safely |
| `Tools/fetch-source` | downloads a page, unwraps gzip/deflate and detects its charset (BOM, `meta`, strict decoding, scoring); explicit `meta`/`--charset` is trusted for non-Cyrillic pages |
| `Tools/text-eol` | normalizes line endings without touching encoding or BOM |
| `Tools/md` | checks relative links and `%20` in paths |

Current limitation: `fetch-source` auto-detection without `meta`/`--charset` and its scoring are still
Cyrillic-first (task `001`). `console-utf8 suspect` is profile-driven: set `.console-utf8.json` for the
expected script (task `002`).

## Demos: non-ASCII encodings

Both demos are offline: fixtures live under [`Examples/encoding`](Examples/encoding/README.md).

### 1. Shift_JIS page → UTF-8

The demo server encodes a Japanese page as Shift_JIS. In one terminal:

```cmd
dotnet run Examples\encoding\serve.cs
```

In another:

```cmd
Tools\fetch-source\run.cmd http://127.0.0.1:8099/shift_jis.html -o Temp\shift_jis.txt
```

Expected report (path and byte counts vary by checkout):

```text
OK   enc=shift_jis score=100 decompress=none bytes=220 chars=59 out=<repo>\Temp\shift_jis.txt
```

`Temp\shift_jis.txt` is UTF-8 and contains the page text. `fetch-source` took `shift_jis` from
`<meta charset="Shift_JIS">`; it did not guess.

### 2. CJK text → `suspect`

```cmd
copy Examples\encoding\console-utf8.cjk.json .console-utf8.json
Tools\console-utf8\run.cmd suspect Examples\encoding\cjk.txt
rem suspect: profile=cjk enc=utf8 ... suspects=0
Tools\console-utf8\run.cmd suspect Examples\encoding\cjk-cp866.txt
rem suspect: profile=cjk enc=utf8 ... suspects=1; exit code 1
del .console-utf8.json
```

The first file is legitimate Chinese/Japanese/Korean text; the second is the same text decoded as CP866.
The profile is described in [`Tools/console-utf8/README.md`](Tools/console-utf8/README.md); without it
the default Cyrillic profile flags both.

## Quick start

Requirements: Windows 10/11, .NET 10 SDK. The harness is Windows-oriented: the launchers are batch files and
a few tools rely on Windows console behavior. On Linux/macOS the onboarding stops with a clear blocker — use
a Windows VM; native Linux support is under research, task `023`.

First run — open the folder in your agent and say **"Run onboarding.md"**. The agent asks for the
project and the working language, detects the platform, creates the `main`/`dev` repository, adapts
the harness, checks the tools, and creates the first task. The procedure is
[`onboarding.md`](onboarding.md); the rulebook is [`AGENTS.md`](AGENTS.md).

Already working in this repository:

```cmd
Tools\check\run.cmd
Tools\status\run.cmd
```

For day-to-day work, read `AGENTS.md`; it is the single authority on how the agent behaves.

## Documentation map

Internal docs are in Russian; this table is the English entry point.

| Document | What it covers |
|---|---|
| [Standard for tools (Tools)](<Docs/Разработка/Стандарт разработки инструментов (Tools).md>) | layers, DTO/entity, EF Core, logging, tests |
| [Task and doc style](<Docs/Разработка/Стиль задач и документации.md>) | file skeleton, acceptance criteria, status marks, links |
| [Testing](<Docs/Разработка/Тестирование.md>) | unit/integration/external tests, fixtures, run commands |
| [Architecture tests (ArchUnitNET)](<Docs/Разработка/Архитектурные тесты (ArchUnitNET).md>) | namespace/attribute/transitive rules, baseline |
| [Code style](<Docs/Разработка/Стиль кода.md>) | formatting, declarations, EF Core/JSON, external sources |
| [Serena practice](<Docs/Разработка/Serena — наш стек и практика работы.md>) | MCP navigation, root, warm-up |
| [Licenses and third-party dependencies](<Docs/Разработка/Лицензии и внешние зависимости.md>) | audit, MIT, notices |

## Status

Status: v0.1 template (pre-1.0). Russian is the default README ([README.md](README.md)); this is the
English version. Backlog — `Issues/Backlog`. License — MIT, see below.

## License

MIT — see [LICENSE](LICENSE). Third-party packages and tools are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Two components need a note:

- The vendored `serena-dotnet` tests use FluentAssertions under the Xceed Community License: free for
  open-source and non-commercial use, commercial use requires a paid Xceed license.
- `Tools/fetch-source` uses `UTF.Unknown` under MPL-1.1: weak copyleft — the obligations apply only to
  the library's own files, which are used unmodified. The notice and source link are in
  [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

The AGPL `iText` dependency was removed together with `Tools/xlsx-pdf-inspect` (task `15.1`); it stays
only in projects that still need that tool.

## Name

`Solo .NET Harness` is the project name; the repository is `solo-dotnet-harness`.

- **Tagline:** Solo-first .NET harness for AI coding agents.
- **Description:** A repo-level harness for a solo .NET developer working with AI coding agents:
  rules, skills, C# tools, issue queue and worktrees. Solo-first, not solo-only.
- **Topics:** `ai-agents`, `agent-harness`, `coding-agent`, `agents-md`, `dotnet`, `csharp`,
  `issue-driven-development`, `worktree`, `solo-developer`.
- **Scope:** built for one owner and one active agent loop; contributors can join separate task
  branches; team-ready extension points are documented in "Solo-first, not solo-only".

The name was checked on 29.11.2026: no exact `solo-dotnet-harness` project or GitHub account;
the NuGet id is free. See task `006`.

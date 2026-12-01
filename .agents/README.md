# Agent setup

This setup starts from EventSourcing.JVM's shared skills, command pointers and session hooks, with .NET formatting and compilation adapted from Ogooreck. Claude Code, Codex and OpenCode share the canonical files under `.agents`.

## Prerequisites

Use Node.js 24 or newer to run the TypeScript hooks and tests directly, without npm dependencies. Application checks need the .NET SDK used by the projects. The local tool manifest in `.config/dotnet-tools.json` pins Fantomas to Ogooreck's version; run `dotnet tool restore` to install it.

## Skills

The skill body lives in `.agents/skills/<name>/SKILL.md`. Codex and OpenCode discover skills there. Claude Code commands in `.claude/commands/` and OpenCode commands in `.opencode/commands/` are thin pointers to the same body.

The shared workflows are `brainstorm`, `specification`, `review-specification`, `plan`, `review-plan`, `implement-step`, `review-implementation`, `run-plan`, `diataxis` and `readme-writer`. They retain the JVM workflow conventions: numbered criteria, revisioned specs and plans, progress notes, fresh-context reviews, and explicit outcomes for implementation steps. The README skill is adapted for this repository's .NET samples and workshops.

To add a skill, write its canonical `SKILL.md` with `name` and `description` front matter, then add a command pointer in both agent command directories. `CLAUDE.md` imports the repository's `AGENTS.md`.

## Change check

After a file-edit tool runs, the hook records the nearest `.csproj` or `.fsproj`. A project or solution file edit records that exact file, so a folder with several solutions is unambiguous. Shared `.props`, `.targets`, `.editorconfig`, root SDK or NuGet settings, and files without one identifiable owning project record `EventSourcing.NetCore.slnx`.

When the agent stops, the hook checks each recorded target:

| Target | Format | Compile |
| --- | --- | --- |
| C# project | `dotnet format <project>` | `dotnet build <project>` |
| F# project | `dotnet tool restore`, then `dotnet fantomas <project-folder>` | `dotnet build <project>` |
| Solution | `dotnet format <solution>`, `dotnet tool restore`, then `dotnet fantomas <solution-folder>` | `dotnet build <solution>` |

Checks run from the repository root with explicit project or solution paths. The .NET SDK handles package restore during formatting and compilation. A failed formatter or tool restore stops that target's check before compilation. Tests are run separately by the agent, according to `AGENTS.md`; the stop hook does not start Docker or run tests.

Documentation, agent configuration and tool manifests do not trigger application builds. Build outputs (`bin`, `obj`, `build`), Git metadata and files outside the repository are ignored. The source and runtime-configuration extensions recognized by the hook are listed in `hooks/edited-packages.ts`. Files written by shell scripts are not recorded automatically: run the equivalent checks manually after scripted edits.

The hooks use edit-tool inputs, rather than `git diff`, so existing uncommitted changes do not choose which projects to check. A formatter can change other files in a recorded project, or throughout a recorded solution. Inspect its diff before finishing. A project's build also builds its references, but does not check all downstream consumers; run the affected tests yourself when shared Core code changes.

| Agent | On edit | On stop | Configuration |
| --- | --- | --- | --- |
| Claude Code | `PostToolUse` on `Edit\|Write\|MultiEdit\|NotebookEdit` runs `record-edit.ts` | `Stop` runs `validate-change.ts` | `.claude/settings.json` |
| Codex | `PostToolUse` on `apply_patch\|Edit\|Write` runs `record-edit.ts` | `Stop` runs `validate-change.ts` | `.codex/hooks.json` |
| OpenCode | `tool.execute.after` on `edit`, `write`, `apply_patch` | `session.status` with `idle` status | `.opencode/plugins/validate-change.ts` |

Claude Code and Codex store one target per line at `.agents/.cache/agent-check/<session_id>`, ignored by Git. Passing targets are removed; failed targets remain for the next stop. Failure returns exit code 2 with check output. A missing or invalid session id skips recording, and `stop_hook_active` skips recursive stop checks. The repository root is resolved through Git even when the session works in a subdirectory. A failed marker write never blocks an edit.

OpenCode keeps edited targets per session in memory. Its asynchronous idle check reports failures through an error toast and the OpenCode log. It runs only one check at a time.

Hook configuration follows the upstream [Claude Code hook reference](https://code.claude.com/docs/en/hooks) and [Codex hook reference](https://learn.chatgpt.com/docs/hooks). Restart or reload the agent after installing the setup, and enable project hooks if the client requires project trust. The commands require `node` and `git` on `PATH`; Codex's hook command uses a POSIX-compatible shell, as in the source repositories. The stop timeout is 300 seconds, so a cold restore or full solution check can need a manual run.

## Manual checks

From the repository root:

```shell
dotnet format Core/Core.csproj
dotnet build Core/Core.csproj
dotnet tool restore
dotnet fantomas Sample/ECommerce.Equinox/ECommerce.Domain
dotnet build Sample/ECommerce.Equinox/ECommerce.Domain/ECommerce.Domain.fsproj
```

For shared build settings, use `dotnet format EventSourcing.NetCore.slnx`, `dotnet tool restore`, `dotnet fantomas .` and `dotnet build EventSourcing.NetCore.slnx`.

## Hook tests

```shell
node --test .agents/hooks/*.spec.ts .opencode/plugins/*.spec.ts
```

Tests use Node's built-in test runner and need no dependency installation. Integration tests create temporary Git repositories and put a fake `dotnet` executable on the child process's `PATH`. They verify project selection, the formatter/build order, both languages, session isolation, failed-check output and retries without running application builds or changing global process state. The fixtures remove their temporary repositories after each suite. Their executable shims require a POSIX shell.

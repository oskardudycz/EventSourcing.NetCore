# EventSourcing.NetCore

Tutorials, workshops and samples about Event Sourcing and event-driven design in C# and F#. See `README.md` for what each part teaches.

## Project structure

- `Core/` and `Core.*`: shared aggregates, event stores, messaging, serialization, web API and testing helpers. The adjacent `*.Tests` projects test these components.
- `Sample/`: independent examples, including Helpdesk with Marten and Wolverine, ECommerce, KurrentDB, HotelManagement, EventsVersioning, projections and the CRUDToCQRS progression. `Sample/ECommerce.Equinox` is written in F#.
- `Workshops/IntroductionToEventSourcing/`: exercises and `Solved/` examples, with separate exercise and solved solutions.
- `Workshops/BuildYourOwnEventStore/` and `Workshops/EventDrivenArchitecture/`: exercises and their solutions. EventDrivenArchitecture uses `Solutions/`.
- `EventSourcing.Integration.Tests/` and `Marten.Integration.Tests/`: cross-cutting integration tests.

`EventSourcing.NetCore.slnx` is the root solution used by CI. Many samples and workshops also have their own solutions, and some folders have more than one. Always name the project or solution explicitly. Samples can reference the root `Core.*` projects; they are not isolated copies.

Keep workshop exercises and solutions distinct. Change the part the user requested; do not fill in all exercises or synchronize solutions unless the task calls for it.

## Build environment

The projects target .NET 10. CI installs the .NET 10 SDK. `global.json` selects Microsoft.Testing.Platform for `dotnet test`; it does not pin an SDK version. Use `--project` or `--solution` for tests, as the CI workflow does.

Package versions are centralized in `Directory.Packages.props`. Shared build settings are in `Directory.Build.props` and `Core.Build.props`; some samples and workshops have their own `Directory.Build.props` too. Inspect the nearest settings before changing a project.

Integration tests need Docker. Fixtures in `Core.Testing/Fixtures` reuse services from the `eventsourcing` Docker Compose project when available, or start Testcontainers. The root Compose file has profiles including `postgres`, `kurrentdb`, `kafka`, `elasticsearch` and `ci`. Read the fixture and the sample's README to choose the required services. Preserve services that were running before the task.

### Everyday commands

Run from the repository root, replacing the project path with the one you changed:

```shell
dotnet restore EventSourcing.NetCore.slnx
dotnet build Core/Core.csproj
dotnet test --project Core.Tests/Core.Tests.csproj
dotnet test --project Core.Tests/Core.Tests.csproj --filter 'FullyQualifiedName~AggregateWithWhenTests'
dotnet format Core/Core.csproj
dotnet tool restore
dotnet fantomas Sample/ECommerce.Equinox/ECommerce.Domain
dotnet build Sample/ECommerce.Equinox/ECommerce.Domain/ECommerce.Domain.fsproj
```

The local tool manifest in `.config/dotnet-tools.json` pins Fantomas, Ogooreck.Mcp and dotnet-package-skills. Run `dotnet tool restore` before formatting F# or connecting to the test MCP server.

## Code style

Use `.editorconfig` as the source of truth. Apply C# formatting with `dotnet format <project-or-solution>` and F# formatting with `dotnet fantomas <folder-or-file>`. Always run the relevant formatters in apply mode and fix their issues before the final checks. Shared build settings require both formatters across the root solution. The completion hooks format and compile the edited projects; see `.agents/README.md` for their scope.

Nullable reference types, implicit usings and warnings as errors are enabled by `Directory.Build.props`. Follow the existing namespace and file layout in the area you change. Samples teach different approaches deliberately: preserve each example's design instead of imposing one architecture across all of them. Within a sample, group business code by module and feature, following its existing slices, and keep reusable infrastructure in its Core area.

READMEs contain copied code examples, rather than generated MarkdownSnippets output. When changing code shown in a README, update the relevant example too.

## Tests

Tests describe observable usage scenarios. Use Given / When / Then: the state before an operation, the operation, then what the caller observes. Use the existing test helpers in the affected sample and `Core.Testing`, including Ogooreck where it is already used. Before adding, editing or debugging an Ogooreck test, read `.agents/skills/ogooreck-tests/SKILL.md` and follow it. The skill is installed from the version in `Directory.Packages.props`, including for renames and scripted changes. Refresh both installed copies after upgrading Ogooreck; see `.agents/README.md`.

C# tests use xUnit v3 and commonly Shouldly. F# tests also use FsCheck and Unquote. Follow the nearby assertions and scenario helpers. Test behavior through the entry points calling code uses, and use real databases through the existing fixtures for integration tests. Give scenarios independent ids so tests do not depend on execution order or another test's state.

Run the smallest relevant tests through the Ogooreck MCP server’s `ogooreck_test_run` while changing code. Pass the project or solution path and the required test-runner arguments. The server builds the tests and collects their spans; do not build first and then pass `--no-build`. Use `--no-build` only to repeat a successful run whose code has not changed. Start failure, hang and performance investigations from the run result and its spans, using `ogooreck_test_spans`, `ogooreck_find_spans`, `ogooreck_concurrent_spans`, `ogooreck_slowest_steps` or `ogooreck_critical_path`. Every run saves a spans file that can be read later with `ogooreck_import_spans`. If the MCP server is unavailable, restore the local tools and reload the agent connection; report the missing connection instead of silently switching to plain `dotnet test`. Use plain `dotnet test` when investigating a difference between an MCP run and CI, as the package’s skill describes. Shared Core changes can affect several samples, so check the consumers too. Workshop tests may intentionally fail until the exercise is solved; distinguish that from a regression introduced by your change.

## Agent skills

Shared skills live in `.agents/skills/<name>/SKILL.md`. That file is the canonical body, so edit the skill there.

Codex and OpenCode read `.agents/skills/` directly. Claude Code uses the thin pointers in `.claude/commands/<name>.md`. OpenCode also has pointers in `.opencode/commands/<name>.md` for slash commands. When adding a shared skill, add both command pointers.

The brainstorm, specification, planning, implementation and review workflows are copied from EventSourcing.JVM; they are shared with Ogooreck. Use them for the workflows they describe. A routine edit does not need a new specification and plan. The Ogooreck test skill is supplied by its NuGet package rather than maintained here: `.agents/skills/ogooreck-tests` is read by Codex and OpenCode, and `.claude/skills/ogooreck-tests` by Claude Code. Do not edit these installed skill bodies by hand.

See `.agents/README.md` for hook setup, manual checks and limitations. Run hook and plugin tests from the root with:

```shell
node --test .agents/hooks/*.spec.ts .opencode/plugins/*.spec.ts
```

## Verification

The completion hooks format and compile each edited project, without running application tests. C# projects use `dotnet format` then `dotnet build`; F# projects use `dotnet tool restore`, `dotnet fantomas` on the project folder, then `dotnet build`. Shared build settings trigger the root solution check, including both formatters.

For documentation or agent-configuration changes, validate the changed files and configuration. The application build is not required.

Before reporting a code development phase complete, run the relevant tests through `ogooreck_test_run` and the affected CI checks. For the full suite, call the tool once on `EventSourcing.NetCore.slnx` with the Release configuration and the main workflow’s filter, then once on `Marten.Integration.Tests/Marten.Integration.Tests.csproj` with its filter. Let those runs build the current code. The shell commands below describe CI; agent test runs use their matching arguments through MCP. The main workflow in `.github/workflows/build.dotnet.yml` is the source of truth for the full check. It starts `docker compose --profile ci up -d --wait`, generates Wolverine code, restores and builds Release, then runs the suite in two parts:

```shell
dotnet run --project Sample/Helpdesk.Wolverine/Helpdesk.Api/Helpdesk.Api.csproj --configuration Debug -- codegen write
dotnet restore --property:Configuration=Release
dotnet build --configuration Release --no-restore
dotnet test --solution EventSourcing.NetCore.slnx --configuration Release --no-build --filter "Category!=SkipCI&FullyQualifiedName!~Marten.Integration.Tests"
dotnet test --project Marten.Integration.Tests/Marten.Integration.Tests.csproj --configuration Release --no-build --filter "Category!=SkipCI"
```

Run the Marten integration project separately, as CI does. Use `--no-build` only after a successful build of the current code in the same configuration. If a build is interrupted, ask before running it again.

Report which verification commands ran, whether they passed, and why any relevant checks were skipped.

## Working rules

- Use Git worktrees only when explicitly requested by the user.
- Use simple, direct, straightforward language (STE English). Keep explanations concise, example-based, and focused on the problem. Simplify without oversimplifying.
- If a requirement or intended behavior is unclear, ask instead of assuming.
- Do not monkey-patch globals, prototypes, or third-party modules. If a change appears to require monkey-patching, stop and ask first.
- Prefer simple, easily removable code over premature abstractions. Do not introduce a new abstraction unless explicitly requested.
- Do not use comments inside the code unless asked. If you want to do it, review code and make it self-explanatory instead.
- Use a test-first approach for behavior changes. Name tests after observable behavior from the usage perspective, not implementation details.
- Treat questions, design discussions, and requests for opinions as read-only. Wait for explicit approval before editing files or running mutating commands.
- Never reverse a decision already agreed to (a requirement, a behaviour, a test that guards it) unless explicitly approved by that specific reversal. Ask user and explain tradeoffs.
- Plan to use subagents, when available, for independent, non-sequential work that can usefully run in parallel, such as research, repository exploration, focused implementation, verification, and review. Keep user interaction, cross-cutting decisions, and final synthesis in the main context. Ask for that usage before sending them. Don't start subagents with inherit context. Give subagents sufficient context and require concrete, evidence-backed findings so important details are not lost.
- Clean up what you started before you report a task as done: stop the containers, Docker Compose services, other background processes you started, remove the images you pulled only for a check, and delete your temporary files, copies and scratchpad content. Leave what was there before you started, such as containers of other projects or the shared NuGet and npm caches, and report what you removed.
- Do not commit, push, open or edit pull requests, create branches or tags, rebase, reset, or otherwise modify Git history unless the user explicitly asks or a skill being run says so.
- Never add co-author lines (such as `Co-Authored-By`) or "Generated with" footers to commits and pull requests.
- Write commit messages and pull request descriptions for their reader, as the Emmett pull requests are written (for example event-driven-io/emmett#459 and #462). Start with what the reader or the sample's user faced before, described as it was, with a concrete example. Then say what they get now, with a short usage snippet when the change has one, and what is left for later, with its issue. Write plain prose. Use a list only for separate cases, and a plain `Breaking changes:` line instead of headers; add headers only when a long description needs them. Say what the tests check when that tells the reader which behaviour is kept. Leave out process notes, such as what was verified, test counts or how the work was done. Link the issue it fixes (`Fixes #123`). Title it in the past tense with what the reader gets, for example "Ensured that a workflow with a separate inbox decides each input once".
- Explain, do not advocate. No overhype, filler words such as "robust", "seamless" or "comprehensive", or strawman: describe the previous state and the alternatives as they are, not exaggerated to make the change look better.
- Do not add manual line breaks inside Markdown paragraphs. Keep each paragraph on a single line and let the renderer or editor wrap it.

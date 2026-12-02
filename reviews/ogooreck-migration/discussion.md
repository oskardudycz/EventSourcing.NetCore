# Review input: Ogooreck migration

Revision: 1. This is the summary of the agreed discussion that the user approved as input for the implementation review. There is no separate plan, specification or Q&A document. Treat PR #315 as review step 1.

## Scope

Review PR #315, `ogooreck-1.1.1`, against `coding-agent-setup`. The reviewed commits are `08445895` (Apply C# and F# formatting) and `9b3a83c3` (Upgrade Ogooreck and simplify API test scenarios). Use `git diff coding-agent-setup...9b3a83c3`. The underlying shared agent framework is in the still-open PR #314; inspect its code where needed to assess integration, but distinguish pre-existing issues from regressions in this PR.

## Agreed requirements

1. Port the agent setup from EventSourcing.JVM and Ogooreck to this .NET repository. Codex, Claude Code and OpenCode must have the shared skills and commands they need. The base branch supplies the shared workflow and formatting hooks; this PR adds the Ogooreck-specific skill and MCP integration.
2. Upgrade Ogooreck to 1.1.1. Install its package-provided test skill for Codex/OpenCode and Claude Code, and configure its MCP server for all three agents. Use the skill and the MCP tools during test development; installing them alone is insufficient. Do not edit the installed skill bodies manually.
3. Use the standard test-runner reporting dependency required by the MCP server. The user rejected a conditional package-reference-scanning MSBuild workaround and accepted explicit private TRX reporter references in xUnit test projects. Do not reintroduce that workaround.
4. Upgrade Marten and Marten.AspNetCore to a compatible current version. This PR selects 9.64.0. Do not freeze them to an older version to avoid fixing the migration.
5. Finish migrating the existing Ogooreck API tests, including the affected samples and workshop exercise/solution test projects. Follow the shipped Ogooreck skill: readable Given/When/Then tests, one When, observable outcomes, behavior-based names, reusable request steps and named scenario arrays where useful. Do not leave long inline request lambdas or hidden business-state setup in test fixtures. Tests may be split when they cover distinct actions.
6. Prefer Given setup through requests, as clients create that state. Event setup is allowed where it simplifies a multistep event-sourced scenario. Publishing a message from another system is also a valid Given. Keep each sample's architecture and existing observable guards; do not solve workshop exercises or remove their CI exclusions.
7. Preserve meaningful response checks, including business state, response status, generated identifiers, concurrency versions and published messages where the existing scenario checks them. Use independent identifiers and pass the test cancellation token. Follow the skill's guidance for retries and catch-up.
8. Use the application's inherited JSON settings in response expectations. Do not copy serializer settings into tests, invent custom deserialization to bypass the built-in expectations, or weaken checks to hide mismatched payloads.
9. Align Helpdesk's stored JSON and HTTP response format with the Wolverine sample: camelCase fields and string enum values. Use the supported Marten configuration. Keep explicit wire-format checks. The user explicitly rejected adding `PropertyNameCaseInsensitive` as a workaround for old persisted data.
10. These are samples. Show the proper setup for fresh data. Do not add old-data compatibility code, legacy-data tests, migration machinery or projection-rebuild instructions merely to accommodate data produced during development. No Ogooreck release beyond 1.1.1 is required to complete this migration.
11. Apply C# formatting with `dotnet format` and F# formatting with Fantomas, including automatic formatter application in the agent completion hooks. Checking formatting without applying and fixing it does not satisfy the requirement. Whole-solution formatting was explicitly requested and is separated into its own commit.
12. Use Git worktrees only when explicitly requested, and record that rule in AGENTS.md. No worktrees were requested for this work.
13. Use plain, user-focused commits and PR descriptions: no conventional-commit prefixes, coauthor trailers, or test-count filler. PR #315 builds on #314.
14. If a real problem is found, report it directly. Do not silently add an unrelated workaround. Research supported library configuration before making guesses. The relevant official documentation and the installed WolverineFx.Marten 6.61.0 package's source commit were consulted for the JSON alignment.

## Verification already performed

The implementer reports successful `dotnet format EventSourcing.NetCore.slnx --no-restore` and `dotnet fantomas .` application, hook/plugin tests, configuration parsing and `git diff --check`. The final MCP runs build current code in Release: the root solution with `Category!=SkipCI&FullyQualifiedName!~Marten.Integration.Tests`, and Marten.Integration.Tests separately with `Category!=SkipCI`. Both passed. Existing exercise exclusions and explicitly skipped tests remain. Use this evidence as reported evidence, not proof that the review has no findings.

The final root MCP spans file is `/tmp/ogooreck-spans/20261202-072536-41d5c398ecdf43188a9f548c6311b55a.json`. The separate Marten run's file is `/tmp/ogooreck-spans/20261202-072613-261d8cafeedf4725a476c7f040b34dfc.json`. Containers and the Kafka image pulled for testing were removed afterward. Do not start services or rerun the full suite merely to repeat this check during a read-only review.

## Review conventions

Read `AGENTS.md`, `.agents/skills/ogooreck-tests/SKILL.md`, and the nearest build settings for the code being assessed. Do not edit files or change Git history as a reviewer. No earlier review exists for this step. Both axes must inspect every changed file, including the formatting commit, and every affected test. Skip linter/type-checker-only observations and cosmetic wording. Findings need a concrete consequence, supporting code and requirement/rule quotes, file locations, and a proposed ownership tag. Decisions explicitly covered above belong to implementation when violated; do not re-open an agreed requirement as an unresolved design question.

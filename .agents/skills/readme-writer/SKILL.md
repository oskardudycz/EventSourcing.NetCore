---
name: readme-writer
description: Create or update README files for the .NET samples, workshops and shared projects, keeping commands and code examples consistent with the repository.
---

# README maintenance

Read `AGENTS.md`, the existing README, and the code and build configuration for the area being documented. Preserve the README's established structure and user-written explanations. For a narrow change, update only the affected sections.

## Sources of truth

- Use the `.csproj` or `.fsproj` for target frameworks, references and entry points, `Directory.Packages.props` for dependency versions, and the nearest `Directory.Build.props` for build behavior.
- Name the exact project or solution in commands. Some sample folders contain several solutions. This repository uses Microsoft.Testing.Platform: test commands use `dotnet test --project <project>` or `dotnet test --solution <solution>`.
- Check the sample's actual configuration and fixtures before documenting Docker services, connection strings or environment variables. Link to the root `docker-compose.yml` and use the profiles the example needs.
- Read the feature's tests and entry points before describing behavior. Copy C# or F# examples that match the package versions in this repository. Do not copy APIs from newer Ogooreck or Marten sources without checking compatibility.
- Workshop exercises and solutions teach different stages. Keep exercise instructions separate from solution walkthroughs and do not add spoilers to an exercise README unless requested.

## Shape

Let the reader understand what the example teaches, what they need, how to run it and what to observe. Include these when they help:

1. A short purpose statement and the concept the sample demonstrates.
2. Prerequisites supported by the project, including .NET and Docker where needed.
3. Copyable setup, build, run and test commands with the working directory stated.
4. One small example of the behavior, with expected output or events when useful.
5. The modules or slices to read next, and links to related samples or workshop stages.

Use the existing conceptual material in the root README; do not replace it with a NuGet package template. `Core.*` projects are shared repository helpers, so describe the actual use rather than inventing package installation instructions. Do not invent badges, performance claims, supported versions or contributing documents.

For a large README, first gather brief notes about the relevant modules, tests and configuration. Keep research files in the task's working area and remove scratch files when finished. Do not create analysis files in every source directory. Use a fresh-context subagent for a separate writing pass when the workflow calls for it and delegation is authorized; give it concrete source paths and the intended reader.

## Validation

Check relative links, explicit project paths and code examples against the current files. Run new commands when practical and within the task's scope; report commands that were not executed. Keep examples in C# or F# fenced blocks, and commands in shell blocks. Update copied README examples when their source changes. Keep each Markdown paragraph on a single line.

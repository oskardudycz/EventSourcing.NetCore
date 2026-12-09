using System.Text.RegularExpressions;
using ECommerce.Workshop;
using Shouldly;
using Xunit;

namespace ECommerce.WorkshopKit.Tests;

public partial class WorkshopDocsTests
{
    private static readonly string Kit = KitFolder.PathOf("workshop");
    private static readonly string Incidents = Path.Combine(Kit, "e10_incidents");

    private static readonly string[] AgentCalls =
    [
        "search_tempo_traces",
        "get_tempo_trace",
        "query_prometheus",
        "query_loki_logs",
        "alerting_rules_read",
        "execute_sql",
        "getTopicMessagesV2",
        "getConsumerGroupsPage",
        "rabbitmq_broker_"
    ];

    private static readonly Dictionary<string, string[]> WordsWeUse = new()
    {
        ["at-least-once-delivery"] = ["at-least-once"],
        ["idempotent-handling"] = ["idempotent"],
        ["predictable-ids"] = ["predictable id"],
        ["correlation-id-and-causation-id"] = ["correlation id", "causation id"],
        ["trace-context"] = ["trace context"],
        ["outbox-pattern"] = ["outbox"],
        ["store-subscription-and-checkpoint"] = ["store subscription"],
        ["channel-queue-and-routing-key"] = ["routing key"],
        ["retry-policy"] = ["retry policy"],
        ["dead-letter"] = ["dead letter", "dead-letter"],
        ["our-facts-and-their-rumours"] = ["rumour"],
        ["summary-event"] = ["summary event"],
        ["revision-and-global-position"] = ["global position", "seq_id"],
        ["queue-order-and-processing-order"] = ["processing order"],
        ["causally-related-messages"] = ["causally"],
        ["grouping-key"] = ["grouping key"]
    };

    [Fact]
    public void RootReadmeAndItsKitsList_LinkToTheKit()
    {
        var readme = File.ReadAllText(Path.Combine(KitFolder.Sample, "..", "..", "README.md"));

        readme.ShouldContain(
            "### 7.4 [Light and Dark Side of Event-Driven Architecture self-paced kit](./Sample/ECommerce/workshop/)");
        readme.ShouldContain(
            "- [7.4 Light and Dark Side of Event-Driven Architecture self-paced kit](#74-light-and-dark-side-of-event-driven-architecture-self-paced-kit)");
    }

    [Fact]
    public void EveryExercise_HasItsTaskAndItsSolution()
    {
        var folders = FoldersOf(Kit).Where(folder => folder != Incidents).Concat(FoldersOf(Incidents)).ToList();

        folders.ShouldNotBeEmpty();
        foreach (var exercise in folders)
        {
            File.Exists(Path.Combine(exercise, "README.md")).ShouldBeTrue(exercise);
            File.Exists(Path.Combine(exercise, "SOLUTION.md")).ShouldBeTrue(exercise);
        }
    }

    [Fact]
    public void Incidents_AreExerciseTenAndItsReadmeListsEachOfThem()
    {
        var readme = File.ReadAllText(Path.Combine(Incidents, "README.md"));

        readme.ShouldStartWith("# Exercise 10: Incidents");
        FoldersOf(Incidents).Count.ShouldBe(6);
        foreach (var incident in FoldersOf(Incidents))
            readme.ShouldContain($"(./{Path.GetFileName(incident)}/)");
    }

    [Fact]
    public void EveryRelativeLinkOfTheKit_PointsToAFile()
    {
        foreach (var file in MarkdownFilesOf(Kit))
        {
            foreach (Match link in RelativeLink().Matches(File.ReadAllText(file)))
            {
                var target = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, link.Groups[1].Value));
                (File.Exists(target) || Directory.Exists(target)).ShouldBeTrue($"link {link.Groups[1].Value} in {file}");

                var anchor = link.Groups[2].Value;
                if (anchor.Length == 0 || Directory.Exists(target))
                    continue;

                var lines = LineAnchor().Match(anchor);
                if (lines.Success)
                {
                    var lastLine = int.Parse(lines.Groups[3].Success ? lines.Groups[3].Value : lines.Groups[1].Value);
                    File.ReadAllLines(target).Length
                        .ShouldBeGreaterThanOrEqualTo(lastLine, $"line {lastLine} of {link.Groups[1].Value} in {file}");
                }
                else if (target.EndsWith(".md"))
                    HeadingAnchorsOf(target).ShouldContain(anchor[1..], $"anchor {anchor} of {link.Groups[1].Value} in {file}");
            }
        }
    }

    [Fact]
    public void EveryFilePathTheKitNames_Exists()
    {
        foreach (var file in MarkdownFilesOf(Kit))
            foreach (Match path in NamedPath().Matches(File.ReadAllText(file)))
            {
                var name = path.Groups[1].Value;
                (File.Exists(KitFolder.PathOf(name)) || File.Exists(Path.Combine(KitFolder.Sample, "..", "..", name)))
                    .ShouldBeTrue($"{name} named in {file}");
            }
    }

    [Fact]
    public void KitsReadme_ListsEveryExercise()
    {
        var readme = File.ReadAllText(Path.Combine(Kit, "README.md"));

        foreach (var folder in FoldersOf(Kit))
            readme.ShouldContain($"(./{Path.GetFileName(folder)}/)");
    }

    [Fact]
    public void EveryExercise_StartsFromTheAttendeesWorkGivesTheProblemAndLeavesTheCodeToItsSolution()
    {
        foreach (var readme in ExerciseFiles("README.md"))
        {
            var text = File.ReadAllText(readme);

            ShouldContainInOrder(text, readme,
                "## From your own work", "## Why", "## What you'll learn", "## Start", "## Tasks", "## Ask the agent",
                "## Wrap up", "(./SOLUTION.md)");
            text.ShouldContain("<details>", customMessage: readme);
            CodeLink().IsMatch(text).ShouldBeFalse(readme);
        }
    }

    [Fact]
    public void NoExercise_TellsTheCallsTheAgentShouldMakeBeforeTheSolution()
    {
        foreach (var readme in ExerciseFiles("README.md"))
        {
            var askTheAgent = Section(File.ReadAllText(readme), "## Ask the agent");

            foreach (var call in AgentCalls)
                askTheAgent.ShouldNotContain(call, customMessage: readme);
        }
    }

    [Fact]
    public void EverySolution_ListsOneFactPerLineToCheckTheAgentsAnswersAgainst()
    {
        foreach (var solution in ExerciseFiles("SOLUTION.md").Concat(IncidentFiles("SOLUTION.md")))
        {
            var askingTheAgent = Section(File.ReadAllText(solution), "## Asking the agent");
            var checks = Regex.Count(askingTheAgent, "Check its answers? against");
            var listedChecks = Regex.Count(askingTheAgent, "Check its answers? against these facts:\n\n- ");

            checks.ShouldBePositive(solution);
            checks.ShouldBe(listedChecks, solution);
        }
    }

    [Fact]
    public void KitsReadme_DefinesTheWordsTheExercisesUse()
    {
        var readme = Path.Combine(Kit, "README.md");

        File.ReadAllText(readme).ShouldContain("## Words we use");
        foreach (var anchor in WordsWeUse.Keys)
            HeadingAnchorsOf(readme).ShouldContain(anchor);
    }

    [Fact]
    public void EveryExercise_LinksTheDefinitionOfEachWordItUses()
    {
        var files = ExerciseFiles("README.md").Concat(ExerciseFiles("SOLUTION.md"))
            .Concat(IncidentFiles("README.md")).Concat(IncidentFiles("SOLUTION.md"));

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            var lowerCase = LinkTarget().Replace(text, "]").ToLowerInvariant();

            foreach (var (anchor, words) in WordsWeUse)
                if (words.Any(lowerCase.Contains))
                    text.ShouldContain($"({KitReadmeFrom(file)}#{anchor})",
                        customMessage: $"{file} uses '{words[0]}' without linking its definition");
        }
    }

    [Fact]
    public void EveryIncident_HoldsOnlyItsTicketAndNamesNoExercise()
    {
        foreach (var readme in IncidentFiles("README.md"))
        {
            var text = File.ReadAllText(readme);

            ShouldContainInOrder(text, readme, "## The ticket", "## Find out", "## Wrap up", "(./SOLUTION.md)");
            foreach (var forbidden in (string[])["](../../e", "Exercise", "exercise"])
                text.ShouldNotContain(forbidden, customMessage: readme);
            CodeLink().IsMatch(text).ShouldBeFalse(readme);
        }
    }

    [Fact]
    public void NoIncidentReadme_NamesAnExerciseScenarioOrItsFault()
    {
        foreach (var readme in IncidentFiles("README.md"))
        {
            var text = File.ReadAllText(readme);
            var incident = Scenarios.Named(Path.GetFileName(Path.GetDirectoryName(readme)!));

            foreach (var forbidden in (string[])["concurrency-and-consistency", "delivery-guarantees", "compensation-and-deadlines"])
                text.ShouldNotContain(forbidden, customMessage: readme);
            foreach (var fault in incident.Faults)
            {
                text.ShouldNotContain(fault.Id, customMessage: readme);
                text.ShouldNotContain(fault.Label, customMessage: readme);
            }
        }
    }

    private static void ShouldContainInOrder(string text, string file, params string[] parts)
    {
        var from = 0;
        foreach (var part in parts)
        {
            var at = text.IndexOf(part, from, StringComparison.Ordinal);
            at.ShouldBeGreaterThanOrEqualTo(0, $"'{part}' after position {from} in {file}");
            from = at + part.Length;
        }
    }

    private static string KitReadmeFrom(string file) =>
        Path.GetRelativePath(Path.GetDirectoryName(file)!, Path.Combine(Kit, "README.md")).Replace('\\', '/');

    private static IEnumerable<string> ExerciseFiles(string name) =>
        FoldersOf(Kit).Where(folder => folder != Incidents).Select(folder => Path.Combine(folder, name));

    private static IEnumerable<string> IncidentFiles(string name) =>
        FoldersOf(Incidents).Select(folder => Path.Combine(folder, name));

    private static List<string> FoldersOf(string parent) =>
        Directory.GetDirectories(parent).Order(StringComparer.Ordinal).ToList();

    private static IEnumerable<string> MarkdownFilesOf(string folder) =>
        Directory.EnumerateFiles(folder, "*.md", SearchOption.AllDirectories);

    private static string Section(string markdown, string heading)
    {
        var start = markdown.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, heading);
        var end = markdown.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);

        return end < 0 ? markdown[start..] : markdown[start..end];
    }

    private static List<string> HeadingAnchorsOf(string markdown) =>
        File.ReadAllLines(markdown)
            .Where(line => line.StartsWith('#'))
            .Select(line => HeadingAnchorCharacters().Replace(HeadingMarks().Replace(line, "").ToLowerInvariant(), "")
                .Replace(' ', '-'))
            .ToList();

    [GeneratedRegex(@"\]\((\.{1,2}/[^)#\s]*)(#[^)]*)?\)")]
    private static partial Regex RelativeLink();

    [GeneratedRegex(@"#L(\d+)(-L(\d+))?")]
    private static partial Regex LineAnchor();

    [GeneratedRegex(@"`((?:[\w.-]+/)+[\w.-]+\.(?:cs|json|yml|yaml|sql|toml|ts|cshtml))`")]
    private static partial Regex NamedPath();

    [GeneratedRegex(@"\]\([^)]*\.(cs|cshtml)(#[^)]*)?\)")]
    private static partial Regex CodeLink();

    [GeneratedRegex(@"\]\([^)]*\)")]
    private static partial Regex LinkTarget();

    [GeneratedRegex(@"^#+\s*")]
    private static partial Regex HeadingMarks();

    [GeneratedRegex(@"[^a-z0-9 _-]")]
    private static partial Regex HeadingAnchorCharacters();
}

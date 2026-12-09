using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Shouldly;

namespace ECommerce.Tests.Grafana;

public sealed record TempoSpan(string Name, params TempoSpan[] Below);

public sealed class GrafanaApi(Func<Uri> grafanaUrl)
{
    private static readonly TimeSpan Ingestion = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);
    private static readonly HttpClient Http = new();

    public static string TraceWith(IReadOnlyDictionary<string, string> spanAttributes) =>
        "{ " + string.Join(" && ", spanAttributes.Select(attribute => $"span.{attribute.Key} = \"{attribute.Value}\"")) +
        " }";

    public static void Flushed(params IServiceProvider[] apps)
    {
        foreach (var app in apps)
        {
            app.GetService<TracerProvider>()?.ForceFlush();
            app.GetService<MeterProvider>()?.ForceFlush();
            app.GetService<LoggerProvider>()?.ForceFlush();
        }
    }

    public Task ExpectTraceInTempo(string traceQl, TempoSpan root, CancellationToken ct) =>
        Eventually(async () =>
        {
            var spans = new List<RecordedSpan>();
            foreach (var traceId in await TraceIds(traceQl, ct))
                spans.AddRange(await SpansOf(traceId, ct));

            spans.Any(candidate => candidate.Name == root.Name && IsBelow(root, candidate, spans))
                .ShouldBeTrue($"No trace of {traceQl} in Tempo has the spans {root}. Spans in Tempo:\n" +
                              string.Join("\n", spans.Select(span => $"{span.Name} ({span.SpanId} under {span.ParentSpanId})")));
        }, ct);

    public Task ExpectCommandsHandled(string commandType, CancellationToken ct) =>
        ExpectMetricInPrometheus(
            $"sum(eventdriven_command_handling_count_total{{eventdriven_command_type=\"{commandType}\"}})", ct);

    public Task ExpectEventsAppended(string eventType, CancellationToken ct) =>
        ExpectMetricInPrometheus(
            $"sum(eventdriven_event_appending_count_total{{eventdriven_event_type=\"{eventType}\"}})", ct);

    public Task ExpectLogsOf(string serviceName, CancellationToken ct) =>
        ExpectLogsInLoki($"{{service_name=\"{serviceName}\"}}", ct);

    public Task ExpectLogsInLoki(string query, CancellationToken ct) =>
        Eventually(async () =>
        {
            var answer = await Get(Proxied("loki", "/loki/api/v1/query_range", "query", query), ct);
            var lines = answer.GetProperty("data").GetProperty("result").EnumerateArray()
                .SelectMany(stream => stream.GetProperty("values").EnumerateArray())
                .ToList();

            lines.ShouldNotBeEmpty($"Log lines of {query}");
        }, ct);

    public Task ExpectMetricInPrometheus(string query, CancellationToken ct) =>
        Eventually(async () =>
        {
            var answer = await Get(Proxied("prometheus", "/api/v1/query", "query", query), ct);
            var sum = answer.GetProperty("data").GetProperty("result").EnumerateArray()
                .Sum(result => double.Parse(result.GetProperty("value")[1].GetString()!,
                    System.Globalization.CultureInfo.InvariantCulture));

            sum.ShouldBePositive($"Value of {query}");
        }, ct);

    public Task ExpectAlertRuleFiring(string rule, CancellationToken ct) =>
        ExpectAlertRuleFiring(rule, new Dictionary<string, string>(), TimeSpan.FromMinutes(2), ct);

    public Task ExpectAlertRuleFiring(string rule, IReadOnlyDictionary<string, string> labels, TimeSpan within,
        CancellationToken ct) =>
        Eventually(async () => (await AlertsOf(rule, labels, ct)).ShouldNotBeEmpty($"Firing alerts of {rule}"),
            within, ct);

    public Task ExpectAlertRuleNotFiring(string rule, IReadOnlyDictionary<string, string> labels, TimeSpan within,
        CancellationToken ct) =>
        Eventually(async () => (await AlertsOf(rule, labels, ct)).ShouldBeEmpty($"Firing alerts of {rule}"),
            within, ct);

    public async Task<IReadOnlyList<string>> DashboardTitles(CancellationToken ct)
    {
        IReadOnlyList<string> titles = [];
        await Eventually(async () =>
        {
            titles = (await Get("/api/search?type=dash-db", ct)).EnumerateArray()
                .Select(dashboard => dashboard.GetProperty("title").GetString()!)
                .ToList();
            titles.ShouldNotBeEmpty("Dashboards in Grafana");
        }, ct);

        return titles;
    }

    public async Task ExpectValidDashboardQueries(CancellationToken ct)
    {
        foreach (var dashboard in (await Get("/api/search?type=dash-db", ct)).EnumerateArray())
            foreach (var query in QueriesOf(await PanelsOf(dashboard.GetProperty("uid").GetString()!, ct)))
            {
                using var answer = await Http.GetAsync(new Uri(grafanaUrl(), Proxied("prometheus", "/api/v1/query", "query", query)), ct);
                var body = await answer.Content.ReadAsStringAsync(ct);

                body.ShouldContain("\"status\":\"success\"", customMessage: $"Answer of {query}, HTTP {(int)answer.StatusCode}");
            }
    }

    public async Task ExpectDashboardShowing(string dashboardUid, string[] panelTitles, CancellationToken ct)
    {
        foreach (var title in panelTitles)
            await Eventually(async () =>
            {
                var queries = QueriesOf((await PanelsOf(dashboardUid, ct)).Where(panel => TitleOf(panel) == title));
                queries.ShouldNotBeEmpty($"Queries of the panel {title} on {dashboardUid}");

                var shown = new List<double>();
                foreach (var query in queries)
                    shown.AddRange((await Prometheus(query, ct)).Where(value => value > 0));

                shown.ShouldNotBeEmpty($"Data of the panel {title} on {dashboardUid}");
            }, ct);
    }

    public async Task ExpectEachQueryShowing(string dashboardUid, string panelTitle, CancellationToken ct)
    {
        var queries = QueriesOf((await PanelsOf(dashboardUid, ct)).Where(panel => TitleOf(panel) == panelTitle));
        queries.ShouldNotBeEmpty($"Queries of the panel {panelTitle} on {dashboardUid}");

        foreach (var query in queries)
            await Eventually(async () =>
                (await Prometheus(query, ct)).Where(value => value > 0)
                .ShouldNotBeEmpty($"Data of the query {query} of the panel {panelTitle} on {dashboardUid}"), ct);
    }

    private async Task<IReadOnlyList<JsonElement>> PanelsOf(string dashboardUid, CancellationToken ct) =>
        (await Get($"/api/dashboards/uid/{dashboardUid}", ct)).GetProperty("dashboard").GetProperty("panels")
        .EnumerateArray().ToList();

    private static string? TitleOf(JsonElement panel) =>
        panel.TryGetProperty("title", out var title) ? title.GetString() : null;

    private static IReadOnlyList<string> QueriesOf(IEnumerable<JsonElement> panels) =>
        panels
            .SelectMany(panel => panel.TryGetProperty("targets", out var targets) ? targets.EnumerateArray().ToList() : [])
            .Where(target => target.TryGetProperty("expr", out _))
            .Select(target => WithConcreteRanges(target.GetProperty("expr").GetString()!))
            .ToList();

    private static string WithConcreteRanges(string expression) =>
        expression
            .Replace("$__rate_interval", "5m")
            .Replace("$__interval", "5m")
            .Replace("$__range", "1h");

    private async Task<IReadOnlyList<double>> Prometheus(string query, CancellationToken ct) =>
        (await Get(Proxied("prometheus", "/api/v1/query", "query", query), ct))
        .GetProperty("data").GetProperty("result").EnumerateArray()
        .Select(result => double.Parse(result.GetProperty("value")[1].GetString()!,
            System.Globalization.CultureInfo.InvariantCulture))
        .ToList();

    private async Task<IReadOnlyList<JsonElement>> AlertsOf(string rule, IReadOnlyDictionary<string, string> labels,
        CancellationToken ct)
    {
        var answer = await Get("/api/prometheus/grafana/api/v1/rules", ct);

        return answer.GetProperty("data").GetProperty("groups").EnumerateArray()
            .SelectMany(group => group.GetProperty("rules").EnumerateArray())
            .Where(candidate => candidate.GetProperty("name").GetString() == rule)
            .SelectMany(candidate => candidate.TryGetProperty("alerts", out var alerts)
                ? alerts.EnumerateArray().ToList()
                : [])
            .Where(alert => alert.GetProperty("state").GetString()?.StartsWith("Alerting") == true)
            .Where(alert => labels.All(label =>
                alert.GetProperty("labels").TryGetProperty(label.Key, out var value) &&
                value.GetString() == label.Value))
            .ToList();
    }

    public async Task ScreenshotOf(IPage page, string dashboardUid, string file)
    {
        await page.SetViewportSizeAsync(1400, 1700);
        await OpenDashboard(page, dashboardUid);
        await page.ScreenshotAsync(new PageScreenshotOptions { Path = file });
    }

    public async Task ScreenshotOfRow(IPage page, string dashboardUid, string rowTitle, string aPanel, string file)
    {
        await page.SetViewportSizeAsync(1400, 900);
        await OpenDashboard(page, dashboardUid);
        await page.GetByText(rowTitle, new PageGetByTextOptions { Exact = true }).First
            .EvaluateAsync("row => row.scrollIntoView({block: 'start'})");
        await page.GetByText(aPanel).First.WaitForAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync(new PageScreenshotOptions { Path = file });
    }

    public async Task ScreenshotOfAlertRules(IPage page, string folder, string aRule, string file)
    {
        await page.SetViewportSizeAsync(1400, 980);
        await page.GotoAsync(new Uri(grafanaUrl(), $"/alerting/list?view=list&search=namespace:{folder}").ToString());
        await page.GetByText(aRule).First.WaitForAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync(new PageScreenshotOptions { Path = file });
    }

    private async Task OpenDashboard(IPage page, string dashboardUid)
    {
        await page.GotoAsync(new Uri(grafanaUrl(), $"/d/{dashboardUid}?orgId=1&from=now-15m&to=now&kiosk").ToString());
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.Locator("canvas").First.WaitForAsync();
    }

    private async Task<IReadOnlyList<string>> TraceIds(string traceQl, CancellationToken ct)
    {
        var answer = await Get(Proxied("tempo", "/api/search", "q", traceQl), ct);

        return answer.TryGetProperty("traces", out var traces)
            ? traces.EnumerateArray().Select(trace => trace.GetProperty("traceID").GetString()!).ToList()
            : [];
    }

    private async Task<IReadOnlyList<RecordedSpan>> SpansOf(string traceId, CancellationToken ct)
    {
        var answer = await Get($"/api/datasources/proxy/uid/tempo/api/traces/{traceId}", ct);

        return answer.GetProperty("batches").EnumerateArray()
            .SelectMany(batch => batch.GetProperty("scopeSpans").EnumerateArray())
            .SelectMany(scope => scope.GetProperty("spans").EnumerateArray())
            .Select(span => new RecordedSpan(
                span.GetProperty("spanId").GetString()!,
                span.TryGetProperty("parentSpanId", out var parent) ? parent.GetString() ?? "" : "",
                span.GetProperty("name").GetString()!))
            .ToList();
    }

    private static bool IsBelow(TempoSpan expected, RecordedSpan parent, IReadOnlyList<RecordedSpan> spans) =>
        expected.Below.All(child => spans.Any(candidate =>
            candidate.Name == child.Name && IsDescendant(candidate, parent, spans) && IsBelow(child, candidate, spans)));

    private static bool IsDescendant(RecordedSpan span, RecordedSpan ancestor, IReadOnlyList<RecordedSpan> spans)
    {
        for (var current = span; current.ParentSpanId != "";)
        {
            if (current.ParentSpanId == ancestor.SpanId)
                return true;

            var parent = spans.FirstOrDefault(candidate => candidate.SpanId == current.ParentSpanId);
            if (parent == null)
                return false;
            current = parent;
        }

        return false;
    }

    private async Task<JsonElement> Get(string path, CancellationToken ct) =>
        await Http.GetFromJsonAsync<JsonElement>(new Uri(grafanaUrl(), path), ct);

    private static string Proxied(string datasource, string path, string parameter, string value) =>
        $"/api/datasources/proxy/uid/{datasource}{path}?{parameter}={Uri.EscapeDataString(value)}";

    private static Task Eventually(Func<Task> check, CancellationToken ct) => Eventually(check, Ingestion, ct);

    private static async Task Eventually(Func<Task> check, TimeSpan within, CancellationToken ct)
    {
        var giveUpAt = DateTime.UtcNow + within;
        while (true)
        {
            try
            {
                await check();
                return;
            }
            catch (Exception) when (DateTime.UtcNow < giveUpAt)
            {
                await Task.Delay(PollInterval, ct);
            }
        }
    }

    private sealed record RecordedSpan(string SpanId, string ParentSpanId, string Name);
}

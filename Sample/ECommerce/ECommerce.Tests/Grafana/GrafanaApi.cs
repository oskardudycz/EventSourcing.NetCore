using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Shouldly;

namespace ECommerce.Tests.Grafana;

public sealed record TempoSpan(string Name, params TempoSpan[] Below);

public sealed class GrafanaApi(TestGrafana grafana)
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
        await Http.GetFromJsonAsync<JsonElement>(new Uri(grafana.Url, path), ct);

    private static string Proxied(string datasource, string path, string parameter, string value) =>
        $"/api/datasources/proxy/uid/{datasource}{path}?{parameter}={Uri.EscapeDataString(value)}";

    private static async Task Eventually(Func<Task> check, CancellationToken ct)
    {
        var giveUpAt = DateTime.UtcNow + Ingestion;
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

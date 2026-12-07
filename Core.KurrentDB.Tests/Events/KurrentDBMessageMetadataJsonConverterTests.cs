using System.Diagnostics;
using System.Text.Json;
using Core.KurrentDB.Events;
using Core.OpenTelemetry;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using Shouldly;
using Xunit;

namespace Core.KurrentDB.Tests.Events;

public class KurrentDBMessageMetadataJsonConverterTests
{
    private readonly JsonSerializerOptions serializerOptions = new()
    {
        Converters = { new KurrentDBMessageMetadataJsonConverter() }
    };
    private readonly ActivityScope activityScope = new();

    public KurrentDBMessageMetadataJsonConverterTests()
    {
        Activity.DefaultIdFormat = ActivityIdFormat.W3C;
        ActivitySourceProvider.AddDummyListener();
        TelemetryPropagator.UseDefaultCompositeTextMapPropagator();
    }

    [Fact]
    public void Serialize_ForNonEmptyMessageMetadata_ShouldSucceed()
    {
        // Given
        using var activity = activityScope.Start("test", new StartActivityOptions())!;

        var propagationContext = new PropagationContext(activity.Context, Baggage.Current);

        // When
        var json = JsonSerializer.Serialize(propagationContext, serializerOptions);

        json.ShouldBe(
                $"{{\"$correlationId\":\"{activity.Context.TraceId}\",\"$causationId\":\"{activity.Context.SpanId}\",\"traceparent\":\"00-{propagationContext.ActivityContext.TraceId}-{propagationContext.ActivityContext.SpanId}-01\"}}");
    }

    [Fact]
    public void Deserialize_ForNonEmptyMessageMetadata_ShouldSucceed()
    {
        // Given
        const string traceId = "83c414374747d7383946dcf56830cb79";
        const string spanId = "0c180e05010f2d3f";
        var expectedPropagationContext = new PropagationContext(
            new ActivityContext(
                ActivityTraceId.CreateFromString(traceId),
                ActivitySpanId.CreateFromString(spanId),
                ActivityTraceFlags.Recorded,
                isRemote: true
            ),
            Baggage.Create()
        );
        var json =
            $"{{\"$correlationId\":\"{traceId}\",\"$causationId\":\"{spanId}\",\"traceparent\":\"00-{traceId}-{spanId}-01\"}}";

        // When
        var propagationContext = JsonSerializer.Deserialize<PropagationContext>(json, serializerOptions);

        propagationContext.ShouldBe(expectedPropagationContext);
    }
}

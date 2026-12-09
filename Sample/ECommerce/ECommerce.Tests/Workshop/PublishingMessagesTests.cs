using Shipments.Messaging;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Workshop.WorkshopRequests;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests.Workshop;

[Trait("Category", "SkipCI")]
public class PublishingMessagesTests(ECommerceApps apps)
{
    private const string ConfirmPackageSentType = "Shipments.Messaging.ConfirmPackageSent";
    private readonly string shipmentId = $"urn:ecommerce:shipment:{Guid.NewGuid()}";
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    [Fact]
    public Task TheWebApiDocumentOffersPublishingAMessage() =>
        apps.Payments.Given()
            .When(Get("/openapi/payments.json"))
            .Then([
                ExpectResponse(OK, Satisfying(async response =>
                    (await response.Content.ReadAsStringAsync(ct)).ShouldContain("\"/messages\"")))
            ], ct);

    [Fact]
    public Task PublishingAMessage_ReachesTheBus() =>
        apps.Shipments.Given()
            .When(PublishMessage(ConfirmPackageSentType, new { shipmentId, carrier = "DHL", trackingNumber = "123" }))
            .Then([
                ExpectResponse(OK),
                ExpectPublishedIn(apps.OnKafka.Published, new ConfirmPackageSent(shipmentId, "DHL", "123", null))
            ], ct);

    [Fact]
    public Task PublishingAMessageWithIdsInItsHeaders_KeepsTheIds()
    {
        var correlationId = Guid.NewGuid().ToString();
        var causationId = Guid.NewGuid().ToString();
        var customerId = Guid.NewGuid().ToString();

        return apps.Shipments.Given()
            .When(PublishMessage(ConfirmPackageSentType, new { shipmentId, carrier = "DHL", trackingNumber = "123" },
                CorrelationId(correlationId), CausationId(causationId), CustomerId(customerId)))
            .Then([
                ExpectResponse(OK),
                ExpectTrace(Span("handle ConfirmPackageSent", new Dictionary<string, string>
                {
                    ["messaging.message.correlation_id"] = correlationId,
                    ["messaging.message.causation_id"] = causationId,
                    ["customerId"] = customerId
                }))
            ], ct);
    }

    [Fact]
    public Task PublishingAMessageThatLacksAField_IsRefusedSayingWhy() =>
        apps.Shipments.Given()
            .When(PublishMessage(ConfirmPackageSentType, new { shipmentId, carrier = "DHL" }))
            .Then([
                ExpectResponse(BadRequest, Satisfying(async response =>
                {
                    var body = await response.Content.ReadAsStringAsync(ct);
                    body.ShouldContain("ConfirmPackageSent");
                    body.ShouldContain("trackingNumber");
                })),
                ExpectNothingPublishedIn(apps.OnKafka.Published)
            ], ct);
}

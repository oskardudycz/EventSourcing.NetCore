using Microsoft.AspNetCore.Mvc;
using Payments.Messaging;

namespace Payments.Api.CheckoutSessions;

public static class CheckoutSessionEndpoints
{
    private const string Document = "payments";
    private const string Tag = "Payments";

    public static IEndpointRouteBuilder MapCheckoutSessionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/payments/{paymentId}/checkout-session",
                async (
                    string paymentId,
                    CreateCheckoutSessionRequest request,
                    [FromServices] PaymentFacade payments,
                    [FromServices] LongPollingDeadline longPolling,
                    CancellationToken ct
                ) =>
                {
                    var session = await payments.CreateCheckoutSession(
                        new CreateCheckoutSession(
                            new PaymentId($"urn:ecommerce:payment:{paymentId}"),
                            request.ReferenceId,
                            request.SuccessUrl,
                            request.CancelUrl),
                        longPolling.Deadline,
                        ct);

                    return Results.Ok(new CheckoutSessionResponse(session.Url, session.ExpiresAt));
                })
            .WithGroupName(Document)
            .WithTags(Tag)
            .WithName("CreateCheckoutSession")
            .Produces<CheckoutSessionResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway);

        return endpoints;
    }
}

public record CreateCheckoutSessionRequest(string ReferenceId, Uri SuccessUrl, Uri CancelUrl);

public record CheckoutSessionResponse(Uri Url, DateTimeOffset ExpiresAt);

public record LongPollingDeadline(TimeSpan Deadline);

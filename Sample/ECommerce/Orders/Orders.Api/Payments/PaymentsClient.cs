using System.Net;
using Microsoft.AspNetCore.Mvc;

namespace Orders.Api.Payments;

public class PaymentsClient(HttpClient http)
{
    public async Task<CheckoutSessionResponse> CreateCheckoutSession(
        string paymentTail,
        CreateCheckoutSessionRequest request,
        CancellationToken ct
    )
    {
        using var response = await Send(paymentTail, request, ct);

        if (response.IsSuccessStatusCode)
            return await SessionOf(response, ct);

        var detail = await DetailOf(response, ct);

        throw response.StatusCode switch
        {
            HttpStatusCode.NotFound => new KeyNotFoundException(detail),
            HttpStatusCode.Conflict => new InvalidOperationException(detail),
            HttpStatusCode.BadGateway => new GatewayException(detail),
            _ => new GatewayException(detail)
        };
    }

    private async Task<HttpResponseMessage> Send(
        string paymentTail,
        CreateCheckoutSessionRequest request,
        CancellationToken ct
    )
    {
        try
        {
            return await http.PostAsJsonAsync($"/payments/{paymentTail}/checkout-session", request, ct);
        }
        catch (HttpRequestException unreachable)
        {
            throw new GatewayException($"Payments is unreachable: {unreachable.Message}");
        }
    }

    private static async Task<CheckoutSessionResponse> SessionOf(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<CheckoutSessionResponse>(ct)
                   ?? throw new GatewayException("Payments answered without a checkout session");
        }
        catch (Exception unreadable) when (unreadable is System.Text.Json.JsonException or NotSupportedException)
        {
            throw new GatewayException($"Payments answered with an unreadable checkout session: {unreadable.Message}");
        }
    }

    private static async Task<string> DetailOf(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return (await response.Content.ReadFromJsonAsync<ProblemDetails>(ct))?.Detail
                   ?? response.ReasonPhrase ?? response.StatusCode.ToString();
        }
        catch (Exception unreadable) when (unreadable is System.Text.Json.JsonException or NotSupportedException)
        {
            return response.ReasonPhrase ?? response.StatusCode.ToString();
        }
    }
}

public record CreateCheckoutSessionRequest(string ReferenceId, Uri SuccessUrl, Uri CancelUrl);

public record CheckoutSessionResponse(Uri Url, DateTimeOffset ExpiresAt);

public class GatewayException(string message): Exception(message);

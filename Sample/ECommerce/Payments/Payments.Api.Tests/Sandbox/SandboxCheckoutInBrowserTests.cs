using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Core.Messaging;
using Marten;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Payments.Api.CheckoutSessions;
using Payments.Messaging;
using Shouldly;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Payments.Api.Tests.Sandbox;

[Trait("Category", "SkipCI")]
public class SandboxCheckoutInBrowserTests: IAsyncLifetime
{
    private static readonly Regex CheckoutPage = new(".*/sandbox/checkout/.*");

    private readonly PaymentsApplicationFactory factory = new();
    private readonly List<string> failedResponses = [];
    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;
    private PaymentId PaymentId => PaymentId.DerivedFrom(referenceId);

    private IPlaywright playwright = null!;
    private IBrowser browser = null!;
    private IPage page = null!;
    private Uri baseAddress = null!;

    public async ValueTask InitializeAsync()
    {
        factory.UseKestrel(0);
        factory.StartServer();
        baseAddress = new Uri(factory.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First());

        playwright = await Playwright.CreateAsync();
        browser = await playwright.Chromium.LaunchAsync();
        page = await browser.NewPageAsync();
        page.Response += (_, response) =>
        {
            if (response.Status >= 400 && response.Url.StartsWith(baseAddress.ToString(), StringComparison.Ordinal))
                failedResponses.Add($"{response.Status} {response.Url}");
        };
    }

    [Fact]
    public async Task PayNowOpensThePaymentPageWithTheCardFormAndTheWayBack()
    {
        var checkout = await OrderAwaitingPayment();

        await PaysNow(checkout);

        await Expect(page).ToHaveURLAsync(CheckoutPage);
        await Expect(page.GetByText("Pay with card")).ToBeVisibleAsync();
        await Expect(page.GetByText("Back to Demo Shop")).ToBeVisibleAsync();
        failedResponses.ShouldBeEmpty();
    }

    [Fact]
    public async Task TheCardNumberFieldSuggestsTheTestCardsAndWhatEachDoes()
    {
        var checkout = await OrderAwaitingPayment();

        await PaysNow(checkout);

        var testCards = page.Locator("#test-cards option");
        await Expect(testCards).ToHaveCountAsync(2);
        await Expect(testCards.Nth(0)).ToHaveAttributeAsync("value", "4242 4242 4242 4242");
        await Expect(testCards.Nth(1)).ToHaveAttributeAsync("value", "4000 0000 0000 0002");
    }

    [Fact]
    public async Task ADeclinedCardStaysOnThePageAndChangesNothingSoTheCustomerCanTryAgain()
    {
        var checkout = await OrderAwaitingPayment();
        await PaysNow(checkout);
        var eventsBefore = await PaymentEvents();

        await TriesADeclinedCard();

        await Expect(page).ToHaveURLAsync(CheckoutPage);
        await Expect(page.GetByText("Your card was declined.")).ToBeVisibleAsync();
        await Expect(page.GetByText("Pay with card")).ToBeVisibleAsync();
        (await PaymentEvents()).ShouldBe(eventsBefore);
    }

    public async ValueTask DisposeAsync()
    {
        await browser.DisposeAsync();
        playwright.Dispose();
        await factory.DisposeAsync();
    }

    private async Task<CheckoutSessionResponse> OrderAwaitingPayment()
    {
        await factory.Services.GetRequiredService<IMessageBus>()
            .Publish([new AuthorizePayment(PaymentId.Value, referenceId, 200, null, null)], ct);

        using var client = new HttpClient { BaseAddress = baseAddress };
        var orderPage = new Uri(baseAddress, $"/shop/orders/{PaymentId.Tail}");
        var response = await client.PostAsJsonAsync(
            $"/payments/{PaymentId.Tail}/checkout-session",
            new CreateCheckoutSessionRequest(referenceId, orderPage, orderPage),
            ct);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<CheckoutSessionResponse>(ct))!;
    }

    private Task PaysNow(CheckoutSessionResponse checkout) =>
        page.GotoAsync(new Uri(baseAddress, checkout.Url).ToString());

    private async Task TriesADeclinedCard()
    {
        await page.Locator("#cardNumber").FillAsync("4000 0000 0000 0002");
        await page.Locator("button.pay").ClickAsync();
    }

    private async Task<IReadOnlyList<long>> PaymentEvents()
    {
        await using var session = factory.Services.GetRequiredService<IDocumentStore>().QuerySession();
        var events = await session.Events.FetchStreamAsync(PaymentId.Value, token: ct);

        return events.Select(@event => @event.Version).ToList();
    }
}

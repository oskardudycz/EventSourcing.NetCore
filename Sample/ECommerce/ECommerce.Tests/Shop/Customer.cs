using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Shouldly;

namespace ECommerce.Tests.Shop;

public sealed class Customer(ShopInBrowser shop, string name)
{
    private Guid? customerId;

    public Customer(ShopInBrowser shop) : this(shop, $"Marty McFly {Guid.NewGuid()}")
    {
    }

    public Guid CustomerId => customerId.ShouldNotBeNull("The customer id, which the shop gives at login");

    public string OrderTail => $"{CustomerId}-1";

    public string Order => $"/shop/customers/{CustomerId}/orders/{OrderTail}";

    private IPage Page => shop.Page;

    public async Task LogsIn()
    {
        await TypesTheirName();
        await PressesLogIn();
    }

    public async Task TypesTheirName()
    {
        await Page.GotoAsync(shop.Url("/shop"));
        await Page.GetByLabel("Your name").FillAsync(name);
    }

    public async Task PressesLogIn()
    {
        await Button("Log in").ClickAsync();
        await Page.WaitForURLAsync(new Regex(".*/products$"));
        customerId = Guid.Parse(new Uri(Page.Url).AbsolutePath.Split('/')[3]);
    }

    public async Task AddsToCart(int product)
    {
        await Page.GotoAsync(shop.Url($"/shop/customers/{CustomerId}/products"));
        await Button("Add to cart").Nth(product).ClickAsync();
        await Page.WaitForURLAsync(new Regex(".*/cart$"));
    }

    public async Task ChecksOut()
    {
        await Button("Check out").ClickAsync();
        await Page.WaitForURLAsync(new Regex(".*/orders/.*"));
    }

    public async Task PaysNow()
    {
        await Button("Pay now").ClickAsync();
        await Page.WaitForURLAsync(new Regex(".*/sandbox/checkout/.*"));
    }

    public async Task PaysWithACardThatWorks()
    {
        await TypesTheTestCard();
        await Pays();
    }

    public Task TypesTheTestCard() =>
        Page.Locator("#cardNumber").FillAsync("4242 4242 4242 4242");

    public async Task Pays()
    {
        await PayButton().ClickAsync();
        await Page.WaitForURLAsync(new Regex(".*" + Regex.Escape(Order) + "$"));
    }

    public Task WaitsUntilTheOrderIs(string progress) => shop.UntilThePageShows(progress);

    public Task OpensTheIdsOfTheOrder() => Page.GetByText("Show ids").ClickAsync();

    public async Task Copies(string id)
    {
        await Page.Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await Button($"Copy the {id} id").ClickAsync();
    }

    public async Task WaitsForTheOrderPageToRefresh()
    {
        for (var refresh = 0; refresh < 2; refresh++)
            await Page.WaitForResponseAsync(response => response.Url.EndsWith(Order, StringComparison.Ordinal));
    }

    public Task OpensOrders() =>
        Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Orders", Exact = true }).ClickAsync();

    private ILocator PayButton() =>
        Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { NameRegex = new Regex(@"^Pay \$") });

    private ILocator Button(string buttonName) =>
        Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = buttonName });
}

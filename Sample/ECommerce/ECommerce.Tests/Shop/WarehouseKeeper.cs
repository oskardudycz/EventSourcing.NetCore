using Microsoft.Playwright;

namespace ECommerce.Tests.Shop;

public sealed class WarehouseKeeper(ShopInBrowser shop)
{
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(30);

    public Task SendsThePackageOf(Customer customer) =>
        shop.InAnotherTab(tab => Press(tab, customer, "Send"));

    public Task SendsThePackageOf(Customer customer, string screenshotBefore) =>
        shop.InAnotherTab(async tab =>
        {
            await (await PackageOf(tab, customer)).WaitForAsync();
            await ShopInBrowser.ScreenshotOf(tab, screenshotBefore);
            await Press(tab, customer, "Send");
        });

    public Task RejectsThePackageOf(Customer customer) =>
        shop.InAnotherTab(tab => Press(tab, customer, "Reject"));

    private async Task Press(IPage tab, Customer customer, string button)
    {
        var package = await PackageOf(tab, customer);
        await package.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = button }).ClickAsync();
        await tab.WaitForURLAsync(url => url.EndsWith("/sandbox/warehouse", StringComparison.Ordinal));
    }

    private async Task<ILocator> PackageOf(IPage tab, Customer customer)
    {
        var row = tab.Locator($"tr:has(td[title='{customer.OrderTail}'])");
        var giveUpAt = DateTime.UtcNow + GiveUpAfter;

        await tab.GotoAsync(shop.Url("/sandbox/warehouse"));
        while (await row.CountAsync() == 0 && DateTime.UtcNow < giveUpAt)
        {
            await tab.WaitForTimeoutAsync(50);
            await tab.ReloadAsync();
        }

        return row;
    }
}

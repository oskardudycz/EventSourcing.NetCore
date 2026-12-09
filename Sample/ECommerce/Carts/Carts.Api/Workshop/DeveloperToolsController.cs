using ECommerce.Workshop;
using Microsoft.AspNetCore.Mvc;
using Shop.Pages;

namespace Carts.Api.Workshop;

[ApiExplorerSettings(IgnoreApi = true)]
public class DeveloperToolsController(WorkshopApps apps, WorkshopScenario running): Controller
{
    public record Page(
        string? Scenario,
        IReadOnlyList<WorkshopScenario.LiveSwitch> Switches,
        bool OffersTheSlowView,
        bool OffersTwoConsumersPerQueue,
        bool TwoConsumersPerQueueOn,
        bool LoggedIn,
        bool SlowViewOn
    );

    [HttpGet("developer-tools")]
    public async Task<IActionResult> Show(CancellationToken ct)
    {
        var customer = LoggedInCustomer.From(Request.Cookies[LoggedInCustomer.Cookie]);
        var states = await apps.States(customer?.CustomerId, ct);
        var offeringConsumers = states.Where(state => state.OffersTwoConsumersPerQueue).ToList();

        return View(new Page(
            running.Scenario?.Name,
            states.SelectMany(state => state.Switches)
                .GroupBy(live => live.Id)
                .Select(same => same.First() with { On = same.Any(live => live.On) })
                .ToList(),
            running.OffersTheSlowView,
            offeringConsumers.Count > 0,
            offeringConsumers.Count > 0 && offeringConsumers.All(state => state.TwoConsumersPerQueueOn),
            customer != null,
            states.Any(state => state.SlowViewOn)
        ));
    }

    [HttpPost("developer-tools/faults/{id}")]
    public async Task<IActionResult> SwitchFault(string id, [FromForm] bool on, CancellationToken ct) =>
        await apps.PostToEach($"/workshop/faults/{Uri.EscapeDataString(id)}", on, ct)
            ? BackToThePage()
            : NotFound($"The scenario has no fault '{id}' to switch");

    [HttpPost("developer-tools/slow-view")]
    public async Task<IActionResult> SwitchTheSlowView([FromForm] bool on, CancellationToken ct)
    {
        if (!running.OffersTheSlowView)
            return NotFound("The running scenario offers no slow view");

        var customer = LoggedInCustomer.From(Request.Cookies[LoggedInCustomer.Cookie]);
        if (customer == null)
            return SeeOther("/shop/login");

        await apps.PostToEach($"/workshop/slow-view/{customer.CustomerId}", on, ct);
        return BackToThePage();
    }

    [HttpPost("developer-tools/two-consumers-per-queue")]
    public async Task<IActionResult> SwitchTwoConsumersPerQueue([FromForm] bool on, CancellationToken ct) =>
        await apps.PostToEach("/workshop/two-consumers-per-queue", on, ct)
            ? BackToThePage()
            : NotFound("The running scenario and bus offer no second consumer per queue");

    [HttpPost("shop/named-customers/login")]
    public IActionResult LogInAsNamedCustomer([FromForm] string name)
    {
        if (running.Scenario?.Customer(name) is not { } named)
            return NotFound($"The running scenario has no named customer '{name}'");

        var customer = new LoggedInCustomer(named.Id, named.Name);
        Response.Cookies.Append(LoggedInCustomer.Cookie, customer.CookieValue(),
            new CookieOptions { Path = "/", HttpOnly = true, MaxAge = TimeSpan.FromDays(30) });

        return SeeOther($"/shop/customers/{customer.CustomerId}/products");
    }

    private IActionResult BackToThePage() => SeeOther("/developer-tools");

    private IActionResult SeeOther(string path)
    {
        Response.Headers.Location = path;
        return StatusCode(StatusCodes.Status303SeeOther);
    }
}

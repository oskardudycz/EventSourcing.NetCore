using Microsoft.AspNetCore.Mvc;

namespace Carts.Api.Shop;

[ApiExplorerSettings(IgnoreApi = true)]
[Route("shop")]
public class ShopController: Controller
{
    private static readonly TimeSpan LoginLifetime = TimeSpan.FromDays(30);

    public const string CustomerCookie = "customer";

    public record LoggedInCustomer(Guid CustomerId, string Name)
    {
        public static LoggedInCustomer? From(string? cookie)
        {
            if (cookie == null)
                return null;

            var value = cookie.Split(':', 2);

            return value.Length == 2 && Guid.TryParse(value[0], out var customerId)
                ? new LoggedInCustomer(customerId, value[1])
                : null;
        }

        public string Cookie() => $"{CustomerId}:{Name}";
    }

    public record ShopHeader(Guid CustomerId, string Current);

    [HttpGet("")]
    public IActionResult Start()
    {
        var customer = LoggedInCustomer.From(Request.Cookies[CustomerCookie]);
        if (customer == null)
            return Redirect("/shop/login");

        return Redirect($"/shop/customers/{customer.CustomerId}/products");
    }

    [HttpGet("login")]
    public IActionResult Login() => View();

    [HttpPost("login")]
    public IActionResult LogIn([FromForm] string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Redirect("/shop/login");

        var customer = new LoggedInCustomer(Guid.NewGuid(), name.Trim());
        Response.Cookies.Append(CustomerCookie, customer.Cookie(),
            new CookieOptions { Path = "/", HttpOnly = true, MaxAge = LoginLifetime });

        return Redirect($"/shop/customers/{customer.CustomerId}/products");
    }

    [HttpPost("logout")]
    public IActionResult LogOut()
    {
        TempData.Clear();
        Response.Cookies.Delete(CustomerCookie, new CookieOptions { Path = "/" });

        return Redirect("/shop/login");
    }
}

public record ShopLayout(string GrafanaUrl, string EventCatalogUrl);

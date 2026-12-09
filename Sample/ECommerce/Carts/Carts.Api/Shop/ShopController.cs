using Microsoft.AspNetCore.Mvc;
using Shop.Pages;

namespace Carts.Api.Shop;

[ApiExplorerSettings(IgnoreApi = true)]
[Route("shop")]
public class ShopController: Controller
{
    private static readonly TimeSpan LoginLifetime = TimeSpan.FromDays(30);

    [HttpGet("")]
    public IActionResult Start()
    {
        var customer = LoggedInCustomer.From(Request.Cookies[LoggedInCustomer.Cookie]);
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
        Response.Cookies.Append(LoggedInCustomer.Cookie, customer.CookieValue(),
            new CookieOptions { Path = "/", HttpOnly = true, MaxAge = LoginLifetime });

        return Redirect($"/shop/customers/{customer.CustomerId}/products");
    }

    [HttpPost("logout")]
    public IActionResult LogOut()
    {
        TempData.Clear();
        Response.Cookies.Delete(LoggedInCustomer.Cookie, new CookieOptions { Path = "/" });

        return Redirect("/shop/login");
    }
}

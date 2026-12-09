namespace Shop.Pages;

public record ShopHeader(Guid CustomerId, string Current);

public record ShopLayout(string GrafanaUrl, string EventCatalogUrl);

public record LoggedInCustomer(Guid CustomerId, string Name)
{
    public const string Cookie = "customer";

    public static LoggedInCustomer? From(string? cookie)
    {
        if (cookie == null)
            return null;

        var value = cookie.Split(':', 2);

        return value.Length == 2 && Guid.TryParse(value[0], out var customerId)
            ? new LoggedInCustomer(customerId, value[1])
            : null;
    }

    public string CookieValue() => $"{CustomerId}:{Name}";
}

using System.Text.RegularExpressions;
using Core.Messaging;
using Microsoft.AspNetCore.Builder;

namespace Microsoft.Extensions.Hosting;

public static partial class CustomerOfTheRequest
{
    public static IApplicationBuilder UseCustomerOfTheRequest(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var customer = CustomerPath().Match(context.Request.Path.Value ?? "");

            if (!customer.Success)
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            using var forCustomer = MessageContext.ForCustomer(customer.Groups[1].Value);
            await next(context).ConfigureAwait(false);
        });

    [GeneratedRegex("^(?:/shop)?/customers/([^/]+)")]
    private static partial Regex CustomerPath();
}

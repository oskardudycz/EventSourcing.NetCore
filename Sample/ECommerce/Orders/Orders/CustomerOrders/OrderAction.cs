using System.Text.Json.Serialization;

namespace Orders.CustomerOrders;

[JsonConverter(typeof(JsonStringEnumConverter<OrderAction>))]
public enum OrderAction
{
    PayNow,
    RetryPayment,
    CancelOrder
}

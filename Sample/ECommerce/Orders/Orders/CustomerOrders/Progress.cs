using System.Text.Json.Serialization;

namespace Orders.CustomerOrders;

[JsonConverter(typeof(JsonStringEnumConverter<Progress>))]
public enum Progress
{
    AwaitingPayment,
    PaymentFailed,
    OutOfStock,
    Processing,
    Shipped,
    Completed,
    Canceled,
    ClosedUnpaid
}

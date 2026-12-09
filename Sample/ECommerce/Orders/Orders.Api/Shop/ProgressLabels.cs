using Orders.CustomerOrders;

namespace Orders.Api.Shop;

public static class ProgressLabels
{
    public static string Label(this Progress progress) =>
        progress switch
        {
            Progress.AwaitingPayment => "Awaiting payment",
            Progress.PaymentFailed => "Payment failed",
            Progress.OutOfStock => "Out of stock",
            Progress.Processing => "Processing",
            Progress.Shipped => "Shipped",
            Progress.Completed => "Completed",
            Progress.Canceled => "Canceled",
            Progress.ClosedUnpaid => "Closed unpaid",
            _ => progress.ToString()
        };

    public static bool IsFinal(this Progress progress) =>
        progress is Progress.Completed or Progress.Canceled or Progress.ClosedUnpaid;
}

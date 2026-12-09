namespace Orders.Unpaid;

public record OrderAwaitingPayment(string Id, string OrderId, DateTimeOffset? DueAt);

namespace Orders;

public record PaymentTerms(TimeSpan TimeToPay)
{
    public DateTimeOffset DueAt(DateTimeOffset failedAt) => failedAt + TimeToPay;
}

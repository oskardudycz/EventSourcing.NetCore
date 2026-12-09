namespace ECommerce.Workshop;

public record FaultTimings(TimeSpan StockReservedDelay, TimeSpan SlowSend, TimeSpan SlowWrite)
{
    public static FaultTimings NoFaults() => new(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero);
}

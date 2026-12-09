namespace Core.PostgreSQL.PublishAndDelete;

public enum SweepLocking
{
    RowLocks,
    SingleSweep,
    None
}

public class PublishAndDeleteOutboxOptions
{
    public string Schema { get; set; } = "public";

    public bool CreateSchema { get; set; } = true;

    public int BatchSize { get; set; } = 100;

    public TimeSpan GracePeriod { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromSeconds(5);

    public SweepLocking SweepLocking { get; set; } = SweepLocking.RowLocks;

    public RetryPolicy RetryPolicy { get; set; } = new();
}

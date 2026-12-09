namespace Core.PostgreSQL.OffsetBased;

public class OffsetBasedOutboxOptions
{
    public string Schema { get; set; } = "public";

    public bool CreateSchema { get; set; } = true;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(100);

    public int BatchSize { get; set; } = 100;

    public TimeSpan LockTimeout { get; set; } = TimeSpan.FromSeconds(300);

    public TimeSpan RetryInterval { get; set; } = TimeSpan.FromSeconds(1);

    public string InstanceId { get; set; } = Guid.NewGuid().ToString();
}

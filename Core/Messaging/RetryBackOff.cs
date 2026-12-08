using Polly.Retry;

namespace Core.Messaging;

public static class RetryBackOff
{
    public const int Retries = 2;

    public static RetryStrategyOptions Exponential(TimeSpan initialInterval) =>
        new()
        {
            MaxRetryAttempts = Retries,
            DelayGenerator = arguments => ValueTask.FromResult<TimeSpan?>(
                initialInterval * Math.Pow(2, arguments.AttemptNumber)
                + initialInterval / 2 * Random.Shared.NextDouble())
        };
}

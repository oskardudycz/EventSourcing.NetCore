namespace Core.PostgreSQL.PublishAndDelete;

public class RetryPolicy
{
    public const int DefaultAttempts = 3;

    private readonly List<(Type Failure, int Attempts)> deadLetterRules = [];

    public RetryPolicy DeadLetter<TException>(int afterAttempts = DefaultAttempts) where TException : Exception
    {
        deadLetterRules.Add((typeof(TException), afterAttempts));
        return this;
    }

    public (int Attempts, bool DeadLetters) For(Exception failure)
    {
        for (var current = failure; current != null; current = current.InnerException)
            foreach (var (type, attempts) in deadLetterRules)
                if (type.IsInstanceOfType(current))
                    return (attempts, true);

        return (DefaultAttempts, false);
    }
}

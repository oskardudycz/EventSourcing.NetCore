namespace Core.PostgreSQL;

public class RetryPolicy
{
    public const int DefaultAttempts = 3;

    private readonly List<(Func<Exception, bool> Matches, int Attempts)> deadLetterRules = [];

    public RetryPolicy DeadLetter<TException>(int afterAttempts = DefaultAttempts) where TException : Exception =>
        DeadLetter<TException>(_ => true, afterAttempts);

    public RetryPolicy DeadLetter<TException>(Func<TException, bool> when, int afterAttempts = DefaultAttempts)
        where TException : Exception
    {
        deadLetterRules.Add((failure => failure is TException matching && when(matching), afterAttempts));
        return this;
    }

    public (int Attempts, bool DeadLetters) For(Exception failure)
    {
        for (var current = failure; current != null; current = current.InnerException)
            foreach (var (matches, attempts) in deadLetterRules)
                if (matches(current))
                    return (attempts, true);

        return (DefaultAttempts, false);
    }
}

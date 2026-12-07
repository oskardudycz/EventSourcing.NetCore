namespace Core.Messaging;

public static class RoutingPattern
{
    public static bool Matches(string pattern, string? key) =>
        Matches(pattern.Split('.'), 0, key?.Split('.') ?? [], 0);

    private static bool Matches(string[] pattern, int p, string[] words, int w)
    {
        if (p == pattern.Length)
            return w == words.Length;

        if (pattern[p] == "#")
            return Matches(pattern, p + 1, words, w) || (w < words.Length && Matches(pattern, p, words, w + 1));

        return w < words.Length
               && (pattern[p] == "*" || pattern[p] == words[w])
               && Matches(pattern, p + 1, words, w + 1);
    }
}

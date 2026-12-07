using System.Collections.Concurrent;
using Shouldly;

namespace Core.Testing.Messaging;

public class MessageCatcher
{
    private readonly ConcurrentQueue<object> published = new();

    public IReadOnlyList<object> Published => published.ToList();

    public Task Catch(object message, CancellationToken ct)
    {
        published.Enqueue(message);
        return Task.CompletedTask;
    }

    public void ShouldNotReceiveAnyMessage() =>
        Published.ShouldBeEmpty($"Expected no messages, but recorded:\n{Numbered(Published)}");

    public void ShouldReceiveSingleMessage(object message) =>
        ShouldReceiveMessages(message);

    public void ShouldReceiveMessages(params object[] messages) =>
        Published.ShouldBe(
            messages,
            $"Expected messages:\n{Numbered(messages)}\nRecorded messages:\n{Numbered(Published)}"
        );

    private static string Numbered(IEnumerable<object> messages) =>
        string.Join("\n", messages.Select((message, index) => $"{index + 1}. {message}"));
}

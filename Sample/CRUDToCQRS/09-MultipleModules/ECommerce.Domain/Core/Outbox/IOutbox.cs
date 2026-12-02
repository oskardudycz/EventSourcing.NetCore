namespace ECommerce.Domain.Core.Outbox;

public interface IOutbox
{
    public Task Enqueue(object message);
}

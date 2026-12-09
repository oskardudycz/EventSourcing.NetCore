using Bielu.AspNetCore.AsyncApi.Attributes;

namespace ECommerce.Tests.Documents.SameName.Registered
{
    public record Renamed(string RegisteredId);
}

namespace ECommerce.Tests.Documents.SameName.RegisteredInLongerNamespace
{
    public record Renamed(string LongerId);
}

namespace ECommerce.Tests.Documents.SameName.Unregistered
{
    public record Renamed(int UnregisteredCount);
}

namespace ECommerce.Tests.Documents.SameName
{
    [AsyncApi(AsyncApiMessageNamesTests.Document)]
    public class SameNameMessageHandlers
    {
        [Channel(AsyncApiMessageNamesTests.Document)]
        [ReceiveOperation(typeof(Registered.Renamed), OperationId = "same-names_receive_registered")]
        [Message(typeof(Registered.Renamed), Title = nameof(Registered.Renamed))]
        public void OnRegistered(Registered.Renamed message) => throw new NotImplementedException();

        [Channel(AsyncApiMessageNamesTests.Document)]
        [ReceiveOperation(typeof(RegisteredInLongerNamespace.Renamed), OperationId = "same-names_receive_longer")]
        [Message(typeof(RegisteredInLongerNamespace.Renamed), Title = nameof(RegisteredInLongerNamespace.Renamed))]
        public void OnRegisteredInLongerNamespace(RegisteredInLongerNamespace.Renamed message) =>
            throw new NotImplementedException();

        [Channel(AsyncApiMessageNamesTests.Document)]
        [ReceiveOperation(typeof(Unregistered.Renamed), OperationId = "same-names_receive_unregistered")]
        [Message(typeof(Unregistered.Renamed), Title = nameof(Unregistered.Renamed))]
        public void OnUnregistered(Unregistered.Renamed message) => throw new NotImplementedException();
    }
}

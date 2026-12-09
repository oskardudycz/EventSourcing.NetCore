using System.Reflection;
using System.Text.Json;
using Bielu.AspNetCore.AsyncApi.Attributes;
using Core.Ids;
using Core.Kafka.Messaging;
using Core.Messaging;
using Core.RabbitMQ.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using CartMessages = Carts.Messaging;
using OrderMessages = Orders.Messaging;
using PaymentMessages = Payments.Messaging;
using ShipmentMessages = Shipments.Messaging;

namespace ECommerce.Tests.Messaging;

public class ECommerceMessagingTests(ECommerceApps apps)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private readonly string orderId = OrderMessages.OrderId.Of(Guid.NewGuid()).Value;
    private readonly string cartId = CartMessages.ShoppingCartId.Of(Guid.NewGuid(), 1).Value;
    private readonly Guid customerId = Guid.NewGuid();

    private string PaymentId => PaymentMessages.PaymentId.DerivedFrom(orderId).Value;

    private string ShipmentId => ShipmentMessages.ShipmentId.DerivedFrom(orderId).Value;

    [Fact]
    public void EveryPublishedMessageIsNamedAndReadBackByTheModuleThatPublishesIt() =>
        Modules().ShouldAllBe(module => module.Published.All(message =>
            Equivalent(ReadBack(module.Serializer, module.Serializer, message), message)));

    [Fact]
    public void OrdersTrustTheExternalEventsOfPaymentsShipmentsAndCarts()
    {
        var orders = SerializerOf(apps.OnKafka.Orders.Services);
        var externalEvents = new (MessageSerializer Writer, object Message)[]
        {
            (SerializerOf(apps.OnKafka.Payments.Services),
                new PaymentMessages.PaymentAuthorized(orderId, PaymentId, Now)),
            (SerializerOf(apps.OnKafka.Payments.Services),
                new PaymentMessages.PaymentCaptured(orderId, PaymentId, Now)),
            (SerializerOf(apps.OnKafka.Payments.Services),
                new PaymentMessages.PaymentFailed(orderId, PaymentId, Now)),
            (SerializerOf(apps.OnKafka.Shipments.Services),
                new ShipmentMessages.StockReserved(ShipmentId, orderId, Now)),
            (SerializerOf(apps.OnKafka.Shipments.Services),
                new ShipmentMessages.PackageWasSent(ShipmentId, orderId, "DHL", "JD01", Now)),
            (SerializerOf(apps.OnKafka.Shipments.Services),
                new ShipmentMessages.ShipmentFailed(ShipmentId, orderId,
                    ShipmentMessages.ShipmentFailed.FailureReason.ProductsOutOfStock, Now)),
            (SerializerOf(apps.OnKafka.Carts.Services),
                new CartMessages.ShoppingCartCheckedOut(cartId, customerId, [], 10, Now))
        };

        externalEvents.ShouldAllBe(external =>
            Equivalent(ReadBack(external.Writer, orders, external.Message), external.Message));
    }

    [Fact]
    public void EachModuleTrustsItsOwnMessages() =>
        Modules().ShouldAllBe(module => module.Published.Any() && module.Published.All(message =>
            module.Serializer.IsKnown(module.Serializer.TypeNameOf(message.GetType()))));

    [Fact]
    public void EachModuleDeclaresItsOwnChannelsAndQueues()
    {
        Flat(Modules().ToDictionary(module => module.Name, module => OwnChannels(module.Services)))
            .ShouldBe(Flat(new Dictionary<string, string[]>
            {
                ["carts"] = [CartMessages.ShoppingCartsMessaging.External],
                ["orders"] = [Orders.OrdersMessaging.Internal],
                ["payments"] =
                [
                    Payments.PaymentsMessaging.Requests, Payments.PaymentsMessaging.Responses,
                    Payments.PaymentsMessaging.Internal
                ],
                ["shipments"] =
                [
                    Shipments.ShipmentsMessaging.Requests, Shipments.ShipmentsMessaging.Responses,
                    Shipments.ShipmentsMessaging.Internal
                ]
            }));

        Flat(QueuesOf(apps.OnRabbitMQ)).ShouldBe(Flat(new Dictionary<string, RabbitMQQueue[]>
        {
            ["carts"] = [],
            ["orders"] =
            [
                new(Orders.OrdersMessaging.PaymentsResponses, Payments.PaymentsMessaging.Responses,
                    Orders.OrdersMessaging.ResponsesForOrders),
                new(Orders.OrdersMessaging.ShipmentsResponses, Shipments.ShipmentsMessaging.Responses,
                    Orders.OrdersMessaging.ResponsesForOrders),
                new(Orders.OrdersMessaging.ShoppingCartsExternal, CartMessages.ShoppingCartsMessaging.External, "#"),
                new(Orders.OrdersMessaging.Internal, Orders.OrdersMessaging.Internal, "#")
            ],
            ["payments"] =
            [
                new(Payments.PaymentsMessaging.Requests, Payments.PaymentsMessaging.Requests, "#"),
                new(Payments.PaymentsMessaging.Internal, Payments.PaymentsMessaging.Internal, "#")
            ],
            ["shipments"] =
            [
                new(Shipments.ShipmentsMessaging.Requests, Shipments.ShipmentsMessaging.Requests, "#"),
                new(Shipments.ShipmentsMessaging.Internal, Shipments.ShipmentsMessaging.Internal, "#")
            ]
        }));

        Flat(ConsumerGroupsOf(apps.OnKafka)).ShouldBe(Flat(new Dictionary<string, KafkaConsumerGroup[]>
        {
            ["carts"] = [],
            ["orders"] =
            [
                new(Orders.OrdersMessaging.PaymentsResponses, Payments.PaymentsMessaging.Responses,
                    Orders.OrdersMessaging.ResponsesForOrders),
                new(Orders.OrdersMessaging.ShipmentsResponses, Shipments.ShipmentsMessaging.Responses,
                    Orders.OrdersMessaging.ResponsesForOrders),
                new(Orders.OrdersMessaging.ShoppingCartsExternal, CartMessages.ShoppingCartsMessaging.External, "#"),
                new(Orders.OrdersMessaging.Internal, Orders.OrdersMessaging.Internal, "#")
            ],
            ["payments"] =
            [
                new(Payments.PaymentsMessaging.Requests, Payments.PaymentsMessaging.Requests, "#"),
                new(Payments.PaymentsMessaging.Internal, Payments.PaymentsMessaging.Internal, "#")
            ],
            ["shipments"] =
            [
                new(Shipments.ShipmentsMessaging.Requests, Shipments.ShipmentsMessaging.Requests, "#"),
                new(Shipments.ShipmentsMessaging.Internal, Shipments.ShipmentsMessaging.Internal, "#")
            ]
        }));
    }

    [Fact]
    public void EachModuleDeclaresItsOwnRoutes() =>
        Modules().ShouldAllBe(module => module.Services.GetServices<MessageRoutes>().Count() == 1);

    [Fact]
    public void EachModuleDeclaresItsOwnTypeMapping() =>
        Modules().ShouldAllBe(module => module.Services.GetServices<MessageMapping>().Count() == 1);

    [Fact]
    public void TheTypeMapperIsBuiltFromTheMappingsOfTheModules()
    {
        var mapped = new (IServiceProvider Services, Type Message)[]
        {
            (apps.OnKafka.Carts.Services, typeof(CartMessages.ShoppingCartCheckedOut)),
            (apps.OnKafka.Orders.Services, typeof(OrderMessages.PlaceOrder)),
            (apps.OnKafka.Payments.Services, typeof(PaymentMessages.CapturePayment)),
            (apps.OnKafka.Shipments.Services, typeof(ShipmentMessages.ReserveStock))
        };

        mapped.ShouldAllBe(one =>
            TypeMapperOf(one.Services).ToType(TypeMapperOf(one.Services).ToName(one.Message)) == one.Message);
    }

    [Fact]
    public void EveryPublishedMessageTypeHasAChannelAndARoutingKey() =>
        Modules().ShouldAllBe(module => module.Published.All(message =>
            RouterOf(module.Services).RouteFor(message).Target != null
            && RouterOf(module.Services).RouteFor(message).Key != null));

    [Fact]
    public void EveryChannelAMessageIsRoutedToIsDeclared() =>
        Modules().ShouldAllBe(module => module.Published.All(message =>
            module.Services.GetServices<MessageChannel>().Select(channel => channel.Name)
                .Contains(RouterOf(module.Services).RouteFor(message).Target)));

    [Fact]
    public void ACommandIsRoutedWithTheRoutingKeyOfItsEntity() =>
        RouterOf(apps.OnKafka.Orders.Services).RouteFor(new OrderMessages.CapturePayment(PaymentId, null)).Key
            .ShouldBe("ecommerce.payment." + Urns.TailOf(PaymentId));

    [Fact]
    public void ReserveStockIsRoutedWithTheRoutingKeyOfItsOrder() =>
        RouterOf(apps.OnKafka.Orders.Services).RouteFor(new OrderMessages.ReserveStock(orderId, [], null, null)).Key
            .ShouldBe("ecommerce.order." + Urns.TailOf(orderId));

    [Fact]
    public void ThePublishedMessagesListCoversEveryMessageTheModulesReceive()
    {
        var published = Modules()
            .SelectMany(module => module.Published.Select(message => module.Serializer.TypeNameOf(message.GetType())))
            .ToHashSet();

        var received = Modules()
            .SelectMany(module => ReceivedBy(module.Code).Select(type => module.Serializer.TypeNameOf(type)))
            .ToList();

        received.ShouldNotBeEmpty();
        received.Where(name => !published.Contains(name)).ShouldBeEmpty();
    }

    private record Module(
        string Name,
        IServiceProvider Services,
        MessageSerializer Serializer,
        Assembly Code,
        object[] Published
    );

    private Module[] Modules() =>
    [
        new("carts", apps.OnKafka.Carts.Services, SerializerOf(apps.OnKafka.Carts.Services),
            typeof(CartMessages.ShoppingCartsMessageHandlers).Assembly,
            [new CartMessages.ShoppingCartCheckedOut(cartId, customerId, [], 10, Now)]),
        new("orders", apps.OnKafka.Orders.Services, SerializerOf(apps.OnKafka.Orders.Services),
            typeof(OrderMessages.OrdersInternalMessageHandlers).Assembly,
            [
                new OrderMessages.AuthorizePayment(PaymentId, orderId, 10, null, null),
                new OrderMessages.CapturePayment(PaymentId, null),
                new OrderMessages.CancelPayment(PaymentId, null),
                new OrderMessages.ReserveStock(orderId, [], null, null),
                new OrderMessages.RequestFulfillment(ShipmentId, null),
                new OrderMessages.ReleaseStock(ShipmentId, null),
                new OrderMessages.PlaceOrder(orderId, cartId, customerId, [], 10, null),
                new OrderMessages.RecordOrderPaymentAuthorization(orderId, PaymentId, Now),
                new OrderMessages.RecordOrderStockReservation(orderId, ShipmentId, Now),
                new OrderMessages.RecordOrderPackageSent(orderId, "DHL", "JD01", Now),
                new OrderMessages.RecordOrderPaymentCapture(orderId, PaymentId, Now),
                new OrderMessages.RecordOrderPaymentFailure(orderId, PaymentId, Now, null),
                new OrderMessages.RecordOrderShipmentFailure(orderId, OrderMessages.CancellationReason.Requested, Now),
                new OrderMessages.RetryOrderPayment(orderId, null),
                new OrderMessages.CloseUnpaidOrder(orderId, null),
                new OrderMessages.CancelOrder(orderId, OrderMessages.CancellationReason.Requested, null)
            ]),
        new("payments", apps.OnKafka.Payments.Services, SerializerOf(apps.OnKafka.Payments.Services),
            typeof(PaymentMessages.PaymentsMessageHandlers).Assembly,
            [
                new PaymentMessages.ConfirmPaymentAuthorization(PaymentId, Now, null),
                new PaymentMessages.ConfirmPaymentCapture(PaymentId, null),
                new PaymentMessages.FailPaymentCapture(PaymentId, PaymentMessages.CaptureFailureReason.UnexpectedError,
                    null),
                new PaymentMessages.TimeOutPayment(PaymentId, Now),
                new PaymentMessages.ExpirePaymentAuthorization(PaymentId, Now),
                new PaymentMessages.PaymentAuthorized(orderId, PaymentId, Now),
                new PaymentMessages.PaymentCaptured(orderId, PaymentId, Now),
                new PaymentMessages.PaymentFailed(orderId, PaymentId, Now)
            ]),
        new("shipments", apps.OnKafka.Shipments.Services, SerializerOf(apps.OnKafka.Shipments.Services),
            typeof(ShipmentMessages.ShipmentsMessageHandlers).Assembly,
            [
                new ShipmentMessages.ConfirmPackageSent(ShipmentId, "DHL", "JD01", null),
                new ShipmentMessages.RejectFulfillment(ShipmentId, null),
                new ShipmentMessages.DeliverPackage(ShipmentId, null),
                new ShipmentMessages.StockReserved(ShipmentId, orderId, Now),
                new ShipmentMessages.PackageWasSent(ShipmentId, orderId, "DHL", "JD01", Now),
                new ShipmentMessages.ShipmentFailed(ShipmentId, orderId,
                    ShipmentMessages.ShipmentFailed.FailureReason.ProductsOutOfStock, Now)
            ])
    ];

    private static (string Module, T Declared)[] Flat<T>(Dictionary<string, T[]> declarations) =>
        declarations.SelectMany(module => module.Value.Select(declared => (module.Key, declared))).ToArray();

    private static string[] OwnChannels(IServiceProvider services) =>
        services.GetServices<MessageChannel>()
            .Where(channel => !channel.OwnedByAnotherModule)
            .Select(channel => channel.Name)
            .ToArray();

    private static Dictionary<string, RabbitMQQueue[]> QueuesOf(ShopApps shop) =>
        new()
        {
            ["carts"] = shop.Carts.Services.GetRequiredService<RabbitMQQueues>().All.ToArray(),
            ["orders"] = shop.Orders.Services.GetRequiredService<RabbitMQQueues>().All.ToArray(),
            ["payments"] = shop.Payments.Services.GetRequiredService<RabbitMQQueues>().All.ToArray(),
            ["shipments"] = shop.Shipments.Services.GetRequiredService<RabbitMQQueues>().All.ToArray()
        };

    private static Dictionary<string, KafkaConsumerGroup[]> ConsumerGroupsOf(ShopApps shop) =>
        new()
        {
            ["carts"] = shop.Carts.Services.GetRequiredService<KafkaConsumerGroups>().All.ToArray(),
            ["orders"] = shop.Orders.Services.GetRequiredService<KafkaConsumerGroups>().All.ToArray(),
            ["payments"] = shop.Payments.Services.GetRequiredService<KafkaConsumerGroups>().All.ToArray(),
            ["shipments"] = shop.Shipments.Services.GetRequiredService<KafkaConsumerGroups>().All.ToArray()
        };

    private static IEnumerable<Type> ReceivedBy(Assembly module) =>
        module.GetExportedTypes()
            .Where(type => type.GetCustomAttribute<AsyncApiAttribute>() != null)
            .SelectMany(handlers => handlers.GetMethods())
            .SelectMany(method => method.GetCustomAttributes<ReceiveOperationAttribute>())
            .Select(operation => operation.MessagePayloadType!);

    private static MessageSerializer SerializerOf(IServiceProvider services) =>
        services.GetRequiredService<MessageSerializer>();

    private static MessageTypeMapper TypeMapperOf(IServiceProvider services) =>
        services.GetRequiredService<MessageTypeMapper>();

    private static MessageRouter RouterOf(IServiceProvider services) =>
        new(services.GetServices<MessageRoutes>());

    private static object ReadBack(MessageSerializer writer, MessageSerializer reader, object message) =>
        reader.Read(writer.TypeNameOf(message.GetType()), writer.Write(message));

    private static bool Equivalent(object read, object written) =>
        JsonSerializer.Serialize(read, read.GetType(), MessageSerializer.JsonOptions)
        == JsonSerializer.Serialize(written, written.GetType(), MessageSerializer.JsonOptions);
}

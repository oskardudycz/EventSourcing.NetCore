using Xunit;

namespace ECommerce.Tests.Purchase;

[Collection(ShopOnKafka.Name)]
public class PurchaseOnKafkaTests(ECommerceApps apps): DurablePurchaseTests(apps.OnKafka);

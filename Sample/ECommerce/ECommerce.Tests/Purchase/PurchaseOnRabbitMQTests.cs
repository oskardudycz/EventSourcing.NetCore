namespace ECommerce.Tests.Purchase;

public class PurchaseOnRabbitMQTests(ECommerceApps apps): DurablePurchaseTests(apps.OnRabbitMQ);

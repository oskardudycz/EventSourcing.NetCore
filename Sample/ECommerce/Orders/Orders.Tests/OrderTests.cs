using Ogooreck.BusinessLogic;
using Orders.CustomerOrders;
using Orders.Messaging;
using Shouldly;
using static Orders.Messaging.OrderEvent;

namespace Orders.Tests;

public class OrderTests
{
    private readonly DeciderSpecification<object, OrderEvent, Order> spec =
        Specification.For<object, OrderEvent, Order>(OrderDecider.Decide, Order.Evolve, Order.Initial);

    private static readonly Action<OrderEvent[]> Nothing = events => events.ShouldBeEmpty();

    private readonly OrderId orderId = OrderId.Of(Guid.NewGuid());
    private readonly string cartId = $"urn:ecommerce:cart:{Guid.NewGuid()}";
    private readonly Guid customerId = Guid.NewGuid();
    private readonly string paymentId;
    private readonly string shipmentId;
    private readonly PricedProductItem[] productItems = [new PricedProductItem(Guid.NewGuid(), 2, 12.5)];
    private readonly double totalPrice = 25;
    private readonly string carrier = "DHL";
    private readonly string trackingNumber = "JD014600006281234567";
    private readonly DateTimeOffset now = DateTimeOffset.Now;
    private readonly DateTimeOffset authorizedAt;
    private readonly DateTimeOffset reservedAt;
    private readonly DateTimeOffset sentAt;
    private readonly DateTimeOffset capturedAt;
    private readonly DateTimeOffset retriedAt;
    private readonly DateTimeOffset dueAt;
    private readonly DateTimeOffset closedAt;
    private readonly string retriedPaymentId;

    private readonly OrderPlaced placed;
    private readonly OrderPaymentAuthorized paymentAuthorized;
    private readonly OrderStockReserved stockReserved;
    private readonly OrderConfirmed confirmed;
    private readonly OrderPaymentCaptured paymentCaptured;
    private readonly OrderPackageSent packageSent;
    private readonly OrderPaymentDue paymentDue;
    private readonly OrderPaymentFailed latePaymentFailure;
    private readonly OrderPaymentFailed unpaid;
    private readonly OrderPaymentRetried paymentRetried;
    private readonly OrderClosedUnpaid closedUnpaid;
    private readonly OrderCanceled canceledBeforeThePayment;

    public OrderTests()
    {
        paymentId = PaymentId.DerivedFrom(orderId.Value).Value;
        shipmentId = $"urn:ecommerce:shipment:{orderId.Tail}";
        authorizedAt = now.AddMinutes(1);
        reservedAt = now.AddMinutes(2);
        sentAt = now.AddMinutes(3);
        capturedAt = now.AddMinutes(4);
        retriedAt = now.AddMinutes(5);
        dueAt = now.AddDays(14);
        closedAt = dueAt;
        retriedPaymentId = PaymentId.DerivedFrom(orderId.Value, 2).Value;
        placed = new OrderPlaced(orderId, cartId, customerId, productItems, totalPrice, now);
        paymentAuthorized = new OrderPaymentAuthorized(orderId, paymentId, authorizedAt);
        stockReserved = new OrderStockReserved(orderId, shipmentId, reservedAt);
        confirmed = new OrderConfirmed(orderId, paymentId, shipmentId, reservedAt);
        paymentCaptured = new OrderPaymentCaptured(orderId, paymentId, totalPrice, capturedAt);
        packageSent = new OrderPackageSent(orderId, carrier, trackingNumber, sentAt);
        paymentDue = new OrderPaymentDue(orderId, paymentId, sentAt);
        latePaymentFailure = new OrderPaymentFailed(orderId, capturedAt, dueAt);
        unpaid = new OrderPaymentFailed(orderId, authorizedAt, dueAt);
        paymentRetried = new OrderPaymentRetried(orderId, retriedPaymentId, totalPrice, retriedAt);
        closedUnpaid = new OrderClosedUnpaid(orderId, closedAt);
        canceledBeforeThePayment = new OrderCanceled(
            orderId,
            paymentId,
            Order.PaymentStatus.NotAuthorized,
            null,
            Order.ShipmentStatus.NotReserved,
            CancellationReason.Requested,
            now);
    }

    [Fact]
    public void PlacingEmitsOrderPlacedCarryingTheCartItCameFrom() =>
        spec.Given()
                .When(new PlaceOrder(orderId.Value, cartId, customerId, productItems, totalPrice, now))
                .Then(placed);

    [Fact]
    public void PlacingAPlacedOrderEmitsNothing() =>
        spec.Given(placed)
                .When(new PlaceOrder(orderId.Value, cartId, customerId, productItems, totalPrice, now))
                .Then(Nothing);

    [Fact]
    public void TheFirstHoldOnItsOwnDoesNotConfirmTheOrder() =>
        spec.Given(placed)
                .When(new RecordOrderPaymentAuthorization(orderId.Value, paymentId, authorizedAt))
                .Then(paymentAuthorized);

    [Fact]
    public void TheStockReservationArrivingLastConfirmsTheOrder() =>
        spec.Given(placed, paymentAuthorized)
                .When(new RecordOrderStockReservation(orderId.Value, shipmentId, reservedAt))
                .Then(stockReserved, confirmed);

    [Fact]
    public void TheAuthorizationArrivingLastConfirmsTheOrderJustTheSame() =>
        spec.Given(placed, stockReserved)
                .When(new RecordOrderPaymentAuthorization(orderId.Value, paymentId, authorizedAt))
                .Then(paymentAuthorized, new OrderConfirmed(orderId, paymentId, shipmentId, authorizedAt));

    [Fact]
    public void RecordingTheSameAuthorizationTwiceEmitsNothing() =>
        spec.Given(placed, paymentAuthorized)
                .When(new RecordOrderPaymentAuthorization(orderId.Value, paymentId, authorizedAt))
                .Then(Nothing);

    [Fact]
    public void RecordingTheSameReservationTwiceEmitsNothing() =>
        spec.Given(placed, stockReserved)
                .When(new RecordOrderStockReservation(orderId.Value, shipmentId, reservedAt))
                .Then(Nothing);

    [Fact]
    public void RecordingTheDispatchOfAConfirmedOrderMakesThePaymentDue() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed)
                .When(new RecordOrderPackageSent(orderId.Value, carrier, trackingNumber, sentAt))
                .Then(packageSent, paymentDue);

    [Fact]
    public void RecordingADispatchBeforeTheOrderIsConfirmedEmitsNothing() =>
        spec.Given(placed, paymentAuthorized)
                .When(new RecordOrderPackageSent(orderId.Value, carrier, trackingNumber, sentAt))
                .Then(Nothing);

    [Fact]
    public void RecordingTheSameDispatchTwiceEmitsNothing() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent)
                .When(new RecordOrderPackageSent(orderId.Value, carrier, trackingNumber, sentAt))
                .Then(Nothing);

    [Fact]
    public void TheCaptureAfterTheDispatchCompletesTheOrder() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent, paymentDue)
                .When(new RecordOrderPaymentCapture(orderId.Value, paymentId, capturedAt))
                .Then(paymentCaptured, new OrderCompleted(orderId, capturedAt));

    [Fact]
    public void RecordingACaptureBeforeTheDispatchEmitsNothing() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed)
                .When(new RecordOrderPaymentCapture(orderId.Value, paymentId, capturedAt))
                .Then(Nothing);

    [Fact]
    public void RecordingACaptureBeforeTheOrderIsConfirmedEmitsNothing() =>
        spec.Given(placed, paymentAuthorized)
                .When(new RecordOrderPaymentCapture(orderId.Value, paymentId, capturedAt))
                .Then(Nothing);

    [Fact]
    public void AFailedPaymentBeforeConfirmationKeepsTheOrderOpenForTheCustomerToPayAgain() =>
        spec.Given(placed)
                .When(new RecordOrderPaymentFailure(orderId.Value, paymentId, authorizedAt, dueAt))
                .Then(new OrderPaymentFailed(orderId, authorizedAt, dueAt));

    [Fact]
    public void AFailedPaymentWithStockAlreadyReservedKeepsTheOrderOpenAndTheStockHeld() =>
        spec.Given(placed, stockReserved)
                .When(new RecordOrderPaymentFailure(orderId.Value, paymentId, authorizedAt, dueAt))
                .Then(new OrderPaymentFailed(orderId, authorizedAt, dueAt));

    [Fact]
    public void ALapsedHoldAfterConfirmationBeforeTheParcelLeftCancelsAndAsksForTheStockBack() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed)
                .When(new RecordOrderPaymentFailure(orderId.Value, paymentId, sentAt, dueAt))
                .Then(
                        new OrderPaymentFailed(orderId, sentAt, dueAt),
                        new OrderCanceled(
                                orderId,
                                paymentId,
                                Order.PaymentStatus.NotAuthorized,
                                shipmentId,
                                Order.ShipmentStatus.Reserved,
                                CancellationReason.PaymentFailed,
                                sentAt));

    [Fact]
    public void AnOutOfStockShipmentWithTheCardAlreadyAuthorizedCancelsAndCancelsThatHold() =>
        spec.Given(placed, paymentAuthorized)
                .When(
                        new RecordOrderShipmentFailure(orderId.Value, CancellationReason.ProductWasOutOfStock, reservedAt))
                .Then(
                        new OrderShipmentFailed(orderId, CancellationReason.ProductWasOutOfStock, reservedAt),
                        new OrderCanceled(
                                orderId,
                                paymentId,
                                Order.PaymentStatus.Authorized,
                                null,
                                Order.ShipmentStatus.NotReserved,
                                CancellationReason.ProductWasOutOfStock,
                                reservedAt));

    [Fact]
    public void BothParticipantsFailingCancelsTheOrderOnce() =>
        spec.Given(placed, new OrderPaymentFailed(orderId, authorizedAt, dueAt))
                .When(
                        new RecordOrderShipmentFailure(orderId.Value, CancellationReason.ProductWasOutOfStock, reservedAt))
                .Then(
                        new OrderShipmentFailed(orderId, CancellationReason.ProductWasOutOfStock, reservedAt),
                        new OrderCanceled(
                                orderId,
                                paymentId,
                                Order.PaymentStatus.NotAuthorized,
                                null,
                                Order.ShipmentStatus.NotReserved,
                                CancellationReason.PaymentFailed,
                                reservedAt));

    [Fact]
    public void AShipmentFailureAfterTheParcelLeftEmitsNothing() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent)
                .When(
                        new RecordOrderShipmentFailure(orderId.Value, CancellationReason.ProductWasOutOfStock, sentAt))
                .Then(Nothing);

    [Fact]
    public void APaymentFailureAfterTheParcelLeftIsRecordedButDoesNotCancelTheOrder() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent)
                .When(new RecordOrderPaymentFailure(orderId.Value, paymentId, capturedAt, dueAt))
                .Then(new OrderPaymentFailed(orderId, capturedAt, dueAt));

    [Fact]
    public void ACaptureAfterALatePaymentFailureEmitsNothing() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent, latePaymentFailure)
                .When(new RecordOrderPaymentCapture(orderId.Value, paymentId, capturedAt))
                .Then(Nothing);

    [Fact]
    public void APaymentFailureAfterTheCaptureEmitsNothing() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent, paymentCaptured)
                .When(new RecordOrderPaymentFailure(orderId.Value, paymentId, capturedAt, dueAt))
                .Then(Nothing);

    [Fact]
    public void CancellingAnUntouchedOrderLeavesNothingToUndo() =>
        spec.Given(placed)
                .When(new CancelOrder(orderId.Value, CancellationReason.Requested, now))
                .Then(new OrderCanceled(
                        orderId,
                        paymentId,
                        Order.PaymentStatus.NotAuthorized,
                        null,
                        Order.ShipmentStatus.NotReserved,
                        CancellationReason.Requested,
                        now));

    [Fact]
    public void CancellingBeforeConfirmationAsksForTheHoldAlreadyTakenBack() =>
        spec.Given(placed, paymentAuthorized)
                .When(new CancelOrder(orderId.Value, CancellationReason.Requested, now))
                .Then(new OrderCanceled(
                        orderId,
                        paymentId,
                        Order.PaymentStatus.Authorized,
                        null,
                        Order.ShipmentStatus.NotReserved,
                        CancellationReason.Requested,
                        now));

    [Fact]
    public void CancellingAConfirmedOrderEmitsNothing() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed)
                .When(new CancelOrder(orderId.Value, CancellationReason.Requested, now))
                .Then(Nothing);

    [Fact]
    public void CancellingAfterTheParcelLeftEmitsNothing() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent)
                .When(new CancelOrder(orderId.Value, CancellationReason.Requested, now))
                .Then(Nothing);

    [Fact]
    public void CancellingACompletedOrderEmitsNothing() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        paymentCaptured,
                        new OrderCompleted(orderId, capturedAt))
                .When(new CancelOrder(orderId.Value, CancellationReason.Requested, now))
                .Then(Nothing);

    [Fact]
    public void AHoldRecordedAfterTheOrderWasCanceledAsksToReleaseIt() =>
        spec.Given(
                        placed,
                        new OrderShipmentFailed(orderId, CancellationReason.ProductWasOutOfStock, reservedAt),
                        new OrderPaymentFailed(orderId, authorizedAt, dueAt),
                        new OrderCanceled(
                                orderId,
                                paymentId,
                                Order.PaymentStatus.NotAuthorized,
                                null,
                                Order.ShipmentStatus.NotReserved,
                                CancellationReason.PaymentFailed,
                                authorizedAt))
                .When(new RecordOrderPaymentAuthorization(orderId.Value, paymentId, capturedAt))
                .Then(new OrderPaymentReleaseRequested(orderId, paymentId, capturedAt));

    [Fact]
    public void AnAuthorizationForACanceledOrdersPaymentAsksToReleaseIt() =>
        spec.Given(placed, canceledBeforeThePayment)
                .When(new RecordOrderPaymentAuthorization(orderId.Value, paymentId, authorizedAt))
                .Then(new OrderPaymentReleaseRequested(orderId, paymentId, authorizedAt));

    [Fact]
    public void AnAuthorizationRecordedAgainAfterTheReleaseEmitsNothing() =>
        spec.Given(placed, canceledBeforeThePayment, new OrderPaymentReleaseRequested(orderId, paymentId, authorizedAt))
                .When(new RecordOrderPaymentAuthorization(orderId.Value, paymentId, authorizedAt))
                .Then(Nothing);

    [Fact]
    public void AnotherAuthorizationForAnOrderCanceledWhileAuthorizedEmitsNothing() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        new OrderCanceled(
                                orderId,
                                paymentId,
                                Order.PaymentStatus.Authorized,
                                null,
                                Order.ShipmentStatus.NotReserved,
                                CancellationReason.Requested,
                                now))
                .When(new RecordOrderPaymentAuthorization(orderId.Value, paymentId, authorizedAt))
                .Then(Nothing);

    [Fact]
    public void AStockReservationForACanceledOrderAsksToReleaseIt() =>
        spec.Given(placed, canceledBeforeThePayment)
                .When(new RecordOrderStockReservation(orderId.Value, shipmentId, reservedAt))
                .Then(new OrderStockReleaseRequested(orderId, shipmentId, reservedAt));

    [Fact]
    public void AStockReservationRecordedAgainAfterTheReleaseEmitsNothing() =>
        spec.Given(placed, canceledBeforeThePayment, new OrderStockReleaseRequested(orderId, shipmentId, reservedAt))
                .When(new RecordOrderStockReservation(orderId.Value, shipmentId, reservedAt))
                .Then(Nothing);

    [Fact]
    public void AStockReservationForAnOrderCanceledWhileReservedEmitsNothing() =>
        spec.Given(
                        placed,
                        stockReserved,
                        new OrderCanceled(
                                orderId,
                                paymentId,
                                Order.PaymentStatus.NotAuthorized,
                                shipmentId,
                                Order.ShipmentStatus.Reserved,
                                CancellationReason.Requested,
                                now))
                .When(new RecordOrderStockReservation(orderId.Value, shipmentId, reservedAt))
                .Then(Nothing);

    [Fact]
    public void AnAuthorizationForAnotherPaymentOfACanceledOrderEmitsNothing() =>
        spec.Given(
                        placed,
                        unpaid,
                        paymentRetried,
                        new OrderCanceled(
                                orderId,
                                retriedPaymentId,
                                Order.PaymentStatus.NotAuthorized,
                                null,
                                Order.ShipmentStatus.NotReserved,
                                CancellationReason.Requested,
                                retriedAt))
                .When(new RecordOrderPaymentAuthorization(orderId.Value, paymentId, retriedAt))
                .Then(Nothing);

    [Fact]
    public void ARejectedFulfillmentCancelsAConfirmedOrderAndAsksForBothHoldsBack() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed)
                .When(
                        new RecordOrderShipmentFailure(orderId.Value, CancellationReason.CouldNotShip, sentAt))
                .Then(
                        new OrderShipmentFailed(orderId, CancellationReason.CouldNotShip, sentAt),
                        new OrderCanceled(
                                orderId,
                                paymentId,
                                Order.PaymentStatus.Authorized,
                                shipmentId,
                                Order.ShipmentStatus.Reserved,
                                CancellationReason.CouldNotShip,
                                sentAt));

    [Fact]
    public void RetryingAPaymentThatFailedAfterTheParcelLeftAsksForANewPayment() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent, paymentDue, latePaymentFailure)
                .When(new RetryOrderPayment(orderId.Value, retriedAt))
                .Then(paymentRetried);

    [Fact]
    public void RetryingAPaymentThatHasNotFailedEmitsNothing() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent, paymentDue)
                .When(new RetryOrderPayment(orderId.Value, retriedAt))
                .Then(Nothing);

    [Fact]
    public void RetryingAnUnpaidOrderBeforeConfirmationAsksForANewPayment() =>
        spec.Given(placed, stockReserved, unpaid)
                .When(new RetryOrderPayment(orderId.Value, retriedAt))
                .Then(paymentRetried);

    [Fact]
    public void RetryingACanceledOrderEmitsNothing() =>
        spec.Given(
                        placed,
                        unpaid,
                        new OrderCanceled(
                                orderId,
                                paymentId,
                                Order.PaymentStatus.NotAuthorized,
                                null,
                                Order.ShipmentStatus.NotReserved,
                                CancellationReason.Requested,
                                retriedAt))
                .When(new RetryOrderPayment(orderId.Value, retriedAt))
                .Then(Nothing);

    [Fact]
    public void TheRetriedPaymentAuthorizedBeforeConfirmationConfirmsTheOrder() =>
        spec.Given(placed, stockReserved, unpaid, paymentRetried)
                .When(new RecordOrderPaymentAuthorization(orderId.Value, retriedPaymentId, retriedAt))
                .Then(
                        new OrderPaymentAuthorized(orderId, retriedPaymentId, retriedAt),
                        new OrderConfirmed(orderId, retriedPaymentId, shipmentId, retriedAt));

    [Fact]
    public void AnAuthorizationOfTheFailedPaymentBeforeConfirmationEmitsNothing() =>
        spec.Given(placed, stockReserved, unpaid, paymentRetried)
                .When(new RecordOrderPaymentAuthorization(orderId.Value, paymentId, retriedAt))
                .Then(Nothing);

    [Fact]
    public void AStockFailureWhileTheRetriedPaymentIsPendingWaitsForItsAnswer() =>
        spec.Given(placed, unpaid, paymentRetried)
                .When(
                        new RecordOrderShipmentFailure(orderId.Value, CancellationReason.ProductWasOutOfStock, retriedAt))
                .Then(new OrderShipmentFailed(orderId, CancellationReason.ProductWasOutOfStock, retriedAt));

    [Fact]
    public void TheRetriedPaymentAuthorizedAfterAStockFailureCancelsAndAsksForThatHoldBack() =>
        spec.Given(
                        placed,
                        unpaid,
                        paymentRetried,
                        new OrderShipmentFailed(orderId, CancellationReason.ProductWasOutOfStock, retriedAt))
                .When(new RecordOrderPaymentAuthorization(orderId.Value, retriedPaymentId, retriedAt))
                .Then(
                        new OrderPaymentAuthorized(orderId, retriedPaymentId, retriedAt),
                        new OrderCanceled(
                                orderId,
                                retriedPaymentId,
                                Order.PaymentStatus.Authorized,
                                null,
                                Order.ShipmentStatus.NotReserved,
                                CancellationReason.ProductWasOutOfStock,
                                retriedAt));

    [Fact]
    public void RetryingWhileARetryIsRunningEmitsNothing() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried)
                .When(new RetryOrderPayment(orderId.Value, retriedAt))
                .Then(Nothing);

    [Fact]
    public void TheNewAuthorizationMakesThePaymentDue() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried)
                .When(new RecordOrderPaymentAuthorization(orderId.Value, retriedPaymentId, retriedAt))
                .Then(
                        new OrderPaymentAuthorized(orderId, retriedPaymentId, retriedAt),
                        new OrderPaymentDue(orderId, retriedPaymentId, retriedAt));

    [Fact]
    public void AnAuthorizationOfTheFailedPaymentDuringARetryEmitsNothing() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried)
                .When(new RecordOrderPaymentAuthorization(orderId.Value, paymentId, retriedAt))
                .Then(Nothing);

    [Fact]
    public void CapturingTheNewPaymentCompletesTheOrder() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried,
                        new OrderPaymentAuthorized(orderId, retriedPaymentId, retriedAt),
                        new OrderPaymentDue(orderId, retriedPaymentId, retriedAt))
                .When(new RecordOrderPaymentCapture(orderId.Value, retriedPaymentId, retriedAt))
                .Then(
                        new OrderPaymentCaptured(orderId, retriedPaymentId, totalPrice, retriedAt),
                        new OrderCompleted(orderId, retriedAt));

    [Fact]
    public void AFailedRetryWaitsForTheCustomerAgain() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried)
                .When(new RecordOrderPaymentFailure(orderId.Value, retriedPaymentId, retriedAt, dueAt))
                .Then(new OrderPaymentFailed(orderId, retriedAt, dueAt));

    [Fact]
    public void AFailedRetryKeepsTheDateTheFirstFailureGaveTheCustomer() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried)
                .When(
                        new RecordOrderPaymentFailure(orderId.Value, retriedPaymentId, retriedAt, dueAt.AddDays(14)))
                .Then(new OrderPaymentFailed(orderId, retriedAt, dueAt));

    [Fact]
    public void ARepeatedFailureOfTheFirstPaymentDuringTheRetryRecordsNothing() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried)
                .When(new RecordOrderPaymentFailure(orderId.Value, paymentId, retriedAt, dueAt))
                .Then(Nothing);

    [Fact]
    public void AFailureOfTheFirstPaymentAfterTheSecondConfirmedTheOrderRecordsNothing() =>
        spec.Given(
                        placed,
                        stockReserved,
                        unpaid,
                        paymentRetried,
                        new OrderPaymentAuthorized(orderId, retriedPaymentId, retriedAt),
                        new OrderConfirmed(orderId, retriedPaymentId, shipmentId, retriedAt))
                .When(new RecordOrderPaymentFailure(orderId.Value, paymentId, retriedAt, dueAt))
                .Then(Nothing);

    [Fact]
    public void ACaptureOfTheFirstPaymentWhileTheSecondIsCurrentRecordsNothing() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried,
                        new OrderPaymentAuthorized(orderId, retriedPaymentId, retriedAt),
                        new OrderPaymentDue(orderId, retriedPaymentId, retriedAt))
                .When(new RecordOrderPaymentCapture(orderId.Value, paymentId, retriedAt))
                .Then(Nothing);

    [Fact]
    public void ASecondRetryAsksForTheThirdPayment() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried,
                        new OrderPaymentFailed(orderId, retriedAt, dueAt))
                .When(new RetryOrderPayment(orderId.Value, retriedAt))
                .Then(new OrderPaymentRetried(
                        orderId, PaymentId.DerivedFrom(orderId.Value, 3).Value, totalPrice, retriedAt));

    [Fact]
    public void ClosingAnOrderStillUnpaidAfterTheParcelLeftEmitsOrderClosedUnpaid() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent, paymentDue, latePaymentFailure)
                .When(new CloseUnpaidOrder(orderId.Value, closedAt))
                .Then(new OrderClosedUnpaid(orderId, closedAt));

    [Fact]
    public void ClosingBeforeThePaymentIsDueEmitsNothing() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent, paymentDue, latePaymentFailure)
                .When(new CloseUnpaidOrder(orderId.Value, dueAt.AddMinutes(-1)))
                .Then(Nothing);

    [Fact]
    public void ClosingAnUnpaidOrderBeforeConfirmationCancelsItAndAsksForTheStockBack() =>
        spec.Given(placed, stockReserved, unpaid)
                .When(new CloseUnpaidOrder(orderId.Value, dueAt))
                .Then(new OrderCanceled(
                        orderId,
                        paymentId,
                        Order.PaymentStatus.NotAuthorized,
                        shipmentId,
                        Order.ShipmentStatus.Reserved,
                        CancellationReason.PaymentFailed,
                        dueAt));

    [Fact]
    public void ClosingAnUnpaidOrderBeforeConfirmationBeforeThePaymentIsDueEmitsNothing() =>
        spec.Given(placed, stockReserved, unpaid)
                .When(new CloseUnpaidOrder(orderId.Value, dueAt.AddMinutes(-1)))
                .Then(Nothing);

    [Fact]
    public void ClosingAnUnpaidOrderWhileItsRetriedPaymentIsPendingCancelsIt() =>
        spec.Given(placed, stockReserved, unpaid, paymentRetried)
                .When(new CloseUnpaidOrder(orderId.Value, dueAt))
                .Then(new OrderCanceled(
                        orderId,
                        retriedPaymentId,
                        Order.PaymentStatus.NotAuthorized,
                        shipmentId,
                        Order.ShipmentStatus.Reserved,
                        CancellationReason.PaymentFailed,
                        dueAt));

    [Fact]
    public void CancelingAnUnpaidOrderAsksForTheStockBack() =>
        spec.Given(placed, stockReserved, unpaid)
                .When(new CancelOrder(orderId.Value, CancellationReason.Requested, retriedAt))
                .Then(new OrderCanceled(
                        orderId,
                        paymentId,
                        Order.PaymentStatus.NotAuthorized,
                        shipmentId,
                        Order.ShipmentStatus.Reserved,
                        CancellationReason.Requested,
                        retriedAt));

    [Fact]
    public void ClosingWhileARetryIsRunningBeforeThePaymentIsDueEmitsNothing() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried)
                .When(new CloseUnpaidOrder(orderId.Value, dueAt.AddMinutes(-1)))
                .Then(Nothing);

    [Fact]
    public void ClosingWhileARetryIsRunningEmitsOrderClosedUnpaid() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried)
                .When(new CloseUnpaidOrder(orderId.Value, closedAt))
                .Then(new OrderClosedUnpaid(orderId, closedAt));

    [Fact]
    public void ClosingAnOrderWhosePaymentHasNotFailedEmitsNothing() =>
        spec.Given(placed, paymentAuthorized, stockReserved, confirmed, packageSent, paymentDue)
                .When(new CloseUnpaidOrder(orderId.Value, closedAt))
                .Then(Nothing);

    [Fact]
    public void ClosingACompletedOrderEmitsNothing() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        paymentCaptured,
                        new OrderCompleted(orderId, capturedAt))
                .When(new CloseUnpaidOrder(orderId.Value, closedAt))
                .Then(Nothing);

    [Fact]
    public void AnAuthorizationAfterTheOrderWasClosedUnpaidAsksForTheCapture() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried,
                        closedUnpaid)
                .When(new RecordOrderPaymentAuthorization(orderId.Value, retriedPaymentId, closedAt))
                .Then(
                        new OrderPaymentAuthorized(orderId, retriedPaymentId, closedAt),
                        new OrderPaymentDue(orderId, retriedPaymentId, closedAt));

    [Fact]
    public void CapturingThePaymentOfAnOrderClosedUnpaidCompletesIt() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried,
                        closedUnpaid,
                        new OrderPaymentAuthorized(orderId, retriedPaymentId, closedAt),
                        new OrderPaymentDue(orderId, retriedPaymentId, closedAt))
                .When(new RecordOrderPaymentCapture(orderId.Value, retriedPaymentId, closedAt))
                .Then(
                        new OrderPaymentCaptured(orderId, retriedPaymentId, totalPrice, closedAt),
                        new OrderCompleted(orderId, closedAt));

    [Fact]
    public void AnAuthorizationRecordedAgainAfterTheOrderWasClosedUnpaidEmitsNothing() =>
        spec.Given(
                        placed,
                        paymentAuthorized,
                        stockReserved,
                        confirmed,
                        packageSent,
                        paymentDue,
                        latePaymentFailure,
                        paymentRetried,
                        closedUnpaid,
                        new OrderPaymentAuthorized(orderId, retriedPaymentId, closedAt),
                        new OrderPaymentDue(orderId, retriedPaymentId, closedAt))
                .When(new RecordOrderPaymentAuthorization(orderId.Value, retriedPaymentId, closedAt))
                .Then(Nothing);

}

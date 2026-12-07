using System.Collections.Concurrent;
using Core.Commands;
using Core.Messaging;
using HotelManagement.Sagas.GroupCheckouts;
using HotelManagement.Sagas.GuestStayAccounts;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using static HotelManagement.Sagas.GuestStayAccounts.GuestCheckoutFailed;
using GuestCheckoutFailed = HotelManagement.Sagas.GuestStayAccounts.GuestCheckoutFailed;

namespace HotelManagement.Tests.Sagas.GroupCheckouts;

public class GroupCheckoutSagaTests
{
    private const string HotelManagement = "hotel-management";

    private readonly GroupCheckoutSaga saga;
    private readonly ConcurrentQueue<object> sent = new();
    private readonly Guid groupCheckoutId = Guid.CreateVersion7();
    private readonly Guid clerkId = Guid.CreateVersion7();
    private readonly DateTimeOffset now = DateTimeOffset.UtcNow;
    private readonly CancellationToken ct = CancellationToken.None;

    public GroupCheckoutSagaTests()
    {
        var services = new ServiceCollection()
            .AddSingleton(new MessageRoutes()
                .RouteTarget(MessageRoutes.InNamespace(typeof(GroupCheckoutSaga).Namespace!), HotelManagement)
                .RouteTarget(MessageRoutes.InNamespace(typeof(CheckOutGuest).Namespace!), HotelManagement))
            .AddSingleton(new MessageChannel(HotelManagement))
            .AddSingleton(new MessageQueue(HotelManagement, HotelManagement, "#"))
            .Subscribe<CheckOutGuest>(HotelManagement, Record)
            .Subscribe<RecordGuestCheckoutsInitiation>(HotelManagement, Record)
            .Subscribe<RecordGuestCheckoutCompletion>(HotelManagement, Record)
            .Subscribe<RecordGuestCheckoutFailure>(HotelManagement, Record)
            .AddSingleton<IMessageBus, InMemoryMessageBus>();

        saga = new GroupCheckoutSaga((ICommandBus)services.BuildServiceProvider().GetRequiredService<IMessageBus>());
    }

    [Fact]
    public async Task GroupCheckoutInitiated_ShouldSchedule_CheckOutGuestForEachGuesAndRecordGuestCheckoutsInitiation()
    {
        // Given
        var guestStayAccountIds = new[] { Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7() };
        var @event = new GroupCheckoutInitiated(groupCheckoutId, clerkId, guestStayAccountIds, now);

        // When
        await saga.Handle(@event, ct);

        // Then
        ShouldHaveSent(
            new CheckOutGuest(guestStayAccountIds[0], groupCheckoutId),
            new CheckOutGuest(guestStayAccountIds[1], groupCheckoutId),
            new CheckOutGuest(guestStayAccountIds[2], groupCheckoutId),
            new RecordGuestCheckoutsInitiation(groupCheckoutId, guestStayAccountIds)
        );
    }

    [Fact]
    public async Task GuestCheckedOutWithGroupCheckOutId_ShouldSchedule_RecordGuestCheckoutCompletion()
    {
        // Given
        var guestStayAccountId = Guid.CreateVersion7();
        var @event = new GuestCheckedOut(guestStayAccountId, now, groupCheckoutId);

        // When
        await saga.Handle(@event, ct);

        // Then
        ShouldHaveSent(
            new RecordGuestCheckoutCompletion(groupCheckoutId, guestStayAccountId, now)
        );
    }

    [Fact]
    public async Task GuestCheckedOutWithoutGroupCheckOutId_ShouldNotSchedule_RecordsGuestCheckoutCompletion()
    {
        // Given
        var guestStayAccountId = Guid.CreateVersion7();
        var @event = new GuestCheckedOut(guestStayAccountId, now);

        // When
        await saga.Handle(@event, ct);

        // Then
        ShouldNotHaveSent(
            new RecordGuestCheckoutCompletion(groupCheckoutId, guestStayAccountId, now)
        );
    }

    [Fact]
    public async Task GuestCheckoutFailedWithGroupCheckOutId_ShouldSchedule_RecordGuestCheckoutFailure()
    {
        // Given
        var guestStayAccountId = Guid.CreateVersion7();
        var @event = new GuestCheckoutFailed(guestStayAccountId, FailureReason.BalanceNotSettled, now, groupCheckoutId);

        // When
        await saga.Handle(@event, ct);

        // Then
        ShouldHaveSent(
            new RecordGuestCheckoutFailure(groupCheckoutId, guestStayAccountId, now)
        );
    }

    [Fact]
    public async Task GuestCheckoutFailedWithoutGroupCheckOutId_ShouldNotSchedule_RecordGuestCheckoutFailure()
    {
        // Given
        var guestStayAccountId = Guid.CreateVersion7();
        var @event = new GuestCheckoutFailed(guestStayAccountId, FailureReason.BalanceNotSettled, now);

        // When
        await saga.Handle(@event, ct);

        // Then
        ShouldNotHaveSent(
            new RecordGuestCheckoutFailure(groupCheckoutId, guestStayAccountId, now)
        );
    }

    private Task Record(object command, CancellationToken ct)
    {
        sent.Enqueue(command);
        return Task.CompletedTask;
    }

    private void ShouldHaveSent(params object[] expected) =>
        expected.ShouldBeSubsetOf(sent);

    private void ShouldNotHaveSent(params object[] expected) =>
        sent.ShouldNotContain(command => expected.Contains(command));
}

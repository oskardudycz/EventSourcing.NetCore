using System.Diagnostics;
using Core.EntityFramework.Projections;
using Core.EntityFramework.Tests.Fixtures;
using Core.Events;
using Core.OpenTelemetry;
using Core.Testing.Messaging;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace Core.EntityFramework.Tests;

public record Opened(Guid ShoppingCartId, Guid ClientId);

public record ProductItemAdded(Guid ShoppingCartId, int Count);

public record Cancelled(Guid ShoppingCartId);

public class ShoppingCartProjection: EntityFrameworkProjection<ShoppingCart, Guid, TestDbContext>
{
    public ShoppingCartProjection()
    {
        ViewId(c => c.Id);

        Creates<Opened>(Create);
        Projects<ProductItemAdded>(e => e.ShoppingCartId, Apply);
        Deletes<Cancelled>(e => e.ShoppingCartId);
    }

    private ShoppingCart Create(Opened opened) =>
        new() { Id = opened.ShoppingCartId, ClientId = opened.ClientId, ProductCount = 0 };


    private ShoppingCart Apply(ShoppingCart cart, ProductItemAdded added)
    {
        cart.ProductCount += added.Count;
        return cart;
    }
}

public class EntityFrameworkProjectionTests(EfCorePostgresContainerFixture<TestDbContext> fixture)
    : IClassFixture<EfCorePostgresContainerFixture<TestDbContext>>
{
    private readonly TestDbContext context = fixture.DbContext;

    [Fact]
    public async Task Applies_Works_Separately()
    {
        var projection = new ShoppingCartProjection { DbContext = context };

        var cartId = Guid.CreateVersion7();
        var clientId = Guid.CreateVersion7();

        await projection.Handle([MessageEnvelope.From(new Opened(cartId, clientId))], CancellationToken.None);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var savedEntity = await context.ShoppingCarts.Where(e => e.Id == cartId).FirstOrDefaultAsync(cancellationToken: TestContext.Current.CancellationToken);
        savedEntity.ShouldNotBeNull();
        savedEntity.ShouldBeEquivalentTo(new ShoppingCart { Id = cartId, ClientId = clientId, ProductCount = 0 });

        await projection.Handle([MessageEnvelope.From(new ProductItemAdded(cartId, 2))], CancellationToken.None);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        savedEntity = await context.ShoppingCarts.Where(e => e.Id == cartId).FirstOrDefaultAsync(cancellationToken: TestContext.Current.CancellationToken);
        savedEntity.ShouldNotBeNull();
        savedEntity.ShouldBeEquivalentTo(new ShoppingCart { Id = cartId, ClientId = clientId, ProductCount = 2 });


        await projection.Handle([MessageEnvelope.From(new Cancelled(cartId))], CancellationToken.None);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        savedEntity = await context.ShoppingCarts.Where(e => e.Id == cartId).FirstOrDefaultAsync(cancellationToken: TestContext.Current.CancellationToken);
        savedEntity.ShouldBeNull();
    }

    [Fact]
    public async Task Applies_Works_In_Batch()
    {
        var projection = new ShoppingCartProjection { DbContext = context };

        var cartId = Guid.CreateVersion7();
        var clientId = Guid.CreateVersion7();

        await projection.Handle([
            MessageEnvelope.From(new Opened(cartId, clientId)),
            MessageEnvelope.From(new ProductItemAdded(cartId, 2)),
            MessageEnvelope.From(new ProductItemAdded(cartId, 3)),
            MessageEnvelope.From(new ProductItemAdded(cartId, 5))
        ], CancellationToken.None);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var savedEntity = await context.ShoppingCarts.Where(e => e.Id == cartId).FirstOrDefaultAsync(cancellationToken: TestContext.Current.CancellationToken);
        savedEntity.ShouldNotBeNull();
        savedEntity.ShouldBeEquivalentTo(new ShoppingCart { Id = cartId, ClientId = clientId, ProductCount = 10 });
    }

    [Fact]
    public async Task EachAppliedMessageHasASpanInItsOwnTraceLinkedToTheBatch()
    {
        using var finishedSpans = new FinishedSpans();
        var projection = new ShoppingCartProjection { DbContext = context };
        var cartId = Guid.CreateVersion7();

        var opened = InRequest(() => MessageEnvelope.From(new Opened(cartId, Guid.CreateVersion7())));
        var added = InRequest(() => MessageEnvelope.From(new ProductItemAdded(cartId, 2)));

        ActivityContext batch;
        using (var batchSpan = ActivitySourceProvider.Instance.StartActivity("batch")!)
        {
            batch = batchSpan.Context;
            await projection.Handle([opened, added], CancellationToken.None);
        }

        foreach (var envelope in new IMessageEnvelope[] { opened, added })
        {
            var created = envelope.Metadata.PropagationContext!.Value.ActivityContext;
            var applied = finishedSpans.All.Single(span =>
                span.DisplayName == "project ShoppingCartProjection" && span.ParentSpanId == created.SpanId);
            applied.TraceId.ShouldBe(created.TraceId);
            applied.Links.Select(link => link.Context.SpanId).ShouldBe([batch.SpanId]);
        }
    }

    private static IMessageEnvelope InRequest(Func<IMessageEnvelope> create)
    {
        using var _ = ActivitySourceProvider.Instance.StartActivity("request");
        return create();
    }

    [Fact]
    public async Task Applies_Works_In_Batch_With_AddAndDeleteOnTheSameRecord()
    {
        var projection = new ShoppingCartProjection { DbContext = context };

        var cartId = Guid.CreateVersion7();
        var clientId = Guid.CreateVersion7();

        await projection.Handle([
            MessageEnvelope.From(new Opened(cartId, clientId)),
            MessageEnvelope.From(new Cancelled(cartId))
        ], CancellationToken.None);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var savedEntity = await context.ShoppingCarts.Where(e => e.Id == cartId).FirstOrDefaultAsync(cancellationToken: TestContext.Current.CancellationToken);
        savedEntity.ShouldBeNull();
    }

    [Fact]
    public async Task SmokeTest()
    {
        var entity = new ShoppingCart { Id = Guid.CreateVersion7(), ProductCount = 2, ClientId = Guid.CreateVersion7() };
        context.ShoppingCarts.Add(entity);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var savedEntity = await context.ShoppingCarts.FindAsync(new object?[] { entity.Id }, TestContext.Current.CancellationToken);
        Assert.NotNull(savedEntity);
        savedEntity.ShouldNotBeNull();
        savedEntity.ShouldBeEquivalentTo(entity);
    }
}

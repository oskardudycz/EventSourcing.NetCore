using System.Net.Mime;
using System.Text.Json.Nodes;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Carts.Api.Tests.CurrentShoppingCarts.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.CurrentShoppingCarts;

public class ShoppingCartsDocumentationTests(ApiFixture fixture): ApiTest(fixture)
{
    private readonly Guid customerId = Guid.CreateVersion7();

    [Fact]
    public Task TheRealErrorBodyMatchesTheDocumentedOne() =>
        API.Given()
            .When(GetCart(customerId))
            .Then([
                ExpectResponse(NotFound,
                    Body<JsonNode>(problem =>
                    {
                        problem["title"].ShouldNotBeNull();
                        problem["status"]!.GetValue<int>().ShouldBe(404);
                        problem["detail"].ShouldNotBeNull();
                        problem.AsObject().ShouldAllBe(field => field.Value != null);
                    }),
                    Satisfying(response =>
                        response.Content.Headers.ContentType?.MediaType.ShouldBe(MediaTypeNames.Application.ProblemJson)))
            ], TestContext.Current.CancellationToken);
}

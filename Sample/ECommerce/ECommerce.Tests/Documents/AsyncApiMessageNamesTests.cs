using System.Text.Json.Nodes;
using Bielu.AspNetCore.AsyncApi.Extensions;
using Core.Messaging;
using ECommerce.ServiceDefaults;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using Longer = ECommerce.Tests.Documents.SameName.RegisteredInLongerNamespace;
using Registered = ECommerce.Tests.Documents.SameName.Registered;

namespace ECommerce.Tests.Documents;

public class AsyncApiMessageNamesTests
{
    public const string Document = "same-names";

    [Theory]
    [InlineData("tests.renamed.v1", "tests:renamed:v1",
        "ECommerce.Tests.Documents.SameName.Registered.Renamed", "registeredId")]
    [InlineData("tests.longer.renamed.v1", "tests.longer:renamed:v1",
        "ECommerce.Tests.Documents.SameName.RegisteredInLongerNamespace.Renamed", "longerId")]
    [InlineData("ECommerce.Tests.Documents.SameName.Unregistered.Renamed",
        "ECommerce.Tests.Documents.SameName.Unregistered.Renamed",
        "ECommerce.Tests.Documents.SameName.Unregistered.Renamed", "unregisteredCount")]
    public async Task EachOfTheMessagesWithTheSameClassNameIsASeparateMessageNamedAsOnTheBus(
        string id,
        string busName,
        string className,
        string property
    )
    {
        var document = await AsyncApiDocument();
        var messages = document["components"]!["messages"]!.AsObject();

        messages.Count.ShouldBe(3);
        var message = messages[id].ShouldNotBeNull();
        message["name"]!.GetValue<string>().ShouldBe(busName);
        message["externalDocs"]!["description"]!.GetValue<string>().ShouldBe(className);
        SchemaOf(document, message)["properties"]!.AsObject().Select(p => p.Key).ShouldBe([property]);
    }

    private static JsonNode SchemaOf(JsonNode document, JsonNode message)
    {
        var reference = message["payload"]!["$ref"]!.GetValue<string>();
        return document["components"]!["schemas"]![reference["#/components/schemas/".Length..]]!;
    }

    private static async Task<JsonNode> AsyncApiDocument()
    {
        var ct = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services
            .AddSingleton(new MessageMapping()
                .Register<Registered.Renamed>("tests:renamed:v1")
                .Register<Longer.Renamed>("tests.longer:renamed:v1"))
            .AddSingleton(sp => new MessageTypeMapper(sp.GetServices<MessageMapping>()))
            .AddECommerceAsyncApi(Document, "Messages with the same class name", events: []);

        await using var app = builder.Build();
        app.MapAsyncApi();
        await app.StartAsync(ct);

        return JsonNode.Parse(await app.GetTestClient().GetStringAsync($"/asyncapi/{Document}.json", ct))!;
    }
}

using System.Text;
using Core.Messaging;
using Shouldly;
using Xunit;

namespace Core.Tests.Messaging;

public class MessageSerializerTests
{
    public record RoomInspected(string RoomId);

    public record RoomInspectedV1(string Room);

    private readonly MessageSerializer serializer = new(new MessageTypeMapper([
        new MessageMapping()
            .Trust(typeof(MessageSerializerTests).Namespace!)
            .Register<RoomInspected>("rooms.RoomInspected")
            .Register<RoomInspectedV1, RoomInspected>("rooms.RoomInspected.v1", old => new RoomInspected(old.Room))
            .Register("rooms.RoomInspected.v0", json => new RoomInspected(json["r"]!.GetValue<string>()))
    ]));

    public record Unmapped(string Id);

    public record RoomCleaned(DateTimeOffset CleanedAt);

    [Fact]
    public void AnInstantIsWrittenInUtcWithZ() =>
        Encoding.UTF8.GetString(serializer.Write(new RoomCleaned(new DateTimeOffset(2026, 1, 1, 14, 0, 0, TimeSpan.FromHours(2)))))
            .ShouldBe("""{"cleanedAt":"2026-01-01T12:00:00Z"}""");

    [Fact]
    public void AnInstantWithAnOffsetIsReadAsTheSameInstant() =>
        serializer.Read(typeof(RoomCleaned).FullName!, Json("""{"cleanedAt":"2026-01-01T14:00:00+02:00"}"""))
            .ShouldBe(new RoomCleaned(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void AMessageWithAnExplicitNameIsWrittenUnderIt() =>
        serializer.TypeNameOf(typeof(RoomInspected)).ShouldBe("rooms.RoomInspected");

    [Fact]
    public void AMessageWithoutAnExplicitNameIsWrittenUnderItsTypeName() =>
        serializer.TypeNameOf(typeof(Unmapped)).ShouldBe(typeof(Unmapped).FullName);

    [Fact]
    public void ATypeNameIsKnownWhenAModuleMapsItOrTrustsItsNamespace()
    {
        serializer.IsKnown("rooms.RoomInspected").ShouldBeTrue();
        serializer.IsKnown("rooms.RoomInspected.v0").ShouldBeTrue();
        serializer.IsKnown(typeof(RoomInspectedV1).FullName!).ShouldBeTrue();
        serializer.IsKnown("rooms.Unknown").ShouldBeFalse();
        serializer.IsKnown("System.Diagnostics.Process").ShouldBeFalse();
    }

    [Fact]
    public void AMessageIsKnownUnderItsCurrentAndOldNames() =>
        serializer.TypeNamesOf(typeof(RoomInspected))
            .ShouldBe(["rooms.RoomInspected", "rooms.RoomInspected.v1", "rooms.RoomInspected.v0"], ignoreOrder: true);

    [Fact]
    public void ConsumerMapsTheExplicitTypeNameToTheCurrentType() =>
        serializer.Read("rooms.RoomInspected", Json("""{"roomId":"room-1"}""")).ShouldBe(new RoomInspected("room-1"));

    [Fact]
    public void ATypeNameInsideATrustedNamespaceIsRead() =>
        serializer.Read(typeof(RoomInspected).FullName!, Json("""{"roomId":"room-1"}"""))
            .ShouldBe(new RoomInspected("room-1"));

    [Fact]
    public void ATypeNameOutsideTheTrustedNamespacesIsNotRead() =>
        Should.Throw<UnreadableMessageException>(() => serializer.Read("System.Diagnostics.Process", Json("{}")))
            .Message.ShouldContain("System.Diagnostics.Process");

    [Fact]
    public void ABodyThatIsNotJsonIsNotRead() =>
        Should.Throw<UnreadableMessageException>(() => serializer.Read("rooms.RoomInspected", Json("not json")))
            .Message.ShouldContain("rooms.RoomInspected");

    [Fact]
    public void OldVersionOfAMessageIsTransformedFromItsOldType() =>
        serializer.Read("rooms.RoomInspected.v1", Json("""{"room":"101"}""")).ShouldBe(new RoomInspected("101"));

    [Fact]
    public void OldVersionOfAMessageIsTransformedFromItsJson() =>
        serializer.Read("rooms.RoomInspected.v0", Json("""{"r":"101"}""")).ShouldBe(new RoomInspected("101"));

    [Fact]
    public void OldVersionWithABodyThatIsNotJsonIsNotRead() =>
        Should.Throw<UnreadableMessageException>(() => serializer.Read("rooms.RoomInspected.v1", Json("""{"room":""")))
            .Message.ShouldContain("rooms.RoomInspected.v1");

    private static byte[] Json(string json) => Encoding.UTF8.GetBytes(json);
}

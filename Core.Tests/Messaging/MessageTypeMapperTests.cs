using Core.Messaging;
using Shouldly;
using Xunit;

namespace Core.Tests.Messaging;

public class MessageTypeMapperTests
{
    public record RoomInspected(string RoomId);

    public record RoomCleaned(string RoomId);

    [Fact]
    public void ANestedRecordIsNamedByItsDotNetTypeName()
    {
        var typeMapper = new MessageTypeMapper([new MessageMapping().Trust(typeof(MessageTypeMapperTests).Namespace!)]);

        typeMapper.ToName(typeof(RoomInspected)).ShouldBe("Core.Tests.Messaging.MessageTypeMapperTests+RoomInspected");
        typeMapper.ToType(typeMapper.ToName(typeof(RoomInspected))).ShouldBe(typeof(RoomInspected));
    }

    [Fact]
    public void AnExplicitNameIsWrittenAndReadBack()
    {
        var typeMapper = new MessageTypeMapper([new MessageMapping().Register<RoomInspected>("rooms.Inspected")]);

        typeMapper.ToName(typeof(RoomInspected)).ShouldBe("rooms.Inspected");
        typeMapper.ToType("rooms.Inspected").ShouldBe(typeof(RoomInspected));
    }

    [Fact]
    public void MappingsOfSeveralModulesAreMerged()
    {
        var typeMapper = new MessageTypeMapper([
            new MessageMapping().Register<RoomInspected>("rooms.Inspected"),
            new MessageMapping().Register<RoomCleaned>("rooms.Cleaned")
        ]);

        typeMapper.ToType("rooms.Inspected").ShouldBe(typeof(RoomInspected));
        typeMapper.ToType("rooms.Cleaned").ShouldBe(typeof(RoomCleaned));
    }

    [Fact]
    public void TwoTypesUnderOneExplicitNameFailNamingBoth()
    {
        MessageMapping[] mappings =
        [
            new MessageMapping().Register<RoomInspected>("rooms.Inspected"),
            new MessageMapping().Register<RoomCleaned>("rooms.Inspected")
        ];

        var exception = Should.Throw<InvalidOperationException>(() => new MessageTypeMapper(mappings));

        exception.Message.ShouldContain("rooms.Inspected");
        exception.Message.ShouldContain(typeof(RoomInspected).FullName!);
        exception.Message.ShouldContain(typeof(RoomCleaned).FullName!);
    }

    [Fact]
    public void ATypeOutsideTheTrustedNamespacesHasNoType()
    {
        var typeMapper = new MessageTypeMapper([new MessageMapping().Trust("Some.Other.Namespace")]);

        typeMapper.ToType(typeof(RoomInspected).FullName!).ShouldBeNull();
    }

    [Fact]
    public void EachAppHasItsOwnTypeNames()
    {
        var carts = new MessageTypeMapper([new MessageMapping().Register<RoomInspected>("carts.RoomInspected")]);
        var orders = new MessageTypeMapper([new MessageMapping().Register<RoomInspected>("orders.RoomInspected")]);

        carts.ToName(typeof(RoomInspected)).ShouldBe("carts.RoomInspected");
        orders.ToName(typeof(RoomInspected)).ShouldBe("orders.RoomInspected");
        carts.ToType("orders.RoomInspected").ShouldBeNull();
        orders.ToType("carts.RoomInspected").ShouldBeNull();
    }
}

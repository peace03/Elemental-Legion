using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using LiteNetLib.Utils;
using Xunit;
using DeliveryMethod = LiteNetLib.DeliveryMethod;

namespace ElementalLegion.Tests;

public sealed class MatchOpeningProtocolTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LobbyPublishesTheHostOpeningSetting(bool enabled)
    {
        var rules = new GameRules(Data());
        var writer = new NetDataWriter();
        M5Protocol.WriteLobbyState(writer, "연출 검증", 0, 2, 2,
            [new LobbyMember("방장", rules.StartingElements[0], true)], openingEnabled: enabled);

        Assert.True(M5Protocol.TryReadLobbyState(new NetDataReader(writer.CopyData()), rules, out var lobby));
        Assert.Equal(enabled, lobby.OpeningEnabled);

        byte[] bytes = writer.CopyData();
        bytes[6] = 2;
        Assert.False(M5Protocol.TryReadLobbyState(new NetDataReader(bytes), rules, out _));
        Assert.False(M5Protocol.TryReadLobbyOpening(new NetDataReader([(byte)PacketKind.LobbyOpening, 2]), out _));
        Assert.False(M5Protocol.TryReadLobbyOpening(new NetDataReader([(byte)PacketKind.LobbyOpening, 1, 0]), out _));
    }

    [Fact]
    public void ReadinessAndScheduleValidateTheConnectionScopedFields()
    {
        var writer = new NetDataWriter();
        MatchOpeningProtocol.WriteReady(writer, 123, 25_000);
        Assert.True(MatchOpeningProtocol.TryReadReady(new NetDataReader(writer.CopyData()), out ulong id, out long sent));
        Assert.Equal(123UL, id);
        Assert.Equal(25_000, sent);
        Assert.False(MatchOpeningProtocol.TryReadReady(new NetDataReader(writer.CopyData()[..^1]), out _, out _));

        MatchOpeningProtocol.WriteState(writer, new MatchOpeningState(123, MatchOpeningPhase.Scheduled, 50_000, 50_750, 25_000));
        Assert.True(MatchOpeningProtocol.TryReadState(new NetDataReader(writer.CopyData()), out var schedule));
        Assert.Equal(MatchOpeningPhase.Scheduled, schedule.Phase);
        Assert.Equal(50_750, schedule.StartMilliseconds);
        Assert.Equal(25_000, schedule.EchoMilliseconds);

        byte[] badPhase = writer.CopyData();
        badPhase[9] = byte.MaxValue;
        Assert.False(MatchOpeningProtocol.TryReadState(new NetDataReader(badPhase), out _));
        Assert.False(MatchOpeningProtocol.TryReadState(new NetDataReader(writer.CopyData()[..^1]), out _));
    }

    [Fact]
    public void ClientAcceptsPreparationBeforeWelcomeAndIgnoresAReplay()
    {
        GameDataDocument data = Data();
        var rules = new GameRules(data);
        using var client = new ClientConnection(rules, new NetworkSettings(data));
        var writer = new NetDataWriter();
        M5Protocol.WriteLobbyState(writer, "연출 검증", 0, 2, 2,
            [new LobbyMember("방장", rules.StartingElements[0], true)]);
        Receive(client, writer);

        long now = MatchOpeningProtocol.NowMilliseconds;
        MatchOpeningProtocol.WriteState(writer, new MatchOpeningState(123, MatchOpeningPhase.Preparing, now, 0));
        Receive(client, writer);
        Assert.True(client.Opening.IsHolding);
        Assert.Equal(ConnectionState.Lobby, client.State);

        Protocol.WriteWelcome(writer, 1, rules.MapSize);
        Receive(client, writer);
        Assert.True(client.Opening.IsHolding);
        client.ConfirmOpeningReady();

        MatchOpeningProtocol.WriteState(writer, new MatchOpeningState(123, MatchOpeningPhase.Finished, now, 0));
        Receive(client, writer);
        Assert.False(client.Opening.IsHolding);
        MatchOpeningProtocol.WriteState(writer, new MatchOpeningState(123, MatchOpeningPhase.Scheduled, now, now + 750));
        Receive(client, writer);
        Assert.Equal(MatchOpeningPhase.Finished, client.Opening.Phase);
    }

    [Fact]
    public void ScheduledEndReleasesLocalPresentationWithoutWaitingForAnotherPacket()
    {
        GameDataDocument data = Data();
        var rules = new GameRules(data);
        using var client = new ClientConnection(rules, new NetworkSettings(data));
        var writer = new NetDataWriter();
        M5Protocol.WriteLobbyState(writer, "연출 검증", 0, 2, 2,
            [new LobbyMember("방장", rules.StartingElements[0], true)]);
        Receive(client, writer);
        MatchOpeningProtocol.WriteState(writer, new MatchOpeningState(123, MatchOpeningPhase.Preparing, 20_000, 0));
        Receive(client, writer);
        Assert.True(client.OpeningBlocksPlay);

        MatchOpeningProtocol.WriteState(writer, new MatchOpeningState(123, MatchOpeningPhase.Scheduled, 20_000, 10_000));
        Receive(client, writer);
        Assert.Equal(10d, client.OpeningElapsedSeconds);
        Assert.False(client.OpeningBlocksPlay);
        Assert.Equal(MatchOpeningPhase.Scheduled, client.Opening.Phase);
    }

    private static GameDataDocument Data() => new(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "gamedata.json")));

    private static void Receive(ClientConnection client, NetDataWriter writer)
        => client.ReceivePacket(new NetDataReader(writer.CopyData()), 0, DeliveryMethod.ReliableOrdered);
}

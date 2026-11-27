using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using ElementalLegion.Server;
using ElementalLegion.Shared.Net;
using LiteNetLib;
using LiteNetLib.Utils;
using Xunit;
using ConnectionState = ElementalLegion.Shared.Net.ConnectionState;

namespace ElementalLegion.Tests;

public sealed class LobbyChatTests
{
    [Fact]
    public void LobbyChatPacketsValidateCountTextAndTrailingBytes()
    {
        var settings = new NetworkSettings(GameRulesTests.Data());
        var writer = new NetDataWriter();
        M5Protocol.WriteLobbyChatSend(writer, "  안녕하세요  ");
        Assert.True(M5Protocol.TryReadLobbyChatSend(new NetDataReader(writer.CopyData()), settings, out string text));
        Assert.Equal("안녕하세요", text);
        M5Protocol.WriteLobbyChatMessage(writer, new LobbyChatMessage("발신자", text));
        byte[] packet = writer.CopyData();
        Assert.True(M5Protocol.TryReadLobbyChatMessage(new NetDataReader(packet), settings, out var message));
        Assert.Equal("발신자", message.Nickname);
        Assert.Equal("안녕하세요", message.Text);
        Assert.False(M5Protocol.TryReadLobbyChatMessage(new NetDataReader([.. packet, 0]), settings, out _));
        Assert.False(M5Protocol.TryReadLobbyChatMessage(new NetDataReader(packet[..^1]), settings, out _));
        Assert.Throws<ArgumentException>(() => M5Protocol.WriteLobbyChatSend(writer, "첫 줄\n다음 줄"));
        M5Protocol.WriteLobbyChatHistory(writer, 20);
        Assert.True(M5Protocol.TryReadLobbyChatHistory(new NetDataReader(writer.CopyData()), out int count));
        Assert.Equal(20, count);
        Assert.False(M5Protocol.TryReadLobbyChatHistory(new NetDataReader([(byte)PacketKind.LobbyChatHistory, 21]), out _));
    }

    [Fact]
    public void LobbyChatRetainsOnlyTheLastTwentyAndThrottlesEachSender()
    {
        var settings = new NetworkSettings(GameRulesTests.Data());
        var history = new LobbyChat(settings);
        var writer = new NetDataWriter();
        long? firstSentAt = null;
        long? secondSentAt = null;
        long interval = 1000L * settings.ProximityChatCooldown;
        for (int index = 1; index <= 21; index++)
        {
            M5Protocol.WriteLobbyChatSend(writer, $"메시지 {index}");
            Assert.True(history.TryReceive(new NetDataReader(writer.CopyData()), "첫째", ref firstSentAt, interval * index, out _));
            Assert.False(history.TryReceive(new NetDataReader(writer.CopyData()), "첫째", ref firstSentAt, interval * index + 1, out _));
        }
        M5Protocol.WriteLobbyChatSend(writer, "다른 발신자");
        Assert.True(history.TryReceive(new NetDataReader(writer.CopyData()), "둘째", ref secondSentAt, interval * 21, out _));
        var packets = new List<byte[]>();
        history.SendHistory(writer, writer => packets.Add(writer.CopyData()));
        Assert.Equal(21, packets.Count);
        Assert.True(M5Protocol.TryReadLobbyChatHistory(new NetDataReader(packets[0]), out int count));
        Assert.Equal(20, count);
        Assert.True(M5Protocol.TryReadLobbyChatMessage(new NetDataReader(packets[1]), settings, out var first));
        Assert.Equal("메시지 3", first.Text);
        Assert.True(M5Protocol.TryReadLobbyChatMessage(new NetDataReader(packets[^1]), settings, out var last));
        Assert.Equal("다른 발신자", last.Text);
        Assert.Equal("둘째", last.Nickname);
    }

    [Fact]
    public void ClientPublishesCompleteLobbyHistoryAndClearsItOnDisconnect()
    {
        var rules = GameRulesTests.Rules();
        var settings = new NetworkSettings(GameRulesTests.Data());
        using var connection = new ClientConnection(rules, settings);
        var writer = new NetDataWriter();
        int changes = 0;
        connection.LobbyChatChanged += () => changes++;
        M5Protocol.WriteLobbyChatMessage(writer, new LobbyChatMessage("방장", "대기실 입장 전"));
        Receive();
        Assert.Empty(connection.LobbyChatHistory);
        M5Protocol.WriteLobbyState(writer, "테스트", 0, 2, 2, [new LobbyMember("방장", rules.StartingElements[0], false)]);
        Receive();
        M5Protocol.WriteLobbyChatMessage(writer, new LobbyChatMessage("방장", "기존 표시"));
        Receive(M5Protocol.ChatChannel);
        Assert.Equal(0, changes);
        Receive();
        Assert.Equal("기존 표시", Assert.Single(connection.LobbyChatHistory).Text);

        M5Protocol.WriteLobbyChatHistory(writer, 2);
        Receive();
        M5Protocol.WriteLobbyChatMessage(writer, new LobbyChatMessage("방장", "백업 첫 메시지"));
        Receive();
        Assert.Equal("기존 표시", Assert.Single(connection.LobbyChatHistory).Text);
        Assert.Equal(1, changes);
        M5Protocol.WriteLobbyChatMessage(writer, new LobbyChatMessage("방장", "백업 두 번째 메시지"));
        Receive();
        Assert.Equal(["백업 첫 메시지", "백업 두 번째 메시지"], connection.LobbyChatHistory.Select(message => message.Text));
        Assert.Equal(2, changes);
        connection.Disconnect();
        Assert.Empty(connection.LobbyChatHistory);
        Assert.Equal(3, changes);

        void Receive(byte channel = 0) => connection.ReceivePacket(new NetDataReader(writer.CopyData()), channel, DeliveryMethod.ReliableOrdered);
    }

    [Fact]
    public void LanLobbyChatReplaysHistoryAndClearsWhenTheMatchStarts()
    {
        var rules = GameRulesTests.Rules();
        var data = GameRulesTests.Data();
        using (var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            data.Root["server"]!["discoveryPort"] = ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
        var settings = new NetworkSettings(data);
        byte[] proof = RandomNumberGenerator.GetBytes(Protocol.AccountKeyBytes);
        using var server = new UdpGameServer(rules, settings, room: new LanRoomOptions("대기실 채팅", 2, 2, rules.MaxPlayers, proof));
        using var host = new ClientConnection(rules, settings);
        using var guest = new ClientConnection(rules, settings);
        int element = rules.StartingElements[0];
        server.Start(0);
        Assert.False(host.SendLobbyChat("연결 전"));
        host.Connect("127.0.0.1", server.Port, element, "방장", hostProof: proof, requestAccount: true);
        Pump(() => host.Lobby.HasValue);
        Assert.False(host.SendLobbyChat(new string('가', settings.ChatMaxLength + 1)));
        Assert.True(host.SendLobbyChat("먼저 온 메시지"));
        Pump(() => host.LobbyChatHistory.Count == 1);
        Assert.Equal("방장", host.LobbyChatHistory[0].Nickname);

        guest.Connect("127.0.0.1", server.Port, element, "참가자", requestAccount: true);
        Pump(() => guest.Lobby.HasValue && guest.LobbyChatHistory.Count == 1);
        Assert.Equal("먼저 온 메시지", guest.LobbyChatHistory[0].Text);
        Assert.True(guest.SendLobbyChat("나중에 온 메시지"));
        Pump(() => guest.LobbyChatHistory.Count == 2 && host.LobbyChatHistory.Count == 2);
        Assert.Equal("참가자", host.LobbyChatHistory[1].Nickname);
        Assert.Equal("나중에 온 메시지", host.LobbyChatHistory[1].Text);

        host.SetLobbyReady(element, true);
        guest.SetLobbyReady(element, true);
        Pump(() => host.Lobby!.Value.Members.All(member => member.Ready));
        Thread.Sleep(1000 / rules.CommandRateLimit + 1);
        host.StartRoom();
        Pump(() => host.State == ConnectionState.Connected && guest.State == ConnectionState.Connected);
        Assert.Empty(host.LobbyChatHistory);
        Assert.Empty(guest.LobbyChatHistory);
        Assert.False(guest.SendLobbyChat("경기 시작 뒤"));

        void Pump(Func<bool> done)
        {
            var timer = Stopwatch.StartNew();
            while (!done() && timer.ElapsedMilliseconds < 5000)
            { server.Poll(); host.Poll(); guest.Poll(); Thread.Sleep(1); }
            Assert.True(done(), "LAN 대기실 채팅 응답을 받지 못했습니다.");
        }
    }
}

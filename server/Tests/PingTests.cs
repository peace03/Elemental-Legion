using System.Diagnostics;
using ElementalLegion.Server;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using LiteNetLib.Utils;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>핑 HUD가 쓰는 왕복 지연 측정의 형식, 실제 UDP 왕복, 싱글플레이을 검사한다.</summary>
[Collection(RealTimeNetworkCollection.Name)]
public sealed class PingTests
{
    [Fact]
    public void EchoRejectsWrongLengthAndKind()
    {
        var writer = new NetDataWriter();
        Protocol.WritePing(writer, 1234);
        Assert.Equal(9, writer.Length);
        Assert.True(Protocol.TryReadPing(new NetDataReader(writer.CopyData()), out long value));
        Assert.Equal(1234, value);
        Assert.False(Protocol.TryReadPong(new NetDataReader(writer.CopyData()), out _));
        Assert.False(Protocol.TryReadPing(new NetDataReader(writer.CopyData()[..^1]), out _));
        Assert.False(Protocol.TryReadPing(new NetDataReader(writer.CopyData().Concat(new byte[1]).ToArray()), out _));
    }

    [Fact]
    public void RealUdpServerEchoesSoTheClientMeasuresARoundTrip()
    {
        var data = GameRulesTests.Data(); var rules = new GameRules(data); var settings = new NetworkSettings(data);
        using var host = new UdpGameServer(rules, settings, "m3-demo"); host.Start(0);
        using var client = new ClientConnection(rules, settings) { PingIntervalSeconds = 0.25 };
        var responses = 0;
        client.CommandResponse += (_, _) => responses++;
        client.Connect("127.0.0.1", host.Port, rules.StartingElements[0]);
        Assert.Equal(-1, client.RoundTripMs);
        Pump(() => client.RoundTripMs >= 0, host, client);
        Assert.InRange(client.RoundTripMs, 0, 2000);
        Assert.Equal(0, responses);
        client.Disconnect();
        Assert.Equal(-1, client.RoundTripMs);
    }

    [Fact]
    public void SingleplayerNeverReportsARoundTrip()
    {
        var data = GameRulesTests.Data(); var rules = new GameRules(data);
        using var client = new ClientConnection(rules, new NetworkSettings(data)) { PingIntervalSeconds = 0.25 };
        client.ConnectSingleplayer(rules.StartingElements[0], startImmediately: true, openingEnabled: false);
        Assert.Equal(ConnectionState.Connected, client.State);
        long sent = client.SentPayloadBytes;
        client.Poll();
        Assert.Equal(sent, client.SentPayloadBytes);
        Assert.Equal(-1, client.RoundTripMs);
    }

    [Fact]
    public void PingFloodIsAnsweredOnlyOncePerMinimumInterval()
    {
        long? lastAt = null;
        Assert.True(UdpGameServer.AllowPing(ref lastAt, 0));
        Assert.False(UdpGameServer.AllowPing(ref lastAt, 0));
        // 거절된 핑은 기준 시각을 미루지 않아, 폭주 중에도 간격마다 한 번은 응답한다.
        Assert.False(UdpGameServer.AllowPing(ref lastAt, 99));
        Assert.True(UdpGameServer.AllowPing(ref lastAt, 100));
    }

    private static void Pump(Func<bool> done, UdpGameServer host, ClientConnection client)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(clock.Elapsed.TotalSeconds < 10, "시간 초과: " + client.State + " " + client.Error);
            host.Poll(); client.Poll(); Thread.Sleep(5);
        }
    }
}

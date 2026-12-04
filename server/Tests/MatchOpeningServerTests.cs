using System.Numerics;
using ElementalLegion.Server;
using ElementalLegion.Shared.Net;
using LiteNetLib.Utils;
using Xunit;

namespace ElementalLegion.Tests;

[Collection(RealTimeNetworkCollection.Name)]
public sealed class MatchOpeningServerTests
{
    [Fact]
    public async Task MissingOriginalParticipantSkipsForEveryoneAtThirtySecondsIncludingReconnectedPlayer()
    {
        var rules = GameRulesTests.Rules();
        var settings = new NetworkSettings(GameRulesTests.Data());
        const long begin = 100_000;
        long now = begin;
        using var rooms = new OnlineRooms(rules, settings) { OpeningClock = () => Volatile.Read(ref now) };
        var host = new AccountIdentity(Guid.NewGuid().ToString("N"), "방장");
        var guest = new AccountIdentity(Guid.NewGuid().ToString("N"), "참가자");
        Assert.Null(rooms.Create(host, "준비 대기", 2, 3, out var room));
        Assert.Null(rooms.AttachHosted(room!.Id, host, 0, out var first));
        Assert.Null(rooms.AttachHosted(room.Id, guest, 1, out var second));
        var writer = new NetDataWriter();
        M5Protocol.WriteLobbyReady(writer, 0, true); first!.Input.Writer.TryWrite(writer.CopyData());
        M5Protocol.WriteLobbyReady(writer, 1, true); second!.Input.Writer.TryWrite(writer.CopyData());
        M5Protocol.WriteLobbyAiCount(writer, 1); first.Input.Writer.TryWrite(writer.CopyData());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        await rooms.StartAsync(timeout.Token);
        try
        {
            await Capture();
            M5Protocol.WriteLobbyStart(writer); first.Input.Writer.TryWrite(writer.CopyData());
            var started = await Capture();
            Assert.NotNull(started.World);
            Assert.Equal(0, started.Tick);
            Assert.Single(started.Ai);
            var frames = Drain(first);
            int preparing = Array.FindIndex(frames, packet => packet[0] == (byte)PacketKind.OpeningState);
            Assert.True(preparing >= 0 && frames[preparing + 1][0] == (byte)PacketKind.Welcome);
            Assert.True(MatchOpeningProtocol.TryReadState(new NetDataReader(frames[preparing]), out var state));
            Assert.Equal(MatchOpeningPhase.Preparing, state.Phase);
            Assert.Contains(frames, packet => packet[0] == (byte)PacketKind.Pose);
            Assert.Contains(frames, packet => packet[0] == (byte)PacketKind.Units);
            MatchOpeningProtocol.WriteReady(writer, state.Id, 101);
            first.Input.Writer.TryWrite(writer.CopyData());
            first.Input.Writer.TryWrite(writer.CopyData());
            MatchOpeningProtocol.WriteReady(writer, state.Id == 1 ? 2UL : 1UL, 102);
            second.Input.Writer.TryWrite(writer.CopyData());
            await Capture();
            Assert.Equal(MatchOpeningPhase.Preparing, rooms.HostedProgress(room.Id).Phase);
            second.Abort();
            await Capture();
            Assert.Null(rooms.AttachHosted(room.Id, guest, 1, out var resumed));
            await Capture();
            var returned = Drain(resumed!);
            Assert.True(MatchOpeningProtocol.TryReadState(new NetDataReader(returned[0]), out var returning));
            Assert.Equal(state.Id, returning.Id);
            Assert.True(returning.IsHolding);
            Assert.True(Protocol.TryReadWelcome(new NetDataReader(returned[1]), out _, out bool isResume, out _, out _));
            Assert.True(isResume);
            Assert.Equal(started.Players[guest.Id], resumed!.Owner);
            MatchOpeningProtocol.WriteReady(writer, state.Id, 103);
            resumed.Input.Writer.TryWrite(writer.CopyData());
            Protocol.WriteMove(writer, 1, Vector2.UnitX);
            resumed.Input.Writer.TryWrite(writer.CopyData());
            Volatile.Write(ref now, begin + MatchOpening.PreparationMilliseconds - 1);
            Assert.Equal(0, (await Capture()).Tick);
            Assert.Contains(Drain(resumed), packet => packet[0] == (byte)PacketKind.Rejected);
            Volatile.Write(ref now, begin + MatchOpening.PreparationMilliseconds);
            Assert.True((await Capture()).Tick > 0);
            var terminal = Drain(first).Where(packet => packet[0] == (byte)PacketKind.OpeningState).Last();
            Assert.True(MatchOpeningProtocol.TryReadState(new NetDataReader(terminal), out var ended));
            Assert.Equal(state.Id, ended.Id);
            Assert.Equal(MatchOpeningPhase.Finished, ended.Phase);
            var released = Assert.Single(Drain(resumed), packet => packet[0] == (byte)PacketKind.OpeningState);
            Assert.True(MatchOpeningProtocol.TryReadState(new NetDataReader(released), out var resumedEnd));
            Assert.Equal(MatchOpeningPhase.Finished, resumedEnd.Phase);
            resumed.Input.Writer.TryWrite(writer.CopyData());
            await Capture();
            Assert.Contains(Drain(resumed), packet => packet[0] == (byte)PacketKind.Accepted);
        }
        finally { await rooms.StopAsync(CancellationToken.None); }

        Task<HostMigrationSnapshot> Capture() => rooms.CaptureHostedMigration(room.Id, 1).WaitAsync(timeout.Token);
    }

    private static byte[][] Drain(OnlinePeer peer)
    {
        var frames = new List<byte[]>();
        while (peer.TryTakeOutput(out byte[]? packet, out byte[][]? batch, out bool close))
        {
            if (packet != null) frames.Add(packet);
            if (batch != null) frames.AddRange(batch);
            peer.CompleteOutput();
            if (close) break;
        }
        return frames.ToArray();
    }
}

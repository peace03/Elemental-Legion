using ElementalLegion.Server;
using ElementalLegion.Shared.Net;
using LiteNetLib.Utils;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>방장 PC 방 서버도 중계가 확인한 계정 해금 범위 밖의 주력 원소를 받지 않는지 검사한다.</summary>
public sealed class HostedElementUnlockTests
{
    [Fact]
    public void HostedAttachRejectsALockedStartElementAndKeepsTheUnlockMask()
    {
        var rules = GameRulesTests.Rules();
        var settings = new NetworkSettings(GameRulesTests.Data());
        var host = new AccountIdentity(Guid.NewGuid().ToString("N"), "방장");
        var guest = new AccountIdentity(Guid.NewGuid().ToString("N"), "참가자");
        int unlocked = rules.ProgressionDefaultUnlocked[0];
        int locked = rules.StartingElements.First(element => !rules.ProgressionDefaultUnlocked.Contains(element));
        ulong mask = 1UL << unlocked;
        using var rooms = new OnlineRooms(rules, settings);
        Assert.Null(rooms.Create(host, "해금 제한 방", 2, 2, out var room));

        Assert.Equal("lockedElement", rooms.AttachHosted(room!.Id, host, locked, out var rejected, mask));
        Assert.Null(rejected);
        Assert.Null(rooms.AttachHosted(room.Id, host, unlocked, out var peer, mask));
        Assert.Equal(mask, peer!.AllowedElements);

        // 해금 비트가 없는 예전 호출은 제한 없이(0) 붙는다.
        Assert.Null(rooms.AttachHosted(room.Id, guest, locked, out var legacy));
        Assert.Equal(0UL, legacy!.AllowedElements);
    }

    [Fact]
    public async Task HostedLobbyRefusesToSwitchToALockedElement()
    {
        var rules = GameRulesTests.Rules();
        var settings = new NetworkSettings(GameRulesTests.Data());
        var host = new AccountIdentity(Guid.NewGuid().ToString("N"), "방장");
        int unlocked = rules.ProgressionDefaultUnlocked[0];
        int locked = rules.StartingElements.First(element => !rules.ProgressionDefaultUnlocked.Contains(element));
        using var rooms = new OnlineRooms(rules, settings);
        Assert.Null(rooms.Create(host, "대기실 원소 제한", 2, 2, out var room));
        Assert.Null(rooms.AttachHosted(room!.Id, host, unlocked, out var peer, 1UL << unlocked));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await rooms.StartAsync(timeout.Token);
        try
        {
            var writer = new NetDataWriter();
            M5Protocol.WriteLobbyReady(writer, locked, true);
            Assert.True(peer!.Input.Writer.TryWrite(writer.CopyData()));
            bool refused = false;
            while (!refused)
            {
                timeout.Token.ThrowIfCancellationRequested();
                while (peer.TryTakeOutput(out byte[]? packet, out _, out _))
                {
                    refused |= packet != null && (PacketKind)packet[0] == PacketKind.LobbyError;
                    peer.CompleteOutput();
                }
                if (!refused) await Task.Delay(20, timeout.Token);
            }
            Assert.Equal(unlocked, peer.Element);
            Assert.False(peer.Ready);
        }
        finally { await rooms.StopAsync(CancellationToken.None); }
    }
}

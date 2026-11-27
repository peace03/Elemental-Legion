using System.Collections;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using ElementalLegion.Server;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>서버가 고정 인원 방에서 원시핵 파괴 결과를 전달하고 방을 닫는지 검사한다.</summary>
public sealed class RoomVictoryTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task OnlineRoomSendsOneTerminalResultPerPlayer(bool restore, bool simultaneousDestruction)
    {
        var data = GameRulesTests.Data();
        var rules = new GameRules(data);
        var settings = new NetworkSettings(data);
        var host = new AccountIdentity(Guid.NewGuid().ToString("N"), "방장");
        var guest = new AccountIdentity(Guid.NewGuid().ToString("N"), "참가자");
        int element = rules.StartingElements[0];
        using var original = new OnlineRooms(rules, settings);
        Assert.Null(original.Create(host, "승리 확인", 2, 2, out var room));
        string roomId = room!.Id;
        OnlinePeer winner = Attach(original, roomId, host, element);
        var writer = new NetDataWriter();
        M5Protocol.WriteLobbyOpening(writer, false);
        Send(winner);
        M5Protocol.WriteLobbyReady(writer, element, true);
        Send(winner);
        M5Protocol.WriteLobbyStart(writer);
        Send(winner);
        Tick(original);
        Assert.Equal(0, winner.Owner);
        Assert.False(original.Status(roomId)!.Running);
        Assert.Empty(Drain(winner).Results);

        OnlinePeer loser = Attach(original, roomId, guest, element);
        M5Protocol.WriteLobbyReady(writer, element, true);
        Send(loser);
        Tick(original);
        M5Protocol.WriteLobbyStart(writer);
        Send(winner);
        Tick(original);

        using var restored = new OnlineRooms(rules, settings);
        OnlineRooms running = original;
        if (restore)
        {
            var capture = original.CaptureHostedMigration(roomId, 1, freeze: true);
            Tick(original);
            HostMigrationSnapshot snapshot = MigrationSnapshotCodec.Decode(MigrationSnapshotCodec.Encode(await capture), rules);
            restored.RestoreHostedMigration(snapshot, guest, [host.Id, guest.Id]);
            winner = Attach(restored, roomId, guest, null);
            loser = Attach(restored, roomId, host, null);
            running = restored;
        }

        Assert.Empty(Drain(winner).Results);
        Assert.Empty(Drain(loser).Results);
        NetworkWorld world = WorldIn(running, roomId);
        Assert.Equal(2, world.World.PlayerCount);
        Assert.False(world.HasWinner);
        DestroyCore(world.World, winner.Owner, loser.Owner);
        if (simultaneousDestruction) DestroyCore(world.World, loser.Owner, winner.Owner);

        Tick(running);
        var expected = simultaneousDestruction ? SessionEndReason.BaseDestroyed : SessionEndReason.Victory;
        var terminal = Drain(winner);
        Assert.Equal(expected, Assert.Single(terminal.Results).Reason);
        Assert.True(terminal.Closed);
        if (!simultaneousDestruction) Assert.Equal(1, terminal.Results[0].Journey.Total.SiegeWins);
        terminal = Drain(loser);
        Assert.Equal(SessionEndReason.BaseDestroyed, Assert.Single(terminal.Results).Reason);
        Assert.True(terminal.Closed);

        Tick(running);
        Assert.Empty(Drain(winner).Results);
        Assert.Empty(Drain(loser).Results);
        winner.Abort();
        loser.Abort();
        Tick(running);
        Assert.Null(running.Status(roomId));

        void Send(OnlinePeer peer) => Assert.True(peer.Input.Writer.TryWrite(writer.CopyData()));
    }

    [Fact]
    public async Task OnlineRoomWithLegacyCheckpointStillSendsVictory()
    {
        var data = GameRulesTests.Data();
        var rules = new GameRules(data);
        var settings = new NetworkSettings(data);
        var directory = Directory.CreateTempSubdirectory("elemental-victory-");
        try
        {
            var accounts = new FileAccountStore(Path.Combine(directory.FullName, "accounts"));
            var store = new FileWorldStore(Path.Combine(directory.FullName, "worlds"), rules);
            AccountIdentity host = accounts.Create("방장").Account;
            AccountIdentity guest = accounts.Create("참가자").Account;
            WorldSave saved = SaveLegacyRoom(store, rules, settings, host, guest);
            using var rooms = new OnlineRooms(rules, settings, accounts, store, null,
                TimeProvider.System, NullLogger<OnlineRooms>.Instance, null);
            Assert.Null(rooms.Attach(new OnlineTicket(saved.WorldId, host, true, null, DateTimeOffset.MaxValue), out var hostPeer));
            Assert.Null(rooms.Attach(new OnlineTicket(saved.WorldId, guest, true, null, DateTimeOffset.MaxValue), out var guestPeer));
            Tick(rooms);
            await RoomProperty<Task<bool>>(rooms, saved.WorldId, "SaveTask");
            var winner = Assert.IsType<OnlinePeer>(hostPeer);
            var loser = Assert.IsType<OnlinePeer>(guestPeer);
            Assert.Empty(Drain(winner).Results);
            Assert.Empty(Drain(loser).Results);
            var world = WorldIn(rooms, saved.WorldId);
            Assert.Equal(0, world.Rules.RoomPlayers);
            Assert.Equal(saved.World.MapSize, world.Rules.MapSize);
            DestroyCore(world.World, winner.Owner, loser.Owner);

            Tick(rooms);
            Assert.Equal(SessionEndReason.Victory, Assert.Single(Drain(winner).Results).Reason);
            Assert.Equal(SessionEndReason.BaseDestroyed, Assert.Single(Drain(loser).Results).Reason);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LanRoomAppliesVictoryToTheLastSurvivingClient(bool restoreLegacy)
    {
        var data = GameRulesTests.Data();
        using (var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            data.Root["server"]!["discoveryPort"] = ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
        var rules = new GameRules(data);
        var settings = new NetworkSettings(data);
        byte[] proof = RandomNumberGenerator.GetBytes(Protocol.AccountKeyBytes);
        var room = new LanRoomOptions("승리 확인", 2, 2, rules.MaxPlayers, proof);
        var directory = Directory.CreateTempSubdirectory("elemental-lan-victory-");
        try { CheckRoom(); }
        finally { directory.Delete(recursive: true); }

        void CheckRoom()
        {
            var accounts = new FileAccountStore(Path.Combine(directory.FullName, "accounts"));
            IssuedAccount hostAccount = accounts.Create("방장");
            IssuedAccount guestAccount = accounts.Create("참가자");
            WorldSave? saved = restoreLegacy ? SaveLegacyRoom(new FileWorldStore(Path.Combine(directory.FullName, "worlds"), rules),
                rules, settings, hostAccount.Account, guestAccount.Account, lanPort: 1) : null;
            NetworkWorld? restored = saved == null ? null : new NetworkWorld(rules, settings, saved);
            using var server = new UdpGameServer(rules, settings, room: room, restored: restored, accounts: accounts, owners: saved?.Players);
            using var host = new ClientConnection(rules, settings);
            using var guest = new ClientConnection(rules, settings);
            server.Start(0);
            int element = rules.StartingElements[0];
            if (restoreLegacy)
            {
                host.Connect("127.0.0.1", server.Port, element, resumeKey: hostAccount.Token);
                guest.Connect("127.0.0.1", server.Port, element, resumeKey: guestAccount.Token);
            }
            else
            {
                host.Connect("127.0.0.1", server.Port, element, "방장", hostProof: proof, requestAccount: true);
                Pump(() => host.Lobby?.SelfIndex == 0);
                guest.Connect("127.0.0.1", server.Port, element, "참가자", requestAccount: true);
                Pump(() => guest.Lobby?.Members.Length == 2);
                host.SetLobbyOpening(false);
                Pump(() => guest.Lobby?.OpeningEnabled == false);
                Thread.Sleep(TimeSpan.FromSeconds(2.0 / rules.CommandRateLimit));
                host.SetLobbyReady(element, true);
                guest.SetLobbyReady(element, true);
                Pump(() => host.Lobby?.Members.All(member => member.Ready) == true);
                Thread.Sleep(TimeSpan.FromSeconds(2.0 / rules.CommandRateLimit));
                host.StartRoom();
            }
            Pump(() => host.State == ConnectionState.Connected && guest.State == ConnectionState.Connected);
            if (restoreLegacy)
            {
                Assert.True(host.Resumed);
                Assert.True(guest.Resumed);
                Assert.Equal(saved!.World.MapSize, host.WorldRules.MapSize);
                Assert.Equal(0, host.WorldRules.RoomPlayers);
            }

            DestroyCore(server.Simulation.World, host.PlayerId, guest.PlayerId);
            Pump(() => guest.Defeated);
            Assert.True(server.RoomClosed);
            Pump(() => host.State == ConnectionState.Disconnected);
            Assert.True(host.Victorious);
            Assert.False(host.Defeated);
            Assert.False(guest.Victorious);
            Assert.Equal(1, host.FinalJourney.Total.SiegeWins);

            void Pump(Func<bool> done)
            {
                var timer = Stopwatch.StartNew();
                while (!done() && timer.Elapsed < TimeSpan.FromSeconds(5))
                {
                    server.Poll();
                    server.Step();
                    host.Poll();
                    guest.Poll();
                    Thread.Sleep(1);
                }
                Assert.True(done(), $"방장: {host.State} ({host.JoinFailure}), 참가자: {guest.State} ({guest.JoinFailure})");
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOpponentRemainsInTheMatchUntilItsGhostExpires(bool fixedRoom)
    {
        var data = GameRulesTests.Data();
        data.Root["ghost"]!["decaySeconds"] = 0.1;
        data.Root["ghost"]!["reconnectWindowSeconds"] = 0.1;
        var rules = new GameRules(data);
        var world = new NetworkWorld(fixedRoom ? rules.ForRoom(2) : rules, new NetworkSettings(data));
        int element = rules.StartingElements[0];
        Assert.Equal(JoinFailure.None, world.TryJoin(element, out int survivor));
        Assert.Equal(JoinFailure.None, world.TryJoin(element, out int opponent));
        world.Leave(opponent);

        Assert.Equal(1, world.ConnectedCount);
        Assert.True(world.World.HasGhosts);
        Assert.False(world.HasWinner);
        for (int tick = 0; tick <= rules.GhostDecayTicks; tick++) world.Step();

        Assert.True(world.World.TryGetView(survivor, out _));
        Assert.False(world.World.TryGetView(opponent, out _));
        Assert.Equal(fixedRoom, world.HasWinner);
        if (!fixedRoom) Assert.Equal(JoinFailure.None, world.TryJoin(element, out _));
    }

    private static OnlinePeer Attach(OnlineRooms rooms, string roomId, AccountIdentity account, int? element)
    {
        Assert.Null(rooms.AttachHosted(roomId, account, element, out var peer));
        return Assert.IsType<OnlinePeer>(peer);
    }

    private static WorldSave SaveLegacyRoom(FileWorldStore store, GameRules rules, NetworkSettings settings,
        AccountIdentity host, AccountIdentity guest, int lanPort = 0)
    {
        var world = new NetworkWorld(rules, settings);
        int element = rules.StartingElements[0];
        Assert.Equal(JoinFailure.None, world.TryJoin(element, out int hostId, host.Nickname));
        Assert.Equal(JoinFailure.None, world.TryJoin(element, out int guestId, guest.Nickname));
        string roomId = Guid.NewGuid().ToString("N");
        store.Save(new WorldSave(roomId, world.World.CaptureCheckpoint(), new() { [host.Id] = hostId, [guest.Id] = guestId },
            world.NextPlayerId, "구형 방", 2, 2, lanPort));
        var saved = Assert.IsType<WorldSave>(store.Load(roomId));
        Assert.Equal(0, saved.World.RoomPlayers);
        return saved;
    }

    private static void Tick(OnlineRooms rooms) => typeof(OnlineRooms).GetMethod("Tick", Hidden)!.Invoke(rooms, null);

    private static NetworkWorld WorldIn(OnlineRooms rooms, string roomId) => RoomProperty<NetworkWorld>(rooms, roomId, "World");

    private static T RoomProperty<T>(OnlineRooms rooms, string roomId, string property)
    {
        var byId = (IDictionary)typeof(OnlineRooms).GetField("rooms", Hidden)!.GetValue(rooms)!;
        object room = byId[roomId]!;
        return (T)room.GetType().GetProperty(property)!.GetValue(room)!;
    }

    private static (List<(SessionEndReason Reason, JourneyResultView Journey)> Results, bool Closed) Drain(OnlinePeer peer)
    {
        var results = new List<(SessionEndReason, JourneyResultView)>();
        while (peer.TryTakeOutput(out byte[]? packet, out _, out bool close))
        {
            peer.CompleteOutput();
            if (close) return (results, true);
            if (packet?[0] != (byte)PacketKind.SessionEnded) continue;
            Assert.True(Protocol.TryReadSessionEnded(new NetDataReader(packet), peer.Owner, out var reason, out var journey));
            results.Add((reason, journey));
        }
        return (results, false);
    }

    private static void DestroyCore(SimulationWorld world, int attacker, int defender)
    {
        var state = (WorldState)typeof(SimulationWorld).GetField("state", Hidden)!.GetValue(world)!;
        var target = state.PlayerById[defender];
        var core = Assert.Single(state.Buildings, building => building.OwnerId == defender && building.Kind == BuildingKind.Base);
        target.ProtectionEndTick = 0;
        core.Health = 0.01f;
        SiegeSystem.Attack(state, state.Units.First(unit => unit.OwnerId == attacker), core, 1);
        Assert.True(target.BaseDestroyed);
    }
}

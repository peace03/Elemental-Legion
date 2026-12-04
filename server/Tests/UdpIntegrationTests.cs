using System.Diagnostics;
using System.Numerics;
using ElementalLegion.Server;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>실제 루프백 UDP와 Unity가 사용하는 동일 연결 코드로 두 세션을 검사한다.</summary>
[Collection(RealTimeNetworkCollection.Name)]
public sealed class UdpIntegrationTests
{
    [Fact]
    public void TwoRealClientsConnectMoveObserveAndRejectDifferentGameData()
    {
        var data = GameRulesTests.Data(); var rules = new GameRules(data); var settings = new NetworkSettings(data);
        using var host = new UdpGameServer(rules, settings, "m3-demo"); host.Start(0);
        using var first = new ClientConnection(rules, settings);
        using var second = new ClientConnection(rules, settings);
        long firstTick = -1; Vector2 firstPosition = default;
        bool firstSawOther = false, secondSawOther = false;
        var firstIds = new HashSet<int>(); var secondIds = new HashSet<int>();
        first.PoseReceived += pose => { if(pose.SquadId==1){firstTick = pose.Tick; firstPosition = pose.Position;} };
        first.UnitsReceived += frame => { foreach(var unit in frame.Units.Take(frame.Count)) firstIds.Add(unit.Id); firstSawOther |= second.PlayerId > 0 && frame.Units.Take(frame.Count).Any(unit => unit.OwnerId == second.PlayerId); };
        second.UnitsReceived += frame => { foreach(var unit in frame.Units.Take(frame.Count)) secondIds.Add(unit.Id); secondSawOther |= first.PlayerId > 0 && frame.Units.Take(frame.Count).Any(unit => unit.OwnerId == first.PlayerId); };
        first.Connect("127.0.0.1", host.Port, rules.StartingElements[0]);
        second.Connect("127.0.0.1", host.Port, rules.StartingElements[1]);
        Pump(() => first.State == ConnectionState.Connected && second.State == ConnectionState.Connected && first.Fog.Ready && second.Fog.Ready && firstTick > 0 && firstIds.Count>0 && secondIds.Count>0, host, first, second);
        Assert.NotEqual(first.PlayerId, second.PlayerId);
        Assert.Equal(first.PlayerId, first.Fog.PlayerId);
        Assert.False(firstSawOther); Assert.False(secondSawOther);
        Assert.Equal(host.Simulation.World.GetView(first.PlayerId).Units.Select(unit=>unit.Id).Order(),firstIds.Order());
        Assert.Equal(host.Simulation.World.GetView(second.PlayerId).Units.Select(unit=>unit.Id).Order(),secondIds.Order());
        var otherBase = host.Simulation.World.GetView(second.PlayerId).BasePosition;
        Assert.Equal(ElementalLegion.Shared.Sim.VisionCellState.Unexplored, first.Fog.GetState((int)(otherBase.X / rules.CellSize), (int)(otherBase.Y / rules.CellSize)));
        Vector2 start = firstPosition;
        Vector2 direction = Vector2.Normalize(host.Simulation.World.GetView(second.PlayerId).LegionPosition - host.Simulation.World.GetView(first.PlayerId).LegionPosition);
        first.SendMove(1, direction); second.SendMove(1, -direction);
        Pump(() => firstSawOther && secondSawOther, host, first, second);
        Assert.True(Vector2.Distance(start, firstPosition) > rules.VisionRadius);
        Assert.True(host.SentPayloadBytes > 0);
        var traffic = host.GetTraffic(first.PlayerId);
        Assert.True(traffic.AppSentBytes > 0 && traffic.TransportSentBytes > 0);
        Assert.True(traffic.InitialSyncSentBytes > 0);
        Assert.True(traffic.SentPayload(PacketKind.Units) > 0);
        var different = new GameDataDocument(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "gamedata.json")) + "\n");
        using var rejected = new ClientConnection(new GameRules(different), settings);
        rejected.Connect("127.0.0.1", host.Port, rules.StartingElements[0]);
        Pump(() => rejected.State == ConnectionState.Disconnected, host, first, second, rejected);
        Assert.Equal(JoinFailure.DataMismatch, rejected.JoinFailure);
        int disconnectedOwner = first.PlayerId; first.Disconnect();
        Pump(() => host.Simulation.ConnectedCount == 1, host, second);
        Vector2 stopped = host.Simulation.World.GetView(disconnectedOwner).LegionPosition;
        host.Step(); Assert.Equal(stopped, host.Simulation.World.GetView(disconnectedOwner).LegionPosition);
        Assert.True(string.IsNullOrEmpty(host.LastSocketError), host.LastSocketError);
        Assert.False(first.Fog.Ready);
        Vector2 oldBase=host.Simulation.World.GetView(disconnectedOwner).BasePosition;
        first.Connect("127.0.0.1",host.Port,rules.StartingElements[0]);
        Assert.All(first.Fog.Explored.ToArray(),value=>Assert.Equal(0,value));
        Pump(()=>first.State==ConnectionState.Connected&&first.Fog.Ready,host,first,second);
        Assert.NotEqual(disconnectedOwner,first.PlayerId);
        Assert.Equal(ElementalLegion.Shared.Sim.VisionCellState.Unexplored,first.Fog.GetState((int)(oldBase.X/rules.CellSize),(int)(oldBase.Y/rules.CellSize)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void GuardQuickTransferSendsThreeMembersToFirstSquadWithoutChangingFocus(byte focus)
    {
        var data = GameRulesTests.Data();
        var rules = new GameRules(data);
        var settings = new NetworkSettings(data);
        using var host = new UdpGameServer(rules, settings);
        host.Start(0);
        using var client = new ClientConnection(rules, settings);
        client.Connect("127.0.0.1", host.Port, rules.StartingElements[0]);
        Pump(() => client.Gameplay.State.SpatialReady, host, client);
        client.SendFocus(1, focus);
        Pump(() => client.Gameplay.State.FocusAnchor == focus, host, client);
        int population = client.Gameplay.State.Population;
        int guards = client.Gameplay.State.Squads[3].JoinedCount;
        int field = client.Gameplay.State.Squads[0].JoinedCount;
        Assert.True(guards >= 3);
        float dispatched = 0;
        client.GameplayReceived += frame =>
        {
            foreach (var entry in frame.Events)
                if (entry.Data.Kind == SimEventKind.CommandApplied && entry.Data.Detail == (int)CommandKind.QuickTransfer && entry.Data.Sequence == 2)
                    dispatched = entry.Data.Amount;
        };

        client.SendQuickTransfer(2, 4, 1);
        Pump(() => dispatched > 0, host, client);
        Assert.Equal(3, dispatched);
        Assert.Equal(guards - 3, client.Gameplay.State.Squads[3].JoinedCount);
        Assert.Equal(field + 3, client.Gameplay.State.Squads[0].MemberCount);
        Pump(() => client.Gameplay.State.Squads[0].JoinedCount == field + 3, host, client);
        Assert.Equal(focus, client.Gameplay.State.FocusAnchor);
        Assert.Equal(population, client.Gameplay.State.Population);
    }

    [Fact]
    public void WholeBaseEvacuationAndCancellationStayPrivateOverUdp()
    {
        var data = GameRulesTests.Data();
        var rules = new GameRules(data);
        var settings = new NetworkSettings(data);
        using var host = new UdpGameServer(rules, settings, "m3-demo");
        host.Start(0);
        using var first = new ClientConnection(rules, settings);
        using var second = new ClientConnection(rules, settings);
        bool secondSawAnotherCast = false;
        bool cancellationConfirmed = false;
        first.GameplayReceived += frame => cancellationConfirmed |= HasCancellation(frame);
        second.GameplayReceived += frame => secondSawAnotherCast |= frame.Evacuation.IsCasting || frame.Evacuation.Used || HasCancellation(frame);
        first.Connect("127.0.0.1", host.Port, rules.StartingElements[0]);
        second.Connect("127.0.0.1", host.Port, rules.StartingElements[1]);
        Pump(() => first.Gameplay.State.SpatialReady && second.Gameplay.State.SpatialReady, host, first, second);
        Vector2 origin = first.Gameplay.State.BasePosition;
        var facilities = first.Gameplay.State.Buildings.ToArray().Where(building => building.OwnerId == first.PlayerId)
            .ToDictionary(building => building.Id, building => building.Position);
        Assert.True(facilities.Count > 1);

        first.SendEvacuate(1);
        Pump(() => first.Gameplay.State.Evacuation.IsCasting, host, first, second);
        first.SendCancelEvacuation(2);
        Pump(() => cancellationConfirmed && !first.Gameplay.State.Evacuation.IsCasting, host, first, second);
        Assert.False(first.Gameplay.State.Evacuation.Used);
        Assert.Equal(origin, first.Gameplay.State.BasePosition);

        first.SendEvacuate(3);
        Pump(() => first.Gameplay.State.Evacuation.IsCasting, host, first, second);
        long endTick = first.Gameplay.State.Evacuation.EndTick;
        Assert.Equal(origin, first.Gameplay.State.BasePosition);
        Pump(() => first.Gameplay.State.Evacuation.Used && second.Gameplay.State.Tick >= endTick, host, first, second);
        GameplayFrame completed = first.Gameplay.State;
        Assert.False(completed.Evacuation.IsCasting);
        Assert.True(completed.Tick >= endTick);
        Vector2 move = completed.BasePosition - origin;
        Assert.True(move.Length() >= rules.EvacuationMinimumDistance);
        var relocated = completed.Buildings.ToArray().Where(building => building.OwnerId == first.PlayerId).ToArray();
        Assert.Equal(facilities.Keys.Order(), relocated.Select(building => building.Id).Order());
        foreach (BuildingView building in relocated)
            Assert.True(Vector2.DistanceSquared(facilities[building.Id] + move, building.Position) < .0001f);
        Assert.False(secondSawAnotherCast);

        static bool HasCancellation(GameplayFrame frame)
        {
            foreach (var entry in frame.Events)
                if (entry.Data.Kind == SimEventKind.CommandApplied && entry.Data.Detail == (int)CommandKind.CancelEvacuation && entry.Data.Sequence == 2)
                    return true;
            return false;
        }
    }

    [Fact]
    public void SimultaneousFreshUdpConnectionsReceiveDistinctSafeStarts()
    {
        var rules = GameRulesTests.Rules();
        var settings = new NetworkSettings(GameRulesTests.Data());
        using var host = new UdpGameServer(rules, settings, mainMap: true);
        host.Start(0);
        using var first = new ClientConnection(rules, settings);
        using var second = new ClientConnection(rules, settings);
        int element = rules.StartingElements[0];
        first.Connect("127.0.0.1", host.Port, element, "첫째");
        second.Connect("127.0.0.1", host.Port, element, "둘째");
        Pump(() => first.State == ConnectionState.Connected && second.State == ConnectionState.Connected, host, first, second);
        Assert.Equal(2, host.Simulation.World.PlayerCount);
        WorldView firstView = host.Simulation.World.GetView(first.PlayerId);
        WorldView secondView = host.Simulation.World.GetView(second.PlayerId);
        Assert.True(Vector2.Distance(firstView.BasePosition, secondView.BasePosition) >= settings.MinBaseDistance);
        Assert.All(firstView.Units.Where(unit => unit.OwnerId == first.PlayerId), unit =>
            Assert.True(Vector2.Distance(unit.Position, secondView.BasePosition) >= rules.SpawnMinEnemyUnitDistance));
        Assert.All(secondView.Units.Where(unit => unit.OwnerId == second.PlayerId), unit =>
            Assert.True(Vector2.Distance(unit.Position, firstView.BasePosition) >= rules.SpawnMinEnemyUnitDistance));
        Assert.Equal(WorldMapLayout.CurrentVersion, first.MapLayoutVersion);
        Assert.Equal(WorldMapLayout.CurrentVersion, second.MapLayoutVersion);
    }

    private static void Pump(Func<bool> complete, UdpGameServer host, params ClientConnection[] clients)
    {
        var timeout = Stopwatch.StartNew();
        while (!complete() && timeout.Elapsed < TimeSpan.FromSeconds(10))
        {
            host.Poll(); host.Step(); foreach (var client in clients) client.Poll(); Thread.Sleep(1);
        }
        Assert.True(complete(), "루프백 UDP가 제한 시간 안에 기대 상태가 되지 않았습니다.");
    }
}

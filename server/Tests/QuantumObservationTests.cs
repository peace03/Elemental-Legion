using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>상대의 양자 이동·철수 연출 자료가 시야 안에서만, 남은 시간·목적지 없이 전달되는지 확인한다.</summary>
public sealed class QuantumObservationTests
{
    [Fact]
    public void RecallCastIsSeenOnlyNearTheCasterAndArrivalOnlyWhereTheDestinationIsVisible()
    {
        GameRules rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        // 1은 (50,50)에서 시전하고 (200,200) 본진으로 귀환한다. 2는 출발지만, 3은 본진만 15m 이상 떨어져 본다(사거리 밖·시야 안).
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200), new Vector2(50)));
        setup.Players.Add(new PlayerSpawn(2, "fire", new Vector2(500), new Vector2(65, 50)));
        setup.Players.Add(new PlayerSpawn(3, "fire", new Vector2(800), new Vector2(200, 180)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(50)));
        setup.Units.Add(new UnitSpawn(2, "fire", new Vector2(65, 50)));
        setup.Units.Add(new UnitSpawn(3, "fire", new Vector2(200, 180)));
        var world = new SimulationWorld(rules, setup, 1);
        var senders = new[] { 1, 2, 3 }.ToDictionary(id => id, _ => new GameplayReplicationState(rules));

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Recall(1, 1)));
        Step(world, senders);
        long end = world.GetView(1).RecallEndTick;
        Assert.True(end > world.GetView(1).Tick);

        UnitView seen = Assert.Single(world.GetView(2).Units, unit => unit.OwnerId == 1);
        Assert.True(seen.QuantumCasting);
        Assert.DoesNotContain(world.GetView(3).Units, unit => unit.OwnerId == 1);
        Assert.True(Assert.Single(UnitsOnWire(rules, world.GetView(2)), unit => unit.OwnerId == 1).QuantumCasting);
        GameplayFrame casting = Publish(rules, world.GetView(2), senders[2], 1);
        Assert.Equal(0, casting.RecallSquad);
        Assert.Equal(0, casting.RecallEndTick);
        Assert.Equal(world.GetView(2).RecallArrivalSlots.ToArray(), casting.RecallArrivalSlots.ToArray());

        while (world.GetView(1).Tick < end) Step(world, senders);
        Vector2 arrival = world.GetView(1).Squads[0].Position;
        Assert.True(Vector2.Distance(arrival, new Vector2(200)) < 30);

        var observer = Publish(rules, world.GetView(2), senders[2], 1).Events.ToArray();
        NetworkEvent departed = Assert.Single(observer, item => item.Data.Kind == SimEventKind.QuantumDeparted);
        AssertAnonymous(departed.Data, QuantumMotionKind.Recall);
        Assert.Equal(new Vector2(50), departed.Data.Position);
        Assert.Equal(end, departed.Tick);
        Assert.DoesNotContain(observer, item => item.Data.Kind == SimEventKind.QuantumArrived);

        Assert.True(world.GetView(3).CanSeePoint(arrival));
        Assert.False(world.GetView(2).CanSeePoint(arrival));
        var baseWatcher = Publish(rules, world.GetView(3), senders[3], 1).Events.ToArray();
        NetworkEvent arrived = Assert.Single(baseWatcher, item => item.Data.Kind == SimEventKind.QuantumArrived);
        AssertAnonymous(arrived.Data, QuantumMotionKind.Recall);
        Assert.Equal(arrival, arrived.Data.Position);
        Assert.DoesNotContain(baseWatcher, item => item.Data.Kind == SimEventKind.QuantumDeparted);

        // 시전자 본인은 자기 상태로 연출하므로 사건을 받지 않는다.
        Assert.DoesNotContain(Publish(rules, world.GetView(1), senders[1], 1).Events.ToArray(),
            item => item.Data.Kind is SimEventKind.QuantumDeparted or SimEventKind.QuantumArrived);
        Assert.DoesNotContain(world.GetView(2).Units, unit => unit.QuantumCasting);
    }

    [Fact]
    public void EvacuationCastMarksOnlyTheVisibleCoreAndHidesTheDestination()
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        var layout = WorldMapLayout.Create(rules);
        var setup = new WorldSetup { MapLayoutVersion = WorldMapLayout.CurrentVersion };
        for (int index = 0; index < 2; index++)
        {
            var start = layout.SettlementSites[index * 2];
            setup.Players.Add(new PlayerSpawn(index + 1, index == 0 ? "water" : "fire", start.Position, start.LegionPosition,
                baseLevel: 4, cores: 173));
            setup.Units.Add(new UnitSpawn(index + 1, index == 0 ? "water" : "fire", start.LegionPosition));
        }
        var world = new SimulationWorld(rules, setup, 1);
        var state = (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(world)!;
        PlayerState owner = state.PlayerById[1];
        BuildingState core = state.Buildings.Single(building => building.OwnerId == 1 && building.Kind == BuildingKind.Base);
        UnitState watcher = state.Units.Single(unit => unit.OwnerId == 2);
        var senders = new[] { 1, 2 }.ToDictionary(id => id, _ => new GameplayReplicationState(rules));

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Evacuate(1)));
        Step(world, senders);
        Assert.DoesNotContain(world.GetView(2).Buildings, building => building.Id == core.Id);
        Assert.True(Assert.Single(world.GetView(1).Buildings, building => building.Id == core.Id).Evacuating);

        // 관측자를 원시핵 가장자리 밖에 세워 시전 중인 원시핵을 보게 한다.
        Vector2 outward = Vector2.Normalize(core.Position - owner.BasePosition + new Vector2(0, -1));
        watcher.Position = watcher.Home = core.Position + outward * (core.Radius + 8);
        SquadState watching = state.PlayerById[2].Squads[0];
        watching.Position = watching.Destination = watcher.Position;
        Step(world, senders);
        BuildingView observed = Assert.Single(Publish(rules, world.GetView(2), senders[2], 1).Buildings.ToArray(), building => building.Id == core.Id);
        Assert.True(observed.Evacuating);
        Assert.Equal(0, observed.UpgradeRanks.Total);
        Assert.All(world.GetView(2).Buildings.Where(building => building.Id != core.Id), building => Assert.False(building.Evacuating));
        GameplayFrame casting = Publish(rules, world.GetView(2), senders[2], 1);
        Assert.False(casting.Evacuation.IsCasting);
        Assert.Equal(0, casting.Evacuation.EndTick);

        Vector2 origin = owner.BasePosition;
        while (owner.EvacuationEndTick != 0) Step(world, senders);
        Assert.True(owner.EvacuationUsed);
        Assert.True(world.GetView(2).CanSeePoint(origin));
        var events = Publish(rules, world.GetView(2), senders[2], 1).Events.ToArray();
        NetworkEvent departed = Assert.Single(events, item => item.Data.Kind == SimEventKind.QuantumDeparted);
        AssertAnonymous(departed.Data, QuantumMotionKind.Evacuation);
        Assert.Equal(origin, departed.Data.Position);
        Assert.False(world.GetView(2).CanSeePoint(owner.BasePosition));
        Assert.DoesNotContain(events, item => item.Data.Kind == SimEventKind.QuantumArrived);
        Assert.DoesNotContain(events, item => item.Data.Position == owner.BasePosition);
    }

    [Fact]
    public void ReceiverRejectsQuantumEventsCarryingAnOwnerOrExtraFields()
    {
        GameRules rules = GameRulesTests.Rules();
        var setup = WorldCoreTests.Setup();
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(50)));
        var world = new SimulationWorld(rules, setup, 1);
        world.Step();
        var view = world.GetView(1);
        view.EventBuffer.Add(new SimEvent(SimEventKind.QuantumArrived, -1, 0, 0, new Vector2(55), detail: (int)QuantumMotionKind.Evacuation));
        Assert.Single(Publish(rules, view, new GameplayReplicationState(rules), 1, capture: true).Events.ToArray(),
            item => item.Data.Kind == SimEventKind.QuantumArrived);
        foreach (SimEvent invalid in new[]
                 {
                     new SimEvent(SimEventKind.QuantumArrived, 1, 0, 0, new Vector2(55)),
                     new SimEvent(SimEventKind.QuantumDeparted, -1, 0, 0, new Vector2(55), amount: 3),
                     new SimEvent(SimEventKind.QuantumDeparted, -1, 0, 0, new Vector2(55), detail: 2),
                     new SimEvent(SimEventKind.QuantumDeparted, -1, 0, 0, new Vector2(55), sequence: 4),
                 })
        {
            view.EventBuffer.Clear();
            view.EventBuffer.Add(invalid);
            Assert.False(TryPublish(rules, view, new GameplayReplicationState(rules), 1, out _, capture: true));
        }
    }

    private static void AssertAnonymous(SimEvent data, QuantumMotionKind kind)
    {
        Assert.Equal(-1, data.OwnerId);
        Assert.Equal((int)kind, data.Detail);
        Assert.Equal(0, data.SourceId);
        Assert.Equal(0, data.TargetId);
        Assert.Equal(0, data.EntityId);
        Assert.Equal(0UL, data.Sequence);
        Assert.Equal(0, data.Amount);
        Assert.False(data.HasSourcePosition);
    }

    private static void Step(SimulationWorld world, Dictionary<int, GameplayReplicationState> senders)
    {
        world.Step();
        foreach (var (player, sender) in senders) sender.Capture(world.GetView(player));
    }

    private static NetworkUnit[] UnitsOnWire(GameRules rules, WorldView view)
    {
        var writer = new NetDataWriter();
        var units = new NetworkUnit[Protocol.MaxUnits];
        Protocol.WriteUnits(writer, view, rules.MapSize, 0);
        var reader = new NetDataReader(writer.CopyData());
        Assert.True(Protocol.ReadUnitChunk(reader, rules, units, out _, out _, out _, out int total, out _, out _));
        return units[..total];
    }

    private static GameplayFrame Publish(GameRules rules, WorldView view, GameplayReplicationState sender, uint fogRevision, bool capture = false)
    {
        Assert.True(TryPublish(rules, view, sender, fogRevision, out GameplayFrame frame, capture));
        return frame;
    }

    // 수신기를 해제하면 프레임이 비워지므로 검사 동안 수신기를 유지한다.
    private static bool TryPublish(GameRules rules, WorldView view, GameplayReplicationState sender, uint fogRevision, out GameplayFrame frame, bool capture = false)
    {
        if (capture) sender.Capture(view);
        sender.Prepare(view, fogRevision);
        var receiver = new GameplayReplica(rules);
        var writer = new NetDataWriter();
        for (int part = 0; part < sender.ChunkCount; part++)
        {
            sender.WriteChunk(writer, part);
            receiver.TryAccept(new NetDataReader(writer.CopyData()), 0);
        }
        sender.Commit();
        var fog = new FogStateReplica(rules);
        var fogSender = new FogReplicationState(rules);
        fogSender.Prepare(view);
        for (int part = 0; part < fogSender.ChunkCount; part++)
        {
            fogSender.WriteChunk(writer, part);
            fog.TryAccept(new NetDataReader(writer.CopyData()));
        }
        return receiver.TryPublish(fog, out frame);
    }
}

using System.Numerics;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>신뢰 전투 프레임의 원자 반영·틱 사이 보존·시야 재검사를 검사한다.</summary>
public sealed class M3GameplayTests
{
    [Fact]
    public void RallyStateBelongsToTheOwnerAndRequiresAReserve()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(40), new Vector2(100)));
        setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(200), new Vector2(250)));
        // 1번 분대 대장(군단)과 4번 분대 대장(첫 수비 원소)을 둔다. 대장은 집결하지 않으므로 수비 원소 하나만 집결한다.
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(40), garrison: true));
        setup.Units.Add(new UnitSpawn(1, "earth", new Vector2(47, 40), garrison: true));
        var world = new SimulationWorld(rules, setup, 1);
        Assert.False(world.GetView(1).IsRallying);
        // 대장도 집결 대상이므로 일반 원소 1기만 보내 대장을 대기 병력으로 남긴다.
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Rally(1, 1, 1)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.Rally(1)));
        world.Step();
        Assert.True(world.GetView(1).IsRallying);
        Assert.False(world.GetView(2).IsRallying);

        var sender = new GameplayReplicationState(rules);
        using var receiver = new GameplayReplica(rules);
        sender.Prepare(world.GetView(1), 1);
        var writer = new NetDataWriter();
        var packets = new byte[sender.ChunkCount][];
        for(int part=0;part<sender.ChunkCount;part++)
        {sender.WriteChunk(writer,part);packets[part]=writer.CopyData();Assert.Equal(part==sender.ChunkCount-1,receiver.TryAccept(new NetDataReader(packets[part]),0));}
        Assert.True(receiver.TryPublish(Fog(world.GetView(1)), out var frame));
        Assert.True(frame.IsRallying);
        Assert.Equal(1, frame.RallyingCount);
        Assert.Equal(1, frame.WaitingGarrisonCount);

        receiver.Reset();
        packets[0][GameplayCodec.HeaderBytes + 40] = 3;
        foreach(byte[] packet in packets)Assert.False(receiver.TryAccept(new NetDataReader(packet), 0));
        Assert.True(receiver.Overflowed);
    }

    [Fact]
    public void GarrisonArrivalIsReplicatedWhenTheLastReserveJoins()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200, 200), new Vector2(200, 245)));
        // 군단 대장과 수비대 대장(남는다) 뒤에 마지막 예비 원소 하나를 둔다.
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(200, 245)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(195, 210), garrison: true));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(200, 210), garrison: true));
        var world = new SimulationWorld(rules, setup, 1);
        var view = world.GetView(1);
        Assert.Equal(0, view.GarrisonArrivals);
        // 대장도 집결 대상이므로 마지막 예비 원소 1기만 보낸다.
        world.TryEnqueue(1, SimCommand.Rally(1, 1, 1));
        world.Step();
        Assert.True(view.IsRallying);
        for (int tick = 0; tick < 300 && view.GarrisonCount > 1; tick++) world.Step();
        Assert.False(view.IsRallying);
        Assert.Equal(1, view.GarrisonCount);
        Assert.Equal(1, view.GarrisonArrivals);

        var sender = new GameplayReplicationState(rules);
        using var receiver = new GameplayReplica(rules);
        sender.Prepare(view, 1);
        var writer = new NetDataWriter();
        for(int part=0;part<sender.ChunkCount;part++)
        {sender.WriteChunk(writer,part);Assert.Equal(part==sender.ChunkCount-1,receiver.TryAccept(new NetDataReader(writer.CopyData()),0));}
        Assert.True(receiver.TryPublish(Fog(view), out var frame));
        Assert.Equal(1, frame.GarrisonArrivals);
        Assert.Equal(0, frame.RallyingCount);
        Assert.False(frame.IsRallying);
    }

    [Fact]
    public void GameplayBaselineIsAtomicAndPublishesOwnedStateAndObservedObjects()
    {
        var rules=GameRulesTests.Rules();var setup=WorldCoreTests.Setup(cores:100,level:3);
        setup.Units.Add(new UnitSpawn(1,"water",new Vector2(50)));
        for(int i=0;i<200;i++)setup.Cores.Add(new CoreSpawn(new Vector2(55),1));
        var world=new SimulationWorld(rules,setup,1);var view=world.GetView(1);
        var sender=new GameplayReplicationState(rules);sender.Prepare(view,1);var receiver=new GameplayReplica(rules);receiver.BindPlayer(1);
        var writer=new NetDataWriter();Assert.True(sender.ChunkCount>1);
        for(int part=sender.ChunkCount-1;part>=0;part--)
        {
            sender.WriteChunk(writer,part);Assert.InRange(writer.Length,1,1024);
            Assert.Equal(part==0,receiver.TryAccept(new NetDataReader(writer.CopyData()),0));
            Assert.Equal(-1,receiver.State.Tick);
        }
        var fog=Fog(view);Assert.True(receiver.TryPublish(fog,out var frame));
        Assert.Equal(100,frame.CoreBalance);Assert.Equal(200,frame.Cores.Length);Assert.Equal(view.Buildings.Count,frame.Buildings.Length);
        Assert.Equal(1,frame.ElementCounts[rules.ElementIndex("water")]);Assert.True(frame.SpatialReady);
        receiver.Reset();Assert.Equal(-1,receiver.State.Tick);Assert.Equal(0,receiver.PendingBytes);
    }

    [Fact]
    public void CaptureKeepsOddTickCommandFailureUntilTheNextNetworkFlush()
    {
        var rules=GameRulesTests.Rules();var world=new SimulationWorld(rules,WorldCoreTests.Setup(cores:0),1);
        var sender=new GameplayReplicationState(rules);var receiver=new GameplayReplica(rules);receiver.BindPlayer(1);
        world.TryEnqueue(1,SimCommand.Train(1,"water"));world.Step();sender.Capture(world.GetView(1));
        world.Step();sender.Capture(world.GetView(1));Assert.Empty(world.GetView(1).Events);
        sender.Prepare(world.GetView(1),1);var writer=new NetDataWriter();
        for(int part=0;part<sender.ChunkCount;part++){sender.WriteChunk(writer,part);receiver.TryAccept(new NetDataReader(writer.CopyData()),0);}
        Assert.True(receiver.TryPublish(Fog(world.GetView(1)),out var frame));
        Assert.Single(frame.Events.ToArray(),e=>e.Data.Kind==SimEventKind.CommandRejected&&e.Data.Sequence==1);
    }

    [Fact]
    public void EveryReliableFrameWaitsForFogWithoutDroppingEarlierResults()
    {
        var rules=GameRulesTests.Rules();var world=new SimulationWorld(rules,WorldCoreTests.Setup(cores:0),1);
        var sender=new GameplayReplicationState(rules);var receiver=new GameplayReplica(rules);receiver.BindPlayer(1);var writer=new NetDataWriter();
        for(ulong sequence=1;sequence<=2;sequence++)
        {
            world.TryEnqueue(1,SimCommand.Train(sequence,"water"));world.Step();sender.Capture(world.GetView(1));sender.Prepare(world.GetView(1),1);
            for(int part=0;part<sender.ChunkCount;part++){sender.WriteChunk(writer,part);receiver.TryAccept(new NetDataReader(writer.CopyData()),0);}
            sender.Commit();
        }
        Assert.False(receiver.TryPublish(new FogStateReplica(rules),out _));var fog=Fog(world.GetView(1));
        Assert.True(receiver.TryPublish(fog,out var first));Assert.Equal(1UL,Assert.Single(first.Events.ToArray()).Data.Sequence);
        Assert.True(receiver.TryPublish(fog,out var second));Assert.Equal(2UL,Assert.Single(second.Events.ToArray()).Data.Sequence);
        Assert.False(receiver.TryPublish(fog,out _));
    }

    [Fact]
    public void PreparingAnotherOwnersEventsDoesNotChangeAnUnsentFrame()
    {
        var rules = GameRulesTests.Rules();
        var setup = WorldCoreTests.Setup();
        setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(500), new Vector2(500)));
        var world = new SimulationWorld(rules, setup, 1);
        WorldView first = world.GetView(1), second = world.GetView(2);
        // 같은 크기의 임시 배열을 다시 사용해도 각 수신자의 결과만 보여야 한다.
        for (ulong sequence = 1; sequence <= 20; sequence++)
        {
            first.EventBuffer.Add(new SimEvent(SimEventKind.CommandRejected, 1, 0, 0, Vector2.Zero,
                detail: (int)CommandFailure.InsufficientCores, sequence: sequence));
            second.EventBuffer.Add(new SimEvent(SimEventKind.CommandRejected, 2, 0, 0, Vector2.Zero,
                detail: (int)CommandFailure.PopulationCap, sequence: sequence + 20));
        }
        var firstSender = new GameplayReplicationState(rules);
        var secondSender = new GameplayReplicationState(rules);
        firstSender.Capture(first);
        secondSender.Capture(second);
        firstSender.Prepare(first, 1);
        secondSender.Prepare(second, 1);

        using var receiver = new GameplayReplica(rules);
        receiver.BindPlayer(1);
        var writer = new NetDataWriter();
        for (int part = 0; part < firstSender.ChunkCount; part++)
        {
            firstSender.WriteChunk(writer, part);
            Assert.Equal(part == firstSender.ChunkCount - 1, receiver.TryAccept(new NetDataReader(writer.CopyData()), 0));
        }
        Assert.True(receiver.TryPublish(Fog(first), out var frame));
        Assert.Equal(20, frame.Events.Length);
        for (int i = 0; i < frame.Events.Length; i++)
        {
            NetworkEvent item = frame.Events[i];
            Assert.Equal(1, item.Data.OwnerId);
            Assert.Equal((int)CommandFailure.InsufficientCores, item.Data.Detail);
            Assert.Equal((ulong)i + 1, item.Data.Sequence);
            Assert.Equal((ulong)i + 1, item.Serial);
        }
    }

    private static FogStateReplica Fog(WorldView view)
    {
        var replica=new FogStateReplica(GameRulesTests.Rules());var sender=new FogReplicationState(GameRulesTests.Rules());sender.Prepare(view);var writer=new NetDataWriter();
        for(int part=0;part<sender.ChunkCount;part++){sender.WriteChunk(writer,part);replica.TryAccept(new NetDataReader(writer.CopyData()));}return replica;
    }

    [Fact]
    public void RemovedCoreIsForgottenByTypedIdAndCannotReturnFromAnOlderFrame()
    {
        var rules=GameRulesTests.Rules();var setup=new WorldSetup();setup.Players.Add(new PlayerSpawn(1,"water",new Vector2(1000),new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1,"water",new Vector2(100)));setup.Cores.Add(new CoreSpawn(new Vector2(100),5));
        var world=new SimulationWorld(rules,setup,1);var fog=new FogReplicationState(rules);var games=new GameplayReplicationState(rules);var replica=new GameplayReplica(rules);replica.BindPlayer(1);
        var view=world.GetView(1);int id=Assert.Single(view.Cores).Id;fog.Prepare(view);games.Prepare(view,1);var writer=new NetDataWriter();
        for(int part=0;part<games.ChunkCount;part++){games.WriteChunk(writer,part);replica.TryAccept(new NetDataReader(writer.CopyData()),0);}
        fog.Commit();games.Commit();world.Step();fog.Prepare(view);Assert.True(fog.ForgetChunkCount>0);fog.WriteForget(writer,0);
        var entities=new ObservedEntityId[256];Assert.True(FogProtocol.TryReadEntityForget(new NetDataReader(writer.CopyData()),entities,out long tick,out _,out _,out int count));
        Assert.Equal(1,count);Assert.Equal(new ObservedEntityId(ObservedEntityKind.Core,id),entities[0]);
        replica.Forget(entities[0],tick);Assert.True(replica.TryPublish(Fog(view),out var previous));Assert.Empty(previous.Cores.ToArray());
    }
}

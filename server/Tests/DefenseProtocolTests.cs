using System.Numerics;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using Newtonsoft.Json.Linq;
using Xunit;
namespace ElementalLegion.Tests;

public sealed class DefenseProtocolTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EvacuationCommandCarriesOnlyItsSequence(bool cancel)
    {
        var rules = GameRulesTests.Rules().ForRoom(2);
        var writer = new NetDataWriter();
        void Write(ulong sequence)
        {
            if (cancel) Protocol.WriteCancelEvacuation(writer, sequence);
            else Protocol.WriteEvacuate(writer, sequence);
        }
        Write(7);
        var packet = writer.CopyData();
        Assert.Equal(sizeof(byte) + sizeof(ulong), packet.Length);
        Assert.Equal((byte)(cancel ? PacketKind.CancelEvacuation : PacketKind.Evacuate), packet[0]);
        Assert.True(Protocol.TryReadCommand(new NetDataReader(packet), rules, out var command));
        Assert.Equal(cancel ? CommandKind.CancelEvacuation : CommandKind.Evacuate, command.Kind);
        Assert.Equal(7UL, command.Sequence);
        for (int length = 0; length < packet.Length; length++)
            Assert.False(Protocol.TryReadCommand(new NetDataReader(packet[..length]), rules, out _));

        writer.Put((byte)2);
        Assert.False(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out _));
        writer.Put(float.NaN);
        writer.Put(200f);
        Assert.False(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out _));
        Write(0);
        Assert.False(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out _));
    }

    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(1, 1, false)]
    [InlineData(2, 0, false)]
    public void EvacuationCancellationResultRequiresItsOwnerAndZeroAmount(int owner, int amount, bool valid)
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        world.Step();
        var view = world.GetView(1);
        var result = new SimEvent(SimEventKind.CommandApplied, owner, 0, 0, view.BasePosition, amount,
            detail: (int)CommandKind.CancelEvacuation, sequence: 7);
        var body = new NetDataWriter();
        GameplayCodec.WriteBody(body, view, new[] { new NetworkEvent(1, view.Tick, result) }, 1);

        var frame = new GameplayFrame(rules);
        Assert.Equal(valid, GameplayCodec.ReadBody(new NetDataReader(body.CopyData()), rules, frame, view.Tick, 1, 1));
        if (valid) Assert.Equal((int)CommandKind.CancelEvacuation, Assert.Single(frame.Events.ToArray()).Data.Detail);
    }

    [Fact]
    public void EvacuationFrameCarriesNoTargetAndRejectsInvalidCastStates()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        world.Step();
        var view = world.GetView(1);

        void Verify(EvacuationView evacuation, bool valid, bool recalling = false)
        {
            view.Evacuation = evacuation;
            view.RecallSquad = recalling ? (byte)1 : (byte)0;
            view.RecallEndTick = recalling ? view.Tick + rules.RecallCastTicks : 0;
            var body = new NetDataWriter();
            GameplayCodec.WriteBody(body, view, Array.Empty<NetworkEvent>(), 0);

            var frame = new GameplayFrame(rules);
            Assert.Equal(valid, GameplayCodec.ReadBody(new NetDataReader(body.CopyData()), rules, frame, view.Tick, 1, 1));
            if (!valid) return;
            Assert.Equal(evacuation.EndTick, frame.Evacuation.EndTick);
            Assert.Equal(evacuation.Used, frame.Evacuation.Used);
            Assert.Equal(evacuation.IsCasting, frame.Evacuation.IsCasting);
        }

        long allowed = view.Tick + rules.EvacuationCastTicks;
        Verify(new EvacuationView(0, 0, allowed, false), true);
        Verify(new EvacuationView(0, 0, 0, true), true);
        Verify(new EvacuationView(0, 0, -1, false), false);
        Verify(new EvacuationView(0, 0, view.Tick, false), false);
        Verify(new EvacuationView(0, 0, allowed + 1, false), false);
        Verify(new EvacuationView(0, 0, allowed, true), false);
        Verify(new EvacuationView(0, 0, allowed, false), false, recalling: true);
    }

    [Fact]
    public void MigrationRejectsAnEvacuationCommandWithALegacyDestination()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Evacuate(1)));
        var data = JObject.FromObject(world.CaptureMigrationState());
        var command = Assert.IsType<JObject>(Assert.Single((JArray)data["Commands"]!));
        Assert.Null(command.Property("EvacuationSiteId"));

        command["EvacuationSiteId"] = 1;
        var tampered = data.ToObject<MigrationWorldState>();
        var error = Assert.Throws<ArgumentException>(() => SimulationWorld.RestoreMigrationState(rules, tampered!));
        Assert.Contains("승계 양자 철수 명령", error.Message);
    }

    [Fact]
    public void EvacuationCastIsSerializedOnlyForItsOwner()
    {
        var rules = GameRulesTests.Rules();
        var setup = WorldCoreTests.Setup();
        setup.Players.Add(new PlayerSpawn(2, "fire", new Vector2(650, 650), new Vector2(650, 670)));
        var world = new SimulationWorld(rules, setup, 1);
        Vector2 origin = world.GetView(1).BasePosition;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Evacuate(1)));
        world.Step();

        foreach (int owner in new[] { 1, 2 })
        {
            var view = world.GetView(owner);
            var body = new NetDataWriter();
            GameplayCodec.WriteBody(body, view, Array.Empty<NetworkEvent>(), 0);
            var frame = new GameplayFrame(rules);
            Assert.True(GameplayCodec.ReadBody(new NetDataReader(body.CopyData()), rules, frame, view.Tick, owner, 1));
            Assert.Equal(owner == 1 ? view.Tick + rules.EvacuationCastTicks : 0, frame.Evacuation.EndTick);
            Assert.Equal(owner == 1, frame.Evacuation.IsCasting);
            Assert.False(frame.Evacuation.Used);
            if (owner == 1) Assert.Equal(origin, frame.BasePosition);
        }
    }

    [Fact]
    public void RaidAlertIsOwnerOnlyAndNeverCarriesAttackerMetadata()
    {
        var rules=GameRulesTests.Rules();var setup=WorldCoreTests.Setup();
        setup.Players.Add(new PlayerSpawn(2,"fire",new Vector2(80,50),new Vector2(70,50)));
        setup.Units.Add(new UnitSpawn(1,"water",new Vector2(50)));
        setup.Units.Add(new UnitSpawn(2,"fire",new Vector2(70,50)));
        var world=new SimulationWorld(rules,setup,1);
        var alert=new SimEvent((SimEventKind)12,1,2,1,new Vector2(50),3,123,45,rules.ElementIndex("fire"),new Vector2(70,50),true,1);
        foreach(int owner in new[]{1,2})
        {
            WorldView view=world.GetView(owner);view.EventBuffer.Add(alert);
            using var replica=new GameplayReplica(rules);var sender=new GameplayReplicationState(rules);var writer=new NetDataWriter();
            sender.Capture(view);sender.Prepare(view,1);
            for(int part=0;part<sender.ChunkCount;part++){sender.WriteChunk(writer,part);replica.TryAccept(new NetDataReader(writer.CopyData()),0);}
            var fog=new FogStateReplica(rules);var fogSender=new FogReplicationState(rules);fogSender.Prepare(view);
            for(int part=0;part<fogSender.ChunkCount;part++){fogSender.WriteChunk(writer,part);fog.TryAccept(new NetDataReader(writer.CopyData()));}
            Assert.True(replica.TryPublish(fog,out var frame));
            if(owner==2){Assert.Empty(frame.Events.ToArray());continue;}
            SimEvent decoded=Assert.Single(frame.Events.ToArray()).Data;
            Assert.Equal((SimEventKind)12,decoded.Kind);Assert.Equal(1,decoded.OwnerId);Assert.Equal(new Vector2(50),decoded.Position);Assert.Equal(3,decoded.Amount);
            Assert.Equal(0,decoded.SourceId);Assert.Equal(0,decoded.TargetId);Assert.Equal(0,decoded.EntityId);Assert.Equal(0,decoded.Detail);Assert.Equal(0UL,decoded.Sequence);
            Assert.Equal(-1,decoded.Element);Assert.False(decoded.HasSourcePosition);Assert.Equal(Vector2.Zero,decoded.SourcePosition);
        }
    }

    [Fact]
    public void ClientRejectsAnAlertAddressedToAnotherOwner()
    {
        var rules=GameRulesTests.Rules();var world=new SimulationWorld(rules,WorldCoreTests.Setup(),1);var view=world.GetView(1);
        var body=new NetDataWriter();var packet=new NetDataWriter();
        GameplayCodec.WriteBody(body,view,new[]{new NetworkEvent(1,view.Tick,new SimEvent((SimEventKind)12,2,0,0,view.BasePosition,1))},1);
        using var replica=new GameplayReplica(rules);
        for(int part=0;part<(body.Length+GameplayCodec.PayloadBytes-1)/GameplayCodec.PayloadBytes;part++)
        {GameplayCodec.WriteChunk(packet,body,view.Tick,1,1,1,part);replica.TryAccept(new NetDataReader(packet.CopyData()),0);}
        Assert.True(replica.Overflowed);Assert.Equal(-1,replica.State.Tick);
    }
}

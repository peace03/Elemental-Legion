using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ElementalLegion.Tests;

public sealed class DemolitionProtocolTests
{
    [Fact]
    public void CommandCarriesOnlySequenceAndBuildingId()
    {
        var rules = GameRulesTests.Rules();
        var writer = new NetDataWriter();
        Protocol.WriteDemolish(writer, 7, 75);
        byte[] packet = writer.CopyData();

        Assert.Equal(sizeof(byte) + sizeof(ulong) + sizeof(int), packet.Length);
        Assert.Equal(45, packet[0]);
        Assert.True(Protocol.TryReadCommand(new NetDataReader(packet), rules, out var command));
        Assert.Equal(CommandKind.Demolish, command.Kind);
        Assert.Equal(14, (int)command.Kind);
        Assert.Equal(7UL, command.Sequence);
        Assert.Equal(75, command.BuildingId);
        for (int length = 0; length < packet.Length; length++)
            Assert.False(Protocol.TryReadCommand(new NetDataReader(packet[..length]), rules, out _));

        writer.Put(1);
        Assert.False(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out _));
    }

    [Theory]
    [InlineData(0, 75)]
    [InlineData(7, 0)]
    [InlineData(7, -1)]
    public void RefusesInvalidSequenceOrBuildingId(int sequence, int buildingId)
    {
        var rules = GameRulesTests.Rules();
        var writer = new NetDataWriter();
        Protocol.WriteDemolish(writer, (ulong)sequence, buildingId);
        Assert.False(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out _));
    }

    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(2, 0, false)]
    [InlineData(1, 1, false)]
    public void AcknowledgementUsesOwnerAndZeroAmount(int owner, float amount, bool accepted)
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        var view = world.GetView(1);
        var applied = new SimEvent(SimEventKind.CommandApplied, owner, 0, 0, view.BasePosition, amount,
            (int)CommandKind.Demolish, 7);
        var body = new NetDataWriter();
        GameplayCodec.WriteBody(body, view, new[] { new NetworkEvent(1, view.Tick, applied) }, 1);

        var frame = new GameplayFrame(rules);
        Assert.Equal(accepted,
            GameplayCodec.ReadBody(new NetDataReader(body.CopyData()), rules, frame, view.Tick, 1, 1));
        if (!accepted) return;
        SimEvent decoded = Assert.Single(frame.Events.ToArray()).Data;
        Assert.Equal((int)CommandKind.Demolish, decoded.Detail);
        Assert.Equal(7UL, decoded.Sequence);
    }

    [Fact]
    public void MigrationKeepsPendingTargetAndSequence()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        SimCommand demolish = SimCommand.Demolish(7, 75);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, demolish));

        var serialized = JObject.FromObject(world.CaptureMigrationState());
        var restored = SimulationWorld.RestoreMigrationState(rules, serialized.ToObject<MigrationWorldState>()!);
        var restoredData = JObject.FromObject(restored.CaptureMigrationState());
        Assert.True(JToken.DeepEquals(serialized["Commands"], restoredData["Commands"]));
        Assert.Equal(CommandAdmission.StaleSequence, restored.TryEnqueue(1, demolish));
    }

    [Theory]
    [InlineData("BuildingId", 0)]
    [InlineData("UpgradeBranch", 1)]
    [InlineData("TargetRank", 1)]
    [InlineData("Count", 1)]
    public void MigrationRefusesInvalidOrUnrelatedCommandData(string field, int value)
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Demolish(7, 75)));
        var saved = JObject.FromObject(world.CaptureMigrationState());
        var command = Assert.IsType<JObject>(Assert.Single((JArray)saved["Commands"]!));
        command[field] = value;
        var tampered = saved.ToObject<MigrationWorldState>();

        var error = Assert.Throws<ArgumentException>(() => SimulationWorld.RestoreMigrationState(rules, tampered!));
        Assert.Contains("승계 시설 명령", error.Message);
    }
}

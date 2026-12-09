using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>Shift 경유점 대기열의 서버 판정·전송·승계를 검증한다.</summary>
public sealed class SquadRouteTests
{
    private static readonly Vector2 First = new(130, 110), Second = new(130, 140), Third = new(100, 140);

    private static SimulationWorld World()
    {
        var setup = new WorldSetup { CameraVisibility = true };
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 110)));
        for (int i = 0; i < 3; i++) setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100 + i * 2, 110)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 105), garrison: true));
        return new SimulationWorld(GameRulesTests.Rules(), setup, 9);
    }

    private static WorldState State(SimulationWorld world) =>
        (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(world)!;

    private static Vector2[] Waypoints(SimulationWorld world, int squad) => world.GetView(1).Squads[squad - 1].Waypoints.ToArray();

    [Fact]
    public void AppendedWaypointsAreVisitedInOrderWithoutStopping()
    {
        var world = World();
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.MoveTo(1, 1, First)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.MoveTo(2, 1, Second, RouteMode.Append)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.MoveTo(3, 1, Third, RouteMode.Append)));
        world.Step();
        SquadView squad = world.GetView(1).Squads[0];
        Assert.Equal(SquadOrderKind.MoveTo, squad.Order);
        Assert.Equal(First, squad.Destination);
        Assert.Equal(new[] { Second, Third }, Waypoints(world, 1));
        Assert.Equal(3UL, squad.AppliedSequence);

        var visited = new System.Collections.Generic.List<Vector2> { First };
        for (int tick = 0; tick < 2000 && world.GetView(1).Squads[0].Order != SquadOrderKind.Hold; tick++)
        {
            world.Step();
            squad = world.GetView(1).Squads[0];
            if (squad.Order == SquadOrderKind.MoveTo && squad.Destination != visited[^1]) visited.Add(squad.Destination);
            // 중간 지점에서 정지(Hold)로 바뀌지 않고 다음 경유점으로 이어 간다.
            if (squad.Order == SquadOrderKind.Hold) Assert.Equal(Third, squad.Position);
        }
        Assert.Equal(new[] { First, Second, Third }, visited);
        Assert.Equal(SquadOrderKind.Hold, world.GetView(1).Squads[0].Order);
        Assert.Empty(Waypoints(world, 1));
    }

    [Fact]
    public void UnreachableWaypointIsSkippedInsteadOfStallingTheRoute()
    {
        var world = World();
        // 본진 중심(건물 안)은 도달할 수 없다. 예전에는 표면에서 MoveTo로 영구히 멈춰 뒤 경유점이 남았다.
        Vector2 baseCenter = new(100, 100);
        world.TryEnqueue(1, SimCommand.MoveTo(1, 1, baseCenter));
        world.TryEnqueue(1, SimCommand.MoveTo(2, 1, First, RouteMode.Append));
        world.TryEnqueue(1, SimCommand.MoveTo(3, 1, baseCenter, RouteMode.Append));
        bool reachedFirst = false;
        for (int tick = 0; tick < 1200; tick++)
        {
            world.Step();
            reachedFirst |= world.GetView(1).Squads[0].Position == First;
        }
        SquadView squad = world.GetView(1).Squads[0];
        Assert.True(reachedFirst);
        Assert.Empty(Waypoints(world, 1));
        // 도달 가능한 First는 실제로 거쳤고, 마지막 점이 막혀 있으면 단일 이동처럼 표면에서 MoveTo로 남는다.
        Assert.Equal(baseCenter, squad.Destination);
        Assert.Equal(SquadOrderKind.MoveTo, squad.Order);
        Assert.NotEqual(baseCenter, squad.Position);
        Assert.True(Vector2.Distance(squad.Position, baseCenter) < Vector2.Distance(First, baseCenter));
    }

    [Fact]
    public void ReplaceLastMovesOnlyTheLastPointAndPlainOrdersClearTheRoute()
    {
        var world = World();
        // 대장이 없는 분대는 이동하지 않으므로 2·3번 분대에 대장을 세운다.
        WorldState state = State(world);
        PlayerState player = state.PlayerById[1];
        CaptainSystem.Promote(state, player, state.Units[1], 2);
        CaptainSystem.Promote(state, player, state.Units[2], 3);
        player.Squads[0].FormationDirty = true;
        // 정지한 분대의 추가·갱신은 일반 지점 이동과 같다.
        world.TryEnqueue(1, SimCommand.MoveTo(1, 2, First, RouteMode.Append));
        world.TryEnqueue(1, SimCommand.MoveTo(2, 4, First, RouteMode.ReplaceLast));
        world.Step();
        Assert.All(new[] { 1, 2 }, index =>
        {
            Assert.Equal(SquadOrderKind.MoveTo, world.GetView(1).Squads[index].Order);
            Assert.Equal(First, world.GetView(1).Squads[index].Destination);
        });

        world.TryEnqueue(1, SimCommand.MoveTo(3, 1, Second));
        world.TryEnqueue(1, SimCommand.MoveTo(4, 1, Third, RouteMode.ReplaceLast));
        world.Step();
        Assert.Equal(Third, world.GetView(1).Squads[0].Destination);
        Assert.Empty(Waypoints(world, 1));

        world.TryEnqueue(1, SimCommand.MoveTo(5, 1, First, RouteMode.Append));
        world.TryEnqueue(1, SimCommand.MoveTo(6, 1, Second, RouteMode.Append));
        world.TryEnqueue(1, SimCommand.MoveTo(7, 1, new Vector2(140, 150), RouteMode.ReplaceLast));
        world.Step();
        Assert.Equal(Third, world.GetView(1).Squads[0].Destination);
        Assert.Equal(new[] { First, new Vector2(140, 150) }, Waypoints(world, 1));

        world.TryEnqueue(1, SimCommand.MoveTo(8, 1, Second));
        world.Step();
        Assert.Equal(Second, world.GetView(1).Squads[0].Destination);
        Assert.Empty(Waypoints(world, 1));

        world.TryEnqueue(1, SimCommand.MoveTo(9, 1, Third, RouteMode.Append));
        world.TryEnqueue(1, SimCommand.Move(10, 1, Vector2.UnitX));
        world.Step();
        Assert.Equal(SquadOrderKind.MoveDir, world.GetView(1).Squads[0].Order);
        Assert.Empty(Waypoints(world, 1));
    }

    [Fact]
    public void AppendBeyondTheLimitRejectsTheWholeCommandWithoutPartialChanges()
    {
        var world = World();
        ulong sequence = 0;
        world.TryEnqueue(1, SimCommand.MoveTo(++sequence, 1, First));
        for (int point = 1; point < SquadView.MaxRoutePoints; point++)
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.MoveTo(++sequence, 1, new Vector2(110 + point, 150), RouteMode.Append)));
        world.TryEnqueue(1, SimCommand.MoveTo(++sequence, 2, Second));
        world.Step();
        Assert.Equal(SquadView.MaxRoutePoints - 1, Waypoints(world, 1).Length);
        ulong applied = world.GetView(1).Squads[1].AppliedSequence;

        ulong rejected = ++sequence;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.MoveTo(rejected, 3, Third, RouteMode.Append)));
        world.Step();
        var failure = Assert.Single(world.GetView(1).Events, item => item.Kind == SimEventKind.CommandRejected);
        Assert.Equal((int)CommandFailure.WaypointLimit, failure.Detail);
        Assert.Equal(rejected, failure.Sequence);
        Assert.Equal(SquadView.MaxRoutePoints - 1, Waypoints(world, 1).Length);
        Assert.Empty(Waypoints(world, 2));
        Assert.Equal(applied, world.GetView(1).Squads[1].AppliedSequence);
        // 이동해 앞 지점을 소비하면 다시 추가할 수 있다.
        for (int tick = 0; tick < 2000 && Waypoints(world, 1).Length == SquadView.MaxRoutePoints - 1; tick++) world.Step();
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.MoveTo(++sequence, 1, Third, RouteMode.Append)));
        world.Step();
        Assert.Equal(Third, Waypoints(world, 1)[^1]);
    }

    [Fact]
    public void GuardWaypointsStayInsideTheBaseRadiusAndGhostingClearsTheRoute()
    {
        var world = World();
        var rules = GameRulesTests.Rules();
        world.TryEnqueue(1, SimCommand.MoveTo(1, 8, new Vector2(110, 100)));
        world.TryEnqueue(1, SimCommand.MoveTo(2, 8, new Vector2(100, 500), RouteMode.Append));
        world.TryEnqueue(1, SimCommand.MoveTo(3, 1, First));
        world.TryEnqueue(1, SimCommand.MoveTo(4, 1, Second, RouteMode.Append));
        world.Step();
        Vector2 guard = Assert.Single(Waypoints(world, 4));
        Assert.InRange(Vector2.Distance(guard, new Vector2(100)), 0, rules.GarrisonRadius + .001f);

        Assert.True(world.BeginGhost(1));
        foreach (SquadState squad in State(world).PlayerById[1].Squads)
        {
            Assert.Equal(SquadOrderKind.Hold, squad.Order);
            Assert.Empty(squad.Waypoints);
        }
    }

    [Fact]
    public void MoveToPacketCarriesTheRouteModeAndRejectsUnknownModes()
    {
        var writer = new NetDataWriter();
        var rules = GameRulesTests.Rules();
        foreach (RouteMode route in new[] { RouteMode.Replace, RouteMode.Append, RouteMode.ReplaceLast })
        {
            Protocol.WriteMoveTo(writer, 5, 3, new Vector2(60, 70), route);
            Assert.True(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out SimCommand command));
            Assert.Equal(route, command.Route);
            Assert.Equal((byte)3, command.SquadMask);
            Assert.Equal(new Vector2(60, 70), command.Direction);
        }
        byte[] invalid = writer.CopyData();
        invalid[10] = 3;
        Assert.False(Protocol.TryReadCommand(new NetDataReader(invalid), rules, out _));
        // 이전 9바이트 본문(경로 방식 없음)은 받지 않는다.
        Assert.False(Protocol.TryReadCommand(new NetDataReader(invalid[..^1]), rules, out _));
    }

    [Fact]
    public void OwnStateCarriesWaypointsAndRejectsImpossibleCounts()
    {
        var rules = GameRulesTests.Rules();
        var world = World();
        world.TryEnqueue(1, SimCommand.MoveTo(1, 1, First));
        world.TryEnqueue(1, SimCommand.MoveTo(2, 1, Second, RouteMode.Append));
        world.TryEnqueue(1, SimCommand.MoveTo(3, 1, Third, RouteMode.Append));
        world.Step();
        var view = world.GetView(1);
        var sender = new GameplayReplicationState(rules);
        var writer = new NetDataWriter();
        sender.Prepare(view, 1);
        var fogSender = new FogReplicationState(rules);
        fogSender.Prepare(view);

        using var replica = new GameplayReplica(rules);
        Assert.True(Publish(replica, null));
        Assert.Equal(new[] { Second, Third }, replica.State.Squads[0].Waypoints.ToArray());
        Assert.True(replica.State.Squads[1].Waypoints.IsEmpty);

        // 분대 레코드는 자기 상태의 82번째 바이트부터 67바이트씩이며 마지막 바이트가 경유점 수다.
        const int firstCount = GameplayCodec.HeaderBytes + 82 + 66, secondCount = firstCount + 67;
        using var tooMany = new GameplayReplica(rules);
        Assert.False(Publish(tooMany, packet => packet[firstCount] = SquadView.MaxRoutePoints));
        using var holding = new GameplayReplica(rules);
        Assert.False(Publish(holding, packet => packet[secondCount] = 1));

        bool Publish(GameplayReplica target, Action<byte[]>? tamper)
        {
            for (int part = 0; part < sender.ChunkCount; part++)
            {
                sender.WriteChunk(writer, part);
                byte[] packet = writer.CopyData();
                if (part == 0) tamper?.Invoke(packet);
                target.TryAccept(new NetDataReader(packet), 0);
            }
            var fog = new FogStateReplica(rules);
            for (int part = 0; part < fogSender.ChunkCount; part++)
            {
                fogSender.WriteChunk(writer, part);
                fog.TryAccept(new NetDataReader(writer.CopyData()));
            }
            return target.TryPublish(fog, out _);
        }
    }

    [Fact]
    public void RoutesAndPendingAppendsSurviveMigrationAndCheckpoints()
    {
        var rules = GameRulesTests.Rules();
        var world = World();
        world.TryEnqueue(1, SimCommand.MoveTo(1, 1, First));
        world.TryEnqueue(1, SimCommand.MoveTo(2, 1, Second, RouteMode.Append));
        world.Step();
        var checkpoint = JObject.Parse(JsonConvert.SerializeObject(world.CaptureCheckpoint()));
        world.TryEnqueue(1, SimCommand.MoveTo(3, 1, Third, RouteMode.Append));
        world.TryEnqueue(1, SimCommand.MoveTo(4, 1, new Vector2(90, 140), RouteMode.ReplaceLast));
        string captured = JsonConvert.SerializeObject(world.CaptureMigrationState());
        var resumed = SimulationWorld.RestoreMigrationState(rules, JsonConvert.DeserializeObject<MigrationWorldState>(captured)!);
        for (int tick = 0; tick < 300; tick++)
        {
            world.Step(); resumed.Step();
            Assert.Equal(JsonConvert.SerializeObject(world.CaptureMigrationState()), JsonConvert.SerializeObject(resumed.CaptureMigrationState()));
            if (tick == 0) Assert.Equal(new[] { Second, new Vector2(90, 140) }, Waypoints(resumed, 1));
        }

        // 다른 명령에 경로 방식이 붙은 승계 자료는 거절한다.
        var json = JObject.Parse(captured);
        JToken command = json["Commands"]!.First(item => (int)item["Kind"]! == (int)CommandKind.MoveTo);
        command["Kind"] = (int)CommandKind.MoveDir;
        Assert.Throws<ArgumentException>(() => SimulationWorld.RestoreMigrationState(rules, json.ToObject<MigrationWorldState>()!));

        JToken saved = checkpoint["Players"]![0]!["Squads"]![0]!;
        Assert.Single((JArray)saved["Waypoints"]!);
        Assert.Null(checkpoint["Players"]![0]!["Squads"]![1]!["Waypoints"]);
        SimulationWorld.RestoreCheckpoint(rules, checkpoint.ToObject<WorldCheckpoint>()!);
        saved["Waypoints"] = JArray.FromObject(Enumerable.Repeat(new { X = 120f, Y = 120f }, SquadView.MaxRoutePoints));
        Assert.Throws<ArgumentException>(() => SimulationWorld.RestoreCheckpoint(rules, checkpoint.ToObject<WorldCheckpoint>()!));
        saved["Waypoints"] = JArray.FromObject(new[] { new { X = 120f, Y = 120f } });
        saved["Order"] = (int)SquadOrderKind.Hold;
        saved["Direction"] = JObject.FromObject(new { X = 0f, Y = 0f });
        Assert.Throws<ArgumentException>(() => SimulationWorld.RestoreCheckpoint(rules, checkpoint.ToObject<WorldCheckpoint>()!));
    }
}

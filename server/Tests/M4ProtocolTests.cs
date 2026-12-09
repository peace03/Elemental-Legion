using System.Diagnostics;
using System.Numerics;
using System.Text;
using ElementalLegion.Server;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>M4 명령과 관측의 바이너리 경계를 검증한다.</summary>
[Collection(RealTimeNetworkCollection.Name)]
public sealed class M4ProtocolTests
{
    /// <summary>
    /// 최대 인구 시나리오에서 관찰자(1번)만 고리 자리에 두고 나머지 14개 진형을 중앙에 겹쳐 최악의 이벤트 폭주를 만든다.
    /// 대장은 분대 중심에 고정되고 사거리 안 적 대장을 먼저 노리므로, 관찰자까지 겹치면 첫 틱에 대장을 잃고 시야가 사라진다.
    /// </summary>
    private static WorldSetup StackedDenseBattle(GameRules rules)
    {
        WorldSetup source = ScenarioFactory.Create(rules, 15, ScenarioKind.MainWorldDense);
        var setup = new WorldSetup { CollectTimings = source.CollectTimings, CameraVisibility = source.CameraVisibility, MapLayoutVersion = source.MapLayoutVersion };
        var center = new Vector2(rules.MapSize * 0.5f);
        var shift = new Dictionary<int, Vector2>();
        for (int index = 0; index < source.Players.Count; index++)
        {
            PlayerSpawn player = source.Players[index];
            Vector2 legion = player.LegionPosition;
            if (player.Id != 1)
            {
                double angle = 2 * Math.PI * index / source.Players.Count;
                legion = center + new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * rules.LeashDistance;
            }
            shift[player.Id] = legion - player.LegionPosition;
            setup.Players.Add(new PlayerSpawn(player.Id, player.MainElement, player.BasePosition, legion, player.BaseLevel,
                player.Cores, player.NatureForge, player.EnergyForge, player.Nickname, player.ColorId));
        }
        foreach (UnitSpawn unit in source.Units)
            setup.Units.Add(new UnitSpawn(unit.OwnerId, unit.Element,
                unit.OwnerId > 0 ? unit.Position + shift[unit.OwnerId] : unit.Position, unit.Health, unit.Converted, unit.Garrison));
        foreach (CoreSpawn core in source.Cores) setup.Cores.Add(core);
        return setup;
    }

    [Fact]
    public void MaximumPopulationBattleFitsAnObservationBatch()
    {
        var rules = GameRulesTests.Rules();
        const int available = 950 * 1024;
        // 실제 예산: 대장 규칙 이후 최악의 겹침 교전(유닛 상한 절반을 넘는 이벤트)도 한 관측 묶음에 모두 들어간다.
        var full = StackedBattleWindow(rules);
        GameplayFrame frame = RoundTrip(full.View, rules, full.Sender, available);
        var events = frame.Events.ToArray();
        Assert.True(events.Length > Protocol.MaxUnits / 2, $"events {events.Length}");
        Assert.Equal(full.Deaths, events.Count(item => item.Data.Kind == SimEventKind.Death));
        Assert.Equal(full.Pickups, events.Count(item => item.Data.Kind == SimEventKind.CorePickedUp && item.Data.OwnerId == full.View.PlayerId));
        Assert.Equal(full.Cues, events.Count(item => IsCue(item.Data.Kind)));

        // 같은 시드로 다시 돌려 예산을 이벤트 전체 크기보다 좁히면 사망·획득은 남기고 표현용 신호만 줄인다.
        var tight = StackedBattleWindow(rules);
        frame = RoundTrip(tight.View, rules, tight.Sender, available / 2);
        events = frame.Events.ToArray();
        Assert.Equal(tight.Deaths, events.Count(item => item.Data.Kind == SimEventKind.Death));
        Assert.Equal(tight.Pickups, events.Count(item => item.Data.Kind == SimEventKind.CorePickedUp && item.Data.OwnerId == tight.View.PlayerId));
        Assert.InRange(events.Count(item => IsCue(item.Data.Kind)), 1, tight.Cues - 1);
    }

    private static bool IsCue(SimEventKind kind) => kind is SimEventKind.Attack or SimEventKind.Impact or SimEventKind.Healed or SimEventKind.ShieldPulse;

    private static (WorldView View, GameplayReplicationState Sender, int Deaths, int Pickups, int Cues) StackedBattleWindow(GameRules rules)
    {
        var world = new SimulationWorld(rules, StackedDenseBattle(rules), 1);
        WorldView view = world.GetView(1);
        var sender = new GameplayReplicationState(rules);
        var settings = new NetworkSettings(GameRulesTests.Data());
        int deaths = 0, pickups = 0, cues = 0;
        for (int index = 0; index < settings.UnitsEveryTicks; index++)
        {
            world.Step();
            sender.Capture(view);
            var conversions = view.Events.Where(item => item.Kind is SimEventKind.Converted or SimEventKind.Rescued).Select(item => item.EntityId).ToHashSet();
            deaths += view.Events.Count(item => item.Kind == SimEventKind.Death && item.EntityId != 0 &&
                (item.EntityKind != ObservedEntityKind.Unit || !conversions.Contains(item.EntityId)));
            pickups += view.Events.Count(item => item.Kind == SimEventKind.CorePickedUp && item.OwnerId == view.PlayerId);
            cues += view.Events.Count(item => IsCue(item.Kind));
        }
        return (view, sender, deaths, pickups, cues);
    }

    [Fact]
    public void HelloRejectsThePreviousVersion()
    {
        var rules = GameRulesTests.Rules();
        var writer = new NetDataWriter();
        Protocol.WriteHello(writer, rules.DataHash, rules.StartingElements[0]);
        byte[] packet = writer.CopyData();
        Assert.Equal(Protocol.Version, BitConverter.ToUInt16(packet, 1));
        BitConverter.GetBytes((ushort)(Protocol.Version - 1)).CopyTo(packet, 1);
        Assert.Equal(JoinFailure.VersionMismatch, Protocol.ReadHello(new NetDataReader(packet), rules, out _));
    }

    [Fact]
    public void WelcomeCarriesActualMapSizeForMigratedRooms()
    {
        var writer = new NetDataWriter();
        Protocol.WriteWelcome(writer, 7, 240, roomPlayers: 2);
        byte[] bytes = writer.CopyData();
        Assert.Equal(10, bytes.Length);
        Assert.True(Protocol.TryReadWelcome(new NetDataReader(bytes), out int owner, out _, out _, out int players, out float mapSize));
        Assert.Equal(7, owner);
        Assert.Equal(2, players);
        Assert.Equal(240f, mapSize);
        Assert.False(Protocol.TryReadWelcome(new NetDataReader(bytes[..6]), out _, out _, out _, out _, out _));
        foreach (float invalid in new[] { 0, -1, float.NaN, float.PositiveInfinity })
        {
            var packet = (byte[])bytes.Clone();
            BitConverter.GetBytes(invalid).CopyTo(packet, 6);
            Assert.False(Protocol.TryReadWelcome(new NetDataReader(packet), out _, out _, out _, out _, out _));
        }
    }

    [Fact]
    public void FacilityUpgradeIntentRequiresExactlyAnIdBranchAndNextRank()
    {
        var rules = GameRulesTests.Rules();
        var writer = new NetDataWriter();
        Protocol.WriteUpgradeFacility(writer, 17, 9, FacilityUpgradeBranch.B, 4);
        byte[] bytes = writer.CopyData();
        Assert.Equal(15, bytes.Length);
        Assert.True(Protocol.TryReadCommand(new NetDataReader(bytes), rules, out SimCommand command));
        Assert.Equal(CommandKind.UpgradeFacility, command.Kind);
        Assert.Equal(17UL, command.Sequence);
        Assert.Equal(9, command.BuildingId);
        Assert.Equal(FacilityUpgradeBranch.B, command.UpgradeBranch);
        Assert.Equal(4, command.TargetRank);
        for (int length = 0; length < bytes.Length; length++)
            Assert.False(Protocol.TryReadCommand(new NetDataReader(bytes[..length]), rules, out _));
        Assert.False(Protocol.TryReadCommand(new NetDataReader(bytes.Append((byte)0).ToArray()), rules, out _));
        foreach ((ulong sequence, int id, byte branch, byte rank) in new (ulong, int, byte, byte)[]
            { (0, 9, 2, 4), (17, 0, 2, 4), (17, -1, 2, 4), (17, 9, 0, 4), (17, 9, 4, 4), (17, 9, 2, 0), (17, 9, 2, 5) })
        {
            Protocol.WriteUpgradeFacility(writer, sequence, id, (FacilityUpgradeBranch)branch, rank);
            Assert.False(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out _));
        }
    }

    [Fact]
    public void HelloAcceptsBoundedUtf8NicknameAndRejectsInvalidPayloads()
    {
        var rules = GameRulesTests.Rules();
        var writer = new NetDataWriter();
        int start = rules.StartingElements[0];
        string name = new string('별', 16);
        Protocol.WriteHello(writer, rules.DataHash, start, name);
        byte[] packet = writer.CopyData();
        Assert.Equal(86, packet.Length);
        Assert.Equal(JoinFailure.None, Protocol.ReadHello(new NetDataReader(packet), rules, out int element, out string nickname));
        Assert.Equal(start, element);
        Assert.Equal(name, nickname);
        Assert.Equal(JoinFailure.Malformed, Protocol.ReadHello(new NetDataReader(packet.Concat(new byte[] { 0 }).ToArray()), rules, out _));
        Assert.Equal(JoinFailure.InvalidNickname, Protocol.ReadHello(new NetDataReader(packet[..^1]), rules, out _));

        byte[] prefix = packet[..36];
        foreach (byte[] invalid in new[]
        {
            Array.Empty<byte>(), new byte[] { 0xc0, 0xaf }, Encoding.UTF8.GetBytes(new string('A', 17)),
            Encoding.UTF8.GetBytes("<color=red>"), Encoding.UTF8.GetBytes("A\u202eB"), Encoding.UTF8.GetBytes(" _- "),
            Encoding.UTF8.GetBytes("별\n밤"), Encoding.UTF8.GetBytes("\u3164")
        })
        {
            writer.Reset();
            writer.Put(prefix);
            writer.Put((ushort)(invalid.Length + 1));
            writer.Put(invalid);
            Assert.Equal(JoinFailure.InvalidNickname, Protocol.ReadHello(new NetDataReader(writer.CopyData()), rules, out _));
        }
    }

    [Fact]
    public void GameplayReplicatesWaitingOrdersToTheirOwnerInOrder()
    {
        var rules = GameRulesTests.Rules();
        var setup = WorldCoreTests.Setup();
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(400), new Vector2(400, 220)));
        var world = new SimulationWorld(rules, setup, 1);
        RuleTestSupport.GrantRoster(world);
        world.TryEnqueue(1, SimCommand.Train(1, "water"));
        world.TryEnqueue(1, SimCommand.Train(2, "light"));
        world.TryEnqueue(1, SimCommand.Train(3, "fire"));
        world.TryEnqueue(1, SimCommand.Train(4, "life"));
        world.Step();
        var first = RoundTrip(world.GetView(1), rules);
        var other = RoundTrip(world.GetView(2), rules);
        // 응집로(물→불)와 점화로(빛→생명)가 따로 진행하고, 대기 주문은 응집로 다음 점화로 순서로 온다.
        Assert.Equal(rules.ElementIndex("water"), first.TrainingLanes[0].Element);
        Assert.Equal(rules.ElementIndex("light"), first.TrainingLanes[1].Element);
        Assert.Equal(new[] { rules.ElementIndex("fire"), rules.ElementIndex("life") }, first.TrainingQueue.Select(order => order.Element));
        Assert.Equal(new ulong[] { 3, 4 }, first.TrainingQueue.Select(order => order.Id));
        Assert.Equal(4, first.ReservedPopulation);
        Assert.Empty(other.TrainingQueue);
        Assert.Equal(0, other.ReservedPopulation);

        var writer = new NetDataWriter();
        Protocol.WriteCancelTraining(writer, 5, 3);
        byte[] packet = writer.CopyData();
        Assert.False(Protocol.TryReadCommand(new NetDataReader(packet[..^1]), rules, out _));
        Assert.True(Protocol.TryReadCommand(new NetDataReader(packet), rules, out var cancel));
        Assert.Equal(3UL, cancel.TrainingOrderId);
        world.TryEnqueue(1, cancel);
        world.Step();
        first = RoundTrip(world.GetView(1), rules);
        Assert.Equal(4UL, Assert.Single(first.TrainingQueue).Id);
        Assert.Contains(first.Events.ToArray(), entry => entry.Data.Kind == SimEventKind.CommandApplied &&
            entry.Data.Detail == (int)CommandKind.CancelTraining);
        Protocol.WriteCancelTraining(writer, 4, 4);
        Assert.True(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out _));
    }

    [Fact]
    public void OwnTrainingStateRejectsSharedOrderIdsAndDueLanes()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        RuleTestSupport.GrantRoster(world);
        world.TryEnqueue(1, SimCommand.Train(1, "water"));
        world.TryEnqueue(1, SimCommand.Train(2, "light"));
        world.TryEnqueue(1, SimCommand.Train(3, "fire"));
        world.TryEnqueue(1, SimCommand.Train(4, "life"));
        world.Step();
        WorldView view = world.GetView(1);
        Assert.True(TryPublish(view, rules));

        // 점화로 대기 주문이 응집로 대기 주문과 같은 번호를 쓰면 취소 대상이 모호하므로 받지 않는다.
        TrainingOrderView life = view.TrainingQueueBuffer[1];
        view.TrainingQueueBuffer[1] = new TrainingOrderView(view.TrainingQueueBuffer[0].Id, life.Element, life.TargetSquad);
        Assert.False(TryPublish(view, rules));
        view.TrainingQueueBuffer[1] = life;

        // 서버는 종료 틱에 바로 완료하므로 진행 중인 줄의 종료 틱이 현재 틱과 같을 수 없다.
        TrainingLaneView lane = view.TrainingLaneBuffer[0];
        view.TrainingLaneBuffer[0] = new TrainingLaneView(lane.BuildingId, lane.Group, lane.Element, lane.TargetSquad, lane.StartTick, view.Tick, lane.WaitingCount);
        Assert.False(TryPublish(view, rules));
        view.TrainingLaneBuffer[0] = new TrainingLaneView(lane.BuildingId, lane.Group, lane.Element, lane.TargetSquad, lane.StartTick, view.Tick + 1, lane.WaitingCount);
        Assert.True(TryPublish(view, rules));

        // 저장본도 시설 사이에 겹치는 주문 번호를 거절해 서버가 그런 상태를 만들지 않게 한다.
        var checkpoint = JObject.Parse(JsonConvert.SerializeObject(world.CaptureCheckpoint()));
        JToken lanes = checkpoint["Players"]![0]!["TrainingLanes"]!;
        SimulationWorld.RestoreCheckpoint(rules, checkpoint.ToObject<WorldCheckpoint>()!);
        lanes[1]!["Orders"]![1]!["Id"] = lanes[0]!["Orders"]![1]!["Id"];
        Assert.Throws<ArgumentException>(() => SimulationWorld.RestoreCheckpoint(rules, checkpoint.ToObject<WorldCheckpoint>()!));
    }

    private static bool TryPublish(WorldView view, GameRules rules)
    {
        var writer = new NetDataWriter();
        var sender = new GameplayReplicationState(rules);
        sender.Prepare(view, 1);
        using var replica = new GameplayReplica(rules);
        Assert.True(replica.BindPlayer(view.PlayerId));
        for (int part = 0; part < sender.ChunkCount; part++)
        {
            sender.WriteChunk(writer, part);
            replica.TryAccept(new NetDataReader(writer.CopyData()), 0);
        }
        var fogSender = new FogReplicationState(rules);
        fogSender.Prepare(view);
        var fog = new FogStateReplica(rules);
        for (int part = 0; part < fogSender.ChunkCount; part++)
        {
            fogSender.WriteChunk(writer, part);
            fog.TryAccept(new NetDataReader(writer.CopyData()));
        }
        return replica.TryPublish(fog, out _);
    }

    [Fact]
    public void BuildRequiresAnExactPayloadAndAValidPlacementIntent()
    {
        var rules = GameRulesTests.Rules();
        var writer = new NetDataWriter();
        writer.Put((byte)14);
        writer.Put(9UL);
        writer.Put((byte)1);
        writer.Put(25);
        writer.Put(30);
        writer.Put(byte.MaxValue);
        byte[] packet = writer.CopyData();

        Assert.True(Protocol.TryReadCommand(new NetDataReader(packet), rules, out var command));
        Assert.Equal(CommandKind.Build, command.Kind);
        Assert.Equal(9UL, command.Sequence);
        Assert.Equal(BuildingKind.NatureForge, command.BuildingKind);
        Assert.Equal(25, command.CellX);
        Assert.Equal(30, command.CellZ);
        Assert.Equal(-1, command.TowerElement);
        for (int length = 0; length < packet.Length; length++)
            Assert.False(Protocol.TryReadCommand(new NetDataReader(packet[..length]), rules, out _));
        Assert.False(Protocol.TryReadCommand(new NetDataReader(packet.Append((byte)0).ToArray()), rules, out _));

        packet[^1] = 0;
        Assert.False(Protocol.TryReadCommand(new NetDataReader(packet), rules, out _));
        packet[^1] = byte.MaxValue;
        packet[10] = packet[11] = packet[12] = packet[13] = byte.MaxValue;
        Assert.False(Protocol.TryReadCommand(new NetDataReader(packet), rules, out _));
    }

    [Fact]
    public void UpgradeAndEachTowerGroupHaveDistinctValidIntents()
    {
        var rules = GameRulesTests.Rules();
        var writer = new NetDataWriter();
        Protocol.WriteUpgradeBase(writer, 12);
        Assert.Equal(9, writer.Length);
        Assert.True(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out var upgrade));
        Assert.Equal(CommandKind.UpgradeBase, upgrade.Kind);
        Assert.Equal(12UL, upgrade.Sequence);

        int energy = rules.ElementIndex("light");
        Protocol.WriteBuild(writer, 13, BuildingKind.EnergyTower, 10, 20, energy);
        Assert.Equal(19, writer.Length);
        Assert.True(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out var build));
        Assert.Equal(energy, build.TowerElement);
        Protocol.WriteBuild(writer, 13, BuildingKind.EnergyTower, 10, 20, rules.StartingElements[0]);
        Assert.False(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out _));
        int nature = rules.ElementIndex("fire");
        Protocol.WriteBuild(writer, 14, BuildingKind.NatureTower, 10, 20, nature);
        Assert.True(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out build));
        Assert.Equal(nature, build.TowerElement);
        Protocol.WriteBuild(writer, 14, BuildingKind.NatureTower, 10, 20, energy);
        Assert.False(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out _));
        Protocol.WriteBuild(writer, 14, BuildingKind.NatureTower, 10, 20);
        Assert.False(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out _));
        Protocol.WriteBuild(writer, 13, BuildingKind.Dome, 10, 20);
        Assert.False(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out _));
    }

    [Fact]
    public void ReusedSlotSupportsHigherOwnerIdsAndGhostFieldsAcrossBothSnapshots()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        int ghost = rules.MaxPlayers + 1, observer = ghost + 1;
        var ghostPosition = new Vector2(100, 100);
        // 수비대 대장은 분대 4 중심(기지 앞 집결점)에 고정되므로 관찰자를 그 시야 안에 둔다.
        var observerPosition = new Vector2(100, 110);
        setup.Players.Add(new PlayerSpawn(ghost, "water", ghostPosition, ghostPosition));
        setup.Players.Add(new PlayerSpawn(observer, "fire", observerPosition, observerPosition));
        setup.Units.Add(new UnitSpawn(ghost, "water", ghostPosition, garrison: true));
        var world = new SimulationWorld(rules, setup, 1);
        Assert.True(world.BeginGhost(ghost));
        world.Step();
        WorldView view = world.GetView(observer);

        var writer = new NetDataWriter();
        var unitReplica = new UnitSnapshotAssembler(rules);
        Protocol.WriteUnits(writer, view, rules.MapSize, 0, 1);
        Assert.True(unitReplica.TryAccept(new NetDataReader(writer.CopyData())));
        Assert.Equal(observer, unitReplica.PlayerId);
        Assert.Equal(ghost, unitReplica.Units[0].OwnerId);
        Assert.True(unitReplica.Units[0].Ghost);
        byte[] invalidFlags = writer.CopyData();
        invalidFlags[42] |= 16;
        Assert.False(new UnitSnapshotAssembler(rules).TryAccept(new NetDataReader(invalidFlags)));

        GameplayFrame frame = RoundTrip(view, rules);
        var building = Assert.Single(frame.Buildings.ToArray(), item => item.OwnerId == ghost);
        Assert.Equal(rules.BuildingHealth(BuildingKind.Base), building.Health);
        Assert.Equal(building.Health, building.MaxHealth);
        Assert.True(building.GhostEndTick > frame.Tick);
        Assert.DoesNotContain(frame.Standings, row => row.PlayerId == ghost);
    }

    [Theory]
    [InlineData(122, true)]
    [InlineData(128, false)]
    public void TowerAttackUsesTypedObservationWhenAUnitHasTheSameId(int towerX, bool visible)
    {
        var json = GameRulesTests.Data().Root.DeepClone();
        json["towers"]!["range"] = 40;
        for (int rank = 1; rank <= GameRules.MaxFacilityUpgradeRank; rank++)
            json["facilityUpgrades"]!["tower"]!["a"]![rank - 1]!["effect"] = 40 + rank;
        json["towers"]!["buildSeconds"] = 0;
        var rules = new GameRules(new GameDataDocument(json.ToString()));
        var setup = new WorldSetup();
        var observer = new Vector2(100, 100);
        var owner = new Vector2(143, 100);
        setup.Players.Add(new PlayerSpawn(1, "water", observer, observer));
        setup.Players.Add(new PlayerSpawn(2, "earth", owner, owner, cores: 100));
        for (int index = 0; index < 3; index++)
            setup.Units.Add(new UnitSpawn(1, "water", observer + Vector2.UnitY * (index * 2), garrison: true));
        var world = new SimulationWorld(rules, setup, 1);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.Build(1, BuildingKind.NatureTower, towerX, 100, rules.ElementIndex("earth"))));
        world.Step();

        var frame = RoundTrip(world.GetView(1), rules);
        var attack = Assert.Single(frame.Events.ToArray(), entry => entry.Data.Kind == SimEventKind.Attack).Data;
        Assert.Equal(visible ? 2 : -1, attack.OwnerId);
        Assert.Equal(visible ? 3 : 0, attack.SourceId);
        Assert.Equal(visible ? ObservedEntityKind.Building : ObservedEntityKind.Unit, attack.SourceKind);
        Assert.Equal(visible, attack.HasSourcePosition);
        Assert.Equal(ObservedEntityKind.Unit, attack.TargetKind);
        Assert.Equal(1, attack.TargetId);
    }

    [Theory]
    [InlineData(122, true)]
    [InlineData(128, false)]
    public void CollectorUpgradeAndProductionArePrivateEvenWhenBuildingIsObserved(int collectorX, bool visible)
    {
        var rules = InstantCollectorRules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 100)));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(143, 100), new Vector2(143, 100), baseLevel: 2, cores: 100));
        var world = new SimulationWorld(rules, setup, 1);
        WorldView observer = world.GetView(1);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.Build(1, BuildingKind.Collector, collectorX, 100)));
        world.Step();

        WorldView owner = world.GetView(2);
        int collectorId = Assert.Single(owner.Buildings, building => building.Kind == BuildingKind.Collector).Id;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.UpgradeFacility(2, collectorId, FacilityUpgradeBranch.B, 1)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.UpgradeFacility(1, collectorId, FacilityUpgradeBranch.B, 1)));
        world.Step();
        GameplayFrame ownerFrame = RoundTrip(owner, rules);
        GameplayFrame observerFrame = RoundTrip(observer, rules);
        var upgraded = Assert.Single(ownerFrame.Buildings.ToArray(), item => item.Id == collectorId);
        Assert.Equal(new FacilityUpgradeRanks(0, 1), upgraded.UpgradeRanks);
        Assert.True(upgraded.NextProductionTick > ownerFrame.Tick);
        Assert.Contains(ownerFrame.Events.ToArray(), item => item.Data.Kind == SimEventKind.CommandApplied && item.Data.Detail == (int)CommandKind.UpgradeFacility);
        var rejected = Assert.Single(observerFrame.Events.ToArray(), item => item.Data.Kind == SimEventKind.CommandRejected);
        Assert.Equal((int)CommandFailure.InvalidPlacement, rejected.Data.Detail);
        Assert.DoesNotContain(observerFrame.Events.ToArray(), item => item.Data.Kind == SimEventKind.CommandApplied);
        Assert.Equal(visible, observer.Buildings.Any(building => building.Id == collectorId));
        var seen = observerFrame.Buildings.ToArray().SingleOrDefault(item => item.Id == collectorId);
        Assert.Equal(visible ? collectorId : 0, seen.Id);
        Assert.Equal(default, seen.UpgradeRanks);
        Assert.Equal(0, seen.NextProductionTick);
        Assert.All(observer.Buildings, item => Assert.Equal(0, item.UpgradeRanks.Total));

        while (owner.Tick < upgraded.NextProductionTick) world.Step();
        var receipt = Assert.Single(RoundTrip(owner, rules).Events.ToArray(), item => item.Data.Kind == SimEventKind.CoresProduced);
        Assert.Equal(collectorId, receipt.Data.EntityId);
        Assert.Equal(rules.CollectorProductionAmount(new FacilityUpgradeRanks(0, 1)), receipt.Data.Amount);
        Assert.Equal(Vector2.Zero, receipt.Data.Position);
        Assert.DoesNotContain(observer.Events, item => item.Kind == SimEventKind.CoresProduced);
        Assert.DoesNotContain(RoundTrip(observer, rules).Events.ToArray(), item => item.Data.Kind == SimEventKind.CoresProduced);
    }

    [Fact]
    public void ProductionReceiptRetainsQuantityWithoutACurrentlyObservedCollector()
    {
        var rules = InstantCollectorRules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 100), cores: 100));
        var world = new SimulationWorld(rules, setup, 1);
        WorldView owner = world.GetView(1);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Build(1, BuildingKind.Collector, 100, 120)));
        world.Step();
        BuildingView collector = Assert.Single(owner.Buildings, item => item.Kind == BuildingKind.Collector);
        while (owner.Tick < collector.NextProductionTick) world.Step();
        Assert.Contains(owner.Events, item => item.Kind == SimEventKind.CoresProduced && item.EntityId == collector.Id);
        var sender = new GameplayReplicationState(rules);
        sender.Capture(owner);
        long productionTick = owner.Tick;
        world.Step();
        owner.BuildingBuffer.RemoveAll(item => item.Id == collector.Id);

        NetworkEvent receipt = Assert.Single(RoundTrip(owner, rules, sender).Events.ToArray(), item => item.Data.Kind == SimEventKind.CoresProduced);
        Assert.Equal(productionTick, receipt.Tick);
        Assert.Equal(1UL, receipt.Serial);
        Assert.Equal(1, receipt.Data.OwnerId);
        Assert.Equal((float)rules.CollectorCoresPerCycle, receipt.Data.Amount);
        Assert.Equal(ObservedEntityKind.Building, receipt.Data.EntityKind);
        Assert.Equal(0, receipt.Data.EntityId);
        Assert.Equal(Vector2.Zero, receipt.Data.Position);
        Assert.Equal(0, receipt.Data.SourceId);
        Assert.Equal(0, receipt.Data.TargetId);
        Assert.Equal(ObservedEntityKind.Unit, receipt.Data.TargetKind);
        Assert.Equal(0, receipt.Data.Detail);
        Assert.Equal(0UL, receipt.Data.Sequence);
        Assert.Equal(-1, receipt.Data.Element);
    }

    [Fact]
    public void NonSpatialPickupRequiresOwnerAndCanonicalFields()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        WorldView view = world.GetView(1);
        var body = new NetDataWriter();
        var frame = new GameplayFrame(rules);

        Assert.True(AcceptsReceipt());
        Assert.True(AcceptsReceipt(amount: int.MaxValue));
        Assert.False(AcceptsReceipt(owner: 2));
        Assert.False(AcceptsReceipt(owner: -1));
        Assert.False(AcceptsReceipt(source: 1));
        Assert.False(AcceptsReceipt(target: 1));
        Assert.False(AcceptsReceipt(position: Vector2.UnitX));
        Assert.False(AcceptsReceipt(sourcePosition: Vector2.UnitY));
        Assert.False(AcceptsReceipt(hasSourcePosition: true));
        Assert.False(AcceptsReceipt(detail: 1));
        Assert.False(AcceptsReceipt(sequence: 1));
        Assert.False(AcceptsReceipt(element: 0));
        Assert.False(AcceptsReceipt(entityKind: ObservedEntityKind.Unit));
        Assert.False(AcceptsReceipt(sourceKind: ObservedEntityKind.Building));
        Assert.False(AcceptsReceipt(targetKind: ObservedEntityKind.Building));
        Assert.False(AcceptsReceipt(amount: 0));
        Assert.False(AcceptsReceipt(amount: 1.5f));
        Assert.False(AcceptsReceipt(amount: MathF.BitIncrement(int.MaxValue)));

        bool AcceptsReceipt(int owner = 1, int source = 0, int target = 0, Vector2 position = default, float amount = 8f,
            int detail = 0, ulong sequence = 0, int element = -1, Vector2 sourcePosition = default, bool hasSourcePosition = false,
            ObservedEntityKind entityKind = ObservedEntityKind.Core, ObservedEntityKind sourceKind = ObservedEntityKind.Unit,
            ObservedEntityKind targetKind = ObservedEntityKind.Unit)
        {
            var receipt = new SimEvent(SimEventKind.CorePickedUp, owner, source, target, position, amount, detail, sequence,
                element, sourcePosition, hasSourcePosition, entityKind: entityKind, sourceKind: sourceKind, targetKind: targetKind);
            GameplayCodec.WriteBody(body, view, new[] { new NetworkEvent(1, view.Tick, receipt) }, 1);
            return GameplayCodec.ReadBody(new NetDataReader(body.CopyData()), rules, frame, view.Tick, 1, 1);
        }
    }


    [Fact]
    public void OwnerFrameCarriesEveryBranchRankOfTheSameFacility()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200), new Vector2(200, 220), baseLevel: 3, cores: 2000, natureForge: true));
        var world = new SimulationWorld(rules, setup, 1);
        int forgeId = Assert.Single(world.GetView(1).Buildings, building => building.Kind == BuildingKind.NatureForge).Id;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.UpgradeFacility(1, forgeId, FacilityUpgradeBranch.A, 1)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.UpgradeFacility(2, forgeId, FacilityUpgradeBranch.B, 1)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.UpgradeFacility(3, forgeId, FacilityUpgradeBranch.A, 2)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.UpgradeFacility(4, forgeId, FacilityUpgradeBranch.C, 1)));
        world.Step();
        GameplayFrame frame = RoundTrip(world.GetView(1), rules);
        Assert.Equal(new FacilityUpgradeRanks(2, 1), Assert.Single(frame.Buildings.ToArray(), item => item.Id == forgeId).UpgradeRanks);
        // 공용 이동속도 단계는 시설 레코드가 아니라 자기 상태로 온다.
        Assert.Equal(1, frame.MoveSpeedRank);
    }

    [Fact]
    public void WireRejectsForeignUpgradeFieldsAndProductionMetadata()
    {
        var rules = InstantCollectorRules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 100), baseLevel: 2));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(143, 100), new Vector2(143, 100), cores: 100, baseLevel: 2));
        var world = new SimulationWorld(rules, setup, 1);
        WorldView observer = world.GetView(1);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.Build(1, BuildingKind.Collector, 122, 100)));
        world.Step();
        var collector = Assert.Single(observer.Buildings, building => building.Kind == BuildingKind.Collector);
        var body = new NetDataWriter();
        var frame = new GameplayFrame(rules);
        GameplayCodec.WriteBody(body, observer, Array.Empty<NetworkEvent>(), 0);
        byte[] intact = body.CopyData();
        Assert.True(Reads(intact));
        // 마지막 시설 뒤에는 빈 핵·영역·전향 후보·사건 개수만 있다.
        int productionOffset = intact.Length - 16 - sizeof(long);
        byte[] forged = (byte[])intact.Clone();
        // 남의 시설에 붙은 갈래별 단계(A 또는 B)는 하나만 있어도 거절한다.
        forged[productionOffset - 3] = 1;
        Assert.False(Reads(forged));
        forged = (byte[])intact.Clone();
        forged[productionOffset - 2] = 1;
        Assert.False(Reads(forged));
        forged = (byte[])intact.Clone();
        BitConverter.GetBytes(observer.Tick + 1).CopyTo(forged, productionOffset);
        Assert.False(Reads(forged));

        Assert.True(AcceptsReceipt());
        Assert.False(AcceptsReceipt(owner: 2));
        Assert.False(AcceptsReceipt(collectorId: collector.Id));
        Assert.False(AcceptsReceipt(collectorId: Assert.Single(observer.Buildings, item => item.OwnerId == 1).Id));
        Assert.False(AcceptsReceipt(kind: ObservedEntityKind.Core));
        Assert.False(AcceptsReceipt(position: Vector2.UnitX));
        Assert.False(AcceptsReceipt(amount: 0));
        Assert.False(AcceptsReceipt(amount: 1.5f));

        bool Reads(byte[] bytes) => GameplayCodec.ReadBody(new NetDataReader(bytes), rules, frame, observer.Tick, 1, 1);
        bool AcceptsReceipt(int owner = 1, int collectorId = 0, ObservedEntityKind kind = ObservedEntityKind.Building,
            Vector2 position = default, float amount = 1f)
        {
            var receipt = new SimEvent(SimEventKind.CoresProduced, owner, 0, 0, position, amount, entityId: collectorId, entityKind: kind);
            GameplayCodec.WriteBody(body, observer, new[] { new NetworkEvent(1, observer.Tick, receipt) }, 1);
            return Reads(body.CopyData());
        }
    }

    [Fact]
    public void DestroyedBuildingIsForgottenWithoutForgettingAUnitWithTheSameId()
    {
        var json = GameRulesTests.Data().Root.DeepClone();
        json["buildings"]!["base"]!["hp"] = 1;
        var rules = new GameRules(new GameDataDocument(json.ToString()));
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 100)));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(300, 300), new Vector2(107, 100)));
        setup.Units.Add(new UnitSpawn(2, "earth", new Vector2(107, 100)));
        var world = new SimulationWorld(rules, setup, 1);
        var fog = new FogReplicationState(rules);
        fog.Prepare(world.GetView(2));
        fog.Commit();

        world.Step();
        var view = world.GetView(2);
        Assert.False(world.TryGetView(1, out _));
        Assert.Equal(1, Assert.Single(view.Units).Id);
        fog.Prepare(view);
        Assert.Equal(1, fog.ForgetChunkCount);
        var writer = new NetDataWriter();
        fog.WriteForget(writer, 0);
        var ids = new ObservedEntityId[FogProtocol.ForgetPerChunk];
        Assert.True(FogProtocol.TryReadEntityForget(new NetDataReader(writer.CopyData()), ids, out _, out _, out _, out int count));
        Assert.Equal(new ObservedEntityId(ObservedEntityKind.Building, 1), Assert.Single(ids.Take(count)));

        var attack = Assert.Single(RoundTrip(view, rules).Events.ToArray(), entry => entry.Data.Kind == SimEventKind.Attack).Data;
        Assert.Equal(0, attack.TargetId);
        Assert.Equal(0, attack.EntityId);
    }

    [Fact]
    public void UdpBuildUpgradeAndDemolitionOnlyPublishResultsToTheOwner()
    {
        var data = GameRulesTests.Data();
        var rules = new GameRules(data);
        var settings = new NetworkSettings(data);
        using var host = new UdpGameServer(rules, settings, "m4-demo");
        host.Start(0);
        using var first = new ClientConnection(rules, settings);
        using var second = new ClientConnection(rules, settings);
        const string nickname = "별빛 군단_1";
        first.Connect("127.0.0.1", host.Port, rules.StartingElements[0], nickname);
        second.Connect("127.0.0.1", host.Port, rules.StartingElements[1], nickname);
        Pump(() => first.Gameplay.State.SpatialReady && second.Gameplay.State.SpatialReady, host, first, second);
        int firstOwner = first.PlayerId;
        var applied = new List<ulong>();
        var other = new List<ulong>();
        first.GameplayReceived += frame => AddApplied(frame, applied);
        second.GameplayReceived += frame => AddApplied(frame, other);
        Vector2 site = first.Gameplay.State.BasePosition + new Vector2(rules.BuildRadius-rules.NatureForgeRadius-rules.BuildGridSize, 0);
        first.SendBuild(1, BuildingKind.NatureForge,
            (int)MathF.Round(site.X / rules.BuildGridSize), (int)MathF.Round(site.Y / rules.BuildGridSize));
        first.SendUpgradeBase(2);
        Pump(() => applied.Count == 2 && second.Gameplay.State.Tick >= first.Gameplay.State.Tick, host, first, second);
        Assert.Equal(new ulong[] { 1, 2 }, applied);
        Assert.Empty(other);
        Assert.Equal(2, first.Gameplay.State.BaseLevel);
        Assert.Equal(1, second.Gameplay.State.BaseLevel);
        var pending = Assert.Single(first.Gameplay.State.Buildings.ToArray(), building => building.Kind == BuildingKind.NatureForge);
        Assert.True(pending.ConstructionEndTick > first.Gameplay.State.Tick);
        Assert.Equal(0, first.Gameplay.State.OwnBuildingCount);
        Assert.DoesNotContain(second.Gameplay.State.Buildings.ToArray(), building => building.OwnerId == firstOwner);
        Assert.Equal(new[] { firstOwner, second.PlayerId }, second.Gameplay.State.Standings.Select(row => row.PlayerId));
        Assert.All(second.Gameplay.State.Standings, row => Assert.Equal(nickname, row.Nickname));
        Assert.True(second.Gameplay.State.Standings[0].Score > second.Gameplay.State.Standings[1].Score);

        Pump(() => first.Gameplay.State.Tick >= pending.ConstructionEndTick, host, first, second);
        Assert.True(rules.TryGetFacilityUpgrade(BuildingKind.NatureForge, FacilityUpgradeBranch.B, 1, out FacilityUpgrade upgrade));
        long before = first.Gameplay.State.CoreBalance;
        first.SendUpgradeFacility(3, pending.Id, FacilityUpgradeBranch.B, 1);
        Pump(() => applied.Count == 3 && second.Gameplay.State.Tick >= first.Gameplay.State.Tick, host, first, second);
        Assert.Equal(3UL, applied[^1]);
        var upgraded = Assert.Single(first.Gameplay.State.Buildings.ToArray(), building => building.Id == pending.Id);
        Assert.Equal(new FacilityUpgradeRanks(0, 1), upgraded.UpgradeRanks);
        Assert.Equal(before - upgrade.Cost, first.Gameplay.State.CoreBalance);

        long paid = (long)rules.BuildingCost(BuildingKind.NatureForge) + upgrade.Cost;
        long refund = (long)decimal.Floor(paid * rules.DemolitionRefundRatio);
        first.SendDemolish(4, upgraded.Id);
        Pump(() => applied.Count == 4 && second.Gameplay.State.Tick >= first.Gameplay.State.Tick, host, first, second);
        Assert.Equal(4UL, applied[^1]);
        Assert.DoesNotContain(first.Gameplay.State.Buildings.ToArray(), building => building.Id == upgraded.Id);
        Assert.Equal(before - upgrade.Cost + refund, first.Gameplay.State.CoreBalance);
        Assert.Empty(other);
    }

    [Fact]
    public void UdpBaseDefeatClosesOnlyTheLosingSessionAndAllowsFreshJoin()
    {
        var original = GameRulesTests.Data();
        var json = original.Root.DeepClone();
        int earth = new GameRules(original).ElementIndex("earth");
        json["buildings"]!["base"]!["hp"] = 1;
        json["elements"]![earth]!["attack"] = 1000;
        json["elements"]![earth]!["hp"] = 10000;
        var data = new GameDataDocument(json.ToString());
        var rules = new GameRules(data);
        var settings = new NetworkSettings(data);
        using var host = new UdpGameServer(rules, settings, "m3-demo");
        host.Start(0);
        using var victim = new ClientConnection(rules, settings);
        using var attacker = new ClientConnection(rules, settings);
        victim.Connect("127.0.0.1", host.Port, rules.ElementIndex("smoke"));
        attacker.Connect("127.0.0.1", host.Port, earth);
        Pump(() => victim.Gameplay.State.SpatialReady && attacker.Gameplay.State.SpatialReady, host, victim, attacker);

        int victimOwner = victim.PlayerId;
        var attackerView = host.Simulation.World.GetView(attacker.PlayerId);
        var victimBase = victim.Gameplay.State.BasePosition;
        attacker.SendMove(1, Vector2.Normalize(victimBase - attackerView.LegionPosition));
        Pump(() => victim.Defeated, host, victim, attacker);
        Assert.Equal(ConnectionState.Disconnected, victim.State);
        Assert.Equal(JoinFailure.None, victim.JoinFailure);
        Assert.Equal(ConnectionState.Connected, attacker.State);
        Assert.Equal(1, host.Simulation.ConnectedCount);
        Assert.False(host.Simulation.World.TryGetView(victimOwner, out _));
        Assert.Equal(victimOwner, host.GetGameplayReport(victimOwner).PlayerId);
        attacker.SendMove(2, Vector2.Zero);

        victim.Connect("127.0.0.1", host.Port, rules.ElementIndex("water"));
        Pump(() => victim.Gameplay.State.SpatialReady, host, victim, attacker);
        Assert.False(victim.Defeated);
        Assert.True(victim.PlayerId > victimOwner);
        Assert.Equal(rules.ElementIndex("water"), victim.Gameplay.State.MainElement);
        Assert.NotEqual(victimBase, victim.Gameplay.State.BasePosition);
        Assert.True(Vector2.Distance(victim.Gameplay.State.BasePosition, attackerView.LegionPosition) >= rules.SpawnMinEnemyUnitDistance);
    }

    private static void AddApplied(GameplayFrame frame, List<ulong> results)
    {
        foreach (NetworkEvent item in frame.Events)
            if (item.Data.Kind == SimEventKind.CommandApplied) results.Add(item.Data.Sequence);
    }

    private static GameRules InstantCollectorRules()
    {
        var json = GameRulesTests.Data().Root.DeepClone();
        json["buildings"]!["collector"]!["buildSeconds"] = 0;
        return new GameRules(new GameDataDocument(json.ToString()));
    }

    private static void AssertPickup(SimEvent pickup, int coreId, Vector2 position, int ownerId, int collectorId)
    {
        Assert.Equal(ownerId, pickup.OwnerId);
        Assert.Equal(collectorId, pickup.SourceId);
        Assert.Equal(collectorId > 0 ? ObservedEntityKind.Building : ObservedEntityKind.Unit, pickup.SourceKind);
        Assert.False(pickup.HasSourcePosition);
        Assert.Equal(Vector2.Zero, pickup.SourcePosition);
        Assert.Equal(position, pickup.Position);
        Assert.Equal(8f, pickup.Amount);
        Assert.Equal(ObservedEntityKind.Core, pickup.EntityKind);
        Assert.Equal(coreId, pickup.EntityId);
    }

    private static GameplayFrame RoundTrip(WorldView view, GameRules rules, GameplayReplicationState? gameplay = null,
        int wireBudget = GameplayCodec.MaxBytes)
    {
        var writer = new NetDataWriter();
        var fog = new FogStateReplica(rules);
        var fogSender = new FogReplicationState(rules);
        fogSender.Prepare(view);
        for (int part = 0; part < fogSender.ChunkCount; part++)
        {
            fogSender.WriteChunk(writer, part);
            fog.TryAccept(new NetDataReader(writer.CopyData()));
        }
        var replica = new GameplayReplica(rules);
        Assert.True(replica.BindPlayer(view.PlayerId));
        gameplay ??= new GameplayReplicationState(rules);
        gameplay.Capture(view);
        gameplay.Prepare(view, fog.Revision, wireBudget);
        int totalWireBytes = 0;
        for (int part = 0; part < gameplay.ChunkCount; part++)
        {
            gameplay.WriteChunk(writer, part);
            totalWireBytes += writer.Length + OnlineFrame.HeaderBytes;
            replica.TryAccept(new NetDataReader(writer.CopyData()), 0);
        }
        Assert.InRange(totalWireBytes, 1, wireBudget);
        Assert.True(replica.TryPublish(fog, out var frame));
        Assert.Equal(0, replica.PendingBytes);
        return frame;
    }

    private static void Pump(Func<bool> complete, UdpGameServer host, params ClientConnection[] clients)
    {
        var timeout = Stopwatch.StartNew();
        while (!complete() && timeout.Elapsed < TimeSpan.FromSeconds(10))
        {
            host.Poll();
            for (int tick = 0; tick < 4; tick++) host.Step();
            foreach (ClientConnection client in clients) client.Poll();
            Thread.Sleep(1);
        }
        Assert.True(complete(), $"루프백 UDP에서 기대한 상태를 받지 못했습니다. tick={host.Simulation.World.Metrics.Tick}; " +
            string.Join(", ", clients.Select(client => $"{client.PlayerId}:{client.State}:{client.Error}:{client.Defeated}:" +
                (host.Simulation.World.TryGetView(client.PlayerId, out var view) ? $"{view.LegionPosition}/{view.Population}/{view.Buildings.Count}" : "removed"))));
    }
}

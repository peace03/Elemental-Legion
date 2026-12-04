using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>응집로·점화로 여러 채의 건설 제한·비용, 자동 배정·고정·전체 주문, 건물별 소실과 저장·복제를 확인한다.</summary>
public sealed class MultiForgeTests
{
    private static readonly Vector2 Base = new(200);
    private static readonly Vector2[] Sites = { new(200, 185), new(186, 200), new(214, 200), new(200, 215) };

    [Fact]
    public void ForgeCostRisesPerOwnedForgeAndStopsAtTheDataLimit()
    {
        var rules = GameRulesTests.Rules();
        Assert.Equal(3, rules.ForgeLimit(BuildingKind.NatureForge));
        Assert.Equal(3, rules.ForgeLimit(BuildingKind.EnergyForge));
        Assert.Equal(new[] { 30, 60, 90 }, Enumerable.Range(0, 3).Select(count => rules.BuildingCost(BuildingKind.NatureForge, count)));
        Assert.Equal(new[] { 55, 110, 165 }, Enumerable.Range(0, 3).Select(count => rules.BuildingCost(BuildingKind.EnergyForge, count)));
        // 참가자당 건물 몫 68 = 본진 1 + 양성소 6 + 위성 6 + 포집기 20, 철수 전후 두 세트.
        Assert.Equal(20, rules.CollectorSlots);
        Assert.Equal(1, rules.ForgeLimit(BuildingKind.Dome));
        Assert.Equal(rules.BuildingCost(BuildingKind.Dome), rules.BuildingCost(BuildingKind.Dome, 2));

        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", Base, new Vector2(200, 230), cores: 1000));
        var world = new SimulationWorld(rules, setup, 1);
        long cores = 1000;
        for (int index = 0; index < 3; index++)
        {
            Apply(world, SimCommand.Build((ulong)index + 1, BuildingKind.NatureForge, (int)Sites[index].X, (int)Sites[index].Y));
            cores -= 30 * (index + 1);
            Assert.Equal(cores, world.GetView(1).CoreBalance);
        }
        Apply(world, SimCommand.Build(4, BuildingKind.NatureForge, (int)Sites[3].X, (int)Sites[3].Y), CommandFailure.BuildingLimit);
        Assert.Equal(cores, world.GetView(1).CoreBalance);
        // 건설 중인 양성소도 수에 들어가고, 완공되면 채마다 양성 줄이 생긴다.
        for (int tick = 0; tick < rules.BuildingConstructionTicks(BuildingKind.NatureForge); tick++) world.Step();
        Assert.Equal(3, world.GetView(1).TrainingLanes.Count);
        Assert.All(world.GetView(1).TrainingLanes, lane => Assert.Equal(ElementGroup.Nature, lane.Group));
    }

    [Fact]
    public void AutoAssignmentUsesTheSharedRuleAndSpreadsParallelOrders()
    {
        var (world, state, player, forges) = ThreeNatureForges();
        // 할인(A)을 올린 셋째 채가 모두 비어 있을 때 먼저 받는다.
        forges[2].UpgradeRanks = new FacilityUpgradeRanks(1, 0);
        int water = state.Rules.ElementIndex("water");
        long before = player.Cores;
        for (ulong sequence = 1; sequence <= 4; sequence++)
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(sequence, "water", 1, 1)));
        world.Step();
        int discounted = state.Rules.TrainingCost(water, water, forges[2].UpgradeRanks);
        int normal = state.Rules.TrainingCost(water, water);
        Assert.True(discounted < normal);
        // 1번 → 할인 건물, 2·3번 → 비어 있는 건물을 먼저 지은 순서, 4번 → 남은 시간이 같으면 다시 할인 건물.
        Assert.Equal(new ulong[] { 1, 4 }, player.LaneOf(forges[2].Id).Queue.Select(order => order.Id));
        Assert.Equal(new ulong[] { 2 }, player.LaneOf(forges[0].Id).Queue.Select(order => order.Id));
        Assert.Equal(new ulong[] { 3 }, player.LaneOf(forges[1].Id).Queue.Select(order => order.Id));
        Assert.Equal(before - discounted * 2 - normal * 2, player.Cores);
        // 세 채가 동시에 양성한다.
        Assert.Equal(3, world.GetView(1).TrainingLanes.Count(lane => lane.Active));

        // 남은 시간이 가장 짧은 건물이 할인보다 앞선다.
        Assert.True(TrainingForgeChoice.Prefers(10, default, 9, 11, new FacilityUpgradeRanks(4, 4), 1));
        Assert.True(TrainingForgeChoice.Prefers(10, new FacilityUpgradeRanks(0, 2), 9, 10, new FacilityUpgradeRanks(0, 1), 1));
        Assert.True(TrainingForgeChoice.Prefers(10, default, 1, 10, default, 2));
    }

    [Fact]
    public void FixedForgeOrdersGoToThatForgeAndRejectForeignOrWrongGroupTargets()
    {
        var (world, state, player, forges) = ThreeNatureForges();
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(1, "water", 2, 1, forges[1].Id)));
        world.Step();
        Assert.Equal(2, player.LaneOf(forges[1].Id).Queue.Count);
        Assert.Empty(player.LaneOf(forges[0].Id).Queue);

        BuildingState energy = state.Buildings.Single(building => building.Kind == BuildingKind.EnergyForge);
        long cores = player.Cores;
        Reject(world, SimCommand.Train(2, "light", 1, 1, forges[0].Id), CommandFailure.InvalidPlacement);
        Reject(world, SimCommand.Train(3, "water", 1, 1, energy.Id), CommandFailure.InvalidPlacement);
        Reject(world, SimCommand.Train(4, "water", 1, 1, 999), CommandFailure.NotUnlocked);
        Assert.Equal(cores, player.Cores);
        Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.Train(5, "water", 1, 1, -2)));
    }

    [Fact]
    public void EachForgeOrderIsAllOrNothing()
    {
        var (world, state, player, forges) = ThreeNatureForges();
        int water = state.Rules.ElementIndex("water");
        int cost = state.Rules.TrainingCost(water, water);
        player.Cores = cost * 3 - 1;
        Reject(world, SimCommand.Train(1, "water", 1, 1, TrainingForgeChoice.EachForge), CommandFailure.InsufficientCores);
        Assert.Equal(0, player.TrainingCount);
        Assert.Equal(cost * 3 - 1, player.Cores);

        // 수비대 자리가 2개뿐이면 3기 전체를 거절한다.
        player.Cores = 1000;
        int guardRoom = state.Rules.GarrisonCap(player.BaseLevel) - TrainingSystem.GarrisonSlotsUsed(state, player);
        ulong sequence = 1;
        for (int left = guardRoom - 2; left > 0; left -= state.Rules.MaxTrainingBatchCount)
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1,
                SimCommand.Train(++sequence, "water", Math.Min(left, state.Rules.MaxTrainingBatchCount), 4, forges[0].Id)));
        world.Step();
        int queued = player.TrainingCount;
        Assert.Equal(guardRoom - 2, queued);
        Reject(world, SimCommand.Train(++sequence, "water", 1, 4, TrainingForgeChoice.EachForge), CommandFailure.PopulationCap);
        Assert.Equal(queued, player.TrainingCount);

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(++sequence, "water", 1, 1, TrainingForgeChoice.EachForge)));
        world.Step();
        Assert.All(forges, forge => Assert.Contains(player.LaneOf(forge.Id).Queue, order => order.Id >= (ulong)queued + 1));
        Assert.Equal(queued + 3, player.TrainingCount);
    }

    [Fact]
    public void LosingOneForgeOnlyClearsItsOwnQueue()
    {
        var (world, state, player, forges) = ThreeNatureForges();
        int water = state.Rules.ElementIndex("water");
        int cost = state.Rules.TrainingCost(water, water);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(1, "water", 2, 1, forges[0].Id)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(2, "water", 2, 1, forges[1].Id)));
        world.Step();
        long cores = player.Cores;
        long otherEnd = player.LaneOf(forges[1].Id).EndTick;

        forges[0].Health = 0;
        world.Step();
        // 착수분은 소실, 대기분 1기만 환불. 다른 채의 대기열과 타이머는 그대로다.
        Assert.Null(player.LaneOf(forges[0].Id));
        Assert.Equal(cores + cost, player.Cores);
        Assert.Equal(2, player.LaneOf(forges[1].Id).Queue.Count);
        Assert.Equal(otherEnd, player.LaneOf(forges[1].Id).EndTick);
        Assert.True(player.NatureForge);
        Assert.Equal(2, player.TrainingCount);
        Assert.Equal(2, world.GetView(1).TrainingLanes.Count(lane => lane.Group == ElementGroup.Nature));
    }

    [Fact]
    public void PerForgeQueuesSurviveCheckpointAndReplication()
    {
        var (world, state, player, forges) = ThreeNatureForges();
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(1, "water", 2, 1, forges[2].Id)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(2, "fire", 2, 4, forges[0].Id)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(3, "light", 1, 2)));
        world.Step();

        var restored = SimulationWorld.RestoreCheckpoint(state.Rules, world.CaptureCheckpoint());
        Assert.True(restored.TryResumeGhost(1));
        var expected = world.GetView(1).TrainingLanes.Select(lane => (lane.BuildingId, lane.Element, lane.WaitingCount, lane.EndTick - world.GetView(1).Tick));
        var actual = restored.GetView(1).TrainingLanes.Select(lane => (lane.BuildingId, lane.Element, lane.WaitingCount, lane.EndTick - restored.GetView(1).Tick));
        Assert.Equal(expected, actual);

        WorldView view = world.GetView(1);
        GameplayFrame frame = Publish(state.Rules, view)!;
        Assert.Equal(view.TrainingLanes, frame.TrainingLanes);
        Assert.Equal(view.TrainingQueue.Select(order => (order.Id, order.BuildingId)), frame.TrainingQueue.Select(order => (order.Id, order.BuildingId)));
        Assert.Equal(new[] { forges[0].Id, forges[2].Id }, frame.TrainingQueue.Select(order => order.BuildingId));

        // 다른 양성소 대기 주문과 번호가 겹치면 받지 않는다.
        TrainingOrderView first = view.TrainingQueueBuffer[0], second = view.TrainingQueueBuffer[1];
        view.TrainingQueueBuffer[1] = new TrainingOrderView(first.Id, second.Element, second.TargetSquad, second.BuildingId);
        Assert.Null(Publish(state.Rules, view));
        view.TrainingQueueBuffer[1] = second;
        // 계열 최대 채수를 넘는 줄 수는 받지 않는다.
        TrainingLaneView extra = TrainingLaneView.Idle(900, ElementGroup.Nature);
        view.TrainingLaneBuffer.Add(extra);
        Assert.Null(Publish(state.Rules, view));
    }

    [Fact]
    public void EachForgeOrderRejectsAllWhenPopulationRoomIsShort()
    {
        var (world, state, player, forges) = ThreeNatureForges();
        long cores = player.Cores;
        // 인구 여유가 2기뿐이면 3채 x 1기 전체 주문을 통째로 거절하고 핵·예약·슬롯을 건드리지 않는다.
        player.PopulationCap = player.Population + player.ReservedPopulation + 2;
        int slots = state.ReservedUnitSlots;
        Reject(world, SimCommand.Train(1, "water", 1, 1, TrainingForgeChoice.EachForge), CommandFailure.PopulationCap);
        Assert.Equal(0, player.TrainingCount);
        Assert.Equal(cores, player.Cores);
        Assert.Equal(slots, state.ReservedUnitSlots);
        // 같은 여유로 고정 주문 2기는 받는다.
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(2, "water", 2, 1, forges[0].Id)));
        world.Step();
        Assert.Equal(2, player.TrainingCount);
    }

    [Fact]
    public void FixedForgeTargetMustBeMyCompletedForge()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", Base, new Vector2(200, 230), 3, 2000, natureForge: true));
        setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(600), new Vector2(600, 630), 3, 2000, natureForge: true));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = State(world);
        PlayerState player = state.PlayerById[1];
        BuildingState foreign = state.Buildings.Single(building => building.OwnerId == 2 && building.Kind == BuildingKind.NatureForge);
        Apply(world, SimCommand.Build(1, BuildingKind.NatureForge, (int)Sites[0].X, (int)Sites[0].Y));
        BuildingState building = state.Buildings.Single(b => b.OwnerId == 1 && b.Kind == BuildingKind.NatureForge && b.IsUnderConstruction);
        long cores = player.Cores;
        // 남의 양성소, 건설 중인 내 양성소, 본진(양성소 아님)은 모두 받을 줄이 없어 거절된다.
        Reject(world, SimCommand.Train(2, "water", 1, 1, foreign.Id), CommandFailure.NotUnlocked);
        Reject(world, SimCommand.Train(3, "water", 1, 1, building.Id), CommandFailure.NotUnlocked);
        int baseId = state.Buildings.Single(b => b.OwnerId == 1 && b.Kind == BuildingKind.Base).Id;
        Reject(world, SimCommand.Train(4, "water", 1, 1, baseId), CommandFailure.NotUnlocked);
        Assert.Equal(cores, player.Cores);
        Assert.Equal(0, player.TrainingCount);
        Assert.Equal(0, state.PlayerById[2].TrainingCount);
        // 완공되면 그 채로 고정 주문을 받는다.
        while (building.IsUnderConstruction) world.Step();
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(5, "water", 1, 1, building.Id)));
        world.Step();
        Assert.Single(player.LaneOf(building.Id).Queue);
    }

    [Fact]
    public void DemolishingAnExtraForgeRefundsItsPaidCostAndReleasesOnlyItsReservations()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", Base, new Vector2(200, 230), 3, 2000, natureForge: true));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = State(world);
        PlayerState player = state.PlayerById[1];
        int price = rules.BuildingCost(BuildingKind.NatureForge, 1);
        Assert.Equal(rules.BuildingCost(BuildingKind.NatureForge) * 2, price);
        Apply(world, SimCommand.Build(1, BuildingKind.NatureForge, (int)Sites[0].X, (int)Sites[0].Y));
        BuildingState second = state.Buildings.Single(b => b.Kind == BuildingKind.NatureForge && b.IsUnderConstruction);
        Assert.Equal(price, second.PaidCores);
        while (second.IsUnderConstruction) world.Step();
        BuildingState first = state.Buildings.Single(b => b.Kind == BuildingKind.NatureForge && b != second);
        int water = rules.ElementIndex("water");
        int cost = rules.TrainingCost(water, water);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(2, "water", 3, 4, second.Id)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(3, "water", 2, 4, first.Id)));
        world.Step();
        long cores = player.Cores;
        int slots = state.ReservedUnitSlots;
        int garrison = TrainingSystem.GarrisonSlotsUsed(state, player);

        Apply(world, SimCommand.Demolish(4, second.Id));
        // 철거 환급(실제 지불한 2배 건설비 기준) + 대기 2기 환불. 착수 1기는 소실된다.
        Assert.Equal(cores + (long)decimal.Floor(price * rules.DemolitionRefundRatio) + cost * 2, player.Cores);
        Assert.Null(player.LaneOf(second.Id));
        Assert.Equal(2, player.TrainingCount);
        Assert.Equal(slots - 3, state.ReservedUnitSlots);
        Assert.Equal(garrison - 3, TrainingSystem.GarrisonSlotsUsed(state, player));
        Assert.Equal(2, player.ReservedPopulation);
        // 다음 응집로는 다시 2배 가격이다.
        Assert.Equal(price, rules.BuildingCost(BuildingKind.NatureForge, ConstructionSystem.CountOwned(state, player, BuildingKind.NatureForge)));
    }

    private static (SimulationWorld World, WorldState State, PlayerState Player, BuildingState[] Forges) ThreeNatureForges()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", Base, new Vector2(200, 230), 3, 2000, natureForge: true, energyForge: true));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = State(world);
        PlayerState player = state.PlayerById[1];
        state.AddBuilding(player, BuildingKind.NatureForge, Sites[0]);
        state.AddBuilding(player, BuildingKind.NatureForge, Sites[1]);
        BuildingState[] forges = state.Buildings.Where(building => building.Kind == BuildingKind.NatureForge).OrderBy(building => building.Id).ToArray();
        Assert.Equal(3, forges.Length);
        return (world, state, player, forges);
    }

    private static GameplayFrame? Publish(GameRules rules, WorldView view)
    {
        var receiver = new GameplayReplica(rules);
        var sender = new GameplayReplicationState(rules);
        var writer = new NetDataWriter();
        sender.Prepare(view, 1);
        for (int part = 0; part < sender.ChunkCount; part++) { sender.WriteChunk(writer, part); receiver.TryAccept(new NetDataReader(writer.CopyData()), 0); }
        var fog = new FogStateReplica(rules);
        var fogSender = new FogReplicationState(rules);
        fogSender.Prepare(view);
        for (int part = 0; part < fogSender.ChunkCount; part++) { fogSender.WriteChunk(writer, part); fog.TryAccept(new NetDataReader(writer.CopyData())); }
        return receiver.TryPublish(fog, out var frame) ? frame : null;
    }

    private static void Apply(SimulationWorld world, SimCommand command, CommandFailure expected = CommandFailure.None)
    {
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, command));
        world.Step();
        SimEvent result = Assert.Single(world.GetView(1).Events, e => e.Sequence == command.Sequence);
        Assert.Equal(expected == CommandFailure.None ? SimEventKind.CommandApplied : SimEventKind.CommandRejected, result.Kind);
        if (expected != CommandFailure.None) Assert.Equal((int)expected, result.Detail);
    }

    private static void Reject(SimulationWorld world, SimCommand command, CommandFailure expected)
    {
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, command));
        world.Step();
        SimEvent result = Assert.Single(world.GetView(1).Events, e => e.Sequence == command.Sequence);
        Assert.Equal(SimEventKind.CommandRejected, result.Kind);
        Assert.Equal((int)expected, result.Detail);
    }

    private static WorldState State(SimulationWorld world) => (WorldState)typeof(SimulationWorld)
        .GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
}

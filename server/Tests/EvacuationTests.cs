using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>무작위 기지 철수의 완료·저장·실패 동작을 확인한다.</summary>
public sealed class EvacuationTests
{
    [Fact]
    public void SiegeWarningStartsOnHullDamageOnceAndOtherFacilitiesCanStillBeHit()
    {
        var (rules, world, state, owner, attacker, core) = Create();
        state.AddBuilding(owner, BuildingKind.Dome, owner.BasePosition);
        BuildingState dome = owner.Dome!;
        float health = core.Health;
        SiegeSystem.Attack(state, attacker, core, 1);
        Assert.True(dome.Health < dome.MaxHealth);
        Assert.Equal(0, owner.RaidWarningEndTick);
        world.Step();
        dome.Health = 1;
        SiegeSystem.Attack(state, attacker, core, 10);
        Assert.Equal(0, dome.Health);
        Assert.Equal(health, core.Health);
        long warningEnd = owner.RaidWarningEndTick;
        Assert.Equal(state.Tick + rules.SiegeWarningTicks, warningEnd);
        Assert.Equal(state.Tick + rules.DefenseAlarmRepeatTicks, owner.SiegeEndTick);
        SimEvent alarm = Assert.Single(state.Events, item => item.Kind == SimEventKind.BaseUnderAttack && item.OwnerId == owner.Id && item.TargetId == core.Id);
        Assert.Equal(1, alarm.Amount);

        BuildingState forge = state.Buildings.First(building => building.OwnerId == owner.Id && building.Kind == BuildingKind.NatureForge);
        SiegeSystem.Attack(state, attacker, forge, 2);
        Assert.Equal(forge.MaxHealth - 2, forge.Health);
        while (state.Tick < warningEnd) world.Step();
        SiegeSystem.Attack(state, attacker, core, 10);

        Assert.Equal(health - 10, core.Health);
        Assert.Equal(warningEnd, owner.RaidWarningEndTick);
        Assert.Equal(state.Tick + rules.DefenseAlarmRepeatTicks, owner.SiegeEndTick);
    }

    [Fact]
    public void LegacyWorldDoesNotAlarmWhenThereIsNoAppliedDamage()
    {
        var (rules, world, state, owner, attacker, core) = Create(mainLayout: false);
        float health = core.Health;
        SiegeSystem.Attack(state, attacker, core, 0);
        Assert.DoesNotContain(state.Events, item => item.Kind == SimEventKind.BaseUnderAttack);
        SiegeSystem.Attack(state, attacker, core, 4);
        Assert.Equal(4, Assert.Single(state.Events, item => item.Kind == SimEventKind.BaseUnderAttack).Amount);
        Assert.Equal(health - 4, core.Health);
        Assert.Equal(0, owner.RaidWarningEndTick);

        for (int tick = 0; tick <= rules.DefenseAlarmRepeatTicks; tick++) world.Step();
        SiegeSystem.Attack(state, attacker, core, 0);
        Assert.DoesNotContain(state.Events, item => item.Kind == SimEventKind.BaseUnderAttack);
        Assert.Equal(0, owner.SiegeEndTick);
    }

    [Fact]
    public void Level4PopulationAboveTheFixedRecallSlotsStillEvacuatesAndRestores()
    {
        // 인구 상한이 귀환 예약 칸(저장 배치 100칸)을 넘는 Lv4에서도 수비대와 귀환 칸이 함께 옮겨진다.
        var (rules, world, state, owner, _, _) = Create();
        Vector2 origin = owner.BasePosition;
        var slots = owner.RecallArrivalSlots.ToArray();
        Assert.Equal(100, slots.Length);
        Assert.True(rules.PopulationCap(owner.BaseLevel) > slots.Length);
        var guards = new List<UnitState>();
        for (int i = 0; i < rules.GarrisonCap(owner.BaseLevel); i++)
            guards.Add(state.AddUnit(owner.Id, owner.MainElement, slots[i], garrison: true));
        while (owner.Population < rules.PopulationCap(owner.BaseLevel))
            state.AddUnit(owner.Id, owner.MainElement, owner.Squads[0].Position);
        var guardOffsets = guards.Select(guard => guard.Position - origin).ToArray();

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(1)));
        world.Step();
        WorldView view = world.GetView(owner.Id);
        Assert.True(view.Evacuation.IsCasting);
        while (state.Tick < view.Evacuation.EndTick) world.Step();

        Vector2 destination = view.BasePosition;
        Assert.NotEqual(origin, destination);
        Assert.True(view.Evacuation.Used);
        Assert.Equal(rules.PopulationCap(owner.BaseLevel), view.Population);
        Assert.Equal(slots.Select(slot => slot - origin + destination), view.RecallArrivalSlots);
        Assert.All(guards, guard => Assert.Contains(guard.Position, view.RecallArrivalSlots));
        var restored = SimulationWorld.RestoreCheckpoint(rules, world.CaptureCheckpoint());
        Assert.Equal(view.RecallArrivalSlots, restored.GetView(owner.Id).RecallArrivalSlots);
    }

    [Fact]
    public void EvacuationMovesTheWholeBaseAndPreservesAssetState()
    {
        var (rules, world, state, owner, _, core) = Create();
        Vector2 origin = owner.BasePosition;
        core.Health -= 31;
        float coreHealth = core.Health;
        int baseLevel = owner.BaseLevel;
        state.AddBuilding(owner, BuildingKind.Collector, origin - new Vector2(0, 20));
        BuildingState collector = state.Buildings.Last();
        Vector2 collectorOffset = collector.Position - origin;
        collector.Health -= 7;
        collector.UpgradeRanks = new FacilityUpgradeRanks(0, 1);
        float collectorHealth = collector.Health;
        long productionTick = collector.NextProductionTick;
        state.AddBuilding(owner, BuildingKind.NatureTower, origin + new Vector2(20, 0),
            towerElement: rules.ElementIndex("fire"), constructionEndTick: state.Tick + rules.BuildingConstructionTicks(BuildingKind.NatureTower));
        BuildingState unfinished = state.Buildings.Last();
        Vector2 unfinishedOffset = unfinished.Position - origin;
        long constructionEnd = unfinished.ConstructionEndTick;
        var guard = state.AddUnit(owner.Id, owner.MainElement, owner.RecallArrivalSlots[0], garrison: true);
        float guardHealth = guard.Health - 12;
        guard.Health = guardHealth;
        // 비어 있던 4번 분대에 들어온 원소는 대장으로 승격되며 체력 비율을 유지한 채 최대 체력이 배율만큼 커진다.
        float guardRatio = guardHealth / guard.MaxHealth;
        Vector2 guardPosition = guard.Position;
        Vector2 fieldPosition = owner.Squads[0].Position;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Train(1, "water", 3, 4)));
        world.Step();
        WorldView view = world.GetView(owner.Id);
        int ownBuildingCount = view.OwnBuildingCount;
        long trainingStart = view.TrainingLanes[0].StartTick, trainingEnd = view.TrainingLanes[0].EndTick;
        var trainingOrders = owner.TrainingLanes[0].Queue.ToArray();
        Assert.Equal(3, trainingOrders.Length);

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(2)));
        world.Step();
        Assert.True(view.Evacuation.IsCasting);
        Assert.Equal(state.Tick + rules.EvacuationCastTicks, view.Evacuation.EndTick);
        long endTick = view.Evacuation.EndTick;
        Assert.True(trainingEnd > endTick);
        while (state.Tick < endTick) world.Step();

        Vector2 destination = view.BasePosition;
        Assert.NotEqual(origin, destination);
        Assert.True(Vector2.Distance(origin, destination) >= rules.EvacuationMinimumDistance);
        Assert.Equal(destination, core.Position);
        Assert.Equal(coreHealth, core.Health);
        Assert.Equal(baseLevel, view.BaseLevel);
        Assert.Equal(destination + collectorOffset, collector.Position);
        Assert.Equal(collectorHealth, collector.Health);
        Assert.Equal(new FacilityUpgradeRanks(0, 1), collector.UpgradeRanks);
        Assert.Equal(productionTick, collector.NextProductionTick);
        Assert.Equal(destination + unfinishedOffset, unfinished.Position);
        Assert.Equal(constructionEnd, unfinished.ConstructionEndTick);
        Assert.True(unfinished.IsUnderConstruction);
        Assert.False(view.Evacuation.IsCasting);
        Assert.True(view.Evacuation.Used);
        Assert.Equal(ownBuildingCount, view.OwnBuildingCount);
        Assert.Equal(guardRatio * guard.MaxHealth, guard.Health, 3);
        Assert.NotEqual(guardPosition, guard.Position);
        Assert.Equal(fieldPosition, view.Squads[0].Position);
        Assert.Equal(trainingStart, view.TrainingLanes[0].StartTick);
        Assert.Equal(trainingEnd, view.TrainingLanes[0].EndTick);
        Assert.Equal(trainingOrders, owner.TrainingLanes[0].Queue);
        Assert.Equal(0, world.Metrics.Drops);

        int population = view.Population;
        while (state.Tick < trainingEnd) world.Step();
        Assert.Equal(1, view.TrainedCount);
        Assert.Equal(population + 1, view.Population);
    }

    [Fact]
    public void EvacuationKeepsTheWholeBuildRangeInsideTheMap()
    {
        // 철수 목적지가 지도 가장자리에 붙으면 건설 범위 일부가 지도 밖이 되어 지을 수 없다.
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        for (int seed = 1; seed <= 24; seed++)
        {
            var (world, state, owner, _) = Create(rules, seed: seed);
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(1)));
            world.Step();
            long due = world.GetView(owner.Id).Evacuation.EndTick;
            while (state.Tick < due) world.Step();
            Assert.True(world.GetView(owner.Id).Evacuation.Used);
            Vector2 position = owner.BasePosition;
            Assert.InRange(position.X, rules.BuildRadius, rules.MapSize - rules.BuildRadius);
            Assert.InRange(position.Y, rules.BuildRadius, rules.MapSize - rules.BuildRadius);
        }
    }

    [Fact]
    public void NoLegalRandomDestinationRejectsOnceWithoutMovingOrSpending()
    {
        GameDataDocument data = GameRulesTests.Data();
        JObject root = data.Root;
        root["legion"]!["evacuation"]!["minimumDistance"] = 100000;
        GameRules rules = new GameRules(new GameDataDocument(root.ToString())).ForRoom(2);
        var (world, state, owner, core) = Create(rules);
        Vector2 origin = owner.BasePosition;
        long cores = owner.Cores;
        float health = core.Health;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(7)));
        world.Step();
        long due = world.GetView(owner.Id).Evacuation.EndTick;
        while (state.Tick < due) world.Step();

        WorldView view = world.GetView(owner.Id);
        SimEvent rejected = Assert.Single(view.Events, item => item.Sequence == 7);
        Assert.Equal(SimEventKind.CommandRejected, rejected.Kind);
        Assert.Equal((int)CommandFailure.InvalidPlacement, rejected.Detail);
        Assert.Equal(origin, owner.BasePosition);
        Assert.Equal(origin, core.Position);
        Assert.Equal(health, core.Health);
        Assert.Equal(cores, owner.Cores);
        Assert.False(view.Evacuation.Used);
        Assert.False(view.Evacuation.IsCasting);
    }

    [Fact]
    public void OccupiedFirstRandomDestinationIsSkippedForAnotherLegalPoint()
    {
        var (rules, world, state, owner, _, _) = Create();
        Vector2 origin = owner.BasePosition;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(1)));
        world.Step();
        long due = world.GetView(owner.Id).Evacuation.EndTick;
        while (state.Tick < due - 1) world.Step();

        var prediction = SimulationWorld.RestoreMigrationState(rules, RoundTrip(world.CaptureMigrationState()));
        prediction.Step();
        Vector2 occupiedSample = prediction.GetView(owner.Id).BasePosition;
        Assert.NotEqual(origin, occupiedSample);
        Assert.True(prediction.GetView(owner.Id).Evacuation.Used);

        state.AddUnit(2, state.PlayerById[2].MainElement, occupiedSample);
        world.Step();

        Vector2 destination = world.GetView(owner.Id).BasePosition;
        Assert.NotEqual(origin, destination);
        Assert.NotEqual(occupiedSample, destination);
        Assert.True(Vector2.Distance(origin, destination) >= rules.EvacuationMinimumDistance);
        Assert.True(world.GetView(owner.Id).Evacuation.Used);
    }

    [Fact]
    public void MigrationKeepsThePendingCastWhileDiskCheckpointCancelsIt()
    {
        var (rules, world, state, owner, _, _) = Create();
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(1)));
        world.Step();
        var before = world.GetView(owner.Id).Evacuation;
        Assert.True(before.IsCasting);

        var disk = SimulationWorld.RestoreCheckpoint(rules, RoundTrip(world.CaptureCheckpoint()));
        Assert.True(disk.TryResumeGhost(owner.Id));
        Assert.False(disk.GetView(owner.Id).Evacuation.IsCasting);
        Assert.False(disk.GetView(owner.Id).Evacuation.Used);

        var migrated = SimulationWorld.RestoreMigrationState(rules, RoundTrip(world.CaptureMigrationState()));
        Assert.True(migrated.GetView(owner.Id).Evacuation.IsCasting);
        Assert.Equal(before.EndTick, migrated.GetView(owner.Id).Evacuation.EndTick);
        while (migrated.GetView(owner.Id).Tick < before.EndTick) migrated.Step();
        Assert.True(migrated.GetView(owner.Id).Evacuation.Used);
        Assert.True(Vector2.Distance(owner.BasePosition, migrated.GetView(owner.Id).BasePosition) >= rules.EvacuationMinimumDistance);
    }

    [Fact]
    public void TwoBasesCanCompleteInTheSameTickWithoutSharingOccupiedSpace()
    {
        var (rules, world, state, _, _, _) = Create();
        var first = world.GetView(1);
        var second = world.GetView(2);
        var firstOrigin = first.BasePosition;
        var secondOrigin = second.BasePosition;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Evacuate(1)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.Evacuate(1)));
        world.Step();
        long due = first.Evacuation.EndTick;
        Assert.Equal(due, second.Evacuation.EndTick);
        while (state.Tick < due) world.Step();

        Assert.True(first.Evacuation.Used);
        Assert.True(second.Evacuation.Used);
        Assert.True(Vector2.Distance(firstOrigin, first.BasePosition) >= rules.EvacuationMinimumDistance);
        Assert.True(Vector2.Distance(secondOrigin, second.BasePosition) >= rules.EvacuationMinimumDistance);
        Assert.All(state.Buildings.Where(facility => facility.OwnerId == 1), facility =>
            Assert.All(state.Buildings.Where(other => other.OwnerId == 2), other =>
                Assert.True(Vector2.Distance(facility.Position, other.Position) >= facility.Radius + other.Radius)));
    }

    [Fact]
    public void SameTickDuplicateCastIsBusyAndACompletedCastCannotBeReused()
    {
        var (rules, world, _, owner, _, _) = Create();
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(1)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(2)));
        world.Step();
        Assert.Equal((int)CommandFailure.Busy, Assert.Single(world.GetView(owner.Id).Events, item => item.Sequence == 2).Detail);
        long due = world.GetView(owner.Id).Evacuation.EndTick;
        while (world.GetView(owner.Id).Tick < due) world.Step();
        Assert.True(world.GetView(owner.Id).Evacuation.Used);

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(3)));
        world.Step();
        Assert.Equal((int)CommandFailure.NotUnlocked, Assert.Single(world.GetView(owner.Id).Events, item => item.Sequence == 3).Detail);
        Assert.True(world.GetView(owner.Id).Evacuation.Used);
    }

    [Fact]
    public void QueuedCancellationSurvivesMigrationAndUsesOnlyItsOwnersCast()
    {
        var (rules, world, _, owner, _, _) = Create();
        var origin = owner.BasePosition;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(1)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.CancelEvacuation(1)));
        world.Step();
        var ownerView = world.GetView(owner.Id);
        var otherView = world.GetView(2);
        Assert.True(ownerView.Evacuation.IsCasting);
        Assert.False(otherView.Evacuation.IsCasting);
        Assert.Equal((int)CommandFailure.Busy, Assert.Single(otherView.Events, item => item.Kind == SimEventKind.CommandRejected).Detail);

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.CancelEvacuation(2)));
        Assert.Equal(CommandAdmission.StaleSequence, world.TryEnqueue(owner.Id, SimCommand.CancelEvacuation(2)));
        var migrated = SimulationWorld.RestoreMigrationState(rules, RoundTrip(world.CaptureMigrationState()));
        migrated.Step();
        ownerView = migrated.GetView(owner.Id);
        Assert.False(ownerView.Evacuation.IsCasting);
        Assert.False(ownerView.Evacuation.Used);
        Assert.Equal(origin, ownerView.BasePosition);
        SimEvent applied = Assert.Single(ownerView.Events, item => item.Sequence == 2);
        Assert.Equal(SimEventKind.CommandApplied, applied.Kind);
        Assert.Equal((int)CommandKind.CancelEvacuation, applied.Detail);
        Assert.DoesNotContain(migrated.GetView(2).Events, item => item.Sequence == 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancelBeforeResolutionKeepsTheBaseAndAllowsAnotherCast(bool cancelOnCompletionTick)
    {
        var (rules, world, _, owner, _, _) = Create();
        var view = world.GetView(owner.Id);
        Vector2 origin = view.BasePosition;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(1)));
        long due = view.Tick + 1 + rules.EvacuationCastTicks;
        if (cancelOnCompletionTick)
            while (view.Tick < due - 1) world.Step();
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.CancelEvacuation(2)));
        world.Step();
        Assert.Equal(SimEventKind.CommandApplied, Assert.Single(view.Events, item => item.Sequence == 2).Kind);
        while (view.Tick < due) world.Step();
        Assert.Equal(origin, view.BasePosition);
        Assert.False(view.Evacuation.IsCasting);
        Assert.False(view.Evacuation.Used);

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(3)));
        world.Step();
        Assert.True(view.Evacuation.IsCasting);
        long retryDue = view.Evacuation.EndTick;
        while (view.Tick < retryDue) world.Step();
        Assert.True(view.Evacuation.Used);
        Vector2 destination = view.BasePosition;
        Assert.True(Vector2.Distance(origin, destination) >= rules.EvacuationMinimumDistance);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.CancelEvacuation(4)));
        world.Step();
        SimEvent late = Assert.Single(view.Events, item => item.Sequence == 4);
        Assert.Equal(SimEventKind.CommandRejected, late.Kind);
        Assert.Equal((int)CommandFailure.Busy, late.Detail);
        Assert.Equal(destination, view.BasePosition);
        Assert.False(view.Evacuation.IsCasting);
        Assert.True(view.Evacuation.Used);
    }

    [Fact]
    public void DestructionOnCompletionTickWinsBeforeEvacuation()
    {
        var (_, world, state, owner, attacker, core) = Create();
        Vector2 origin = owner.BasePosition;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(owner.Id, SimCommand.Evacuate(1)));
        world.Step();
        long due = world.GetView(owner.Id).Evacuation.EndTick;
        while (state.Tick < due - 1) world.Step();
        core.Health = 1;
        var strikePosition = origin + new Vector2(0, core.Radius + .5f);
        var attackingSquad = state.PlayerById[attacker.OwnerId].Squads[0];
        attackingSquad.Position = attackingSquad.Destination = strikePosition;
        attacker.Position = attacker.Home = strikePosition;
        attacker.Target = null;
        attacker.BuildingTarget = null;
        attacker.AttackRemaining = 0;
        world.Step();

        Assert.False(world.TryGetView(owner.Id, out _));
        Assert.True(owner.BaseDestroyed);
        Assert.False(owner.EvacuationUsed);
        Assert.Equal(origin, owner.BasePosition);
        Assert.Equal(1, world.GetView(2).BattleWins);
    }

    private static (SimulationWorld World, WorldState State, PlayerState Owner, BuildingState Core) Create(GameRules rules, bool mainLayout = true, int seed = 1)
    {
        var layout = WorldMapLayout.Create(rules);
        var setup = new WorldSetup { MapLayoutVersion = mainLayout ? WorldMapLayout.CurrentVersion : (byte)0 };
        for (int index = 0; index < 2; index++)
        {
            var start = layout.SettlementSites[index * 2];
            setup.Players.Add(new PlayerSpawn(index + 1, index == 0 ? "water" : "fire", start.Position, start.LegionPosition,
                baseLevel: 4, cores: 173, natureForge: index == 0, energyForge: index == 0));
            setup.Units.Add(new UnitSpawn(index + 1, index == 0 ? "water" : "fire", start.LegionPosition));
        }
        var world = new SimulationWorld(rules, setup, seed);
        var state = (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(world)!;
        return (world, state, state.PlayerById[1], state.Buildings.Single(building => building.OwnerId == 1 && building.Kind == BuildingKind.Base));
    }

    private static (GameRules Rules, SimulationWorld World, WorldState State, PlayerState Owner, UnitState Attacker, BuildingState Core) Create(bool mainLayout = true)
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        var created = Create(rules, mainLayout);
        return (rules, created.World, created.State, created.Owner,
            created.State.Units.Single(unit => unit.OwnerId == 2), created.Core);
    }

    private static T RoundTrip<T>(T obj) => JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(obj))!;
}

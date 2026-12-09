using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ElementalLegion.Tests;

public sealed class FacilityProgressionTests
{
    [Fact]
    public void DemolitionRefundsHalfOfConstructionAndAllPaidRanksAfterSave()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 3);
        Apply(world, SimCommand.Build(1, BuildingKind.Collector, 216, 200));
        BuildingState facility = State(world).Buildings.Single(building => building.Kind == BuildingKind.Collector);
        StepUntil(world, facility.ConstructionEndTick);
        Apply(world, SimCommand.UpgradeFacility(2, facility.Id, FacilityUpgradeBranch.B, 1));
        Apply(world, SimCommand.UpgradeFacility(3, facility.Id, FacilityUpgradeBranch.B, 2));
        Apply(world, SimCommand.UpgradeFacility(4, facility.Id, FacilityUpgradeBranch.B, 2), CommandFailure.Busy);
        facility.Health = 1;

        long paid = 2000 - world.GetView(1).CoreBalance;
        Assert.Equal(124, paid);
        JObject saved = JObject.FromObject(world.CaptureCheckpoint());
        Assert.Equal(paid, (long)saved["Buildings"]!.Single(b => (int)b["Id"]! == facility.Id)["PaidCores"]!);
        world = SimulationWorld.RestoreCheckpoint(rules, saved.ToObject<WorldCheckpoint>()!);
        Assert.True(world.TryResumeGhost(1));
        long balance = world.GetView(1).CoreBalance;
        Apply(world, SimCommand.Demolish(1, facility.Id));
        Assert.False(State(world).BuildingById.ContainsKey(facility.Id));
        Assert.Equal(balance + 62, world.GetView(1).CoreBalance);
        Apply(world, SimCommand.Demolish(2, facility.Id), CommandFailure.InvalidPlacement);
        Assert.Equal(balance + 62, world.GetView(1).CoreBalance);
        Apply(world, SimCommand.Build(3, BuildingKind.Collector, 216, 200));
    }

    [Fact]
    public void DemolitionDuringConstructionRefundsRoundedDownAndAllowsTheSameTypeAgain()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 4);
        WorldState state = State(world);
        int initialCount = state.PlayerById[1].BuildingCount;
        Apply(world, SimCommand.Build(1, BuildingKind.Dome, 0, 0));
        BuildingState dome = state.Buildings.Single(building => building.Kind == BuildingKind.Dome);
        Assert.True(dome.IsUnderConstruction);
        long balance = world.GetView(1).CoreBalance;

        Apply(world, SimCommand.Demolish(2, dome.Id));
        Assert.Equal(balance + 37, world.GetView(1).CoreBalance);
        Assert.False(state.BuildingById.ContainsKey(dome.Id));
        Assert.Null(state.PlayerById[1].Dome);

        Apply(world, SimCommand.Build(3, BuildingKind.Dome, 0, 0));
        dome = state.Buildings.Single(building => building.Kind == BuildingKind.Dome);
        StepUntil(world, dome.ConstructionEndTick);
        Assert.Same(dome, state.PlayerById[1].Dome);
        Apply(world, SimCommand.Demolish(4, dome.Id));
        Assert.Null(state.PlayerById[1].Dome);
        Assert.Equal(initialCount, state.PlayerById[1].BuildingCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FreeOpeningForgeOnlyRefundsPaidUpgradeEvenForOldSaves(bool oldSave)
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 2);
        BuildingState forge = State(world).Buildings.Single(building => building.Kind == BuildingKind.NatureForge);
        Apply(world, SimCommand.UpgradeFacility(1, forge.Id, FacilityUpgradeBranch.B, 1));
        JObject saved = JObject.FromObject(world.CaptureCheckpoint());
        if (oldSave) ((JObject)saved["Buildings"]!.Single(b => (int)b["Id"]! == forge.Id)).Remove("PaidCores");
        world = SimulationWorld.RestoreCheckpoint(rules, saved.ToObject<WorldCheckpoint>()!);
        Assert.True(world.TryResumeGhost(1));

        Apply(world, SimCommand.Demolish(1, forge.Id));
        Assert.Equal(2000 - 25 + 12, world.GetView(1).CoreBalance);
        Assert.False(State(world).PlayerById[1].NatureForge);
    }

    [Fact]
    public void OldSaveRefundsTheForgeRebuiltOnTheFreeOpeningForgeSite()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 3);
        WorldState state = State(world);
        BuildingState opening = state.Buildings.Single(building => building.Kind == BuildingKind.EnergyForge);
        opening.Health = 0;
        world.Step();
        Apply(world, SimCommand.Build(1, BuildingKind.EnergyForge, (int)opening.Position.X, (int)opening.Position.Y));
        BuildingState replacement = state.Buildings.Single(building => building.Kind == BuildingKind.EnergyForge);
        Assert.Equal(opening.Position, replacement.Position);
        StepUntil(world, replacement.ConstructionEndTick);

        JObject saved = JObject.FromObject(world.CaptureCheckpoint());
        ((JObject)saved["Buildings"]!.Single(b => (int)b["Id"]! == replacement.Id)).Remove("PaidCores");
        world = SimulationWorld.RestoreCheckpoint(rules, saved.ToObject<WorldCheckpoint>()!);
        Assert.True(world.TryResumeGhost(1));
        Apply(world, SimCommand.Demolish(1, replacement.Id));
        Assert.Equal(2000 - 55 + 27, world.GetView(1).CoreBalance);
    }

    [Fact]
    public void DemolitionChecksOwnershipAndProtectsTheCoreAndRuins()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 4, secondPlayer: true);
        WorldState state = State(world);
        BuildingState forge = state.Buildings.Single(building => building.Kind == BuildingKind.NatureForge);
        BuildingState core = state.Buildings.Single(building => building.Kind == BuildingKind.Base && building.OwnerId == 1);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.Demolish(1, forge.Id)));
        world.Step();
        Assert.Contains(world.GetView(2).Events, item => item.Kind == SimEventKind.CommandRejected &&
            item.Sequence == 1 && item.Detail == (int)CommandFailure.InvalidPlacement);
        Assert.Equal(2000, world.GetView(2).CoreBalance);

        Apply(world, SimCommand.Demolish(1, core.Id), CommandFailure.InvalidPlacement);
        forge.Abandoned = true;
        Apply(world, SimCommand.Demolish(2, forge.Id), CommandFailure.InvalidPlacement);
        Assert.Same(core, state.BuildingById[core.Id]);
        Assert.Same(forge, state.BuildingById[forge.Id]);
        Assert.Equal(2000, world.GetView(1).CoreBalance);
    }

    [Fact]
    public void DemolishingAForgeKeepsOnlyTrainingSupportedBySurvivingForges()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 4);
        WorldState state = State(world);
        PlayerState player = state.PlayerById[1];
        BuildingState forge = state.Buildings.Single(building => building.Kind == BuildingKind.NatureForge);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(1, "water", 2, 1)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(2, "light", 1, 1)));
        world.Step();
        Assert.Equal(3, player.TrainingCount);
        int waitingCost = player.TrainingLanes[0].Queue[1].Cost;
        long balance = player.Cores;

        Apply(world, SimCommand.Demolish(3, forge.Id));
        Assert.False(player.NatureForge);
        Assert.True(player.EnergyForge);
        // 응집로의 줄만 없애고 점화로의 양성은 그대로 이어 간다.
        TrainingLane energy = Assert.Single(player.TrainingLanes);
        Assert.Equal(BuildingKind.EnergyForge, energy.Forge.Kind);
        Assert.Equal(rules.ElementIndex("light"), Assert.Single(energy.Queue).Element);
        Assert.True(energy.EndTick > state.Tick);
        Assert.Equal(balance + waitingCost, player.Cores);
    }

    [Fact]
    public void BaseLevelsUnlockOneRankAtATimeAndStopAtPopulation300()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules);
        var view = world.GetView(1);
        BuildingState forge = State(world).Buildings.Single(building => building.Kind == BuildingKind.NatureForge);
        ulong sequence = 0;
        for (byte rank = 1; rank <= 4; rank++)
        {
            long balance = view.CoreBalance;
            Apply(world, SimCommand.UpgradeFacility(++sequence, forge.Id, FacilityUpgradeBranch.A, rank), CommandFailure.NotUnlocked);
            Assert.Equal(balance, view.CoreBalance);
            Apply(world, SimCommand.UpgradeBase(++sequence));
            Assert.Equal(rank + 1, view.BaseLevel);
            Assert.True(rules.TryGetFacilityUpgrade(forge.Kind, FacilityUpgradeBranch.A, rank, out FacilityUpgrade expected));
            balance = view.CoreBalance;
            Apply(world, SimCommand.UpgradeFacility(++sequence, forge.Id, FacilityUpgradeBranch.A, rank));
            Assert.Equal(rank, forge.UpgradeRanks.A);
            Assert.Equal(balance - expected.Cost, view.CoreBalance);
        }

        while (view.BaseLevel < 9) Apply(world, SimCommand.UpgradeBase(++sequence));
        Assert.Equal(300, view.PopulationCap);
        Assert.Equal(20, rules.GarrisonCap(view.BaseLevel));
        Assert.Equal(6, rules.TowerSlots(view.BaseLevel));
        Apply(world, SimCommand.UpgradeBase(++sequence), CommandFailure.MaxLevel);
    }

    [Fact]
    public void InvalidOwnershipAndObsoletePurchaseDoNotSpendCores()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 5, secondPlayer: true);
        WorldState state = State(world);
        BuildingState forge = state.Buildings.Single(building => building.Kind == BuildingKind.NatureForge);
        var view = world.GetView(1);
        Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.UpgradeFacility(1, 0, FacilityUpgradeBranch.A, 1)));
        Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.UpgradeFacility(1, forge.Id, FacilityUpgradeBranch.None, 1)));
        Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.UpgradeFacility(1, forge.Id, FacilityUpgradeBranch.A, 5)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.UpgradeFacility(1, forge.Id, FacilityUpgradeBranch.A, 1)));
        world.Step();
        Assert.Contains(world.GetView(2).Events, item => item.Sequence == 1 && item.Detail == (int)CommandFailure.InvalidPlacement);
        Assert.Equal(2000, world.GetView(2).CoreBalance);

        long balance = view.CoreBalance;
        Apply(world, SimCommand.UpgradeFacility(1, forge.Id, FacilityUpgradeBranch.A, 2), CommandFailure.Busy);
        Assert.Equal(balance, view.CoreBalance);
        Apply(world, SimCommand.UpgradeFacility(2, forge.Id, FacilityUpgradeBranch.A, 1));
        balance = view.CoreBalance;
        Apply(world, SimCommand.UpgradeFacility(3, forge.Id, FacilityUpgradeBranch.A, 1), CommandFailure.Busy);
        Apply(world, SimCommand.UpgradeFacility(4, forge.Id, FacilityUpgradeBranch.B, 2), CommandFailure.Busy);
        Assert.Equal(balance, view.CoreBalance);

        var position = new Vector2(230, 200);
        state.AddBuilding(state.PlayerById[1], BuildingKind.Collector, position, constructionEndTick: state.Tick + 10);
        BuildingState collector = state.Buildings.Single(building => building.Kind == BuildingKind.Collector);
        Apply(world, SimCommand.UpgradeFacility(5, collector.Id, FacilityUpgradeBranch.B, 1), CommandFailure.Busy);
        collector.Health = 0;
        Apply(world, SimCommand.UpgradeFacility(6, collector.Id, FacilityUpgradeBranch.B, 1), CommandFailure.InvalidPlacement);
        Assert.Equal(balance, view.CoreBalance);
        Assert.Equal(new FacilityUpgradeRanks(1, 0), forge.UpgradeRanks);
    }

    [Fact]
    public void MultipleCollectorsCanBeBuiltAndProduceAfterRestore()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules);
        long balance = world.GetView(1).CoreBalance;
        Apply(world, SimCommand.Build(1, BuildingKind.Collector, 216, 200));
        Apply(world, SimCommand.Build(2, BuildingKind.Collector, 184, 200));
        Apply(world, SimCommand.Build(3, BuildingKind.Collector, 216, 200), CommandFailure.InvalidPlacement);
        balance -= 2 * rules.BuildingCost(BuildingKind.Collector);
        Assert.Equal(balance, world.GetView(1).CoreBalance);

        StepUntil(world, world.GetView(1).Tick + rules.BuildingConstructionTicks(BuildingKind.Collector));
        world = SimulationWorld.RestoreCheckpoint(rules, world.CaptureCheckpoint());
        Assert.True(world.TryResumeGhost(1));
        BuildingState[] collectors = State(world).Buildings.Where(building => building.Kind == BuildingKind.Collector).ToArray();
        Assert.Equal(2, collectors.Length);
        long firstProduction = collectors[0].NextProductionTick;
        StepUntil(world, firstProduction - 1);
        Assert.Equal(balance, world.GetView(1).CoreBalance);
        StepUntil(world, firstProduction);
        Assert.Equal(balance + rules.CollectorCoresPerCycle, world.GetView(1).CoreBalance);
        StepUntil(world, firstProduction + 1);
        Assert.Equal(balance + 2 * rules.CollectorCoresPerCycle, world.GetView(1).CoreBalance);
    }

    [Fact]
    public void CollectorLimitReservesFrameSpaceForAllPlayersAndRebuilding()
    {
        var rules = GameRulesTests.Rules();
        int maximumTowerSlots = Enumerable.Range(1, rules.MaxBaseLevel).Max(rules.TowerSlots);
        int buildingsPerPlayer = 1 + 2 * (3 + maximumTowerSlots + rules.CollectorSlots);
        Assert.InRange(rules.MaxPlayers * buildingsPerPlayer, 1, GameplayCodec.MaxBuildings);

        var world = Create(rules);
        WorldState state = State(world);
        PlayerState owner = state.PlayerById[1];
        for (int index = 0; index < rules.CollectorSlots; index++)
            state.AddBuilding(owner, BuildingKind.Collector, new Vector2(190 + index % 6 * 4, 184 + index / 6 * 4));
        long balance = owner.Cores;
        Apply(world, SimCommand.Build(1, BuildingKind.Collector, 216, 200), CommandFailure.BuildingLimit);
        Assert.Equal(balance, owner.Cores);
    }

    [Theory]
    [InlineData(FacilityUpgradeBranch.A)]
    [InlineData(FacilityUpgradeBranch.B)]
    public void CollectorUsesPurchasedScheduleAtEveryRankAndStopsWhenDestroyed(FacilityUpgradeBranch branch)
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 5);
        WorldState state = State(world);
        state.AddBuilding(state.PlayerById[1], BuildingKind.Collector, new Vector2(230, 200));
        BuildingState collector = state.Buildings.Single(building => building.Kind == BuildingKind.Collector);
        Assert.Equal(rules.CollectorIntervalTicks, collector.NextProductionTick);

        for (byte rank = 1; rank <= 4; rank++)
        {
            long before = collector.NextProductionTick;
            Apply(world, SimCommand.UpgradeFacility(rank, collector.Id, branch, rank));
            var ranks = new FacilityUpgradeRanks(0, 0).With(branch, rank);
            long interval = rules.CollectorProductionTicks(ranks);
            int amount = rules.CollectorProductionAmount(ranks);
            Assert.Equal(branch == FacilityUpgradeBranch.A ? Math.Min(before, state.Tick + interval) : before, collector.NextProductionTick);
            StepUntil(world, collector.NextProductionTick - 1);
            long balance = world.GetView(1).CoreBalance;
            world.Step();
            Assert.Equal(balance + amount, world.GetView(1).CoreBalance);
            Assert.Equal(state.Tick + interval, collector.NextProductionTick);
            Assert.Contains(state.Events, e => e.Kind == SimEventKind.CoresProduced && e.EntityId == collector.Id && e.Amount == amount);
        }

        StepUntil(world, collector.NextProductionTick - 1);
        long lastBalance = world.GetView(1).CoreBalance;
        collector.Health = 0;
        world.Step();
        Assert.Equal(lastBalance, world.GetView(1).CoreBalance);
        Assert.DoesNotContain(state.Events, item => item.Kind == SimEventKind.CoresProduced);
    }

    [Fact]
    public void CollectorKeepsRemainingTicksDuringGhostAndResume()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules);
        WorldState state = State(world);
        state.AddBuilding(state.PlayerById[1], BuildingKind.Collector, new Vector2(230, 200));
        BuildingState collector = state.Buildings.Single(building => building.Kind == BuildingKind.Collector);
        StepUntil(world, collector.NextProductionTick - 3);
        Assert.True(world.BeginGhost(1));
        Assert.Equal(state.Tick, collector.ProductionPausedAtTick);
        StepUntil(world, collector.NextProductionTick + 10);
        Assert.Equal(2000, world.GetView(1).CoreBalance);
        Assert.True(world.TryResumeGhost(1));
        Assert.Equal(state.Tick + 3, collector.NextProductionTick);
        StepUntil(world, collector.NextProductionTick - 1);
        Assert.Equal(2000, world.GetView(1).CoreBalance);
        world.Step();
        Assert.Equal(2000 + rules.CollectorCoresPerCycle, world.GetView(1).CoreBalance);
    }

    [Theory]
    [InlineData(BuildingKind.NatureForge, "water", FacilityUpgradeBranch.A, 5, 4, 0f)]
    [InlineData(BuildingKind.NatureForge, "water", FacilityUpgradeBranch.B, 5, 5, 0.15f)]
    [InlineData(BuildingKind.EnergyForge, "light", FacilityUpgradeBranch.A, 17, 14, 0f)]
    [InlineData(BuildingKind.EnergyForge, "light", FacilityUpgradeBranch.B, 17, 17, 0.15f)]
    public void ForgeLocksDiscountAndDamageAtOrderAcceptance(BuildingKind kind, string element, FacilityUpgradeBranch branch,
        int oldPrice, int newPrice, float bonus)
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 5);
        WorldState state = State(world);
        PlayerState owner = state.PlayerById[1];
        BuildingState forge = state.Buildings.Single(building => building.Kind == kind);
        TrainingLane lane = owner.TrainingLanes[(int)rules.Elements[rules.ElementIndex(element)].Group];
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(1, element)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.UpgradeFacility(2, forge.Id, branch, 1)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(3, element, 2, 4)));
        world.Step();
        Assert.Equal(new[] { oldPrice, newPrice, newPrice }, lane.Queue.Select(order => order.Cost));
        Assert.Equal(new[] { 0, bonus, bonus }, lane.Queue.Select(order => order.AttackBonus));
        ulong orderId = lane.Queue[^1].Id;
        long balance = owner.Cores;
        Apply(world, SimCommand.CancelTraining(4, orderId));
        Assert.Equal(balance + newPrice, owner.Cores);
        while (lane.Queue.Count > 0) StepUntil(world, lane.EndTick);
        Assert.Equal(new[] { 0, bonus }, state.Units.Select(unit => unit.TrainingAttackBonus));
        forge.Health = 0;
        world.Step();
        Assert.Equal(new[] { 0, bonus }, state.Units.Select(unit => unit.TrainingAttackBonus));
    }

    [Theory]
    [InlineData(BuildingKind.NatureTower, "water")]
    [InlineData(BuildingKind.EnergyTower, "light")]
    public void TowersApplyPurchasedRangeOrDamageAtEveryRank(BuildingKind kind, string element)
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 5);
        WorldState state = State(world);
        int elementIndex = rules.ElementIndex(element);
        var position = new Vector2(230, 200);
        var radiusPosition = new Vector2(230, 216);
        state.AddBuilding(state.PlayerById[1], kind, position, elementIndex);
        state.AddBuilding(state.PlayerById[1], kind, radiusPosition, elementIndex);
        BuildingState damageTower = state.Buildings.Single(building => building.Kind == kind && building.Position == position);
        BuildingState rangeTower = state.Buildings.Single(building => building.Kind == kind && building.Position == radiusPosition);
        float hp = rules.Elements[elementIndex].Hp;
        UnitState target = state.AddUnit(-1, elementIndex, position + Vector2.UnitX * 4);
        ulong sequence = 0;
        for (byte rank = 1; rank <= 4; rank++)
        {
            target.Position = new Vector2(450);
            Apply(world, SimCommand.UpgradeFacility(++sequence, damageTower.Id, FacilityUpgradeBranch.B, rank));
            Apply(world, SimCommand.UpgradeFacility(++sequence, rangeTower.Id, FacilityUpgradeBranch.A, rank));
            Assert.True(rules.TryGetFacilityUpgrade(kind, FacilityUpgradeBranch.A, rank, out FacilityUpgrade range));
            Assert.True(rules.TryGetFacilityUpgrade(kind, FacilityUpgradeBranch.B, rank, out FacilityUpgrade damage));
            rangeTower.AttackRemaining = damageTower.AttackRemaining = 0;
            target.Health = hp;
            target.Position = position + Vector2.UnitX * 4;
            state.Grid.Rebuild(state.Units);
            SiegeSystem.RunTowers(state);
            Assert.Equal(hp - rules.Elements[elementIndex].Attack * (float)damage.Effect, target.Health, 4);

            target.Health = hp;
            target.Position = radiusPosition + Vector2.UnitX * ((float)range.Effect + 0.01f);
            state.Grid.Rebuild(state.Units);
            SiegeSystem.RunTowers(state);
            Assert.Equal(hp, target.Health);
            target.Position = radiusPosition + Vector2.UnitX * (float)range.Effect;
            state.Grid.Rebuild(state.Units);
            SiegeSystem.RunTowers(state);
            Assert.Equal(hp - rules.Elements[elementIndex].Attack * rules.TowerDamageMultiplier, target.Health, 4);
        }
    }

    [Fact]
    public void TrainingDamageBonusScalesTheStrikeButNotTheBurn()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 5);
        WorldState state = State(world);
        int fire = rules.ElementIndex("fire");
        var position = new Vector2(350);
        UnitState source = state.AddUnit(1, fire, position);
        UnitState target = state.AddUnit(-1, fire, position + Vector2.UnitX);
        source.Target = target;
        source.TrainingAttackBonus = 0.25f;
        var combat = new CombatSystem();
        combat.Run(state);
        Assert.Equal(rules.Elements[fire].Hp - rules.Elements[fire].Attack * 1.25f, target.Health, 4);
        Assert.Equal(rules.Elements[fire].DamagePerSecond, target.Statuses[(int)StatusKind.Burn].Dps);
    }

    [Fact]
    public void CollectorRaisesIntervalAndAmountBranchesTogetherWithPerBranchLevelLocks()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 3);
        WorldState state = State(world);
        state.AddBuilding(state.PlayerById[1], BuildingKind.Collector, new Vector2(230, 200));
        BuildingState collector = state.Buildings.Single(building => building.Kind == BuildingKind.Collector);
        long balance = world.GetView(1).CoreBalance, spent = 0;

        // 서로 다른 갈래는 비용만 내면 함께 오른다.
        ulong sequence = 0;
        foreach (var (branch, rank) in new[] { (FacilityUpgradeBranch.A, (byte)1), (FacilityUpgradeBranch.B, (byte)1),
                     (FacilityUpgradeBranch.B, (byte)2), (FacilityUpgradeBranch.A, (byte)2) })
        {
            Apply(world, SimCommand.UpgradeFacility(++sequence, collector.Id, branch, rank));
            Assert.True(rules.TryGetFacilityUpgrade(BuildingKind.Collector, branch, rank, out FacilityUpgrade upgrade));
            spent += upgrade.Cost;
        }
        Assert.Equal(new FacilityUpgradeRanks(2, 2), collector.UpgradeRanks);
        Assert.Equal(balance - spent, world.GetView(1).CoreBalance);

        // 같은 갈래는 순서대로만 오르고, 원시핵 레벨 잠금은 갈래마다 적용한다.
        Apply(world, SimCommand.UpgradeFacility(++sequence, collector.Id, FacilityUpgradeBranch.A, 2), CommandFailure.Busy);
        Apply(world, SimCommand.UpgradeFacility(++sequence, collector.Id, FacilityUpgradeBranch.B, 4), CommandFailure.Busy);
        Apply(world, SimCommand.UpgradeFacility(++sequence, collector.Id, FacilityUpgradeBranch.A, 3), CommandFailure.NotUnlocked);
        Apply(world, SimCommand.UpgradeFacility(++sequence, collector.Id, FacilityUpgradeBranch.B, 3), CommandFailure.NotUnlocked);
        Assert.Equal(balance - spent, world.GetView(1).CoreBalance);

        // 생산은 A 갈래의 주기와 B 갈래의 수량을 함께 쓴다.
        long interval = rules.CollectorProductionTicks(collector.UpgradeRanks);
        int amount = rules.CollectorProductionAmount(collector.UpgradeRanks);
        Assert.True(interval < rules.CollectorIntervalTicks);
        Assert.True(amount > rules.CollectorCoresPerCycle);
        StepUntil(world, collector.NextProductionTick - 1);
        long before = world.GetView(1).CoreBalance;
        world.Step();
        Assert.Equal(before + amount, world.GetView(1).CoreBalance);
        Assert.Equal(state.Tick + interval, collector.NextProductionTick);

        // 저장·복원과 지불 비용 복구가 두 갈래를 모두 보존한다.
        JObject saved = JObject.FromObject(world.CaptureCheckpoint());
        JObject building = (JObject)saved["Buildings"]!.Single(item => (int)item["Id"]! == collector.Id);
        Assert.Equal(2, (int)building["UpgradeRankA"]!);
        Assert.Equal(2, (int)building["UpgradeRankB"]!);
        building.Remove("PaidCores");
        var restored = SimulationWorld.RestoreCheckpoint(rules, saved.ToObject<WorldCheckpoint>()!);
        BuildingState copy = State(restored).BuildingById[collector.Id];
        Assert.Equal(new FacilityUpgradeRanks(2, 2), copy.UpgradeRanks);
        Assert.Equal((collector.FreeOrigin ? 0 : rules.BuildingCost(BuildingKind.Collector)) + spent, copy.PaidCores);
    }

    [Fact]
    public void ForgeAppliesDiscountAndDamageTogetherAndSurvivesRestore()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 5);
        WorldState state = State(world);
        PlayerState owner = state.PlayerById[1];
        BuildingState forge = state.Buildings.Single(building => building.Kind == BuildingKind.NatureForge);
        Apply(world, SimCommand.UpgradeFacility(1, forge.Id, FacilityUpgradeBranch.A, 1));
        Apply(world, SimCommand.UpgradeFacility(2, forge.Id, FacilityUpgradeBranch.B, 1));
        Assert.Equal(new FacilityUpgradeRanks(1, 1), forge.UpgradeRanks);
        Assert.True(rules.TryGetFacilityUpgrade(BuildingKind.NatureForge, FacilityUpgradeBranch.B, 1, out FacilityUpgrade damage));

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(3, "water", 2, 4)));
        world.Step();
        Assert.Equal(new[] { 4, 4 }, owner.TrainingLanes[0].Queue.Select(order => order.Cost));
        Assert.All(owner.TrainingLanes[0].Queue, order => Assert.Equal((float)(damage.Effect / 100), order.AttackBonus));

        // 할인과 보너스가 함께 붙은 주문도 저장 검증을 통과한다.
        var restored = SimulationWorld.RestoreCheckpoint(rules,
            JObject.FromObject(world.CaptureCheckpoint()).ToObject<WorldCheckpoint>()!);
        PlayerState copy = State(restored).PlayerById[1];
        Assert.Equal(owner.TrainingLanes[0].Queue.Select(order => (order.Cost, order.AttackBonus)),
            copy.TrainingLanes[0].Queue.Select(order => (order.Cost, order.AttackBonus)));
    }

    [Fact]
    public void TowerAppliesRangeAndDamageBranchesTogether()
    {
        var rules = GameRulesTests.Rules();
        int water = rules.ElementIndex("water");
        rules.GetTowerCombatStats(BuildingKind.NatureTower, water, new FacilityUpgradeRanks(2, 3), out float range, out float damage);
        Assert.True(rules.TryGetFacilityUpgrade(BuildingKind.NatureTower, FacilityUpgradeBranch.A, 2, out FacilityUpgrade rangeUpgrade));
        Assert.True(rules.TryGetFacilityUpgrade(BuildingKind.NatureTower, FacilityUpgradeBranch.B, 3, out FacilityUpgrade damageUpgrade));
        Assert.Equal((float)rangeUpgrade.Effect, range);
        Assert.Equal(rules.Elements[water].Attack * (float)damageUpgrade.Effect, damage);
    }

    [Fact]
    public void RestoreRejectsBranchRanksAboveTheBaseLevelLock()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 2);
        BuildingState forge = State(world).Buildings.Single(building => building.Kind == BuildingKind.NatureForge);
        Apply(world, SimCommand.UpgradeFacility(1, forge.Id, FacilityUpgradeBranch.A, 1));
        Apply(world, SimCommand.UpgradeFacility(2, forge.Id, FacilityUpgradeBranch.B, 1));
        JObject saved = JObject.FromObject(world.CaptureCheckpoint());
        Assert.NotNull(SimulationWorld.RestoreCheckpoint(rules, saved.ToObject<WorldCheckpoint>()!));
        saved["Buildings"]!.Single(item => (int)item["Id"]! == forge.Id)["UpgradeRankB"] = 2;
        Assert.Throws<ArgumentException>(() => SimulationWorld.RestoreCheckpoint(rules, saved.ToObject<WorldCheckpoint>()!));
    }

    [Fact]
    public void MoveSpeedRankIsSharedAcrossForgesAndNotRefundedOnDemolition()
    {
        var rules = GameRulesTests.Rules();
        Assert.Equal(1.05f, rules.MoveSpeedMultiplier(1), 5);
        Assert.Equal(1.20f, rules.MoveSpeedMultiplier(4), 5);
        Assert.Equal(1f, rules.MoveSpeedMultiplier(0));
        var world = Create(rules, level: 3);
        WorldState state = State(world);
        PlayerState player = state.PlayerById[1];
        BuildingState nature = state.Buildings.Single(building => building.Kind == BuildingKind.NatureForge);
        BuildingState energy = state.Buildings.Single(building => building.Kind == BuildingKind.EnergyForge);
        BuildingState home = state.Buildings.Single(building => building.Kind == BuildingKind.Base);
        long paidBefore = nature.PaidCores + energy.PaidCores;

        Apply(world, SimCommand.UpgradeFacility(1, home.Id, FacilityUpgradeBranch.C, 1), CommandFailure.InvalidPlacement);
        Apply(world, SimCommand.UpgradeFacility(2, nature.Id, FacilityUpgradeBranch.C, 1));
        Assert.Equal(1, player.MoveSpeedRank);
        Assert.Equal(1980, player.Cores);
        // 다른 양성소에서도 같은 공용 단계를 이어서 산다.
        Apply(world, SimCommand.UpgradeFacility(3, energy.Id, FacilityUpgradeBranch.C, 1), CommandFailure.Busy);
        Apply(world, SimCommand.UpgradeFacility(4, energy.Id, FacilityUpgradeBranch.C, 2));
        Assert.Equal(2, player.MoveSpeedRank);
        Assert.Equal(1950, player.Cores);
        Apply(world, SimCommand.UpgradeFacility(5, nature.Id, FacilityUpgradeBranch.C, 3), CommandFailure.NotUnlocked);
        Assert.Equal(default, nature.UpgradeRanks);
        Assert.Equal(default, energy.UpgradeRanks);
        Assert.Equal(paidBefore, nature.PaidCores + energy.PaidCores);
        Assert.Equal(2, world.GetView(1).MoveSpeedRank);
    }

    [Fact]
    public void MoveSpeedRankScalesOwnSquadsOnly()
    {
        var rules = GameRulesTests.Rules();
        float Travel(bool upgraded)
        {
            // 대장이 없는 분대는 이동 명령을 따르지 않으므로 1번 분대에 대장 한 기를 둔다.
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200), new Vector2(200, 230), 3, 2000, natureForge: true, energyForge: true));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(200, 230)));
            var world = new SimulationWorld(rules, setup, 1);
            PlayerState player = State(world).PlayerById[1];
            if (upgraded) player.MoveSpeedRank = 2;
            Vector2 start = player.LegionPosition;
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(1, new Vector2(0, 1))));
            for (int tick = 0; tick < 10; tick++) world.Step();
            foreach (UnitState unit in State(world).Units.Where(unit => unit.OwnerId == 1 && unit.MoveStep > 0))
                Assert.Equal(rules.LegionSpeed * (float)rules.DeltaTime * (upgraded ? 1.10f : 1f), unit.MoveStep, 4);
            return Vector2.Distance(start, player.LegionPosition);
        }
        float baseline = Travel(false);
        Assert.True(baseline > 0);
        Assert.Equal(1.10f, Travel(true) / baseline, 3);
    }

    [Fact]
    public void MoveSpeedRankSurvivesWhileAnyForgeRemainsAndResetsWithTheLast()
    {
        var rules = GameRulesTests.Rules();
        var world = Create(rules, level: 3);
        BuildingState nature = State(world).Buildings.Single(building => building.Kind == BuildingKind.NatureForge);
        BuildingState energy = State(world).Buildings.Single(building => building.Kind == BuildingKind.EnergyForge);
        Apply(world, SimCommand.UpgradeFacility(1, nature.Id, FacilityUpgradeBranch.C, 1));
        Apply(world, SimCommand.Demolish(2, nature.Id));
        Assert.Equal(1, State(world).PlayerById[1].MoveSpeedRank);

        JObject saved = JObject.FromObject(world.CaptureCheckpoint());
        Assert.Equal(1, (int)saved["Players"]![0]!["MoveSpeedRank"]!);
        world = SimulationWorld.RestoreCheckpoint(rules, saved.ToObject<WorldCheckpoint>()!);
        Assert.True(world.TryResumeGhost(1));
        Assert.Equal(1, State(world).PlayerById[1].MoveSpeedRank);

        State(world).BuildingById[energy.Id].Health = 0;
        world.Step();
        Assert.Equal(0, State(world).PlayerById[1].MoveSpeedRank);
        // 양성소가 없는데 단계가 남은 저장과 레벨 잠금을 넘는 저장은 거절한다.
        saved = JObject.FromObject(world.CaptureCheckpoint());
        saved["Players"]![0]!["MoveSpeedRank"] = 1;
        Assert.Throws<ArgumentException>(() => SimulationWorld.RestoreCheckpoint(rules, saved.ToObject<WorldCheckpoint>()!));
        JObject locked = JObject.FromObject(Create(rules, level: 3).CaptureCheckpoint());
        locked["Players"]![0]!["MoveSpeedRank"] = 3;
        Assert.Throws<ArgumentException>(() => SimulationWorld.RestoreCheckpoint(rules, locked.ToObject<WorldCheckpoint>()!));
    }

    private static SimulationWorld Create(GameRules rules, int level = 1, bool secondPlayer = false)
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200), new Vector2(200, 230), level, 2000,
            natureForge: true, energyForge: level >= 3));
        if (secondPlayer) setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(700), new Vector2(700, 730), level, 2000));
        var world = new SimulationWorld(rules, setup, 1);
        // 양성소 시험은 원소 종류 제한과 무관하므로 모든 원소를 양성 가능 목록에 넣는다.
        RuleTestSupport.GrantRoster(world);
        return world;
    }

    private static void StepUntil(SimulationWorld world, long tick)
    {
        while (world.GetView(1).Tick < tick) world.Step();
    }

    private static void Apply(SimulationWorld world, SimCommand command, CommandFailure expected = CommandFailure.None)
    {
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, command));
        world.Step();
        SimEvent result = Assert.Single(world.GetView(1).Events, e => e.Sequence == command.Sequence);
        Assert.Equal(expected == CommandFailure.None ? SimEventKind.CommandApplied : SimEventKind.CommandRejected, result.Kind);
        if (expected != CommandFailure.None) Assert.Equal((int)expected, result.Detail);
    }

    private static WorldState State(SimulationWorld world) => (WorldState)typeof(SimulationWorld)
        .GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
}

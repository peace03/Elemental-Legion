using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>새 전장의 공성·철수가 전투와 같은 월드 틱 및 저장 경계를 따르는지 확인한다.</summary>
public sealed class EvacuationTests
{
    [Fact]
    public void SiegeWarningStartsOnHullDamageOnceAndOtherFacilitiesCanStillBeHit()
    {
        var (rules, world, state, owner, attacker, core, _) = Create();
        state.AddBuilding(owner, BuildingKind.Dome, owner.BasePosition);
        var dome = owner.Dome;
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
        var alarm = Assert.Single(state.Events, item => item.Kind == SimEventKind.BaseUnderAttack && item.OwnerId == owner.Id && item.TargetId == core.Id);
        Assert.Equal(1, alarm.Amount);

        var forge = state.Buildings.First(building => building.OwnerId == owner.Id && building.Kind == BuildingKind.NatureForge);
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
        var (rules, world, state, owner, attacker, core, _) = Create(mainLayout: false);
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
    public void EvacuatingPreservesCoresAndHealthAndOnlyMovesGuardsAndEmptySquadCenters()
    {
        var (rules, world, state, owner, attacker, core, site) = Create();
        Scout(world, state, owner, site);
        core.Health -= 31;
        float previousHealth = core.Health;
        int level = owner.BaseLevel;
        Vector2 oldBase = owner.BasePosition;
        state.AddBuilding(owner, BuildingKind.Collector, oldBase - new Vector2(0, 20));
        var collector = state.Buildings.Last();
        state.AddBuilding(owner, BuildingKind.NatureTower, oldBase + new Vector2(20, 0),
            towerElement: rules.ElementIndex("fire"), constructionEndTick: state.Tick + rules.BuildingConstructionTicks(BuildingKind.NatureTower));
        var pendingTower = state.Buildings.Last();
        var guard = state.AddUnit(owner.Id, owner.MainElement, owner.RecallArrivalSlots[0], garrison: true);
        guard.Health -= 12;
        float guardHealth = guard.Health;
        Vector2 oldGuardPosition = guard.Position;
        Vector2 field = owner.Squads[0].Position;
        owner.Squads[1].Position = owner.Squads[1].Destination = oldBase + new Vector2(0, 94);
        var passengers = new[]
        {
            state.AddUnit(owner.Id, owner.MainElement, oldBase + new Vector2(-2, 22)),
            state.AddUnit(owner.Id, owner.MainElement, oldBase + new Vector2(2, 22))
        };
        foreach (UnitState passenger in passengers)
        {
            passenger.SquadId = 0; passenger.DestinationSquadId = 2; passenger.IsReinforcing = true;
        }
        SiegeSystem.Attack(state, attacker, core, 5);
        int natureCost = rules.TrainingCost(owner.MainElement, owner.MainElement);
        int energyCost = rules.TrainingCost(rules.ElementIndex("light"), owner.MainElement);
        long startCores = owner.Cores;
        Accept(world, SimCommand.Train(1, "water", 2, 2));
        Accept(world, SimCommand.Train(2, "light", 2, 2));
        Accept(world, SimCommand.Evacuate(3, site.Id));
        Accept(world, SimCommand.Recall(4, 1));
        world.Step();
        var view = world.GetView(owner.Id);
        Assert.Equal(startCores - 2L * natureCost - 2L * energyCost, view.CoreBalance);
        Assert.Equal(4, view.ReservedPopulation);
        Assert.Equal(site.Id, view.Evacuation.TargetSiteId);
        Assert.Equal((int)CommandFailure.Busy, Assert.Single(view.Events, item => item.Sequence == 4).Detail);
        long due = view.Evacuation.EndTick;
        while (state.Tick < due - 1) world.Step();
        Vector2[] locations = passengers.Select(unit => unit.Position).ToArray();
        Vector2 oldCenter = view.Squads[1].Position;
        Assert.Equal(0, view.Squads[1].JoinedCount);
        Assert.Equal(2, view.Squads[1].ReinforcingCount);

        world.Step();

        Assert.Equal(site.Position, view.BasePosition);
        Assert.Equal(site.Position, core.Position);
        Assert.Equal(previousHealth, core.Health);
        Assert.Equal(level, view.BaseLevel);
        Assert.True(view.Evacuation.Used);
        Assert.Equal(0, view.Evacuation.TargetSiteId);
        Assert.Equal(startCores - natureCost, view.CoreBalance);
        Assert.Equal(0, view.ReservedPopulation);
        Assert.False(view.NatureForge || view.EnergyForge || view.IsTraining);
        Assert.Equal(0, view.OwnBuildingCount);
        Assert.Equal(oldBase - new Vector2(0, 20), collector.Position);
        Assert.Equal(oldBase + new Vector2(20, 0), pendingTower.Position);
        Assert.All(view.Buildings.Where(building => building.OwnerId == owner.Id && building.Kind != BuildingKind.Base),
            building => Assert.True(building.Abandoned && building.NextProductionTick == 0 && !building.IsUnderConstruction));
        Assert.Equal(guardHealth, guard.Health);
        Assert.NotEqual(oldGuardPosition, guard.Position);
        Assert.InRange(Vector2.Distance(site.Position, guard.Position), rules.BaseRadius, rules.GarrisonRadius);
        Assert.Equal(field, view.Squads[0].Position);
        Assert.NotEqual(oldCenter, view.Squads[1].Position);
        Assert.Equal(1U, view.Squads[1].MovementRevision);
        for (int index = 0; index < passengers.Length; index++)
        {
            Assert.True(passengers[index].IsReinforcing);
            Assert.Equal(2, passengers[index].DestinationSquadId);
            float maxStep = (float)rules.DeltaTime * rules.LegionSpeed * rules.RallySpeedMultiplier;
            Assert.InRange(Vector2.Distance(locations[index], passengers[index].Position), 0, maxStep + 0.001f);
        }
        Vector2 newCenter = view.Squads[1].Position;
        float distance = Vector2.Distance(passengers[0].Position, newCenter);
        world.Step();
        Assert.True(Vector2.Distance(passengers[0].Position, newCenter) < distance);
        for (int tick = 0; tick < 30 * rules.TickRate && view.Squads[1].ReinforcingCount != 0; tick++) world.Step();
        Assert.Equal(2, view.Squads[1].JoinedCount);
        Assert.Equal(0, view.Squads[1].ReinforcingCount);
        Assert.Equal(startCores - natureCost, view.CoreBalance);
        Assert.Equal(0, world.Metrics.Drops);

        var saved = RoundTrip(world.CaptureCheckpoint());
        var restored = SimulationWorld.RestoreCheckpoint(rules, saved);
        Assert.True(restored.TryResumeGhost(owner.Id));
        Assert.Equal(site.Position, restored.GetView(owner.Id).BasePosition);
        Assert.Equal(view.CoreBalance, restored.GetView(owner.Id).CoreBalance);
        Assert.Equal(0, restored.GetView(owner.Id).OwnBuildingCount);
    }

    [Fact]
    public void ThirdPlayerOccupyingTheRearSitePreventsStartAndCancelsTheWholeCast()
    {
        var (_, world, state, owner, attacker, core, site) = Create(players: 3);
        Scout(world, state, owner, site);
        SiegeSystem.Attack(state, attacker, core, 5);
        Vector2 origin = owner.BasePosition;
        long cores = owner.Cores;
        var thirdParty = state.PlayerById[3];
        Vector2 occupation = site.Position + new Vector2(0, state.Rules.BuildRadius * 0.75f);
        var blocker = state.AddUnit(thirdParty.Id, thirdParty.MainElement, occupation);
        PlaceField(thirdParty, blocker, occupation);
        Accept(world, SimCommand.Evacuate(1, site.Id));
        world.Step();
        Assert.Equal((int)CommandFailure.InvalidPlacement, Assert.Single(world.GetView(1).Events, item => item.Sequence == 1).Detail);
        Assert.Equal(0, owner.EvacuationSite);
        PlaceField(thirdParty, blocker, thirdParty.BasePosition + new Vector2(0, 30));
        Accept(world, SimCommand.Evacuate(2, site.Id));
        world.Step();
        Assert.Equal(site.Id, owner.EvacuationSite);
        Accept(world, SimCommand.Evacuate(3, site.Id));
        world.Step();
        Assert.Equal((int)CommandFailure.Busy, Assert.Single(world.GetView(1).Events, item => item.Sequence == 3).Detail);
        PlaceField(thirdParty, blocker, occupation);
        long finish = owner.EvacuationEndTick;
        while (state.Tick < finish) world.Step();

        Assert.Equal(origin, owner.BasePosition);
        Assert.Equal(cores, owner.Cores);
        Assert.False(owner.EvacuationUsed);
        Assert.Equal(0, owner.EvacuationSite);
        Assert.True(owner.NatureForge && owner.EnergyForge);
        Assert.DoesNotContain(state.Buildings, building => building.Abandoned);
        var result = Assert.Single(world.GetView(1).Events, item => item.Sequence == 2);
        Assert.Equal(SimEventKind.CommandRejected, result.Kind);
        Assert.Equal((int)CommandFailure.InvalidPlacement, result.Detail);
        Assert.Equal(0, result.SourceId);
        Assert.Equal(0, result.TargetId);
        Assert.Equal(0UL, world.GetView(3).Evacuation.ScoutedSites & ~EvacuationSystem.SiteMask(site.Id));
        Assert.Equal(0, world.GetView(3).Evacuation.TargetSiteId);
    }

    [Fact]
    public void HostMigrationKeepsTheCastButDiskRestoreAndLogoutCancelIt()
    {
        var (rules, world, state, owner, attacker, core, site) = Create();
        Scout(world, state, owner, site);
        SiegeSystem.Attack(state, attacker, core, 5);
        Accept(world, SimCommand.Evacuate(1, site.Id));
        var pending = SimulationWorld.RestoreMigrationState(rules, RoundTrip(world.CaptureMigrationState()));
        pending.Step();
        Assert.Equal(site.Id, pending.GetView(1).Evacuation.TargetSiteId);
        world.Step();
        var before = world.GetView(1).Evacuation;
        var saved = RoundTrip(world.CaptureCheckpoint());
        var disk = SimulationWorld.RestoreCheckpoint(rules, saved);
        Assert.True(disk.TryResumeGhost(1));
        Assert.Equal(0, disk.GetView(1).Evacuation.TargetSiteId);
        Assert.Equal(before.ScoutedSites, disk.GetView(1).Evacuation.ScoutedSites);
        Assert.Equal(before.WarningEndTick, disk.GetView(1).Evacuation.WarningEndTick);

        var migrated = SimulationWorld.RestoreMigrationState(rules, RoundTrip(world.CaptureMigrationState()));
        Assert.Equal(site.Id, migrated.GetView(1).Evacuation.TargetSiteId);
        Assert.Equal(before.EndTick, migrated.GetView(1).Evacuation.EndTick);
        while (migrated.GetView(1).Tick < before.EndTick) migrated.Step();
        Assert.True(migrated.GetView(1).Evacuation.Used);
        Assert.Equal(site.Position, migrated.GetView(1).BasePosition);
        Assert.True(world.BeginGhost(1));
        Assert.Equal(0, world.GetView(1).Evacuation.TargetSiteId);
        Assert.False(world.GetView(1).Evacuation.Used);
    }

    [Fact]
    public void DestructionDuringTheSecondSiegeWinsBeforeDueEvacuation()
    {
        var (_, world, state, owner, attacker, core, site) = Create();
        Scout(world, state, owner, site);
        SiegeSystem.Attack(state, attacker, core, 1);
        long warning = owner.RaidWarningEndTick;
        while (state.Tick < warning) world.Step();
        SiegeSystem.Attack(state, attacker, core, 1);
        core.Health = 1;
        Accept(world, SimCommand.Evacuate(1, site.Id));
        world.Step();
        long end = owner.EvacuationEndTick;
        while (state.Tick < end - 1) world.Step();
        Vector2 original = owner.BasePosition;
        PlaceField(state.PlayerById[2], attacker, original + new Vector2(0, core.Radius + 0.5f));
        attacker.AttackRemaining = 0;
        world.Step();

        Assert.False(world.TryGetView(1, out _));
        Assert.True(owner.BaseDestroyed);
        Assert.False(owner.EvacuationUsed);
        Assert.Equal(original, owner.BasePosition);
        Assert.Equal(1, world.GetView(2).BattleWins);
    }

    [Fact]
    public void ASecondAttackAfterEvacuationDoesNotGrantAnotherWarningOrRetreat()
    {
        var (_, world, state, owner, attacker, core, site) = Create();
        Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.Evacuate(1, int.MaxValue)));
        SiegeSystem.Attack(state, attacker, core, 5);
        Accept(world, SimCommand.Evacuate(1, site.Id));
        world.Step();
        Assert.Equal((int)CommandFailure.InvalidPlacement, Assert.Single(world.GetView(1).Events, item => item.Sequence == 1).Detail);
        Scout(world, state, owner, site);
        Accept(world, SimCommand.Recall(2, 1));
        Accept(world, SimCommand.Evacuate(3, site.Id));
        world.Step();
        Assert.Equal((int)CommandFailure.Busy, Assert.Single(world.GetView(1).Events, item => item.Sequence == 3).Detail);
        RecallSystem.Cancel(state, owner);
        Accept(world, SimCommand.Evacuate(4, site.Id));
        world.Step();
        long due = owner.EvacuationEndTick;
        while (state.Tick < due) world.Step();
        Assert.True(owner.EvacuationUsed);
        Assert.Equal(site.Position, owner.BasePosition);
        long firstWarning = owner.RaidWarningEndTick;
        float health = core.Health;
        SiegeSystem.Attack(state, attacker, core, 5);
        Assert.Equal(health - 5, core.Health);
        Assert.Equal(firstWarning, owner.RaidWarningEndTick);
        Accept(world, SimCommand.Evacuate(5, site.Id));
        world.Step();
        Assert.Equal((int)CommandFailure.NotUnlocked, Assert.Single(world.GetView(1).Events, item => item.Sequence == 5).Detail);
        Assert.Equal(0, owner.EvacuationSite);
        core.Health = 1;
        PlaceField(state.PlayerById[2], attacker, site.Position + new Vector2(0, core.Radius + 0.5f));
        attacker.AttackRemaining = 0;
        world.Step();

        Assert.False(world.TryGetView(1, out _));
        Assert.Equal(1, world.GetView(2).BattleWins);
    }

    private static (GameRules Rules, SimulationWorld World, WorldState State, PlayerState Owner, UnitState Attacker, BuildingState Core, RetreatSite Site)
        Create(int players = 2, bool mainLayout = true)
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(players);
        var layout = WorldMapLayout.Create(rules);
        var setup = new WorldSetup { MapLayoutVersion = mainLayout ? WorldMapLayout.CurrentVersion : (byte)0 };
        for (int index = 0; index < players; index++)
        {
            var start = layout.SettlementSites[index * 2];
            setup.Players.Add(new PlayerSpawn(index + 1, index == 0 ? "water" : "fire", start.Position, start.LegionPosition,
                baseLevel: 4, cores: 173, natureForge: index == 0, energyForge: index == 0));
            setup.Units.Add(new UnitSpawn(index + 1, index == 0 ? "water" : "fire", start.LegionPosition));
        }
        var world = new SimulationWorld(rules, setup, 1);
        var state = (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(world)!;
        var core = state.Buildings.Single(building => building.OwnerId == 1 && building.Kind == BuildingKind.Base);
        return (rules, world, state, state.PlayerById[1], state.Units.Single(unit => unit.OwnerId == 2), core, layout.RetreatSites[0]);
    }

    private static void Scout(SimulationWorld world, WorldState state, PlayerState owner, RetreatSite site)
    {
        var unit = state.Units.Single(item => item.OwnerId == owner.Id);
        Vector2 original = unit.Position;
        PlaceField(owner, unit, site.Position + new Vector2(0, state.Rules.BuildRadius * 0.75f));
        world.Step();
        Assert.Equal(EvacuationSystem.SiteMask(site.Id), world.GetView(owner.Id).Evacuation.ScoutedSites);
        Assert.Equal(0UL, world.GetView(2).Evacuation.ScoutedSites);
        PlaceField(owner, unit, original);
    }

    private static void PlaceField(PlayerState owner, UnitState unit, Vector2 point)
    {
        owner.Squads[0].Position = owner.Squads[0].Destination = point;
        unit.Position = unit.Home = point;
        unit.Target = null;
        unit.BuildingTarget = null;
    }

    private static void Accept(SimulationWorld world, SimCommand command) =>
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, command));

    private static T RoundTrip<T>(T obj) => JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(obj))!;
}

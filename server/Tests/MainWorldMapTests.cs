using System.Numerics;
using System.Reflection;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using Newtonsoft.Json.Linq;
using Xunit;
using Xunit.Abstractions;

namespace ElementalLegion.Tests;

/// <summary>공개 평지에서의 서버 이동과 일반 전장의 자원 배치를 확인한다.</summary>
public sealed class MainWorldMapTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("base", false, 0)]
    [InlineData("interval", false, 0)]
    [InlineData("amount", false, 0)]
    [InlineData("flank", false, 0)]
    [InlineData("amount", true, 0)]
    [InlineData("flank", true, 0)]
    [InlineData("flank", false, 15)]
    public void ThreeAndSixMinuteReturnsUseActualProductionAndPickups(string route, bool pressure, int scoutingSeconds)
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        SimulationWorld world = Create(rules);
        Assert.True(world.TryGetSettlementOptions(out SettlementSite site, out _));
        Assert.True(world.TryGetSettlementSpawn(site.Id, out Vector2 home, out Vector2 start));
        Assert.True(rules.TryGetFacilityUpgrade(BuildingKind.Collector, FacilityUpgradeBranch.A, 1, out FacilityUpgrade interval));
        Assert.True(rules.TryGetFacilityUpgrade(BuildingKind.Collector, FacilityUpgradeBranch.B, 1, out FacilityUpgrade amount));
        int cost = rules.BuildingCost(BuildingKind.Collector);
        long budget = cost + Math.Max(interval.Cost, amount.Cost);
        // 같은 Lv2·같은 자본에서 포집기 한 채와 야전 한 분대의 수입을 측정한다.
        Assert.True(world.TryAddPlayer(new PlayerSpawn(1, "water", home, start, baseLevel: 2, cores: budget)));
        Assert.True(world.TryGetSettlementOptions(out var opponent, out _));
        Assert.True(Join(world, 2, opponent));
        BotBrain? enemy = pressure ? new BotBrain(rules, 2, playMatch: true, difficulty: AiDifficulty.Hard) : null;
        bool explore = route == "flank";
        FacilityUpgradeBranch branch = route == "interval" ? FacilityUpgradeBranch.A :
            route == "amount" ? FacilityUpgradeBranch.B : FacilityUpgradeBranch.None;
        int investment = explore ? 0 : cost + (branch == FacilityUpgradeBranch.A ? interval.Cost : branch == FacilityUpgradeBranch.B ? amount.Cost : 0);
        WorldView view = world.GetView(1);
        WorldState state = StateOf(world);
        ulong sequence = 0;
        if (!explore) Enqueue(BuildCollector(++sequence, rules, home - Vector2.UnitY * 17));
        bool upgraded = branch == FacilityUpgradeBranch.None;
        int patrolIndex = 0, visitedPatrolPoints = 0;
        Vector2 center = new Vector2(rules.MapSize * .5f);
        float side = MathF.Sign(home.X - center.X);
        var patrol = new[] { start + Vector2.UnitY * 72, new Vector2(center.X + side * 105, center.Y + 165),
            new Vector2(center.X + side * 170, center.Y + 120), center + Vector2.UnitX * side * 45, start };
        int produced = 0, picked = 0, incoming = 0, pvpAttacks = 0, deaths = 0, moving = 0;
        long safeAfter = 0;
        var ownedUnits = new HashSet<int>(view.Units.Where(unit => unit.OwnerId == 1).Select(unit => unit.Id));
        Vector2 last = start;
        for (int tick = 1; tick <= 360 * rules.TickRate; tick++)
        {
            if (enemy != null && world.GetView(2) is WorldView observation && enemy.Decide(observation) is SimCommand order)
                Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, order));
            if (!upgraded)
            {
                BuildingView collector = view.Buildings.FirstOrDefault(building => building.OwnerId == 1 && building.Kind == BuildingKind.Collector);
                if (collector.Id != 0 && collector.ConstructionEndTick == 0)
                {
                    Enqueue(SimCommand.UpgradeFacility(++sequence, collector.Id, branch, 1));
                    upgraded = true;
                }
            }
            if (explore && tick % 10 == 1)
            {
                Vector2 position = view.LegionPosition;
                if (Vector2.DistanceSquared(position, patrol[patrolIndex]) < 16)
                {
                    visitedPatrolPoints++;
                    patrolIndex = (patrolIndex + 1) % patrol.Length;
                }
                CoreView nearby = view.Cores.OrderBy(core => Vector2.DistanceSquared(position, core.Position)).FirstOrDefault();
                bool danger = pressure && view.Units.Any(unit => unit.OwnerId == 2 && Vector2.DistanceSquared(unit.Position, position) < 32 * 32);
                if (danger) safeAfter = tick + 30 * rules.TickRate;
                bool holdsHome = tick < safeAfter || scoutingSeconds > 0 && tick >= scoutingSeconds * rules.TickRate;
                Vector2 target = holdsHome ? start : nearby.Id == 0 ? patrol[patrolIndex] : nearby.Position;
                if (view.Squads[0].Destination != target) Enqueue(SimCommand.MoveTo(++sequence, 1, target));
            }
            world.Step();
            Assert.DoesNotContain(view.Events, item => item.Kind == SimEventKind.CommandRejected);
            foreach (SimEvent item in state.Events)
            {
                if (item.OwnerId == 1 && item.Kind == SimEventKind.CoresProduced) produced += (int)item.Amount;
                if (item.OwnerId == 1 && item.Kind == SimEventKind.CorePickedUp) picked += (int)item.Amount;
                if (item.OwnerId != 1 && item.Kind == SimEventKind.Attack && ownedUnits.Contains(item.TargetId))
                {
                    incoming++;
                    if (item.OwnerId == 2) pvpAttacks++;
                }
                if (item.Kind == SimEventKind.Death && ownedUnits.Contains(item.TargetId)) deaths++;
            }
            ownedUnits.Clear();
            foreach (UnitView unit in view.Units) if (unit.OwnerId == 1) ownedUnits.Add(unit.Id);
            if (view.LegionPosition != last) moving++;
            last = view.LegionPosition;
            if (tick % (180 * rules.TickRate) != 0) continue;
            Assert.Equal(produced + picked - investment, view.CoreBalance - budget);
            if (!explore) Assert.True(produced > 0 && moving == 0);
            if (explore && scoutingSeconds == 0) Assert.True(visitedPatrolPoints > 0);
            if (scoutingSeconds > 0) Assert.Equal(start, view.LegionPosition);
            output.WriteLine($"seed=1 2p water Lv2 pre-funded route={route} pressure={pressure} scouting_limit={scoutingSeconds}s t={tick / rules.TickRate}s " +
                $"produced={produced} picked={picked} investment={investment} net={view.CoreBalance - budget} " +
                $"march={moving * rules.DeltaTime:F2}s incoming_attacks={incoming} pvp_attacks={pvpAttacks} lost={deaths} patrol_steps={visitedPatrolPoints}");
        }

        void Enqueue(SimCommand command) => Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, command));
    }

    [Fact]
    public void EverySupportedRoomSizeHasSeparatedRandomNeutralGroupsAndNoOpeningCoreGrant()
    {
        GameRules defaults = GameRulesTests.Rules();
        for (int count = 2; count <= defaults.MaxPlayers; count++)
        {
            GameRules rules = defaults.ForRoom(count);
            SimulationWorld world = Create(rules);
            for (int owner = 1; owner <= count; owner++)
            {
                Assert.True(world.TryGetSettlementOptions(out SettlementSite inner, out SettlementSite outer), $"{count}인 방, {owner}번");
                Assert.NotEqual(0, inner.Id);
                Assert.NotEqual(0, outer.Id);
                Assert.Equal(inner.RegionId, outer.RegionId);
                SettlementSite selected = owner % 2 == 0 ? outer : inner;
                Assert.True(Join(world, owner, selected));
                Assert.False(world.TryGetSettlementSpawn(inner.Id, out _, out _));
                Assert.False(world.TryGetSettlementSpawn(outer.Id, out _, out _));
            }
            Assert.False(world.TryGetSettlementOptions(out _, out _));
            world.Step();
            Assert.Equal(0, world.Metrics.EcologyCoreSpawns);
            JObject snapshot = OpeningRouteTests.Snapshot(world);
            JToken[] groups = snapshot["Ecology"]!["Groups"]!.ToArray();
            Assert.All(groups, group => Assert.Equal(-1, (int)group["StarterSite"]!));
            AssertSpacing(groups.Select(group => OpeningRouteTests.Position(group["Anchor"]!)),
                rules.NeutralWalkSpacingSeconds * rules.LegionSpeed);
            Assert.InRange(groups.Sum(group => group["Slots"]!.Count()) + count * rules.MaxPopulation, 0, Protocol.MaxUnits);
            var restored = SimulationWorld.RestoreMigrationState(rules, world.CaptureMigrationState());
            Assert.Equal(count, restored.PlayerCount);
            Assert.Equal(world.MapLayout.Obstacles.Count, restored.MapLayout.Obstacles.Count);
        }
    }

    [Fact]
    public void FieldCoresUseRandomSpacedCoordinatesAndRestoreTheirSupply()
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        var world = Start(1);
        Assert.Equal(0, world.Metrics.EcologyCoreSpawns);
        var restored = SimulationWorld.RestoreMigrationState(rules, world.CaptureMigrationState());
        var differentSeed = Start(2);
        for (int tick = 1; tick < 60 * rules.TickRate; tick++)
        {
            world.Step();
            restored.Step();
            differentSeed.Step();
        }
        JToken[] cores = OpeningRouteTests.Snapshot(world)["Cores"]!.Where(core => (bool?)core["MapSpawn"] == true).ToArray();
        Assert.InRange(cores.Length, 5, 10);
        Vector2[] positions = cores.Select(core => OpeningRouteTests.Position(core["Position"]!)).ToArray();
        AssertSpacing(positions, rules.MapCoreWalkSpacingSeconds * rules.LegionSpeed);
        Assert.True(JToken.DeepEquals(OpeningRouteTests.Snapshot(world)["Cores"], OpeningRouteTests.Snapshot(restored)["Cores"]));
        Assert.False(JToken.DeepEquals(OpeningRouteTests.Snapshot(world)["Cores"], OpeningRouteTests.Snapshot(differentSeed)["Cores"]));
        Assert.NotEqual(FirstNeutralAnchor(world), FirstNeutralAnchor(differentSeed));

        static Vector2 FirstNeutralAnchor(SimulationWorld simulation) =>
            OpeningRouteTests.Position(OpeningRouteTests.Snapshot(simulation)["Ecology"]!["Groups"]![0]!["Anchor"]!);

        SimulationWorld Start(int seed)
        {
            SimulationWorld result = Create(rules, seed);
            Assert.True(result.TryChooseSpawn(out Vector2 home, out Vector2 legion));
            Assert.True(result.TryAddPlayer(new PlayerSpawn(1, "water", home, legion)));
            result.Step();
            return result;
        }
    }

    private static void AssertSpacing(IEnumerable<Vector2> source, double spacing)
    {
        Vector2[] positions = source.ToArray();
        Assert.True(positions.Length >= 2);
        for (int index = 0; index < positions.Length; index++)
            for (int other = index + 1; other < positions.Length; other++)
                Assert.True(Vector2.Distance(positions[index], positions[other]) >= spacing - 0.001);
    }

    [Fact]
    public void CombatCoreDropsKeepTheirPositionNextToAMapCore()
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        SimulationWorld world = Create(rules);
        Assert.True(world.TryChooseSpawn(out Vector2 home, out Vector2 legion));
        Assert.True(world.TryAddPlayer(new PlayerSpawn(1, "water", home, legion)));
        for (int tick = 0; tick < 12 * rules.TickRate; tick++) world.Step();
        WorldState state = StateOf(world);
        CoreState ambient = state.Cores.First(core => core.MapSpawn);
        Vector2 dropPosition = ambient.Position + Vector2.UnitX;
        int id = EconomySystem.DropCore(state, dropPosition, 5);
        CoreState dropped = Assert.Single(state.Cores, core => core.Id == id);
        Assert.Equal(dropPosition, dropped.Position);
        Assert.False(dropped.MapSpawn);
    }

    [Fact]
    public void DefeatedNeutralGroupRespawnsAtAnotherSpacedAnchorAfterRestore()
    {
        var json = GameRulesTests.Data().Root;
        json["neutral"]!["respawnSeconds"] = .2;
        GameRules rules = new GameRules(new GameDataDocument(json.ToString())).ForRoom(2);
        SimulationWorld world = Create(rules);
        JToken[] initial = Groups(world);
        Vector2 oldAnchor = OpeningRouteTests.Position(initial[0]["Anchor"]!);
        var ids = initial[0]["Slots"]!.Select(slot => (int)slot["Unit"]!).ToHashSet();
        foreach (UnitState unit in StateOf(world).Units.Where(unit => ids.Contains(unit.Id)))
        {
            unit.Health = 0;
            unit.Dead = true;
        }
        world.Step();
        Assert.All(Groups(world)[0]["Slots"]!, slot => Assert.Equal(0, (int)slot["Unit"]!));
        SimulationWorld restored = SimulationWorld.RestoreMigrationState(rules, world.CaptureMigrationState());
        for (int tick = 0; tick < 5 * rules.TickRate && restored.Metrics.EcologyRespawns == 0; tick++) restored.Step();
        Assert.Equal(ids.Count, restored.Metrics.EcologyRespawns);
        JToken[] current = Groups(restored);
        Assert.NotEqual(oldAnchor, OpeningRouteTests.Position(current[0]["Anchor"]!));
        Assert.All(current[0]["Slots"]!, slot => Assert.True((int)slot["Unit"]! > 0));
        AssertSpacing(current.Select(group => OpeningRouteTests.Position(group["Anchor"]!)),
            rules.NeutralWalkSpacingSeconds * rules.LegionSpeed);

        static JToken[] Groups(SimulationWorld simulation) => OpeningRouteTests.Snapshot(simulation)["Ecology"]!["Groups"]!.ToArray();
    }

    [Fact]
    public void FormerCentralTerrainAllowsDirectMovementPredictionAndDestinationMovement()
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        WorldMapLayout layout = WorldMapLayout.Create(rules);
        MapObstacle rock = FormerCentralRock(rules);
        Assert.Empty(layout.Obstacles);
        Vector2 start = rock.Position - Vector2.UnitX * (rock.Radius + 9);
        Vector2 destination = rock.Position + Vector2.UnitX * (rock.Radius + 9);
        var setup = new WorldSetup { MapLayoutVersion = WorldMapLayout.CurrentVersion };
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(110, 110), start));
        for (int index = 0; index < 24; index++) setup.Units.Add(new UnitSpawn(1, "water", start + Vector2.UnitY * (index - 12) * rules.MinimumSeparation));
        var world = new SimulationWorld(rules, setup, 1);
        WorldView view = world.GetView(1);
        var prediction = new MovementPrediction(rules);
        prediction.SetMapLayout(layout);
        prediction.Reset(new LegionPose(0, 1, 0, start, Vector2.Zero));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(1, 1, Vector2.UnitX)));
        for (ulong tick = 1; tick <= 40; tick++)
        {
            world.Step();
            prediction.Push(tick, Vector2.UnitX);
        }
        Assert.True(view.LegionPosition.X > rock.Position.X - rock.Radius);
        Assert.InRange(view.LegionPosition.Y, start.Y - .001f, start.Y + .001f);
        Assert.Equal(view.LegionPosition, prediction.Position);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.MoveTo(2, 1, destination)));
        for (int step = 0; step < 44 * rules.TickRate; step++)
        {
            world.Step();
            Assert.InRange(view.LegionPosition.Y, start.Y - .001f, start.Y + .001f);
        }
        Assert.Equal(destination, view.LegionPosition);
        Assert.All(view.Units, unit => Assert.InRange(Vector2.Distance(unit.Position, destination), 0, 12));
        Assert.Single(view.Buildings);
    }

    [Fact]
    public void FormerCentralTerrainAllowsConstructionReinforcementAndRecall()
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        WorldMapLayout layout = WorldMapLayout.Create(rules);
        MapObstacle rock = FormerCentralRock(rules);
        Assert.Empty(layout.Obstacles);
        Vector2 home = rock.Position - Vector2.UnitX * (rock.Radius + 11);
        Vector2 start = home - Vector2.UnitX * 8;
        Vector2 destination = rock.Position + Vector2.UnitX * (rock.Radius + 14);
        int balance = rules.BuildingCost(BuildingKind.Collector);
        var setup = new WorldSetup { MapLayoutVersion = WorldMapLayout.CurrentVersion };
        setup.Players.Add(new PlayerSpawn(1, "water", home, start, cores: balance));
        for (int index = 0; index < 3; index++) setup.Units.Add(new UnitSpawn(1, "water", start + Vector2.UnitY * index * rules.SlotSpacing));
        setup.Units.Add(new UnitSpawn(1, "water", destination));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = StateOf(world);
        UnitState secondSquad = state.Units.Last();
        secondSquad.SquadId = 2;
        state.PlayerById[1].Squads[1].Position = destination;
        state.PlayerById[1].Squads[1].Destination = destination;
        world.Step();
        WorldView view = world.GetView(1);
        Assert.All(view.RecallArrivalSlots, slot => Assert.False(layout.OverlapsObstacle(slot, rules.MinimumSeparation * .5f)));

        Vector2 placement = rock.Position - Vector2.UnitX * (rock.Radius - 3);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, BuildCollector(1, rules, placement)));
        world.Step();
        Assert.Contains(view.Buildings, building => building.Kind == BuildingKind.Collector);
        Assert.Equal(0, view.CoreBalance);

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(2, 1, 2)));
        world.Step();
        Assert.Equal(3, view.Units.Count(u => u.IsReinforcing && u.DestinationSquadId == 2));
        for (int step = 0; step < 44 * rules.TickRate; step++)
        {
            world.Step();
            Assert.All(view.Units, unit => Assert.False(layout.OverlapsObstacle(unit.Position, rules.MinimumSeparation * .5f)));
        }
        Assert.All(view.Units, unit => Assert.True(unit.SquadId == 2 && !unit.IsReinforcing));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Recall(3, 2)));
        world.Step();
        Assert.Equal(2, view.RecallSquad);
        while (view.RecallSquad != 0) world.Step();
        Assert.True(view.RecallReadyTick > view.Tick);
        Assert.All(view.Units, unit =>
        {
            Assert.Contains(unit.Position, view.RecallArrivalSlots);
            Assert.False(layout.OverlapsObstacle(unit.Position, rules.MinimumSeparation * .5f));
        });
    }

    [Fact]
    public void AFullMapHasTwoFrontDirectionsAndBothFlanksReachTheFarSide()
    {
        GameRules defaults = GameRulesTests.Rules();
        GameRules rules = defaults.ForRoom(defaults.MaxPlayers);
        WorldMapLayout layout = WorldMapLayout.Create(rules);
        var setup = new WorldSetup { MapLayoutVersion = WorldMapLayout.CurrentVersion, CameraVisibility = true };
        float middle = rules.MapSize * .5f;
        var routes = new Vector2[4][];
        routes[0] = new[] { new Vector2(middle - 150, middle - 40), new Vector2(middle + 150, middle - 40) };
        routes[1] = new[] { new Vector2(middle + 150, middle + 40), new Vector2(middle - 150, middle + 40) };
        Assert.Empty(layout.Obstacles);
        for (int index = 0; index < 2; index++)
        {
            MapObstacle rock = FormerCentralRock(rules, index == 0 ? -1 : 1);
            Vector2 offset = Vector2.UnitX * (rock.Radius + 14);
            routes[index + 2] = new[] { rock.Position - offset, rock.Position + offset };
        }
        for (int index = 0; index < rules.MaxPlayers; index++)
        {
            var site = layout.SettlementSites[index * 2];
            Vector2 start = index < routes.Length ? routes[index][0] : site.LegionPosition;
            setup.Players.Add(new PlayerSpawn(index + 1, "water", site.Position, start));
            int count = index < 2 ? 30 : index < 4 ? 3 : 0;
            for (int unit = 0; unit < count; unit++)
            {
                var offset = new Vector2(unit % 6 - 2.5f, unit / 6 - 2) * rules.SlotSpacing;
                setup.Units.Add(new UnitSpawn(index + 1, "water", start + offset));
            }
        }
        var world = new SimulationWorld(rules, setup, 1);
        Assert.Equal(rules.MaxPlayers, world.PlayerCount);
        for (int index = 0; index < routes.Length; index++)
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(index + 1, SimCommand.MoveTo(1, 1, routes[index][1])));
        int[] arrived = new int[routes.Length];
        for (int tick = 1; tick <= 55 * rules.TickRate; tick++)
        {
            world.Step();
            for (int index = 0; index < routes.Length; index++)
            {
                WorldView view = world.GetView(index + 1);
                Assert.All(view.Units.Where(unit => unit.OwnerId == index + 1), unit => Assert.All(layout.Obstacles, obstacle =>
                    Assert.True(Vector2.Distance(unit.Position, obstacle.Position) >= obstacle.Radius - .001f)));
                if (arrived[index] == 0 && view.LegionPosition == routes[index][1]) arrived[index] = tick;
            }
        }
        Assert.DoesNotContain(0, arrived);
        for (int index = 0; index < routes.Length; index++)
        {
            WorldView view = world.GetView(index + 1);
            int expected = index < 2 ? 30 : 3;
            Assert.Equal(expected, view.Squads[0].JoinedCount);
            Assert.All(view.Units.Where(unit => unit.OwnerId == index + 1), unit => Assert.InRange(Vector2.Distance(unit.Position, routes[index][1]), 0, 15));
        }
        WorldView scout = world.GetView(3);
        RetreatSite rear = layout.RetreatSites.Where(site => site.Position.X > middle)
            .MinBy(site => Vector2.DistanceSquared(site.Position, scout.LegionPosition));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(3, SimCommand.MoveTo(2, 1, rear.LegionPosition)));
        long startedScouting = scout.Tick;
        while ((scout.Evacuation.ScoutedSites & EvacuationSystem.SiteMask(rear.Id)) == 0 && scout.Tick < startedScouting + 60 * rules.TickRate)
            world.Step();
        Assert.NotEqual(0UL, scout.Evacuation.ScoutedSites & EvacuationSystem.SiteMask(rear.Id));
        output.WriteLine($"room={rules.MaxPlayers} size={rules.MapSize} two_front_30_units={arrived[0] * rules.DeltaTime:F2}/{arrived[1] * rules.DeltaTime:F2}s " +
            $"two_flanks_3_units={arrived[2] * rules.DeltaTime:F2}/{arrived[3] * rules.DeltaTime:F2}s far_side_scout={(scout.Tick - startedScouting) * rules.DeltaTime:F2}s site={rear.Id}");
    }

    [Fact]
    public void ExistingLayoutCheckpointAndMigrationRestoreAsFlatTerrainWithoutMovingSettlements()
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        var original = Create(rules);
        Assert.True(original.TryGetSettlementOptions(out SettlementSite site, out _));
        Assert.True(Join(original, 1, site));
        original.Step();
        WorldCheckpoint checkpoint = original.CaptureCheckpoint();
        Assert.Equal((byte)1, checkpoint.LayoutVersion);
        foreach (SimulationWorld restored in new[]
        {
            SimulationWorld.RestoreCheckpoint(rules, checkpoint),
            SimulationWorld.RestoreMigrationState(rules, original.CaptureMigrationState())
        })
        {
            Assert.Empty(restored.MapLayout.Obstacles);
            Assert.Equal(original.MapLayout.SettlementSites.Select(item => item.Position),
                restored.MapLayout.SettlementSites.Select(item => item.Position));
            Assert.Equal(original.GetView(1).BasePosition, restored.GetView(1).BasePosition);
            Assert.Equal(original.GetView(1).LegionPosition, restored.GetView(1).LegionPosition);
            Assert.False(restored.MapLayout.OverlapsObstacle(FormerCentralRock(rules).Position, rules.BuildRadius));
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-2)]
    public void LegacyTerrainDetoursAreClearedDuringCheckpointAndMigrationRestore(int obstacleId)
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        var world = Create(rules);
        Assert.True(world.TryGetSettlementOptions(out SettlementSite site, out _));
        Assert.True(Join(world, 1, site));
        world.Step();
        JObject checkpoint = JObject.FromObject(world.CaptureCheckpoint());
        JObject migration = JObject.FromObject(world.CaptureMigrationState());
        foreach (JObject saved in new[] { checkpoint, (JObject)migration["World"]! })
        {
            saved["Units"]![0]!["Detour"] = obstacleId;
            saved["Units"]![0]!["DetourSide"] = -1;
        }
        foreach (SimulationWorld restored in new[]
        {
            SimulationWorld.RestoreCheckpoint(rules, checkpoint.ToObject<WorldCheckpoint>()!),
            SimulationWorld.RestoreMigrationState(rules, migration.ToObject<MigrationWorldState>()!)
        })
        {
            JObject restoredUnit = (JObject)JObject.FromObject(restored.CaptureCheckpoint())["Units"]![0]!;
            Assert.Equal(0, (int)restoredUnit["Detour"]!);
            Assert.Equal(0, (int)restoredUnit["DetourSide"]!);
            Assert.Equal(checkpoint["Units"]![0]!["Position"], restoredUnit["Position"]);
            Assert.Empty(restored.MapLayout.Obstacles);
        }
        Assert.Equal(obstacleId, (int)checkpoint["Units"]![0]!["Detour"]!);
    }

    [Theory]
    [InlineData(1, -3)]
    [InlineData(1, int.MinValue)]
    [InlineData(0, -1)]
    public void InvalidNegativeTerrainDetoursAreStillRejected(byte layoutVersion, int obstacleId)
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        var setup = new WorldSetup { MapLayoutVersion = layoutVersion };
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(120, 100)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(120, 100)));
        var world = new SimulationWorld(rules, setup, 1);
        JObject checkpoint = JObject.FromObject(world.CaptureCheckpoint());
        checkpoint["Units"]![0]!["Detour"] = obstacleId;
        Assert.Throws<ArgumentException>(() =>
            SimulationWorld.RestoreCheckpoint(rules, checkpoint.ToObject<WorldCheckpoint>()!));
    }

    [Fact]
    public void PositiveBuildingDetoursRemainLinkedAfterRestore()
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        var world = Create(rules);
        Assert.True(world.TryGetSettlementOptions(out SettlementSite site, out _));
        Assert.True(Join(world, 1, site));
        world.Step();
        JObject checkpoint = JObject.FromObject(world.CaptureCheckpoint());
        int buildingId = (int)checkpoint["Buildings"]![0]!["Id"]!;
        checkpoint["Units"]![0]!["Detour"] = buildingId;
        checkpoint["Units"]![0]!["DetourSide"] = 1;
        var restored = SimulationWorld.RestoreCheckpoint(rules, checkpoint.ToObject<WorldCheckpoint>()!);
        JObject restoredUnit = (JObject)JObject.FromObject(restored.CaptureCheckpoint())["Units"]![0]!;
        Assert.Equal(buildingId, (int)restoredUnit["Detour"]!);
        Assert.Equal(1, (int)restoredUnit["DetourSide"]!);
    }

    // 삭제한 중앙 장애물의 원래 위치를 회귀 검사 대상으로 유지한다.
    private static MapObstacle FormerCentralRock(GameRules rules, int sign = -1) =>
        new MapObstacle(new Vector2(rules.MapSize * .5f, rules.MapSize * (.5f + sign * rules.MainMapObstacleOffsetRatio)),
            rules.MainMapObstacleRadius);

    private static SimulationWorld Create(GameRules rules, int seed = 1)
    {
        var world = new SimulationWorld(rules, new WorldSetup { MapLayoutVersion = WorldMapLayout.CurrentVersion, CameraVisibility = true }, seed);
        world.EnableEcology(rules.RoomMinBaseDistance);
        return world;
    }

    private static bool Join(SimulationWorld world, int owner, SettlementSite site) =>
        world.TryGetSettlementSpawn(site.Id, out Vector2 position, out Vector2 legion) &&
        world.TryAddPlayer(new PlayerSpawn(owner, "water", position, legion));

    private static WorldState StateOf(SimulationWorld world) =>
        (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;

    private static SimCommand BuildCollector(ulong sequence, GameRules rules, Vector2 position) => SimCommand.Build(
        sequence, BuildingKind.Collector, (int)MathF.Round(position.X / rules.BuildGridSize), (int)MathF.Round(position.Y / rules.BuildGridSize));
}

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
        // 첫 원소(줄 왼쪽 끝)가 대장이 되어 군단 중심이 그 자리에 있으므로 출발 위치는 현재 군단 중심이다.
        Vector2 last = view.LegionPosition;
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

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    public void EverySupportedRoomSizeHasSeparatedRandomNeutralGroupsAndNoOpeningCoreGrant(int seed)
    {
        GameRules defaults = GameRulesTests.Rules();
        for (int count = 2; count <= defaults.MaxPlayers; count++)
        {
            GameRules rules = defaults.ForRoom(count);
            SimulationWorld world = Create(rules, seed);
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
            WorldCheckpoint.GroupData[] groups = Groups(world);
            Assert.All(groups, group => Assert.Equal(-1, group.StarterSite));
            AssertNeutralGeometry(world, rules, groups);
            int energyCount = Math.Max(1, (int)Math.Floor(groups.Length * rules.NeutralEnergyGroupRatio));
            Assert.Equal(energyCount, groups.Count(group => group.Energy));
            Assert.Contains(groups, group => group.Energy && OutsideFormerEnergyZone(rules, group.Anchor));
            Assert.Contains(groups, group => !group.Energy && OutsideFormerEnergyZone(rules, group.Anchor));
            Assert.InRange(groups.Sum(group => group.Slots.Length) + count * rules.MaxPopulation, 0, Protocol.MaxUnits);
            var restored = SimulationWorld.RestoreMigrationState(rules, world.CaptureMigrationState());
            Assert.Equal(count, restored.PlayerCount);
            Assert.Equal(world.MapLayout.Obstacles.Count, restored.MapLayout.Obstacles.Count);
            Assert.Equal(groups.Select(group => (group.Anchor, group.Element)), Groups(restored).Select(group => (group.Anchor, group.Element)));
        }
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.001, 1)]
    public void RandomLayoutHonorsEnergyRatioEvenWhenTheFormerCentralZoneIsTooSmall(double ratio, int expected)
    {
        JObject json = GameRulesTests.Data().Root;
        json["neutral"]!["energyGroupRatio"] = ratio;
        json["neutral"]!["energyZoneFraction"] = .001;
        GameRules rules = new GameRules(new GameDataDocument(json.ToString())).ForRoom(2);
        SimulationWorld world = Create(rules);
        Assert.Equal(expected, Groups(world).Count(group => group.Energy));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void FieldCoresUseBothSupplySchedulesAndRestoreTheirSpacedCoordinates(int seed, int players)
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        SimulationWorld world = Start(seed);
        SimulationWorld differentSeed = Start(seed + 1);
        Assert.Equal(0, world.Metrics.EcologyCoreSpawns);
        SimulationWorld? restored = null;
        long ticksPerMinute = 60 * rules.TickRate;
        Assert.Equal(5, rules.MapCoreSpawnPerPlayerPerMinute / rules.OpeningCoreBundleSize);
        Assert.Equal(10, rules.ExplorationBundlesPerMinute);
        for (int tick = 1; tick <= ticksPerMinute; tick++)
        {
            long before = world.Metrics.EcologyCoreSpawns;
            world.Step();
            differentSeed.Step();
            restored?.Step();
            if (tick == ticksPerMinute / 2) restored = SimulationWorld.RestoreMigrationState(rules, world.CaptureMigrationState());
            int bundles = tick % (12 * rules.TickRate) == 0 ? 2 : tick % (6 * rules.TickRate) == 0 ? 1 : 0;
            Assert.Equal(bundles * players, world.Metrics.EcologyCoreSpawns - before);
        }
        Assert.Equal(15 * players, world.Metrics.EcologyCoreSpawns);
        CoreState[] cores = StateOf(world).Cores.ToArray();
        Assert.Equal(15 * players, cores.Length);
        Assert.All(cores, core =>
        {
            Assert.True(core.MapSpawn);
            Assert.Equal(rules.OpeningCoreBundleSize, core.Amount);
            Assert.InRange(core.Position.X, 0, rules.MapSize);
            Assert.InRange(core.Position.Y, 0, rules.MapSize);
            Assert.All(StateOf(world).Buildings, building =>
                Assert.True(Vector2.Distance(core.Position, building.Position) >= building.Radius));
        });
        AssertSpacing(cores.Select(core => core.Position), rules.MapCoreWalkSpacingSeconds * rules.LegionSpeed);
        Assert.True(JToken.DeepEquals(OpeningRouteTests.Snapshot(world)["Cores"], OpeningRouteTests.Snapshot(restored!)["Cores"]));
        Assert.False(JToken.DeepEquals(OpeningRouteTests.Snapshot(world)["Cores"], OpeningRouteTests.Snapshot(differentSeed)["Cores"]));
        Assert.NotEqual(Groups(world)[0].Anchor, Groups(differentSeed)[0].Anchor);

        SimulationWorld Start(int seed)
        {
            SimulationWorld result = Create(rules, seed);
            for (int player = 1; player <= players; player++)
            {
                Assert.True(result.TryChooseSpawn(out Vector2 home, out Vector2 legion));
                Assert.True(result.TryAddPlayer(new PlayerSpawn(player, "water", home, legion)));
            }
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
    public void EverySettlementSiteKeepsItsWholeBuildRangeInsideTheMap()
    {
        // 본진 건설 범위가 지도 밖으로 나가면 범위 안을 눌러도 지을 수 없으므로 입장 자리는 범위 전체를 지도 안에 둔다.
        GameRules world = GameRulesTests.Rules();
        var all = new List<GameRules> { world };
        for (int players = 2; players <= world.MaxPlayers; players++) all.Add(world.ForRoom(players));
        foreach (GameRules rules in all)
            foreach (SettlementSite site in WorldMapLayout.Create(rules).SettlementSites)
            {
                Assert.InRange(site.Position.X, rules.BuildRadius, rules.MapSize - rules.BuildRadius);
                Assert.InRange(site.Position.Y, rules.BuildRadius, rules.MapSize - rules.BuildRadius);
            }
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
    public void FieldCoresRespectTheObjectCapAndRetryAFailedBaseSupply()
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        SimulationWorld world = Create(rules);
        Assert.True(world.TryChooseSpawn(out Vector2 home, out Vector2 legion));
        Assert.True(world.TryAddPlayer(new PlayerSpawn(1, "water", home, legion)));
        WorldState state = StateOf(world);
        while (state.Tick < 12 * rules.TickRate - 1) world.Step();
        Assert.Equal(1, world.Metrics.EcologyCoreSpawns);
        while (state.Cores.Count < GameplayCodec.MaxObjects)
            state.Cores.Add(new CoreState { Id = state.NextId++, Amount = 1, Position = Vector2.Zero, Expires = state.Time + rules.CoreLifetime });
        world.Step();
        Assert.Equal(GameplayCodec.MaxObjects, state.Cores.Count);
        Assert.Equal(1, world.Metrics.EcologyCoreSpawns);
        state.Cores.RemoveAt(state.Cores.Count - 1);
        while (state.Tick < 13 * rules.TickRate) world.Step();
        Assert.Equal(GameplayCodec.MaxObjects, state.Cores.Count);
        Assert.Equal(2, world.Metrics.EcologyCoreSpawns);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(11, false)]
    public void DefeatedNeutralGroupWaitsAndRespawnsOutsideTheFormerCenterAfterRestore(int seed, bool energy)
    {
        GameRules rules = GameRulesTests.Rules().ForRoom(2);
        long respawnTicks = (long)Math.Ceiling(rules.NeutralRespawnSeconds * rules.TickRate);
        Assert.True(respawnTicks > 0);
        SimulationWorld world = Create(rules, seed);
        WorldState state = StateOf(world);
        WorldCheckpoint.GroupData[] initial = Groups(world);
        int index = Array.FindIndex(initial, group => group.Energy == energy);
        WorldCheckpoint.GroupData defeated = initial[index];
        foreach (WorldCheckpoint.SlotData slot in defeated.Slots)
        {
            UnitState unit = state.UnitById[slot.Unit];
            unit.Health = 0;
            unit.Dead = true;
        }
        world.Step();
        long ready = state.Tick + respawnTicks;
        Assert.All(Groups(world)[index].Slots, slot =>
        {
            Assert.Equal(0, slot.Unit);
            Assert.True(slot.Reserved);
            Assert.Equal(ready, slot.ReadyTick);
        });
        SimulationWorld restored = SimulationWorld.RestoreMigrationState(rules, world.CaptureMigrationState());
        Assert.Equal(defeated.Anchor, Groups(restored)[index].Anchor);
        AdvanceTo(ready - 1);
        Assert.Equal(0, restored.Metrics.EcologyRespawns);
        AdvanceTo(ready);
        // 배치 후보를 모두 거절한 틱에는 기존 자리와 예약을 유지하고 1초 뒤 다시 시도한다.
        long deadline = ready + 15L * rules.TickRate;
        while (restored.Metrics.EcologyRespawns == 0 && ready < deadline)
        {
            ready += rules.TickRate;
            WorldCheckpoint.GroupData waiting = Groups(restored)[index];
            Assert.Equal(defeated.Anchor, waiting.Anchor);
            Assert.All(waiting.Slots, slot =>
            {
                Assert.Equal(0, slot.Unit);
                Assert.True(slot.Reserved);
                Assert.Equal(ready, slot.ReadyTick);
            });
            AdvanceTo(ready - 1);
            Assert.Equal(0, restored.Metrics.EcologyRespawns);
            AdvanceTo(ready);
        }
        Assert.Equal(defeated.Slots.Length, restored.Metrics.EcologyRespawns);
        WorldCheckpoint.GroupData[] current = Groups(restored);
        Assert.Equal(defeated.Element, current[index].Element);
        Assert.True(OutsideFormerEnergyZone(rules, current[index].Anchor));
        Assert.True(Vector2.Distance(defeated.Anchor, current[index].Anchor) >= rules.SlotSpacing + 2 * NeutralRadius(rules));
        Assert.All(current[index].Slots, slot =>
        {
            Assert.True(slot.Unit > 0);
            Assert.False(slot.Reserved);
        });
        AssertNeutralGeometry(restored, rules, current);
        Assert.Equal(Groups(world).Select(group => group.Anchor), current.Select(group => group.Anchor));

        void AdvanceTo(long tick)
        {
            while (state.Tick < tick)
            {
                world.Step();
                restored.Step();
            }
        }
    }

    private static WorldCheckpoint.GroupData[] Groups(SimulationWorld simulation) => simulation.CaptureCheckpoint().Ecology.Groups;

    private static float NeutralRadius(GameRules rules) =>
        (MathF.Ceiling(MathF.Sqrt(rules.NeutralMaxGroupSize)) - 1) * rules.SlotSpacing / MathF.Sqrt(2);

    private static bool OutsideFormerEnergyZone(GameRules rules, Vector2 anchor)
    {
        float inset = rules.MapSize * (1 - rules.NeutralEnergyZoneFraction) / 2;
        return anchor.X < inset || anchor.X > rules.MapSize - inset || anchor.Y < inset || anchor.Y > rules.MapSize - inset;
    }

    private static void AssertNeutralGeometry(SimulationWorld world, GameRules rules, WorldCheckpoint.GroupData[] groups)
    {
        AssertSpacing(groups.Select(group => group.Anchor), rules.NeutralWalkSpacingSeconds * rules.LegionSpeed);
        float radius = NeutralRadius(rules);
        Assert.All(groups, group =>
        {
            Assert.InRange(group.Anchor.X, radius, rules.MapSize - radius);
            Assert.InRange(group.Anchor.Y, radius, rules.MapSize - radius);
            Assert.Equal(group.Energy ? ElementGroup.Energy : ElementGroup.Nature, rules.Elements[group.Element].Group);
            Assert.False(world.MapLayout.OverlapsObstacle(group.Anchor, radius));
            Assert.All(world.MapLayout.SettlementSites, site =>
            {
                Assert.True(Vector2.Distance(group.Anchor, site.Position) >= rules.VisionRadius + radius);
                Assert.True(Vector2.Distance(group.Anchor, site.LegionPosition) >= rules.VisionRadius + radius);
            });
            Assert.All(world.MapLayout.RetreatSites, site =>
                Assert.True(Vector2.Distance(group.Anchor, site.Position) >= rules.VisionRadius + radius));
        });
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
        // 첫 원소가 대장이 되어 분대 중심이 그 자리로 오므로, 줄 가운데(start) 원소를 먼저 넣는다.
        setup.Units.Add(new UnitSpawn(1, "water", start));
        for (int index = 0; index < 24; index++)
            if (index != 12) setup.Units.Add(new UnitSpawn(1, "water", start + Vector2.UnitY * (index - 12) * rules.MinimumSeparation));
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
        // 일반 원소 2기와 1번 분대 대장(일반 원소로 바뀜)까지 3기가 옮겨 가고 1번 분대는 사라진다.
        Assert.Equal(3, view.Units.Count(u => u.IsReinforcing && u.DestinationSquadId == 2));
        for (int step = 0; step < 44 * rules.TickRate; step++)
        {
            world.Step();
            Assert.All(view.Units, unit => Assert.False(layout.OverlapsObstacle(unit.Position, rules.MinimumSeparation * .5f)));
        }
        Assert.All(view.Units.Where(unit => unit.SquadId != 1), unit => Assert.True(unit.SquadId == 2 && !unit.IsReinforcing));
        Assert.Equal(4, view.Units.Count(unit => unit.SquadId == 2));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Recall(3, 2)));
        world.Step();
        Assert.Equal(2, view.RecallSquad);
        while (view.RecallSquad != 0) world.Step();
        Assert.True(view.RecallReadyTick > view.Tick);
        Assert.All(view.Units.Where(unit => unit.SquadId == 2), unit =>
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
        output.WriteLine($"room={rules.MaxPlayers} size={rules.MapSize} two_front_30_units={arrived[0] * rules.DeltaTime:F2}/{arrived[1] * rules.DeltaTime:F2}s " +
            $"two_flanks_3_units={arrived[2] * rules.DeltaTime:F2}/{arrived[3] * rules.DeltaTime:F2}s");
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

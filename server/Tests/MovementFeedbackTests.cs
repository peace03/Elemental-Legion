using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using Newtonsoft.Json;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>지점 이동의 우회와 빈 분대 명령, 사망·귀환 이후의 진형을 검증한다.</summary>
public sealed class MovementFeedbackTests
{
    private static WorldState State(SimulationWorld world) => (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
    private static SimulationWorld World(Vector2 start, Vector2 obstacle, int count = 1)
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", obstacle, start, baseLevel: 4));
        for (int i = 0; i < count; i++) setup.Units.Add(new UnitSpawn(1, "water", start + new Vector2(i * 1.5f, 0)));
        return new SimulationWorld(GameRulesTests.Rules(), setup, 31);
    }

    [Theory]
    [InlineData(50, 50, 60, 50, 80, 50)]
    [InlineData(50, 1, 60, 2, 80, 1)]
    public void MoveToRoundsBuildingWithoutCrossingIt(float x, float y, float bx, float by, float gx, float gy)
    {
        var world = World(new Vector2(x, y), new Vector2(bx, by));
        Vector2 goal = new Vector2(gx, gy);
        world.TryEnqueue(1, SimCommand.MoveTo(1, 1, goal));
        AdvanceSafely(world, 220, continuous: true);
        Assert.Equal(goal, world.GetView(1).Squads[0].Position);
    }

    [Fact]
    public void MoveToRoundsSeveralBuildingsAndMigrationKeepsTheSameRoute()
    {
        var world = World(new Vector2(50), new Vector2(60, 50));
        var state = State(world);
        state.AddBuilding(state.Players[0], BuildingKind.NatureForge, new Vector2(70, 56));
        state.AddBuilding(state.Players[0], BuildingKind.NatureForge, new Vector2(70, 44));
        Assert.True(RecallSystem.TryCreateLayout(state, state.Players[0].BasePosition, out var slots));
        state.Players[0].RecallArrivalSlots = Array.AsReadOnly(slots);
        world.TryEnqueue(1, SimCommand.MoveTo(1, 1, new Vector2(90, 50)));
        AdvanceSafely(world, 25);
        var resumed = SimulationWorld.RestoreMigrationState(state.Rules, world.CaptureMigrationState());
        for (int i = 0; i < 220; i++)
        {
            AdvanceSafely(world, 1); resumed.Step();
            Assert.Equal(JsonConvert.SerializeObject(world.CaptureMigrationState()), JsonConvert.SerializeObject(resumed.CaptureMigrationState()));
        }
        Assert.Equal(new Vector2(90, 50), world.GetView(1).Squads[0].Position);
    }

    [Fact]
    public void GoalInsideBuildingStopsSafelyAndRemovingObstacleAllowsMovement()
    {
        var world = World(new Vector2(50), new Vector2(60, 50));
        world.TryEnqueue(1, SimCommand.MoveTo(1, 1, new Vector2(60, 50)));
        AdvanceSafely(world, 100);
        Assert.InRange(world.GetView(1).Squads[0].Position.X, 53.99f, 54.001f);
        var state = State(world);
        var obstacle = state.Buildings[0];
        state.Buildings.Remove(obstacle); state.BuildingById.Remove(obstacle.Id);
        for (int i = 0; i < 100; i++) world.Step();
        Assert.Equal(new Vector2(60, 50), world.GetView(1).Squads[0].Position);
    }

    [Fact]
    public void ClearNarrowGapRemainsPassableAndBlockedGapNeverAllowsPenetration()
    {
        foreach (float gap in new[] { .1f, -.1f })
        {
            var world = World(new Vector2(50), new Vector2(60, 56 + gap));
            var state = State(world);
            state.AddBuilding(state.Players[0], BuildingKind.Base, new Vector2(60, 44 - gap));
            world.TryEnqueue(1, SimCommand.MoveTo(1, 1, new Vector2(80, 50)));
            AdvanceSafely(world, 300);
            Assert.Equal(new Vector2(80, 50), world.GetView(1).Squads[0].Position);
        }
    }

    [Theory]
    [InlineData(false, 8, 100.25f, 5, null)]
    [InlineData(true, 8, 100.25f, 5, null)]
    [InlineData(false, 16, 100.5f, 5, 1)]
    [InlineData(false, 24, 101f, 4, 0)]
    public void SquadMembersRejoinAfterPassingCloseBuildings(bool direct, int unitCount, float startY, int buildingSpacing, int? secondPairOffset)
    {
        var start = new Vector2(86, startY);
        var goal = new Vector2(130, start.Y);
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(104, 116), start, baseLevel: 4));
        var rules = GameRulesTests.Rules();
        int columns = (int)Math.Ceiling(Math.Sqrt(unitCount));
        int rows = (unitCount + columns - 1) / columns;
        // 분대 중심(대장)은 출발점에 둔다. 첫 원소가 격자 모서리에서 대장이 되면 중심이 통로를 벗어난다.
        setup.Units.Add(new UnitSpawn(1, "water", start));
        for (int index = 0; index < unitCount; index++)
        {
            var slot = new Vector2((rows - 1) * 0.5f - index / columns, (columns - 1) * 0.5f - index % columns);
            setup.Units.Add(new UnitSpawn(1, "water", start + slot * rules.SlotSpacing));
        }
        var world = new SimulationWorld(rules, setup, 31);
        var state = State(world);
        PlayerState player = state.Players[0];
        // 포집기 반경은 2m다. 중심 간격 5m는 열린 통로, 4m는 맞닿은 벽을 만든다.
        var lower = new Vector2(100, 98);
        Vector2 upper = lower + Vector2.UnitY * buildingSpacing;
        state.AddBuilding(player, BuildingKind.Collector, lower);
        state.AddBuilding(player, BuildingKind.Collector, upper);
        if (secondPairOffset is int offset)
        {
            var shift = new Vector2(4, offset);
            state.AddBuilding(player, BuildingKind.Collector, lower + shift);
            state.AddBuilding(player, BuildingKind.Collector, upper + shift);
        }
        var squad = player.Squads[0];
        var previous = new Vector2[state.Units.Count];
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1,
            direct ? SimCommand.Move(1, 1, Vector2.UnitX) : SimCommand.MoveTo(1, 1, goal)));
        for (int tick = 0; tick < 430; tick++)
        {
            for (int i = 0; i < previous.Length; i++) previous[i] = state.Units[i].Position;
            world.Step();
            for (int i = 0; i < previous.Length; i++)
            {
                UnitState unit = state.Units[i];
                Vector2 delta = unit.Position - previous[i];
                // 간격 보정은 정지 중 늦춘 추종 걸음이 아니라 적어도 기본 걸음으로 벌어진다(교차검토 권고 4).
                Assert.InRange(delta.Length(), 0, Math.Max(unit.MoveStep, rules.LegionSpeed * (float)rules.DeltaTime) + .001f);
                foreach (BuildingState obstacle in state.Buildings)
                {
                    float along = delta == Vector2.Zero ? 0 : Math.Clamp(Vector2.Dot(obstacle.Position - previous[i], delta) / delta.LengthSquared(), 0, 1);
                    Assert.True(Vector2.Distance(previous[i] + delta * along, obstacle.Position) >= obstacle.Radius - .001f);
                }
            }
            if (direct && squad.Direction != Vector2.Zero && squad.Position.X >= goal.X)
                Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(2, 1, Vector2.Zero)));
        }

        Assert.InRange(squad.Position.X, goal.X, goal.X + rules.LegionSpeed * (float)rules.DeltaTime);
        Assert.All(state.Units, unit =>
            Assert.True(Vector2.Distance(unit.Position, unit.Home) <= rules.SlotSpacing,
                $"원소 {unit.Id} 위치 {unit.Position}, 복귀 위치 {unit.Home}"));
    }

    [Fact]
    public void RallyIntoStationarySquadDoesNotLeaveStackedUnits()
    {
        var world = World(new Vector2(100, 115), new Vector2(100), 8);
        var state = State(world);
        // 첫 수비대 원소는 4번 분대 대장이 되어 남으므로 하나를 더 둔다.
        for (int i = 0; i < 5; i++) state.AddUnit(1, state.Rules.ElementIndex("water"), new Vector2(110, 100 + i * 1.5f), garrison: true);
        world.TryEnqueue(1, SimCommand.Rally(1, 1, 4));
        for (int i = 0; i < 300; i++) world.Step();
        Assert.Equal(12, world.GetView(1).Squads[0].JoinedCount);
        for (int i = 0; i < state.Units.Count; i++)
            for (int j = i + 1; j < state.Units.Count; j++)
                Assert.True(Vector2.Distance(state.Units[i].Position, state.Units[j].Position) >= state.Rules.MinimumSeparation - .01f);
    }



    [Fact]
    public void NewEmptySquadsStartBesideBaseAndAcceptTheFirstReinforcementThere()
    {
        var world = World(new Vector2(100, 110), new Vector2(100));
        foreach (SquadView squad in world.GetView(1).Squads.Skip(1))
            Assert.InRange(Vector2.Distance(squad.Position, world.GetView(1).BasePosition), State(world).Rules.BaseRadius, State(world).Rules.GarrisonRadius);
        State(world).AddUnit(1, State(world).Rules.ElementIndex("water"), new Vector2(110, 110), garrison: true);
        world.TryEnqueue(1, SimCommand.Rally(1, 2, 1));
        for (int tick = 0; tick < 100; tick++) world.Step();
        Assert.Equal(1, world.GetView(1).Squads[1].JoinedCount);
        Assert.True(world.TryAddPlayer(new PlayerSpawn(2, "fire", new Vector2(300), new Vector2(300, 310))));
        foreach (SquadView squad in world.GetView(2).Squads.Skip(1))
            Assert.InRange(Vector2.Distance(squad.Position, world.GetView(2).BasePosition), State(world).Rules.BaseRadius, State(world).Rules.GarrisonRadius);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void SquadSurvivorsWalkIntoACompactCircleAfterDeaths(int losses)
    {
        var rules = GameRulesTests.Rules();
        var center = new Vector2(200);
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), center));
        // 가운데 원소를 먼저 만들어 대장(분대 중심)으로 세우고 나머지를 3×3 격자에 둔다.
        setup.Units.Add(new UnitSpawn(1, "water", center));
        for (int index = 0; index < 9; index++)
        {
            if (index == 4) continue;
            var slot = new Vector2(index % 3 - 1, 1 - index / 3);
            setup.Units.Add(new UnitSpawn(1, index < 3 ? "earth" : "water", center + slot * rules.SlotSpacing));
        }
        var world = new SimulationWorld(rules, setup, 31);
        WorldState state = State(world);
        world.Step();

        UnitState front = state.Units[2];
        CombatSystem.Damage(state, front, 10000, -1, 0, front.Element, impact: false);
        if (losses == 2)
        {
            UnitState side = state.Units[5];
            CombatSystem.Damage(state, side, 10000, -1, 0, side.Element, impact: false);
        }
        for (int tick = 0; tick < rules.TickRate * 3; tick++) world.Step();

        Assert.Equal(9 - losses, world.GetView(1).Squads[0].JoinedCount);
        Assert.DoesNotContain(front, state.Units);
        UnitState[] survivors = state.Units.OrderBy(unit => unit.Role).ThenBy(unit => unit.Id).ToArray();
        Assert.Equal(center, state.Players[0].Squads[0].Position);
        AssertNear(ExpectedSlots(survivors, rules).Select(slot => center + slot), survivors.Select(unit => unit.Position));
    }

    [Fact]
    public void DeathInAnotherSquadDoesNotChangeRecallArrivalPositions()
    {
        var world = World(new Vector2(200), new Vector2(100), 8);
        WorldState state = State(world);
        UnitState[] recalled = state.Units.Skip(5).ToArray();
        foreach (UnitState unit in recalled) unit.SquadId = 2;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Recall(1, 2)));
        for (int tick = 0; tick <= state.Rules.RecallCastTicks; tick++) world.Step();
        Assert.True(state.Players[0].RecallReadyTick > state.Tick);
        Vector2[] positions = recalled.Select(unit => unit.Position).ToArray();

        UnitState fallen = state.Units[0];
        CombatSystem.Damage(state, fallen, 10000, -1, 0, fallen.Element, impact: false);
        for (int tick = 0; tick < state.Rules.TickRate; tick++) world.Step();

        Assert.DoesNotContain(fallen, state.Units);
        Assert.Equal(positions, recalled.Select(unit => unit.Position));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecallKeepsArrivalSlotsUntilMovementThenRestoresTheCircleFormation(bool moveTo)
    {
        var world = World(new Vector2(200), new Vector2(100), 8);
        world.TryEnqueue(1, SimCommand.Recall(1, 1));
        for (int i = 0; i < 61; i++) world.Step();
        var state = State(world);
        var arrivals = state.Units.Select(unit => unit.Position).ToArray();
        for (int i = 0; i < 5; i++) world.Step();
        Assert.Equal(arrivals, state.Units.Select(unit => unit.Position));
        world.TryEnqueue(1, moveTo ? SimCommand.MoveTo(2, 1, new Vector2(150, 130)) : SimCommand.Move(2, 1, Vector2.UnitX));
        world.Step();
        var members = state.Players[0].Squads[0].Units.OrderBy(unit => unit.Role).ThenBy(unit => unit.Id).ToArray();
        AssertNear(ExpectedSlots(members, state.Rules), members.Select(unit => unit.Slot));
    }

    /// <summary>
    /// 기본(앞뒤) 원형 진형의 기대 칸. 대장은 원점이다. 나머지는 전열 점수 내림차순(같으면 역할·ID)으로 줄 세우고,
    /// 고리 k에 floor(2πk)칸을 진행 방향 정면부터 같은 각도로 놓은 칸을 앞쪽(Y 큰 순)·가운데(|X| 작은 순)·왼쪽 순으로 받는다.
    /// 결과는 입력 순서(<paramref name="units"/>)에 맞춘다.
    /// </summary>
    private static Vector2[] ExpectedSlots(UnitState[] units, GameRules rules)
    {
        static float Snap(double value) => (float)(Math.Round(value * 1024) / 1024);
        UnitState[] members = units.Where(unit => !unit.Captain)
            .OrderByDescending(unit => rules.FormationScore(unit.Element)).ThenBy(unit => unit.Role).ThenBy(unit => unit.Id).ToArray();
        var slots = new List<Vector2>();
        for (int ring = 1, left = members.Length; left > 0; ring++)
        {
            int placed = Math.Min((int)Math.Floor(2 * Math.PI * ring), left);
            for (int index = 0; index < placed; index++)
            {
                double angle = 2 * Math.PI * index / placed, radius = ring * (double)rules.SlotSpacing;
                slots.Add(new Vector2(Snap(Math.Sin(angle) * radius), Snap(Math.Cos(angle) * radius)));
            }
            left -= placed;
        }
        Vector2[] ordered = slots.OrderByDescending(slot => slot.Y).ThenBy(slot => Math.Abs(slot.X)).ThenBy(slot => slot.X).ToArray();
        var byUnit = members.Select((unit, index) => (unit, slot: ordered[index])).ToDictionary(pair => pair.unit, pair => pair.slot);
        return units.Select(unit => unit.Captain ? Vector2.Zero : byUnit[unit]).ToArray();
    }

    private static void AssertNear(IEnumerable<Vector2> expected, IEnumerable<Vector2> actual)
    {
        Vector2[] left = expected.ToArray(), right = actual.ToArray();
        Assert.Equal(left.Length, right.Length);
        for (int index = 0; index < left.Length; index++)
            Assert.True(Vector2.Distance(left[index], right[index]) < .001f, $"{index}: {left[index]} != {right[index]}");
    }

    private static void AdvanceSafely(SimulationWorld world, int ticks, bool continuous = false)
    {
        var state = State(world);
        float step = state.Rules.LegionSpeed * (float)state.Rules.DeltaTime;
        for (int i = 0; i < ticks; i++)
        {
            Vector2 before = world.GetView(1).Squads[0].Position;
            world.Step();
            SquadView squad = world.GetView(1).Squads[0];
            Vector2 delta = squad.Position - before;
            Assert.InRange(delta.Length(), continuous && squad.Order == SquadOrderKind.MoveTo ? step * .9f : 0, step + .001f);
            foreach (var building in state.Buildings.Where(building => building.BlocksMovement))
            {
                float fraction = delta == Vector2.Zero ? 0 : Math.Clamp(Vector2.Dot(building.Position - before, delta) / delta.LengthSquared(), 0, 1);
                Assert.True(Vector2.Distance(before + delta * fraction, building.Position) >= building.Radius - .001f);
            }
        }
    }
}

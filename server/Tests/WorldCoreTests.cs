using System.Numerics;
using ElementalLegion.Shared.Sim;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>명령·이동·충돌·시야와 공간 탐색의 경계를 확인한다.</summary>
public sealed class WorldCoreTests
{
    internal static WorldSetup Setup(string main = "water", int cores = 100, int level = 4)
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, main, new Vector2(200, 200), new Vector2(50, 50), level, cores, true, true));
        return setup;
    }

    [Fact]
    public void DiagonalInputIsNormalizedAndInvalidInputChangesNothing()
    {
        var setup = Setup();
        setup.Units.Add(new UnitSpawn(1, "water", setup.Players[0].LegionPosition));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.Move(1, new Vector2(float.NaN, 0))));
        Assert.Equal(CommandAdmission.UnknownPlayer, world.TryEnqueue(9, SimCommand.Move(1, Vector2.One)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(1, Vector2.One)));
        Assert.Equal(CommandAdmission.StaleSequence, world.TryEnqueue(1, SimCommand.Move(1, Vector2.UnitX)));
        world.Step();
        Assert.Equal(0.35f, Vector2.Distance(new Vector2(50, 50), world.GetView(1).LegionPosition), 4);
    }

    [Fact]
    public void SmallDirectionKeepsFixedSpeedAndFormationSpacing()
    {
        var setup = Setup();
        setup.Units.Add(CombatTests.Unit(1, "water", 50, garrison: false));
        setup.Units.Add(CombatTests.Unit(1, "water", 50, garrison: false));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(1, new Vector2(0.1f, 0))));
        world.Step();
        Assert.Equal(0.35f, Vector2.Distance(new Vector2(50, 50), world.GetView(1).LegionPosition), 4);
        world.TryEnqueue(1, SimCommand.Move(2, Vector2.Zero));
        for (int tick = 0; tick < 10; tick++) world.Step();
        Assert.Equal(1.5f, Vector2.Distance(world.GetView(1).Units[0].Position, world.GetView(1).Units[1].Position), 4);
    }

    [Theory]
    [InlineData(2.5f, 1)]
    [InlineData(7, 1)]
    [InlineData(8, 1.6)]
    public void FormationReturnSpeedsUpAtTheCatchUpDistance(float gap, float multiplier)
    {
        var rules = GameRulesTests.Rules();
        var setup = Setup();
        // 대장(1번)은 분대 중심에 고정되므로 진형 복귀는 일반 원소(2번)로 확인한다.
        setup.Units.Add(new UnitSpawn(1, "water", setup.Players[0].LegionPosition));
        setup.Units.Add(new UnitSpawn(1, "water", setup.Players[0].LegionPosition));
        var world = new SimulationWorld(rules, setup, 1);
        world.Step();
        UnitState member = RuleTestSupport.State(world).UnitById[2];
        for (int tick = 0; tick < rules.TickRate && member.Position != member.Home; tick++) world.Step();
        // 복귀 가속은 분대 중심(대장)과의 거리로 판단한다.
        Vector2 start = world.GetView(1).LegionPosition - Vector2.UnitX * gap;
        member.Position = start;

        float remaining = Vector2.Distance(start, member.Home);
        world.Step();

        // 2026-12-11 피드백: 서 있는 분대의 진형 칸은 남은 거리 × follow.response로 따라가고, 최소 settleMinimum배,
        // 최대 speedMultiplier배(원소마다 고정 편차 FollowFactor)다. 따라잡기 거리 밖에서는 적어도 따라잡기 속도를 낸다.
        float moved = Vector2.Distance(start, member.Position);
        float unitStep = rules.LegionSpeed * (float)rules.DeltaTime;
        float factor = MovementSystem.FollowFactor(rules, member);
        float follow = Math.Min(unitStep * rules.FollowSpeedMultiplier * factor,
            Math.Max(unitStep * rules.FollowSettleMinimum, remaining * rules.FollowResponse * (float)rules.DeltaTime * factor));
        // multiplier가 1이면 따라잡기 거리 안이라 따라잡기 최소 속도가 없다.
        float catchUp = multiplier > 1 ? unitStep * multiplier : 0;
        Assert.Equal(Math.Max(catchUp, follow), moved, 4);
    }

    [Fact]
    public void CatchUpContinuesUntilTheUnitReachesTheMovingFormation()
    {
        var rules = GameRulesTests.Rules();
        var setup = Setup();
        Vector2 start = setup.Players[0].LegionPosition - Vector2.UnitX * 12;
        setup.Units.Add(new UnitSpawn(1, "water", start));
        var world = new SimulationWorld(rules, setup, 1);
        world.TryEnqueue(1, SimCommand.Move(1, Vector2.UnitX));

        var view = world.GetView(1);
        for (int tick = 0; tick < rules.TickRate * 4; tick++) world.Step();

        Assert.Equal(view.LegionPosition, Assert.Single(view.Units).Position);
    }

    [Theory]
    [InlineData("earth")]
    [InlineData("crystal")]
    [InlineData("water")]
    public void MovementInputOverridesUnitPursuitAndStoppingResumesIt(string element)
    {
        var rules = GameRulesTests.Rules();
        float range = rules.Elements[rules.ElementIndex(element)].Range;
        // 대장은 추격하지 않고 분대 중심에 고정되므로, 공격하지 않는 생명을 대장으로 두고 2번 원소의 추격을 본다.
        var setup = CombatTests.Battle(CombatTests.Unit(1, "life", 50, garrison: false), CombatTests.Unit(1, element, 50, garrison: false),
            CombatTests.Unit(2, "earth", 50 + range + 3));
        var world = new SimulationWorld(rules, setup, 1);
        world.Step();

        float startX = CombatTests.Find(world, 2).Position.X;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(1, Vector2.UnitY)));
        for (int tick = 0; tick < 3; tick++)
        {
            world.Step();
            // 이동 입력 중에는 추격하지 않고 진형을 따라간다.
            // 진형 칸(대장에서 한 칸)보다 적 쪽으로 나가지 않는다.
            Assert.InRange(CombatTests.Find(world, 2).Position.X, startX - rules.SlotSpacing * 2, world.GetView(1).LegionPosition.X + rules.SlotSpacing + 0.001f);
        }

        Vector2 before = CombatTests.Find(world, 2).Position;
        Vector2 legion = world.GetView(1).LegionPosition;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(2, Vector2.Zero)));
        world.Step();
        Assert.True(CombatTests.Find(world, 2).Position.X > before.X);
        Assert.Equal(legion, world.GetView(1).LegionPosition);
    }

    [Theory]
    [InlineData("earth")]
    [InlineData("water")]
    public void MovingUnitsAttackInRangeWithoutStoppingOrResettingTheirCooldown(string element)
    {
        var rules = GameRulesTests.Rules();
        float range = rules.Elements[rules.ElementIndex(element)].Range;
        var setup = CombatTests.Battle(CombatTests.Unit(1, element, 50, garrison: false),
            CombatTests.Unit(2, "earth", 50 + range / 2));
        var world = new SimulationWorld(rules, setup, 1);
        world.TryEnqueue(1, SimCommand.Move(1, Vector2.UnitY));

        for (int tick = 0; tick < 3; tick++)
        {
            world.Step();
            var view = world.GetView(1);
            Assert.Equal(view.LegionPosition, CombatTests.Find(world, 1).Position);
            Assert.Equal(tick == 0 ? 1 : 0, view.Events.Count(item =>
                item.Kind == SimEventKind.Attack && item.SourceId == 1 && item.TargetId == 2));
        }
    }

    [Fact]
    public void MovementInputOverridesBuildingPursuitAndStoppingResumesIt()
    {
        var rules = GameRulesTests.Rules();
        var setup = Setup();
        var center = setup.Players[0].LegionPosition;
        float range = rules.Elements[rules.ElementIndex("water")].Range;
        var enemyBase = center + Vector2.UnitX * (rules.BaseRadius + range + 3);
        setup.Players.Add(new PlayerSpawn(2, "earth", enemyBase, enemyBase));
        // 생명 대장은 분대 중심에 고정되고, 물(2번)이 건물을 추격한다.
        setup.Units.Add(new UnitSpawn(1, "life", center));
        setup.Units.Add(new UnitSpawn(1, "water", center));
        var world = new SimulationWorld(rules, setup, 1);
        world.Step();
        float startX = CombatTests.Find(world, 2).Position.X;
        world.TryEnqueue(1, SimCommand.Move(1, Vector2.UnitY));

        for (int tick = 0; tick < 3; tick++)
        {
            world.Step();
            // 진형 칸(대장에서 한 칸)보다 적 쪽으로 나가지 않는다.
            Assert.InRange(CombatTests.Find(world, 2).Position.X, startX - rules.SlotSpacing * 2, world.GetView(1).LegionPosition.X + rules.SlotSpacing + 0.001f);
        }

        Vector2 before = CombatTests.Find(world, 2).Position;
        world.TryEnqueue(1, SimCommand.Move(2, Vector2.Zero));
        world.Step();
        Assert.True(CombatTests.Find(world, 2).Position.X > before.X);
    }

    [Fact]
    public void MovingUnitsKeepAttackingBuildingsInRange()
    {
        var rules = GameRulesTests.Rules();
        var setup = Setup();
        var center = setup.Players[0].LegionPosition;
        float range = rules.Elements[rules.ElementIndex("water")].Range;
        var enemyBase = center + Vector2.UnitX * (rules.BaseRadius + range / 2);
        setup.Players.Add(new PlayerSpawn(2, "earth", enemyBase, enemyBase));
        setup.Units.Add(new UnitSpawn(1, "water", center));
        var world = new SimulationWorld(rules, setup, 1);
        world.TryEnqueue(1, SimCommand.Move(1, Vector2.UnitY));

        for (int tick = 0; tick < 3; tick++)
        {
            world.Step();
            var view = world.GetView(1);
            Assert.Equal(view.LegionPosition, Assert.Single(view.Units).Position);
            Assert.Equal(tick == 0 ? 1 : 0, view.Events.Count(item =>
                item.Kind == SimEventKind.Attack && item.OwnerId == 1 && item.TargetKind == ObservedEntityKind.Building));
        }
    }

    [Fact]
    public void StationaryReservesSpreadOutWithoutJoiningTheLegion()
    {
        var rules = GameRulesTests.Rules();
        var setup = Setup();
        var spawn = new Vector2(200, 200 + rules.BaseRadius + rules.SlotSpacing);
        for (int index = 0; index < 3; index++)
            setup.Units.Add(new UnitSpawn(1, "water", spawn, garrison: true));
        var world = new SimulationWorld(rules, setup, 1);

        for (int tick = 0; tick < rules.TickRate; tick++) world.Step();

        var view = world.GetView(1);
        Assert.Equal(3, view.GarrisonCount);
        Assert.False(view.IsRallying);
        for (int left = 0; left < view.Units.Count; left++)
            for (int right = left + 1; right < view.Units.Count; right++)
                Assert.True(Vector2.Distance(view.Units[left].Position, view.Units[right].Position) >= rules.MinimumSeparation - 0.01f);
    }


    [Theory]
    [InlineData(float.Epsilon)]
    [InlineData(float.MaxValue)]
    public void ExtremeFiniteDirectionNormalizesWithoutUnderflowOrOverflow(float magnitude)
    {
        var setup = Setup();
        setup.Units.Add(new UnitSpawn(1, "water", setup.Players[0].LegionPosition));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.TryEnqueue(1, SimCommand.Move(1, new Vector2(magnitude, 0)));
        world.Step();
        Assert.Equal(50.35f, world.GetView(1).LegionPosition.X, 4);
    }

    [Fact]
    public void BuildingsStopSweptMovementAndMapEdgesClamp()
    {
        var setup = Setup();
        setup.Players.Clear();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(60, 50), new Vector2(50, 50)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(50, 50)));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.TryEnqueue(1, SimCommand.Move(1, Vector2.UnitX));
        for (int i = 0; i < 100; i++) world.Step();
        Assert.InRange(world.GetView(1).LegionPosition.X, 53.99f, 54.001f);
        world.TryEnqueue(1, SimCommand.Move(2, -Vector2.One));
        for (int i = 0; i < 400; i++) world.Step();
        Assert.Equal(Vector2.Zero, world.GetView(1).LegionPosition);
    }

    [Theory]
    [InlineData(false, false, 0)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 0)]
    [InlineData(false, false, 2)]
    public void UnitsWalkAroundABuildingToReachTheLegion(bool garrison, bool atMapEdge, int angle)
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        var building = new Vector2(1400, atMapEdge ? 2 : 1400);
        float radians = angle * MathF.PI / 180;
        var direction = new Vector2(MathF.Cos(radians), MathF.Sin(radians));
        var axis = atMapEdge ? new Vector2(building.X, 0.5f) : building;
        var center = axis + direction * (rules.BaseRadius + 12);
        var previous = axis - direction * (rules.BaseRadius + 4);
        setup.Players.Add(new PlayerSpawn(1, "water", building, center));
        // 1번 분대 대장은 군단 중심에 두고, 건물 반대편의 원소(수비대면 4번 분대 대장 다음 원소)가 걸어온다.
        setup.Units.Add(new UnitSpawn(1, "water", center));
        if (garrison) setup.Units.Add(new UnitSpawn(1, "water", building + Vector2.UnitY * (rules.BaseRadius + 2), garrison: true));
        setup.Units.Add(new UnitSpawn(1, "water", previous, garrison: garrison));
        int walker = garrison ? 3 : 2;
        var world = new SimulationWorld(rules, setup, 1);
        // 4번 분대 대장도 집결 대상이므로 걸어올 원소 1기만 보낸다.
        if (garrison) world.TryEnqueue(1, SimCommand.Rally(1, 1, 1));

        // 집결 중(증원)에는 집결 속도, 분대에 합류한 뒤에는 그 원소의 진형 칸 추종 상한(따라잡기 이상)까지 빨라질 수 있다.
        float unitStep = rules.LegionSpeed * (float)rules.DeltaTime;
        float rallyStep = unitStep * rules.RallySpeedMultiplier;
        float followStep = unitStep * Math.Max(rules.CatchUpSpeedMultiplier,
            rules.FollowSpeedMultiplier * MovementSystem.FollowFactor(rules, RuleTestSupport.State(world).UnitById[walker]));
        for (int tick = 0; tick < rules.TickRate * 8; tick++)
        {
            bool rallying = RuleTestSupport.State(world).UnitById[walker].IsReinforcing;
            world.Step();
            UnitState walking = RuleTestSupport.State(world).UnitById[walker];
            Vector2 position = walking.Position;
            Vector2 delta = position - previous;
            float fraction = delta == Vector2.Zero ? 0 : Math.Clamp(Vector2.Dot(building - previous, delta) / delta.LengthSquared(), 0, 1);
            Assert.True(Vector2.Distance(previous + delta * fraction, building) >= rules.BaseRadius - 0.001f);
            Assert.InRange(delta.Length(), 0, (rallying && walking.IsReinforcing ? rallyStep : Math.Max(rallyStep, followStep)) + 0.001f);
            previous = position;
        }
        var unit = CombatTests.Find(world, walker);
        Assert.False(unit.Garrison);
        // 대장 옆 진형 칸(한 칸 간격)에 선다.
        Assert.InRange(Vector2.Distance(center, unit.Position), rules.MinimumSeparation - 0.01f, rules.SlotSpacing + 0.01f);
    }

    [Fact]
    public void FormationUsesASlotOutsideTheWallUntilItsOriginalSlotClears()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        var building = new Vector2(200, 200);
        var center = building + new Vector2(rules.BaseRadius + rules.SlotSpacing / 2, 0);
        setup.Players.Add(new PlayerSpawn(1, "water", building, center));
        // 1번 분대 대장은 군단 중심(벽에서 반 칸)에 두고, 벽 너머의 원소(2번)가 벽 바깥 칸을 쓰는지 본다.
        // 대장은 밀리지 않으므로 벽과 대장 사이에 원소가 끼지 않도록 반 칸을 띄운다.
        setup.Units.Add(new UnitSpawn(1, "water", center));
        setup.Units.Add(new UnitSpawn(1, "water", building - new Vector2(rules.BaseRadius + 1, 0)));
        setup.Units.Add(new UnitSpawn(1, "water", center + Vector2.UnitX * rules.SlotSpacing / 2));
        var world = new SimulationWorld(rules, setup, 1);
        for (int tick = 0; tick < rules.TickRate * 8; tick++) world.Step();
        var view = world.GetView(1);
        Assert.True(view.Units[1].Position.X >= building.X);
        Assert.InRange(Vector2.Distance(view.Units[1].Position, building), rules.BaseRadius - 0.001f, rules.BaseRadius + rules.SlotSpacing * 2);
        for (int left = 0; left < 3; left++)
            for (int right = left + 1; right < 3; right++)
                Assert.True(Vector2.Distance(view.Units[left].Position, view.Units[right].Position) >= rules.MinimumSeparation - 0.01f);

        world.TryEnqueue(1, SimCommand.Move(1, Vector2.UnitY));
        for (int tick = 0; tick < rules.TickRate * 2; tick++) world.Step();
        world.TryEnqueue(1, SimCommand.Move(2, Vector2.Zero));
        for (int tick = 0; tick < rules.TickRate; tick++) world.Step();
        // 벽에서 벗어나면 원래 진형 칸(대장 옆)으로 돌아온다.
        Assert.InRange(Vector2.Distance(view.LegionPosition, view.Units[1].Position), rules.MinimumSeparation - 0.01f, rules.SlotSpacing * 1.5f + 0.01f);
    }

    [Fact]
    public void RateLimitAndBoundedQueueApplyToBotsToo()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, Setup(), 1);
        for (ulong i = 1; i <= (ulong)rules.CommandRateLimit; i++)
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(i, Vector2.Zero)));
        Assert.Equal(CommandAdmission.RateLimited, world.TryEnqueue(1, SimCommand.Move(99, Vector2.Zero)));
        for (int i = 0; i < rules.TickRate; i++) world.Step();
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(100, Vector2.Zero)));
    }

    [Fact]
    public void CommandBudgetsRemainBoundedAndIndependentAcrossHostMigration()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, Setup(), 1);
        ulong sequence = 0;
        for (int index = 0; index < rules.CommandRateLimit; index++)
        {
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(++sequence, Vector2.UnitX)));
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Focus(++sequence, 1)));
        }
        var restored = SimulationWorld.RestoreMigrationState(rules, world.CaptureMigrationState());
        Assert.Equal(CommandAdmission.StaleSequence, restored.TryEnqueue(1, SimCommand.QuickTransfer(sequence, 4, 1)));
        Assert.Equal(CommandAdmission.RateLimited, restored.TryEnqueue(1, SimCommand.MoveTo(sequence + 1, 1, new Vector2(100))));
        Assert.Equal(CommandAdmission.RateLimited, restored.TryEnqueue(1, SimCommand.QuickTransfer(sequence + 1, 4, 1)));
        for (int tick = 0; tick < rules.TickRate; tick++) restored.Step();
        Assert.Equal(CommandAdmission.Accepted, restored.TryEnqueue(1, SimCommand.Move(++sequence, Vector2.UnitX)));
        Assert.Equal(CommandAdmission.Accepted, restored.TryEnqueue(1, SimCommand.QuickTransfer(++sequence, 4, 1)));
    }

    [Fact]
    public void VisionUsesExactRadiusAcrossCellBoundariesAndOwnUnitsRemainKnown()
    {
        var setup = Setup();
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(50, 50)));
        setup.Units.Add(new UnitSpawn(-1, "earth", new Vector2(75, 50)));
        setup.Units.Add(new UnitSpawn(-1, "earth", new Vector2(75.01f, 50)));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        Assert.Equal(2, world.GetView(1).Units.Count);
        Assert.DoesNotContain(world.GetView(1).Units, unit => unit.Position.X > 75);
        Assert.Throws<ArgumentException>(() => world.GetView(999));
    }

    [Fact]
    public void NearestQueryMatchesFullScanAcrossCellBoundaries()
    {
        var random = new Random(17);
        var rules = GameRulesTests.Rules();
        for (int sample = 0; sample < 24; sample++)
        {
            float x = sample % 2 == 0 ? 49.99f : 50.01f;
            Vector2 source = new(x, 50);
            var setup = CombatTests.Battle(CombatTests.Unit(1, "water", x));
            for (int candidate = 0; candidate < 40; candidate++)
            {
                Vector2 point = source + new Vector2((float)(random.NextDouble() * 10 - 5), (float)(random.NextDouble() * 10 - 5));
                setup.Units.Add(new UnitSpawn(2, "life", point));
            }
            var world = new SimulationWorld(rules, setup, 1);
            world.Step();
            // 사거리 안 적 대장이 있으면 대장을 먼저 노리고, 없으면 가장 가까운(같으면 ID가 작은) 적을 노린다.
            float range = rules.Elements[rules.ElementIndex("water")].Range;
            var enemies = world.GetView(1).Units.Where(unit => unit.OwnerId == 2).ToArray();
            var captain = enemies.FirstOrDefault(unit => unit.Captain && Vector2.DistanceSquared(source, unit.Position) <= range * range);
            int expected = captain.Id != 0 ? captain.Id : enemies
                .OrderBy(unit => Vector2.DistanceSquared(source, unit.Position)).ThenBy(unit => unit.Id).First().Id;
            Assert.Equal(expected, Assert.Single(world.GetView(1).Events, item => item.Kind == SimEventKind.Attack && item.OwnerId == 1).TargetId);
        }
    }

    [Fact]
    public void SetupRejectsUnknownOwnersBadPositionsAndExcessPopulation()
    {
        var setup = Setup();
        setup.Units.Add(new UnitSpawn(999, "water", Vector2.One));
        Assert.Throws<ArgumentException>(() => new SimulationWorld(GameRulesTests.Rules(), setup, 1));
        setup.Units.Clear();
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(float.PositiveInfinity, 0)));
        Assert.Throws<ArgumentException>(() => new SimulationWorld(GameRulesTests.Rules(), setup, 1));
        setup.Units.Clear();
        for (int i = 0; i <= GameRulesTests.Rules().PopulationCap(4); i++) setup.Units.Add(new UnitSpawn(1, "water", new Vector2(50, 50)));
        Assert.Throws<ArgumentException>(() => new SimulationWorld(GameRulesTests.Rules(), setup, 1));
    }
}

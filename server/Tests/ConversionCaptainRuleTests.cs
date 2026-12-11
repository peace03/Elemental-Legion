using System.Linq;
using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>
/// 전향 중심 규칙(대장·전향 가능·중립화·대장 우선 공격·양성 목록·분열)의 서버 판정을 검사한다.
/// 수치는 모두 gamedata.json의 규칙 값에서 가져온다.
/// </summary>
public sealed class ConversionCaptainRuleTests
{
    private static void Kill(SimulationWorld world, int unitId)
    {
        UnitState unit = RuleTestSupport.State(world).UnitById[unitId];
        unit.Health = 0;
        unit.Dead = true;
    }

    [Fact]
    public void FirstUnitBecomesCaptainWithScaledHealthAndItsDeathCollapsesTheSquad()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(300), new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(101.5f, 100)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 101.5f)));
        var world = new SimulationWorld(rules, setup, 1);
        WorldView view = world.GetView(1);
        UnitView captain = Assert.Single(view.Units, unit => unit.Captain);
        Assert.Equal(1, captain.Id);
        Assert.Equal(rules.Elements[rules.ElementIndex("water")].Hp * rules.CaptainHealthMultiplier, captain.MaxHealth);
        Assert.Equal(captain.Position, view.Squads[0].Position);
        int population = view.Population;

        Kill(world, 1);
        world.Step();
        SimEvent fallen = Assert.Single(view.Events, item => item.Kind == SimEventKind.CaptainFallen);
        Assert.Equal(1, fallen.Detail);
        Assert.Equal(2f, fallen.Amount);
        Assert.Equal(population - 3, view.Population);
        Assert.Equal(0, view.Squads[0].JoinedCount);
        WorldState state = RuleTestSupport.State(world);
        Assert.All(state.Units.Where(unit => unit.Health > 0), unit => Assert.True(unit.Dormant && unit.OwnerId == -1 && !unit.Captain));

        // 대장이 없는 분대는 중심점이 없어 이동 명령에 움직이지 않는다.
        Vector2 center = view.Squads[0].Position;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(1, Vector2.UnitX)));
        for (int tick = 0; tick < 10; tick++) world.Step();
        Assert.Equal(center, view.Squads[0].Position);
    }

    [Fact]
    public void ConvertibleUnitsJoinTheFirstToucherExtendItsRosterAndOthersNeutralizeAfterTheTimeout()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(300), new Vector2(100)));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(600), new Vector2(103, 100), cores: 100, natureForge: true));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1, "fire", new Vector2(101.5f, 100)));
        setup.Units.Add(new UnitSpawn(1, "earth", new Vector2(100, 96)));
        // 2번 진영 생명(회복 원소라 공격하지 않음)이 불 원소에 접촉 반경 안에서 닿는다.
        setup.Units.Add(new UnitSpawn(2, "life", new Vector2(103, 100)));
        var world = new SimulationWorld(rules, setup, 1);
        WorldView taker = world.GetView(2);
        int fire = rules.ElementIndex("fire");
        Assert.False(taker.InRoster(fire));
        // 서로 공격하기 전에 1번 진영 대장을 쓰러뜨려 분대를 전향 가능 상태로 만든다.
        Kill(world, 1);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.Train(1, "fire")));
        world.Step();
        Assert.Contains(taker.Events, item => item.Kind == SimEventKind.CommandRejected && item.Sequence == 1 &&
            item.Detail == (int)CommandFailure.NotInRoster);
        for (int tick = 0; tick < 3 && CombatTests.Find(world, 2, observer: 2).OwnerId != 2; tick++) world.Step();
        UnitView converted = CombatTests.Find(world, 2, observer: 2);
        Assert.Equal(2, converted.OwnerId);
        Assert.Equal(fire, converted.Element);
        Assert.True(taker.InRoster(fire));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.Train(2, "fire")));
        world.Step();
        Assert.Contains(taker.TrainingLanes, lane => lane.Element == fire);

        // 아무도 닿지 않은 흙은 전향 가능 시간이 지나면 고정 중립이 된다.
        WorldState state = RuleTestSupport.State(world);
        UnitState earth = state.UnitById[3];
        Assert.True(earth.Dormant);
        long neutralAt = earth.DormantEndTick;
        while (state.Tick < neutralAt) world.Step();
        world.Step();
        Assert.False(earth.Dormant);
        Assert.Equal(-1, earth.OwnerId);
        Assert.True(earth.WasNeutral);
    }

    [Theory]
    // 근접(불)만 사거리 안 대장을 먼저 친다. 원거리(물)는 더 가까운 일반 원소를 친다.
    [InlineData("fire", 51.9f, 2)]
    [InlineData("water", 54f, 3)]
    public void OnlyMeleeAutoAttackPrefersAnEnemyCaptainInRangeOverANearerMember(string attacker, float captainX, int expectedTarget)
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, attacker, new Vector2(300), new Vector2(50)));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(600), new Vector2(captainX, 50)));
        setup.Units.Add(new UnitSpawn(1, attacker, new Vector2(50)));
        setup.Units.Add(new UnitSpawn(2, "earth", new Vector2(captainX, 50)));
        setup.Units.Add(new UnitSpawn(2, "earth", new Vector2(51.2f, 50)));
        var world = new SimulationWorld(rules, setup, 1);
        WorldView view = world.GetView(1);
        SimEvent? attack = null;
        for (int tick = 0; tick < 5 * rules.TickRate && attack == null; tick++)
        {
            world.Step();
            foreach (SimEvent item in view.Events)
                if (item.Kind == SimEventKind.Attack && item.SourceId == 1) { attack = item; break; }
        }
        Assert.NotNull(attack);
        Assert.Equal(expectedTarget, attack.Value.TargetId);
    }

    [Fact]
    public void SplitUnlocksWhenALargeSquadLosesItsCaptainArmsWithATrainedUnitAndThenCoolsDown()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(300), new Vector2(100), baseLevel: 4, cores: 1000, natureForge: true));
        int size = rules.SplitUnlockSquadSize;
        int columns = (int)System.Math.Ceiling(System.Math.Sqrt(size));
        for (int index = 0; index < size; index++)
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100 + index % columns * rules.SlotSpacing, 100 + index / columns * rules.SlotSpacing)));
        // 4번 분대: 대장과 일반 원소 둘. 분열은 대장을 뺀 원소의 절반이 돌진한다.
        for (int index = 0; index < 3; index++)
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(300 + index * rules.SlotSpacing, 312), garrison: true));
        var world = new SimulationWorld(rules, setup, 1);
        WorldView view = world.GetView(1);
        Assert.False(view.SplitUnlocked);
        world.Step();

        Kill(world, 1);
        world.Step();
        Assert.Contains(view.Events, item => item.Kind == SimEventKind.SplitUnlocked);
        Assert.True(view.SplitUnlocked);
        Assert.False(view.SplitArmed);
        Vector2 target = view.Squads[3].Position + new Vector2(20, 0);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Split(1, 4, target)));
        world.Step();
        Assert.Contains(view.Events, item => item.Kind == SimEventKind.CommandRejected && item.Sequence == 1 &&
            item.Detail == (int)CommandFailure.SplitUnavailable);

        // 해금 뒤 양성소에서 나온 원소가 분대에 배치되면 무장된다.
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(2, "water", 1, 4)));
        for (int tick = 0; tick < 60 * rules.TickRate && !view.SplitArmed; tick++) world.Step();
        Assert.True(view.SplitArmed);

        int members = view.Units.Count(unit => unit.OwnerId == 1 && unit.SquadId == 4 && !unit.Captain && !unit.IsReinforcing);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Split(3, 4, target)));
        world.Step();
        SimEvent dash = Assert.Single(view.Events, item => item.Kind == SimEventKind.SplitDash);
        Assert.Equal(members / 2, (int)dash.Amount);
        Assert.Equal(4, dash.Detail);
        Assert.Equal(members / 2, RuleTestSupport.State(world).Units.Count(unit => unit.OwnerId == 1 && unit.DashEndTick > 0));
        // 분열 결과(돌진 이벤트·명령 적용)는 소유자 프레임으로 그대로 복제되어야 한다.
        AssertRoundTrip(rules, view, view.Events.ToArray(), SimEventKind.SplitDash);

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Split(4, 4, target)));
        world.Step();
        Assert.Contains(view.Events, item => item.Kind == SimEventKind.CommandRejected && item.Sequence == 4 &&
            item.Detail == (int)CommandFailure.SplitUnavailable);
    }

    [Fact]
    public void CaptainAndConversionEventsSurviveTheGameplayCodec()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        world.Step();
        WorldView view = world.GetView(1);
        var events = new[]
        {
            new SimEvent(SimEventKind.CaptainFallen, 1, 0, 0, view.BasePosition, 3, detail: 2),
            new SimEvent(SimEventKind.SplitUnlocked, 1, 0, 0, view.BasePosition),
            new SimEvent(SimEventKind.Neutralized, -1, 0, 5, view.BasePosition, element: 0, entityId: 5),
            new SimEvent(SimEventKind.SplitDash, 1, 1, 0, view.BasePosition, 2, detail: 1, element: 0,
                sourcePosition: view.BasePosition + Vector2.UnitX, hasSourcePosition: true),
            new SimEvent(SimEventKind.CommandApplied, 1, 0, 0, view.BasePosition, detail: (int)CommandKind.Split, sequence: 9),
        };
        AssertRoundTrip(rules, view, events, SimEventKind.CaptainFallen, SimEventKind.SplitUnlocked, SimEventKind.Neutralized, SimEventKind.SplitDash);
    }

    private static void AssertRoundTrip(GameRules rules, WorldView view, SimEvent[] events, params SimEventKind[] expected)
    {
        var network = events.Select((item, index) => new NetworkEvent((ulong)index + 1, view.Tick, item)).ToArray();
        var body = new NetDataWriter();
        GameplayCodec.WriteBody(body, view, network, network.Length);
        var frame = new GameplayFrame(rules);
        Assert.True(GameplayCodec.ReadBody(new NetDataReader(body.CopyData()), rules, frame, view.Tick, view.PlayerId, 1));
        SimEvent[] read = frame.Events.ToArray().Select(item => item.Data).ToArray();
        Assert.Equal(events.Length, read.Length);
        foreach (SimEventKind kind in expected)
        {
            SimEvent sent = events.First(item => item.Kind == kind), received = read.First(item => item.Kind == kind);
            Assert.Equal(sent.OwnerId, received.OwnerId);
            Assert.Equal(sent.Detail, received.Detail);
            Assert.Equal(sent.Amount, received.Amount);
            Assert.Equal(sent.HasSourcePosition, received.HasSourcePosition);
        }
    }

    [Fact]
    public void MainNatureElementTrainsAtTheConfiguredDiscount()
    {
        var rules = GameRulesTests.Rules();
        int water = rules.ElementIndex("water"), fire = rules.ElementIndex("fire");
        Assert.True(rules.TrainingCost(water, water) < rules.TrainingCost(water, fire));
        Assert.Equal((int)(rules.TrainingCost(water, fire) * (1 - rules.MainDiscount)), rules.TrainingCost(water, water));
    }
}

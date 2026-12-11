using System;
using System.Linq;
using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>
/// 2026-12-11 전향 규칙 개편 2차 플레이 테스트 피드백 재현과 회귀 검사.
/// 2: 이동 중 대형 유지(자리 추종), 5: 접촉 전향은 닿은 원소만, 6: 좁은 건물 틈을 지나 분대를 따라옴.
/// </summary>
public sealed class PlaytestFeedbackRound2Tests
{
    private static readonly string[] Mix = { "earth", "ice", "fire", "smoke", "water", "wind", "lightning" };

    private static GameRules Rules(Action<JObject>? change = null)
    {
        JObject data = GameRulesTests.Data().Root;
        change?.Invoke(data);
        return new GameRules(new GameDataDocument(data.ToString()));
    }

    /// <summary>대장 1기와 일반 원소 members기의 1분대를 만들고 진형이 자리 잡을 때까지 5초 돌린다.</summary>
    private static (SimulationWorld World, WorldState State) Squad(int members, Vector2 center, GameRules? rules = null,
        Action<WorldState>? build = null)
    {
        rules ??= Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(40, 40), center, baseLevel: 5));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(560, 560), new Vector2(560, 540)));
        setup.Units.Add(new UnitSpawn(1, "earth", center));
        setup.Units.Add(new UnitSpawn(2, "life", new Vector2(560, 540)));
        for (int index = 0; index < members; index++)
            setup.Units.Add(new UnitSpawn(1, Mix[index % Mix.Length], center + new Vector2(index % 6 - 3, index / 6 + 1) * 1.5f));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = RuleTestSupport.State(world);
        build?.Invoke(state);
        for (int tick = 0; tick < 5 * rules.TickRate; tick++) world.Step();
        return (world, state);
    }

    private static UnitState[] Members(WorldState state) =>
        state.Units.Where(unit => unit.OwnerId == 1 && unit.SquadId == 1 && !unit.Captain && !unit.IsReinforcing).ToArray();

    /// <summary>자리(진형 슬롯)와 실제 위치 사이 평균 거리, 그리고 진행 방향으로 대장보다 앞선 원소 수다.</summary>
    private static (float Mean, int Ahead) SlotError(WorldState state, Vector2 travel)
    {
        SquadState squad = state.PlayerById[1].Squads[0];
        Vector2 right = new Vector2(squad.Heading.Y, -squad.Heading.X);
        UnitState captain = state.UnitById[squad.CaptainId];
        UnitState[] members = Members(state);
        float sum = 0; int ahead = 0;
        foreach (UnitState unit in members)
        {
            sum += Vector2.Distance(squad.Position + right * unit.Slot.X + squad.Heading * unit.Slot.Y, unit.Position);
            if (Vector2.Dot(unit.Position - captain.Position, travel) > 0.75f) ahead++;
        }
        return (sum / members.Length, ahead);
    }

    // ── 피드백 2: 이동 키로 움직일 때 대형 유지 ──

    /// <summary>
    /// 재현(수정 전 측정): 옆으로 이동 키를 누르면 원소가 분대 속도로만 자리를 쫓아 자리와 평균 3.2m 벌어지고
    /// 앞 칸 원소 11기 중 0~2기만 대장 앞에 섰다(대장이 맨 앞). 수정 후 1초 안에 자리에 붙어 앞 칸 원소가 모두 대장 앞에 선다.
    /// </summary>
    [Fact]
    public void SteeringSidewaysKeepsTheFormationWithFrontUnitsAheadOfTheCaptain()
    {
        var (world, state) = Squad(30, new Vector2(300, 300));
        Vector2 travel = new Vector2(1, 0);
        int front = Members(state).Count(unit => unit.Slot.Y > 0.75f);
        Assert.True(front >= 10);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(1, 1, travel)));
        for (int tick = 0; tick < 1.5 * state.Rules.TickRate; tick++) world.Step();
        var (mean, ahead) = SlotError(state, travel);
        // 남는 차이는 의도한 좌우 흔들림(진폭 0.2m)뿐이다.
        Assert.True(mean <= state.Rules.FollowSwayAmplitude + 0.05f, $"평균 자리 오차 {mean}");
        Assert.Equal(front, ahead);
    }

    /// <summary>재현(수정 전): 반대로 돌면 4초 뒤에도 평균 5.4m 벌어지고 앞 칸 원소가 하나도 대장 앞에 서지 못했다.</summary>
    [Fact]
    public void ReversingSettlesIntoTheFlippedFormationWithinThreeSeconds()
    {
        var (world, state) = Squad(30, new Vector2(300, 300));
        Vector2 travel = new Vector2(0, -1);
        int front = Members(state).Count(unit => unit.Slot.Y > 0.75f);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(1, 1, travel)));
        for (int tick = 0; tick < 3 * state.Rules.TickRate; tick++) world.Step();
        var (mean, ahead) = SlotError(state, travel);
        Assert.True(mean <= state.Rules.FollowSwayAmplitude + 0.05f, $"평균 자리 오차 {mean}");
        Assert.Equal(front, ahead);
    }

    /// <summary>원소마다 추종 속도·흔들림 위상이 달라 딱딱하게 같이 움직이지 않는다. 멈추면 흔들림 없이 제자리다.</summary>
    [Fact]
    public void FollowersDifferInSpeedAndSwayButRestExactlyOnTheirSlots()
    {
        var (world, state) = Squad(12, new Vector2(300, 300));
        UnitState[] members = Members(state);
        float[] factors = members.Select(unit => MovementSystem.FollowFactor(state.Rules, unit)).ToArray();
        Assert.True(factors.Distinct().Count() >= members.Length - 1);
        Assert.All(factors, factor => Assert.InRange(factor, 1 - state.Rules.FollowSpeedVariance, 1 + state.Rules.FollowSpeedVariance));
        float[] sways = members.Select(unit => MovementSystem.Sway(state, unit)).ToArray();
        Assert.All(sways, sway => Assert.InRange(Math.Abs(sway), 0, state.Rules.FollowSwayAmplitude + 1e-4f));
        Assert.True(sways.Distinct().Count() > members.Length / 2);
        // 멈춘 분대는 흔들리지 않고 자리에 정확히 선다.
        Assert.Equal(0, SlotError(state, Vector2.UnitY).Mean, 3);
    }

    [Fact]
    public void FollowDataIsValidated()
    {
        Assert.Throws<ArgumentException>(() => Rules(data => data["legion"]!["formation"]!["follow"]!["speedMultiplier"] = 0.5));
        Assert.Throws<ArgumentException>(() => Rules(data => data["legion"]!["formation"]!["follow"]!["speedVariance"] = 0.9));
        Assert.Throws<ArgumentException>(() => Rules(data => data["legion"]!["formation"]!["follow"]!["swayAmplitude"] = 5));
        Assert.Throws<ArgumentException>(() => Rules(data => data["legion"]!["formation"]!["follow"]!["settleMinimum"] = 0));
    }

    // ── 피드백 5: 대장을 잃은 분대는 원소마다 닿아야 넘어간다 ──

    /// <summary>
    /// 재현(수정 전): 20기 분대의 원소 하나에만 닿았는데 새로 넘어간 원소가 이웃에 닿아 잇달아 넘어가며 5틱 만에 20기 전부 넘어갔다.
    /// 수정 후에는 닿은 원소 하나만 넘어가고 나머지는 전향 가능으로 남는다.
    /// </summary>
    [Fact]
    public void TouchingOneConvertibleUnitTakesOnlyThatUnit()
    {
        var (world, state) = Squad(20, new Vector2(300, 300));
        PlayerState enemy = state.PlayerById[2];
        UnitState toucher = state.UnitById[enemy.Squads[0].CaptainId];
        SquadState mine = state.PlayerById[1].Squads[0];
        UnitState captain = state.UnitById[mine.CaptainId];
        captain.Health = 0; captain.Dead = true;
        world.Step();
        UnitState[] dormant = state.Units.Where(unit => unit.Dormant).ToArray();
        Assert.Equal(20, dormant.Length);
        UnitState target = dormant.OrderByDescending(unit => unit.Position.X).First();
        enemy.Squads[0].Position = enemy.Squads[0].Destination = target.Position + new Vector2(1, 0);
        toucher.Position = enemy.Squads[0].Position;
        Assert.Equal(1, dormant.Count(unit => Vector2.Distance(unit.Position, toucher.Position) <= state.Rules.ConversionContactRadius));
        for (int tick = 0; tick < 2 * state.Rules.TickRate; tick++) world.Step();
        Assert.Equal(2, target.OwnerId);
        Assert.Equal(19, state.Units.Count(unit => unit.Dormant));
        Assert.Equal(1, state.Units.Count(unit => unit.OwnerId == 2 && unit.Converted));
    }

    /// <summary>원래 주인이 되찾을 때도 같다: 되찾은 원소가 옆 원소를 잇달아 되찾지 않는다. 다른 원소로 하나씩 닿으면 하나씩 넘어간다.</summary>
    [Fact]
    public void EachConvertibleUnitNeedsItsOwnTouchEvenForTheOriginalOwner()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 160), new Vector2(100)));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(600), new Vector2(600)));
        // 1분대: 대장과 일렬로 선 일반 원소 셋(서로 1.5m, 접촉 반경 2m 안). 2분대 대장은 멀리 있다.
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1, "fire", new Vector2(101.5f, 100)));
        setup.Units.Add(new UnitSpawn(1, "ice", new Vector2(103, 100)));
        setup.Units.Add(new UnitSpawn(1, "wind", new Vector2(104.5f, 100)));
        setup.Units.Add(new UnitSpawn(1, "earth", new Vector2(100, 140)));
        setup.Units.Add(new UnitSpawn(2, "earth", new Vector2(600)));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = RuleTestSupport.State(world);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 1)));
        world.Step();
        UnitState reclaimer = state.UnitById[5];
        Assert.True(reclaimer.Captain && reclaimer.SquadId == 2);
        UnitState captain = state.UnitById[1];
        captain.Health = 0; captain.Dead = true;
        world.Step();
        UnitState[] dormant = { state.UnitById[2], state.UnitById[3], state.UnitById[4] };
        Assert.All(dormant, unit => Assert.True(unit.Dormant));
        // 2분대 대장을 4번 원소 바로 옆으로 옮겨 하나에만 닿게 한다.
        SquadState second = state.PlayerById[1].Squads[1];
        second.Position = second.Destination = dormant[2].Position + new Vector2(1.2f, 0);
        reclaimer.Position = second.Position;
        for (int tick = 0; tick < state.Rules.TickRate; tick++) world.Step();
        Assert.Equal(1, dormant[2].OwnerId);
        Assert.True(dormant[0].Dormant && dormant[1].Dormant);
        // 저장·복원 뒤에도 같은 묶음의 연쇄 제외가 유지된다.
        SimulationWorld restored = SimulationWorld.RestoreCheckpoint(rules, JsonConvert.DeserializeObject<WorldCheckpoint>(JsonConvert.SerializeObject(world.CaptureCheckpoint()))!);
        WorldState restoredState = RuleTestSupport.State(restored);
        Assert.Equal(dormant[2].ContactBatchEndTick, restoredState.UnitById[4].ContactBatchEndTick);
        Assert.Equal(dormant[2].ContactBatchFrom, restoredState.UnitById[4].ContactBatchFrom);
        // 되찾은 원소를 이웃 바로 옆에 둬도 그 이웃은 넘어가지 않는다.
        foreach (SimulationWorld copy in new[] { world, restored })
        {
            WorldState copyState = RuleTestSupport.State(copy);
            copyState.UnitById[4].Position = copyState.UnitById[3].Position + new Vector2(0.3f, 0);
            copy.Step();
            Assert.True(copyState.UnitById[3].Dormant);
        }
        // 두 번째 접촉(되찾은 묶음 밖의 원소)은 닿은 원소만 가져간다.
        reclaimer.Position = second.Position = second.Destination = dormant[1].Position + new Vector2(0, 1.2f);
        world.Step();
        Assert.Equal(1, dormant[1].OwnerId);
        Assert.True(dormant[0].Dormant);
    }

    // ── 피드백 6: 좁은 건물 틈 ──

    /// <summary>x=320에 맞닿은 포집기 벽을 세우고 y=300에 gap m 틈 하나를 둔다.</summary>
    private static void Wall(WorldState state, float gap)
    {
        PlayerState owner = state.PlayerById[1];
        for (int index = 0; index < 14; index++)
        {
            state.AddBuilding(owner, BuildingKind.Collector, new Vector2(320, 300 + gap / 2 + 2 + index * 4));
            state.AddBuilding(owner, BuildingKind.Collector, new Vector2(320, 300 - gap / 2 - 2 - index * 4));
        }
    }

    /// <summary>
    /// 재현(수정 전 측정): 30기 분대를 이동 키로 1m 틈에 통과시키면 한 원소가 벽을 따라 엉뚱한 쪽으로 미끄러져
    /// 최대 50m까지 처지고 10초 넘게 돌아오지 못했다. 수정 후에는 경로 탐색으로 틈을 찾아 5초 안에 모두 대형 근처로 돌아온다.
    /// </summary>
    [Fact]
    public void UnitsFollowTheirCaptainThroughAOneMetreGapBetweenBuildings()
    {
        var (world, state) = Squad(30, new Vector2(300, 300), build: state => Wall(state, 1));
        SquadState squad = state.PlayerById[1].Squads[0];
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(1, 1, new Vector2(1, 0))));
        int rate = state.Rules.TickRate;
        float worst = 0;
        for (int tick = 1; tick <= 12 * rate; tick++)
        {
            world.Step();
            UnitState[] members = state.Units.Where(unit => unit.OwnerId == 1 && unit.SquadId == 1).ToArray();
            float farthest = members.Max(unit => Vector2.Distance(unit.Position, squad.Position));
            worst = Math.Max(worst, farthest);
            if (tick == 5 * rate)
            {
                Assert.DoesNotContain(members, unit => unit.Position.X < 320);
            }
            if (tick >= 6 * rate) Assert.True(farthest < 8, $"{tick / rate}초에 가장 먼 원소 {farthest}m");
        }
        Assert.True(worst < 15, $"가장 크게 처진 거리 {worst}m");
    }

    /// <summary>우회 경유점은 저장·승계에 들어가 복원한 월드가 원래 월드와 같은 위치로 이어서 움직인다.</summary>
    [Fact]
    public void RouteGuidesSurviveCheckpointAndMigrationRestore()
    {
        var rules = Rules();
        var (world, state) = Squad(30, new Vector2(300, 300), rules, state => Wall(state, 1));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(1, 1, new Vector2(1, 0))));
        int guard = 0;
        while (!state.Units.Any(unit => unit.HasGuide(state.Tick)) && guard++ < 10 * rules.TickRate) world.Step();
        UnitState guided = state.Units.First(unit => unit.HasGuide(state.Tick));
        SimulationWorld restored = SimulationWorld.RestoreCheckpoint(rules, JsonConvert.DeserializeObject<WorldCheckpoint>(JsonConvert.SerializeObject(world.CaptureCheckpoint()))!);
        SimulationWorld migrated = SimulationWorld.RestoreMigrationState(rules,
            JsonConvert.DeserializeObject<MigrationWorldState>(JsonConvert.SerializeObject(world.CaptureMigrationState()))!);
        Assert.Equal(guided.Guide, RuleTestSupport.State(restored).UnitById[guided.Id].Guide);
        Assert.Equal(guided.GuideUntilTick, RuleTestSupport.State(migrated).UnitById[guided.Id].GuideUntilTick);
        for (int tick = 0; tick < 2 * rules.TickRate; tick++) { world.Step(); migrated.Step(); }
        Assert.Equal(JsonConvert.SerializeObject(world.CaptureMigrationState()), JsonConvert.SerializeObject(migrated.CaptureMigrationState()));
    }
}

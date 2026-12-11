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

    // ───── 교차검토 권고(2026-12-11) ─────

    /// <summary>
    /// 벽 서쪽에서 동쪽 목표로 가려는(직선이 벽에 막힌) 원소의 경로 요청을 만든다. 벽 건물(반지름 6m)이 두꺼워
    /// 틈(y=300) 가까이(y 302.6~304.4)에서 출발해야 주변 건물만으로 틈을 지나는 경로가 나온다.
    /// </summary>
    private static void RequestAcrossWall(WorldState state, UnitState unit, float y)
    {
        unit.Position = new Vector2(310, y);
        state.RouteRequests.Add((unit, new Vector2(330, y)));
    }

    /// <summary>
    /// 권고 1 재현: 예전에는 탐색 전에 예산을 깎아, 목표가 건물 안이라 탐색할 게 없는 앞 순번 원소 8기가 매 틱 예산을 다 써
    /// 뒤 순번(다른 플레이어·증원) 원소가 영영 경유점을 못 받았다. 이제 탐색이 필요 없는 요청은 예산을 쓰지 않고,
    /// 실패한 원소는 잠시 다시 요청하지 않으며 그 기억은 저장·승계된다.
    /// </summary>
    [Fact]
    public void RouteBudgetIsNotSpentOnRequestsThatNeedNoSearch()
    {
        var rules = Rules();
        var (world, state) = Squad(12, new Vector2(300, 300), rules, s => Wall(s, 1));
        UnitState[] members = Members(state).OrderBy(unit => unit.Id).ToArray();
        // 앞 순번(ID가 작은) 10기: 목표가 벽 건물 한가운데라 찾을 경로가 없다.
        foreach (UnitState unit in members.Take(10))
        {
            unit.Position = new Vector2(310, 310.5f);
            state.RouteRequests.Add((unit, new Vector2(320, 310.5f)));
        }
        // 마지막 순번(ID가 가장 큰) 원소는 벽 너머로 가야 한다.
        UnitState other = members[^1];
        RequestAcrossWall(state, other, 303);

        MovementSystem.ServeRoutes(state);

        Assert.True(other.HasGuide(state.Tick), "건물 안 목표 요청이 예산을 다 써서 뒤 순번 원소가 경유점을 못 받았다.");
        Assert.All(members.Take(10), unit =>
        {
            Assert.False(unit.HasGuide(state.Tick));
            Assert.True(unit.RouteDeferred(state.Tick));
            Assert.True(unit.RouteRetryTick <= state.Tick + MovementSystem.RouteRetryTicks);
        });
        Assert.Empty(state.RouteRequests);

        // 재탐색 대기는 저장·승계 뒤에도 같다.
        UnitState waiting = members[0];
        SimulationWorld restored = SimulationWorld.RestoreCheckpoint(rules,
            JsonConvert.DeserializeObject<WorldCheckpoint>(JsonConvert.SerializeObject(world.CaptureCheckpoint()))!);
        SimulationWorld migrated = SimulationWorld.RestoreMigrationState(rules,
            JsonConvert.DeserializeObject<MigrationWorldState>(JsonConvert.SerializeObject(world.CaptureMigrationState()))!);
        Assert.Equal(waiting.RouteRetryTick, RuleTestSupport.State(restored).UnitById[waiting.Id].RouteRetryTick);
        Assert.True(RuleTestSupport.State(migrated).UnitById[waiting.Id].RouteDeferred(state.Tick));
    }

    /// <summary>권고 1: 탐색이 필요한 요청이 예산보다 많으면 원소 ID 순에서 시작 위치를 틱마다 돌려 나눈다.</summary>
    [Fact]
    public void RouteRequestsBeyondTheBudgetAreServedInARotatingOrder()
    {
        var (_, state) = Squad(20, new Vector2(300, 300), build: s => Wall(s, 1));
        UnitState[] members = Members(state).OrderBy(unit => unit.Id).ToArray();
        Assert.Equal(20, members.Length);
        void RequestAllWaiting()
        {
            for (int index = 0; index < members.Length; index++)
                if (!members[index].HasGuide(state.Tick)) RequestAcrossWall(state, members[index], 302.6f + index * 0.09f);
        }

        RequestAllWaiting();
        int start = (int)(state.Tick * MovementSystem.UnitRoutesPerTick % members.Length);
        MovementSystem.ServeRoutes(state);
        int[] served = Enumerable.Range(0, members.Length).Where(index => members[index].HasGuide(state.Tick)).ToArray();
        int[] expected = Enumerable.Range(0, MovementSystem.UnitRoutesPerTick).Select(offset => (start + offset) % members.Length).OrderBy(index => index).ToArray();
        Assert.Equal(expected, served);

        // 다음 틱들에 남은 원소가 차례로 받는다(경유점 유지 시간 안).
        for (int tick = 0; tick < 2; tick++)
        {
            state.Tick++;
            RequestAllWaiting();
            MovementSystem.ServeRoutes(state);
        }
        Assert.All(members, unit => Assert.True(unit.HasGuide(state.Tick)));
    }

    /// <summary>권고 2: 경유점은 분대 이동(소속 변경)·증원 목적지·대장 승격이 바뀌면 버린다.</summary>
    [Fact]
    public void RouteGuidesAreDroppedWhenTheUnitChangesSquadOrBecomesCaptain()
    {
        var (world, state) = Squad(12, new Vector2(300, 300), build: s => Wall(s, 1));
        PlayerState player = state.PlayerById[1];
        UnitState[] members = Members(state).OrderBy(unit => unit.Id).ToArray();
        for (int index = 0; index < 3; index++) RequestAcrossWall(state, members[index], 303 + index * 0.5f);
        MovementSystem.ServeRoutes(state);
        Assert.All(members.Take(3), unit => Assert.True(unit.HasGuide(state.Tick)));

        // 분대 간 이동(전송·집결)처럼 소속이 바뀐다.
        UnitState moved = members[0];
        moved.SquadId = 2;
        Assert.False(moved.HasGuide(state.Tick));
        // 증원으로 다른 분대를 향한다.
        UnitState sent = members[1];
        sent.SquadId = 0; sent.DestinationSquadId = 3; sent.IsReinforcing = true;
        Assert.False(sent.HasGuide(state.Tick));
        // 대장으로 승격한다.
        UnitState promoted = members[2];
        CaptainSystem.Promote(state, player, promoted, 3);
        Assert.False(promoted.HasGuide(state.Tick));
        Assert.Equal(0, promoted.GuideUntilTick);
    }

    /// <summary>권고 2(명령 경로): 전송 명령으로 다른 분대에 간 원소는 옛 분대 쪽 경유점을 따르지 않는다.</summary>
    [Fact]
    public void TransferredUnitsDoNotKeepFollowingTheOldSquadsGuide()
    {
        var (world, state) = Squad(12, new Vector2(300, 300), build: s => Wall(s, 1));
        UnitState[] members = Members(state).OrderBy(unit => unit.Id).ToArray();
        for (int index = 0; index < members.Length; index++) RequestAcrossWall(state, members[index], 302.6f + index * 0.15f);
        MovementSystem.ServeRoutes(state);
        var before = members.ToDictionary(unit => unit.Id, unit => (unit.Guide, unit.GuideUntilTick));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(1, 1, 2)));
        world.Step();
        UnitState[] left = members.Where(unit => unit.SquadId != 1).ToArray();
        Assert.NotEmpty(left);
        // 떠난 원소는 이전 경유점(같은 유지 기한)을 들고 있지 않다. 새 목표로 다시 찾은 경유점은 기한이 새로 잡힌다.
        Assert.All(left, unit => Assert.False(unit.HasGuide(state.Tick) && unit.GuideUntilTick == before[unit.Id].GuideUntilTick));
    }

    /// <summary>권고 3: 접촉 전향으로 가져간 원소의 묶음 기록은 주인이 다시 바뀌면(처치 전향·대장 사망) 지운다.</summary>
    [Fact]
    public void ContactBatchMarksAreClearedWhenTheOwnerChangesAgain()
    {
        var rules = ReactionEconomyTests.CertainConversion(instant: true);
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 160), new Vector2(100)));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(600), new Vector2(600)));
        // 1분대: 대장(1)과 일반 원소 둘(2, 3). 1번 진영 2분대 대장(4)은 멀리 있다. 2번 진영 대장(5).
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1, "fire", new Vector2(101.5f, 100)));
        setup.Units.Add(new UnitSpawn(1, "ice", new Vector2(98.5f, 100)));
        setup.Units.Add(new UnitSpawn(1, "earth", new Vector2(100, 140)));
        setup.Units.Add(new UnitSpawn(2, "earth", new Vector2(600)));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = RuleTestSupport.State(world);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 1)));
        world.Step();
        Assert.Equal(2, state.UnitById[4].SquadId);
        UnitState captain = state.UnitById[1];
        captain.Health = 0; captain.Dead = true;
        world.Step();
        UnitState taken = state.UnitById[2];
        Assert.True(taken.Dormant);
        // 2번 진영 대장이 2번에 닿아 가져간다. 2번은 1번 진영 묶음 기록을 갖는다.
        UnitState enemyCaptain = state.UnitById[5];
        enemyCaptain.Position = taken.Position + new Vector2(1, 0);
        state.PlayerById[2].Squads[0].Position = state.PlayerById[2].Squads[0].Destination = enemyCaptain.Position;
        world.Step();
        Assert.Equal(2, taken.OwnerId);
        Assert.True(taken.ContactBatchEndTick > state.Tick);

        // 처치 전향으로 1번 진영이 되찾으면 묶음 기록이 지워진다.
        taken.Health = 0; taken.Dead = true;
        taken.KillerOwner = 1; taken.KillerSource = 4; taken.KillerSquad = 2; taken.KillerElement = rules.ElementIndex("earth");
        world.Step();
        Assert.Equal(1, taken.OwnerId);
        Assert.Equal(0, taken.ContactBatchEndTick);
        Assert.Equal(-1, taken.ContactBatchFrom);

        // 대장 사망으로 다시 전향 가능이 되어도 지난 묶음 기록은 남지 않는다(2번 진영 대장은 멀리 둬서 다시 닿지 않게 한다).
        enemyCaptain.Position = state.PlayerById[2].Squads[0].Position = state.PlayerById[2].Squads[0].Destination = new Vector2(600);
        taken.ContactBatchEndTick = state.Tick + 10; taken.ContactBatchFrom = 1;
        UnitState squadCaptain = state.UnitById[4];
        Assert.Equal(squadCaptain.SquadId, taken.SquadId);
        squadCaptain.Health = 0; squadCaptain.Dead = true;
        world.Step();
        Assert.True(taken.Dormant);
        Assert.Equal(0, taken.ContactBatchEndTick);
        Assert.Equal(-1, taken.ContactBatchFrom);
    }

    /// <summary>
    /// 권고 4: 서 있는 분대에서 겹친 두 원소가 벌어지는 속도는 자리 추종의 정지 최소 걸음(settleMinimum)이 아니라
    /// 기본 걸음을 상한으로 한다. 예전에는 상한이 약 0.35배로 줄어 겹침이 약 3배 오래 남았다.
    /// </summary>
    [Fact]
    public void OverlappingUnitsInAStandingSquadSeparateAtTheBaseStep()
    {
        var (world, state) = Squad(8, new Vector2(300, 300));
        UnitState[] members = Members(state).OrderBy(unit => unit.Id).ToArray();
        UnitState settled = members[0], intruder = members[1];
        // 한 원소는 자기 자리에 정확히 서 있어(추종 걸음이 정지 최소 걸음까지 줄어든 상태) 다른 원소가 그 위에 겹친다.
        settled.Position = settled.Home;
        intruder.Position = settled.Home + new Vector2(0.1f, 0);
        Vector2 before = settled.Position;
        float baseStep = state.Rules.LegionSpeed * (float)state.Rules.DeltaTime;
        world.Step();
        float pushed = Vector2.Distance(before, settled.Position);
        // 간격 보정은 기본 걸음까지 비킨다(예전 상한은 기본 걸음 × settleMinimum이었다).
        Assert.True(pushed > baseStep * state.Rules.FollowSettleMinimum + 0.05f, $"한 틱에 {pushed}m 비킴");
        Assert.True(pushed <= baseStep + 0.001f, $"한 틱에 {pushed}m 비킴");
    }
}

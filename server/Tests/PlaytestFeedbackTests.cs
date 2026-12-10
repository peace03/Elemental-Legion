using System.Linq;
using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>2026-12-10 캠페인 플레이 테스트 피드백(대장 이동·처치 전향·접촉 전향) 재현과 회귀 검사.</summary>
public sealed class PlaytestFeedbackTests
{
    private static GameRules Rules(double pvpChance)
    {
        JObject data = GameRulesTests.Data().Root;
        data["economy"]!["conversionChance"] = pvpChance;
        return new GameRules(new GameDataDocument(data.ToString()));
    }

    private static void Kill(SimulationWorld world, int unitId)
    {
        UnitState unit = RuleTestSupport.State(world).UnitById[unitId];
        unit.Health = 0;
        unit.Dead = true;
    }

    // ── 피드백 1: 대장의 분대 간 이동 ──

    [Fact]
    public void ACaptainLeftAloneMovesToAnotherSquadAsAnOrdinaryUnitAndItsSquadDisappears()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(300), new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100)));
        // 4분대(본진): 대장과 일반 원소 하나.
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(300, 312), garrison: true));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(301.5f, 312), garrison: true));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = RuleTestSupport.State(world);
        UnitState captain = state.UnitById[1];
        Assert.True(captain.Captain);
        captain.Health = captain.MaxHealth * 0.5f;
        int population = world.GetView(1).Population;

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(1, 1, 4)));
        world.Step();
        WorldView view = world.GetView(1);
        Assert.Contains(view.Events, item => item.Kind == SimEventKind.CommandApplied && item.Sequence == 1);
        Assert.DoesNotContain(view.Events, item => item.Kind == SimEventKind.CaptainFallen);
        Assert.False(captain.Captain);
        Assert.False(captain.Dormant);
        Assert.Equal(1, captain.OwnerId);
        Assert.True(captain.IsReinforcing);
        Assert.Equal(4, captain.DestinationSquadId);
        // 일반 원소로 바뀌면서 체력 비율(50%)을 유지한다.
        Assert.Equal(rules.Elements[captain.Element].Hp, captain.MaxHealth);
        Assert.Equal(captain.MaxHealth * 0.5f, captain.Health, 3);
        Assert.Equal(0, state.PlayerById[1].Squads[0].CaptainId);
        Assert.Equal(population, view.Population);
        Assert.DoesNotContain(state.Units, unit => unit.Dormant);
    }

    [Fact]
    public void ACaptainLeavingMembersBehindHandsOverToTheNearestMemberWithoutCollapsing()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 110)));
        // 1분대가 본진 반경 안에 있다. 대장은 반경 안, 남는 두 원소는 반경 밖이라 일반 전송(1기)으로는 대장만 떠날 수 있다.
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 112)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 100 + rules.GarrisonRadius + 4)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 100 + rules.GarrisonRadius + 2)));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = RuleTestSupport.State(world);
        UnitState captain = state.UnitById[1];
        Assert.True(captain.Captain);
        // 이동 중인 분대의 명령은 대장이 바뀌어도 유지된다.
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.MoveTo(1, 1, new Vector2(400, 100 + rules.GarrisonRadius + 3))));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Transfer(2, 1, 2, 1)));
        world.Step();
        WorldView view = world.GetView(1);
        Assert.DoesNotContain(view.Events, item => item.Kind == SimEventKind.CaptainFallen);
        Assert.Equal(2, captain.SquadId);
        SquadState squad = state.PlayerById[1].Squads[0];
        // 남은 두 원소 중 분대 중심에 가까운 원소(3번)가 대장을 잇는다.
        Assert.Equal(3, squad.CaptainId);
        Assert.True(state.UnitById[3].Captain);
        Assert.Equal(rules.Elements[state.UnitById[3].Element].Hp * rules.CaptainHealthMultiplier, state.UnitById[3].MaxHealth);
        Assert.Equal(SquadOrderKind.MoveTo, squad.Order);
        Assert.Equal(squad.Position, state.UnitById[3].Position);
        Assert.False(state.UnitById[2].Dormant);
        Assert.Equal(1, state.UnitById[2].SquadId);
        // 떠난 대장이 들어간 빈 2분대는 그 원소를 대장으로 새로 만든다.
        Assert.Equal(1, state.PlayerById[1].Squads[1].CaptainId);
        Assert.True(captain.Captain);
    }

    // ── 피드백 2: 대장 생존 중 일반 원소 처치 전향 ──

    [Fact]
    public void KillingAMemberWhileItsCaptainLivesConvertsItIntoTheKillersSquad()
    {
        var rules = Rules(1);
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(300), new Vector2(100)));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(600), new Vector2(130, 100)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(101.5f, 100)));
        // 2번 진영 대장은 1번 사거리 밖, 일반 원소는 사거리 안(체력 1)에 둔다.
        setup.Units.Add(new UnitSpawn(2, "earth", new Vector2(130, 100)));
        setup.Units.Add(new UnitSpawn(2, "fire", new Vector2(104, 100), health: 1));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = RuleTestSupport.State(world);
        UnitState victim = state.UnitById[4];
        WorldView killer = world.GetView(1);
        int before = killer.Population;
        for (int tick = 0; tick < 5 * rules.TickRate && victim.OwnerId != 1; tick++) world.Step();
        Assert.Equal(1, victim.OwnerId);
        Assert.Equal(before + 1, killer.Population);
        Assert.True(state.UnitById[3].Captain);
    }

    /// <summary>
    /// 재현: 캠페인 AI 병력은 대부분 중립 사냥·접촉으로 얻은 '이미 전향한' 원소다. 이전 규칙은 이런 원소를 처치하면 핵만 떨어뜨려
    /// 대장이 살아 있는 분대의 일반 원소를 잡아도 아군이 거의 늘지 않았다. 이미 전향한 원소도 다시 추첨해야 한다.
    /// </summary>
    [Fact]
    public void APreviouslyConvertedMemberIsConvertedAgainWhenKilled()
    {
        var rules = Rules(1);
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(300), new Vector2(100)));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(600), new Vector2(130, 100)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100)));
        setup.Units.Add(new UnitSpawn(2, "earth", new Vector2(130, 100)));
        setup.Units.Add(new UnitSpawn(2, "fire", new Vector2(104, 100), health: 1, converted: true));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = RuleTestSupport.State(world);
        UnitState victim = state.UnitById[3];
        Assert.True(victim.Converted);
        for (int tick = 0; tick < 5 * rules.TickRate && victim.OwnerId != 1; tick++) world.Step();
        Assert.Equal(1, victim.OwnerId);
        Assert.Empty(state.Cores);
    }

    /// <summary>캠페인 세션(AI 상대)에서 입장 보호가 끝난 뒤 실제 전투로 AI 일반 원소를 처치하면 전향한다.</summary>
    [Fact]
    public void CampaignKillOfAnAiMemberConverts()
    {
        JObject data = GameRulesTests.Data().Root;
        data["economy"]!["conversionChance"] = 1;
        var document = new GameDataDocument(data.ToString());
        var rules = new GameRules(document);
        using var client = new ClientConnection(rules, new NetworkSettings(document));
        client.ConnectSingleplayer(rules.StartingElements[0], "테스터", true, 1, false);
        WorldState state = RuleTestSupport.State(client.LocalSession.Network.World);
        int me = client.LocalSession.Owner;
        PlayerState ai = state.Players.First(player => player.Id != me);
        PlayerState self = state.PlayerById[me];
        self.ProtectionEndTick = ai.ProtectionEndTick = 0;
        UnitState myCaptain = state.UnitById[self.Squads[0].CaptainId];
        UnitState victim = state.Units.First(unit => unit.OwnerId == ai.Id && unit.SquadId == 1 && !unit.Captain);
        // 이미 전향한 원소(AI가 중립 사냥으로 얻은 원소와 같은 상태)를 내 1분대 앞에 두고, AI 대장은 사거리 밖에 둔다.
        victim.Converted = true;
        victim.Position = myCaptain.Position + new Vector2(4, 0);
        victim.Health = 1;
        ai.Squads[0].Position = ai.Squads[0].Destination = myCaptain.Position + new Vector2(40, 0);
        state.UnitById[ai.Squads[0].CaptainId].Position = ai.Squads[0].Position;
        for (int tick = 0; tick < 3 * rules.TickRate && victim.OwnerId != me; tick++) client.LocalSession.StepTicks(1);
        Assert.Equal(me, victim.OwnerId);
    }

    // ── 피드백 5: 접촉 전향 ──

    private static (SimulationWorld World, WorldState State) DormantCluster(int killerExtraUnits)
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(300), new Vector2(100)));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(600), new Vector2(160, 100)));
        // 1번(대장을 잃을 쪽): 대장 + 일반 원소 둘.
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1, "fire", new Vector2(101.5f, 100)));
        setup.Units.Add(new UnitSpawn(1, "ice", new Vector2(103, 100)));
        // 2번(처치한 쪽): 대장은 멀리, 일반 원소(생명, 공격하지 않음) 하나가 군집 옆으로 걸어온다.
        setup.Units.Add(new UnitSpawn(2, "earth", new Vector2(160, 100)));
        setup.Units.Add(new UnitSpawn(2, "life", new Vector2(110, 100)));
        for (int index = 0; index < killerExtraUnits; index++)
            setup.Units.Add(new UnitSpawn(2, "earth", new Vector2(160 + index % 6 * 1.5f, 104 + index / 6 * 1.5f)));
        var world = new SimulationWorld(rules, setup, 1);
        return (world, RuleTestSupport.State(world));
    }

    [Fact]
    public void AnOrdinaryUnitTouchingAConvertibleUnitTakesItAndTheClusterFollows()
    {
        var (world, state) = DormantCluster(0);
        Kill(world, 1);
        world.Step();
        Assert.True(state.UnitById[2].Dormant && state.UnitById[3].Dormant);
        // 처치한 쪽의 일반 원소(대장이 아님)가 접촉 반경 안으로 들어온다.
        UnitState toucher = state.UnitById[5];
        Assert.False(toucher.Captain);
        // 한 틱 이동(자기 자리로 돌아가는 걸음)을 거쳐도 2m 안에 남도록 0.5m 옆에 둔다.
        toucher.Position = state.UnitById[3].Position + new Vector2(0.5f, 0);
        world.Step(); world.Step();
        Assert.Equal(2, state.UnitById[3].OwnerId);
        Assert.Equal(2, state.UnitById[2].OwnerId);
    }

    /// <summary>
    /// 재현: 처치한 쪽이 인구 상한에 차 있으면 접촉해도 가져가지 못했고, 인구가 줄어 여유가 생긴 원래 주인이 대신 회수했다.
    /// 규칙은 "먼저 닿은 쪽이 가져간다"이므로 상한에 찬 쪽도 가져간다(상한 초과 인구는 양성만 막는다).
    /// </summary>
    [Fact]
    public void AKillerAtThePopulationCapStillTakesTheUnitItTouchesFirst()
    {
        var rules = GameRulesTests.Rules();
        int cap = rules.PopulationCap(1);
        var (world, state) = DormantCluster(cap - 2);
        PlayerState killer = state.PlayerById[2];
        Assert.Equal(killer.PopulationCap, killer.Population);
        Kill(world, 1);
        world.Step();
        state.UnitById[5].Position = state.UnitById[3].Position + new Vector2(0.5f, 0);
        world.Step(); world.Step();
        Assert.Equal(2, state.UnitById[3].OwnerId);
        Assert.Equal(2, state.UnitById[2].OwnerId);
        Assert.Equal(cap + 2, killer.Population);
        WorldView view = world.GetView(2);
        Assert.True(view.Population > view.PopulationCap);
        // 상한을 넘긴 동안 양성은 거절된다.
        killer.Cores = 1000;
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.Train(1, "earth")));
        world.Step();
        Assert.Contains(view.Events, item => item.Kind == SimEventKind.CommandRejected && item.Sequence == 1);
        // 상한 초과 인구도 저장·복원과 관측 복제를 통과한다.
        SimulationWorld restored = SimulationWorld.RestoreCheckpoint(rules, world.CaptureCheckpoint());
        Assert.Equal(cap + 2, restored.GetView(2).Population);
    }

    [Fact]
    public void TheOriginalOwnerCanStillReclaimWhenItTouchesFirst()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 118), new Vector2(100)));
        setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(600), new Vector2(160, 100)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1, "fire", new Vector2(101.5f, 100)));
        setup.Units.Add(new UnitSpawn(2, "earth", new Vector2(160, 100)));
        // 1번 진영 4분대(본진): 대장과 일반 원소 하나.
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 110), garrison: true));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(101.5f, 110), garrison: true));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = RuleTestSupport.State(world);
        Kill(world, 1);
        world.Step();
        Assert.True(state.UnitById[2].Dormant);
        // 원래 주인의 4분대 일반 원소가 먼저 닿는다.
        state.UnitById[5].Position = state.UnitById[2].Position + new Vector2(0, 1.2f);
        world.Step();
        Assert.Equal(1, state.UnitById[2].OwnerId);
        Assert.Equal(4, state.UnitById[2].SquadId);
    }

    // ── 피드백 4: 대장 중심 원형 진형 ──

    [Fact]
    public void FormationRingsHoldAboutTwoPiPerRingAndStayOnTheirRadius()
    {
        Assert.Equal(new[] { 6, 12, 18, 25 }, Enumerable.Range(1, 4).Select(FormationPlanner.RingCapacity));
        var slots = new System.Collections.Generic.List<FormationSlot>();
        FormationPlanner.BuildSlots(slots, 20, 1.5f);
        Assert.Equal(20, slots.Count);
        Assert.Equal(new[] { 6, 12, 2 }, slots.GroupBy(slot => slot.Ring).OrderBy(group => group.Key).Select(group => group.Count()));
        foreach (FormationSlot slot in slots) Assert.Equal(slot.Ring * 1.5f, slot.Offset.Length(), 2);
        Assert.Equal(20, slots.Select(slot => slot.Offset).Distinct().Count());
        // 이웃 칸 사이는 슬롯 간격보다 좁아지지 않는다(대장 칸 포함).
        var points = slots.Select(slot => slot.Offset).Append(Vector2.Zero).ToArray();
        for (int i = 0; i < points.Length; i++)
            for (int j = i + 1; j < points.Length; j++)
                Assert.True(Vector2.Distance(points[i], points[j]) >= 1.5f * 0.99f, $"{points[i]} {points[j]}");
    }

    [Fact]
    public void FormationScoresPutTanksAheadOfRangedUnitsAndTheHealerLast()
    {
        var rules = GameRulesTests.Rules();
        float Score(string id) => rules.FormationScore(rules.ElementIndex(id));
        Assert.True(Score("earth") > Score("fire"));
        Assert.True(Score("magnetism") > Score("crystal"));
        Assert.True(Score("fire") > Score("water"));
        Assert.True(Score("water") > Score("lightning"));
        // 치유 원소는 사거리가 같은 원거리보다도 뒤(안쪽)에 선다.
        Assert.True(Score("life") < Score("water"));
        Assert.Equal(rules.Elements.Select((_, index) => index).OrderBy(index => Score(rules.Elements[index].Id)).First(), rules.ElementIndex("life"));
        // 적 사거리 감소 오라(연기)는 같은 중거리보다 앞에 선다.
        Assert.True(Score("smoke") > Score("gravity"));
    }

    private static (SimulationWorld world, WorldState state) FormationWorld(string[] members)
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "earth", new Vector2(100), new Vector2(300)));
        setup.Units.Add(new UnitSpawn(1, "earth", new Vector2(300)));
        for (int index = 0; index < members.Length; index++)
            setup.Units.Add(new UnitSpawn(1, members[index], new Vector2(300 + (index % 4 - 1.5f) * 1.5f, 297 - index / 4 * 1.5f)));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = RuleTestSupport.State(world);
        return (world, state);
    }

    [Fact]
    public void FrontBackFormationIsACircleAroundTheCaptainWithTanksInFrontAndSupportBehind()
    {
        string[] members = { "life", "light", "earth", "water", "magnetism", "lightning", "fire", "crystal" };
        var (world, state) = FormationWorld(members);
        world.Step();
        PlayerState player = state.PlayerById[1];
        Assert.Equal(FormationMode.FrontBack, player.Formation);
        UnitState captain = state.Units.Single(unit => unit.Captain);
        Assert.Equal(Vector2.Zero, captain.Slot);
        UnitState[] others = state.Units.Where(unit => !unit.Captain).ToArray();
        // 6명은 첫 고리, 나머지 2명은 둘째 고리에 선다.
        Assert.Equal(6, others.Count(unit => System.Math.Abs(unit.Slot.Length() - state.Rules.SlotSpacing) < .01f));
        Assert.Equal(2, others.Count(unit => System.Math.Abs(unit.Slot.Length() - 2 * state.Rules.SlotSpacing) < .01f));
        UnitState Member(string id) => others.Single(unit => state.Rules.Elements[unit.Element].Id == id);
        // 앞(진행 방향, Slot.Y 양수)에 전열, 뒤에 원거리·치유.
        Assert.True(Member("earth").Slot.Y > 0);
        Assert.True(Member("magnetism").Slot.Y > 0);
        Assert.True(Member("life").Slot.Y < 0);
        Assert.True(Member("light").Slot.Y < 0);
        Assert.Equal(others.Min(unit => unit.Slot.Y), Member("life").Slot.Y);
        Assert.Equal(others.Max(unit => unit.Slot.Y), Member("earth").Slot.Y);
    }

    [Fact]
    public void OuterInnerFormationPutsTheSturdiestOnTheOuterRingAndCanBeSwitchedByCommand()
    {
        string[] members = { "life", "light", "earth", "water", "magnetism", "lightning", "fire", "crystal" };
        var (world, state) = FormationWorld(members);
        world.Step();
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Formation(1, FormationMode.OuterInner)));
        world.Step();
        Assert.Contains(world.GetView(1).Events, item => item.Kind == SimEventKind.CommandApplied && item.Sequence == 1);
        PlayerState player = state.PlayerById[1];
        Assert.Equal(FormationMode.OuterInner, player.Formation);
        UnitState[] outer = state.Units.Where(unit => !unit.Captain && unit.Slot.Length() > 1.5f * state.Rules.SlotSpacing).ToArray();
        Assert.Equal(new[] { "earth", "magnetism" }, outer.Select(unit => state.Rules.Elements[unit.Element].Id).OrderBy(id => id));
        // 네 분대 모두 같은 방식을 쓴다. 저장·복원 뒤에도 유지된다.
        string json = Newtonsoft.Json.JsonConvert.SerializeObject(world.CaptureCheckpoint());
        SimulationWorld restored = SimulationWorld.RestoreCheckpoint(state.Rules,
            Newtonsoft.Json.JsonConvert.DeserializeObject<WorldCheckpoint>(json)!);
        Assert.Equal(FormationMode.OuterInner, RuleTestSupport.State(restored).PlayerById[1].Formation);
        // 기본값(앞뒤)으로 돌아가면 저장 파일에 진형 칸을 남기지 않는다(이전 저장과 같은 모양).
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Formation(2, FormationMode.FrontBack)));
        world.Step();
        Assert.DoesNotContain("\"Formation\"", Newtonsoft.Json.JsonConvert.SerializeObject(world.CaptureCheckpoint()));
        Assert.True(state.Units.Single(unit => state.Rules.Elements[unit.Element].Id == "life").Slot.Y < 0);
    }

    [Fact]
    public void FormationPacketRoundTripsAndRejectsUnknownModes()
    {
        var rules = GameRulesTests.Rules();
        var writer = new NetDataWriter();
        Protocol.WriteFormation(writer, 9, FormationMode.OuterInner);
        byte[] packet = writer.CopyData();
        Assert.True(Protocol.TryReadCommand(new NetDataReader(packet), rules, out SimCommand command));
        Assert.Equal(CommandKind.Formation, command.Kind);
        Assert.Equal(9UL, command.Sequence);
        Assert.Equal((int)FormationMode.OuterInner, command.Count);
        packet[^1] = 2;
        Assert.False(Protocol.TryReadCommand(new NetDataReader(packet), rules, out _));
        var (world, _) = FormationWorld(new[] { "fire" });
        Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.Formation(2, (FormationMode)2)));
    }
}

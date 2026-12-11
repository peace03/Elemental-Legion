using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>반응 출처·전향 경계·사망 순서와 핵 지급의 정합성을 확인한다.</summary>
public sealed class ReactionEconomyTests
{
    [Theory]
    [InlineData("water", "lightning", ReactionKind.Electrocute, 103)]
    [InlineData("earth", "wind", ReactionKind.Sandstorm, 101)]
    [InlineData("smoke", "lightning", ReactionKind.PlasmaBurst, 103)]
    public void ReactionSourcesRemainBoundToOriginalSquad(string first, string trigger, ReactionKind reaction, float targetX)
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 120), new Vector2(100, 100), 4));
        // 대장은 분대를 떠나지 않으므로 공격하지 않는 생명을 1번 분대 대장으로 먼저 둔다.
        setup.Units.Add(new UnitSpawn(1, "life", new Vector2(100, 100)));
        setup.Units.Add(new UnitSpawn(1, first, new Vector2(100, 100)));
        setup.Units.Add(new UnitSpawn(1, first, new Vector2(100, 140)));
        setup.Units.Add(new UnitSpawn(1, trigger, new Vector2(100, 100)));
        setup.Units.Add(new UnitSpawn(-1, "earth", new Vector2(targetX, 100)));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 1)); world.Step();
        Assert.Equal(0, world.Metrics.Reactions[(int)reaction]);
        Assert.Equal((byte)2, CombatTests.Find(world, 2).SquadId);
    }

    [Theory]
    [InlineData("water", "lightning", ReactionKind.Electrocute, 103)]
    [InlineData("earth", "wind", ReactionKind.Sandstorm, 101)]
    public void TransferDoesNotRewriteExistingStatusOrPreviousHitSource(string first, string trigger, ReactionKind reaction, float targetX)
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 120), new Vector2(100, 100), 4));
        setup.Units.Add(new UnitSpawn(1, first, new Vector2(100, 100)));
        setup.Units.Add(new UnitSpawn(1, trigger, new Vector2(100, 140)));
        setup.Units.Add(new UnitSpawn(-1, "earth", new Vector2(targetX, 100)));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.Step();
        var json = Newtonsoft.Json.Linq.JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(world.CaptureMigrationState()));
        var source = json["World"]!["Units"]![0]!;
        var triggerUnit = json["World"]!["Units"]![1]!;
        source["AttackRemaining"] = 10;
        triggerUnit["Position"]!["Y"] = 100;
        triggerUnit["SquadId"] = 2;
        world = SimulationWorld.RestoreMigrationState(GameRulesTests.Rules(), json.ToObject<MigrationWorldState>()!);
        world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 1)); world.Step();
        Assert.Equal(0, world.Metrics.Reactions[(int)reaction]);
        var after = Newtonsoft.Json.Linq.JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(world.CaptureMigrationState()));
        int firstIndex = GameRulesTests.Rules().ElementIndex(first);
        Assert.Equal(1, Convert.FromBase64String(after["World"]!["Units"]![2]!["LastHitSquads"]!.Value<string>()!)[firstIndex]);
        if (first == "water")
            Assert.Contains(after["World"]!["Units"]![2]!["Statuses"]!, status => status["SourceSquad"]!.Value<int>() == 1 && status["Source"]!.Value<int>() == 1);
    }

    [Fact]
    public void TransferDoesNotRewriteExistingAreaDamageSource()
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 120), new Vector2(100, 100), 4));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 100)));
        setup.Units.Add(new UnitSpawn(1, "fire", new Vector2(100, 100)));
        setup.Units.Add(new UnitSpawn(-1, "earth", new Vector2(101, 100)));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.Step();
        var json = JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(world.CaptureMigrationState()));
        Assert.Equal(1, Assert.Single(json["World"]!["Areas"]!)!["SourceSquad"]!.Value<int>());
        json["World"]!["Units"]![0]!["AttackRemaining"] = 10;
        json["World"]!["Units"]![1]!["AttackRemaining"] = 10;
        world = SimulationWorld.RestoreMigrationState(GameRulesTests.Rules(), json.ToObject<MigrationWorldState>()!);
        // 물(1번)은 1번 분대 대장이라 남고 불(2번)만 2번 분대로 옮긴다.
        world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 1)); world.Step();
        var after = JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(world.CaptureMigrationState()));
        Assert.Equal(1, Assert.Single(after["World"]!["Areas"]!)!["SourceSquad"]!.Value<int>());
        Assert.Equal(1, after["Units"]![2]!["AreaSquad"]!.Value<int>());
        Assert.Equal((byte)2, CombatTests.Find(world, 2).SquadId);
    }

    [Fact]
    public void GhostBaseDefeatConvertsIntoTheSquadThatDestroyedTheBase()
    {
        var data = GameRulesTests.Data().Root;
        data["buildings"]!["base"]!["hp"] = 1;
        data["economy"]!["conversionChance"] = 1;
        var rules = new GameRules(new GameDataDocument(data.ToString()));
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "earth", new Vector2(193, 182), new Vector2(193, 200)));
        setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(200), new Vector2(200, 224)));
        // 1번 분대 대장은 본진 사거리 밖에 남고, 2번 분대로 옮긴 원소(새 2번 분대 대장)가 본진을 부순다.
        setup.Units.Add(new UnitSpawn(1, "earth", new Vector2(180, 195)));
        setup.Units.Add(new UnitSpawn(1, "earth", new Vector2(193, 200)));
        setup.Units.Add(new UnitSpawn(2, "water", new Vector2(200, 224), garrison: true));
        var world = new SimulationWorld(rules, setup, 1);
        world.BeginGhost(2);
        world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 1));
        for (int tick = 0; tick < 4 && world.TryGetView(2, out _); tick++) world.Step();
        Assert.False(world.TryGetView(2, out _));
        Assert.False(world.HasConversionCandidates);
        Assert.Equal(1, world.Metrics.Conversions);
        Assert.Equal((byte)2, Assert.Single(world.GetView(1).Units, unit => unit.Converted).SquadId);
    }

    internal static GameRules CertainConversion(bool instant = false)
    {
        var root = GameRulesTests.Data().Root;
        root["economy"]!["conversionChance"] = 1;
        root["economy"]!["pvpRecovery"]!["instant"] = instant;
        root["neutral"]!["conversionChance"] = 1;
        return new GameRules(new GameDataDocument(root.ToString()));
    }

    [Fact]
    public void ElectrocuteAmplifiesOnlyPrimaryExtendsChainAndRetainsWet()
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), CombatTests.Battle(CombatTests.Unit(1, "water", 50, garrison: false), CombatTests.Unit(1, "lightning", 50, garrison: false), CombatTests.Unit(2, "earth", 53), CombatTests.Unit(2, "earth", 57.8f)), 1);
        world.Step();
        var rules = GameRulesTests.Rules();
        int earth = rules.ElementIndex("earth");
        float water = rules.ArmorMultiplier(rules.ElementIndex("water"), earth), lightning = rules.ArmorMultiplier(rules.ElementIndex("lightning"), earth);
        // 주 대상(대장): 물 7.2 + 감전 증폭 번개 9.6×1.5, 연쇄 대상: 증폭 없는 번개 4.8. 각각 방어·관통 배율을 곱한다.
        Assert.Equal(CombatTests.Find(world, 3).MaxHealth - (7.2f * water + 14.4f * lightning), CombatTests.Find(world, 3).Health, 3);
        Assert.Equal(CombatTests.Find(world, 4).MaxHealth - 4.8f * lightning, CombatTests.Find(world, 4).Health, 3);
        Assert.Equal(1, world.Metrics.Reactions[(int)ReactionKind.Electrocute]);
        // 원거리 원소는 대장을 우선하지 않으므로 다가온 일반 원소로 표적이 옮겨 가도 젖음·감전이 다시 일어난다.
        for (int i = 0; i < 3 * 20; i++) world.Step();
        Assert.True(world.Metrics.Reactions[(int)ReactionKind.Electrocute] >= 2);
    }

    [Fact]
    public void FreezeMultipliesChillWithoutStackingTheSameEffect()
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), CombatTests.Battle(CombatTests.Unit(1, "water", 50, garrison: false), CombatTests.Unit(1, "ice", 50, garrison: false), CombatTests.Unit(2, "earth", 51)), 1);
        world.Step();
        // 냉기(-15%)와 빙결(-40%)을 곱한다: 0.85 × 0.6.
        Assert.Equal(0.51f, CombatTests.Find(world, 3).AttackSpeedMultiplier, 3);
        Assert.Equal(1, world.Metrics.Reactions[(int)ReactionKind.Freeze]);
    }

    [Theory]
    [InlineData("water", "fire", "Steam", 0.7f)]
    [InlineData("earth", "wind", "Sandstorm", 0.8f)]
    public void FixedAreasApplyTheirRangeDebuff(string first, string second, string kind, float multiplier)
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), CombatTests.Battle(CombatTests.Unit(1, first, 50, garrison: false), CombatTests.Unit(1, second, 50, garrison: false), CombatTests.Unit(2, "earth", 51)), 1);
        world.Step();
        Assert.Equal(1, world.Metrics.Reactions[(int)Enum.Parse<ReactionKind>(kind)]);
        Assert.Equal(multiplier, CombatTests.Find(world, 3).RangeMultiplier, 3);
    }

    [Fact]
    public void BurnSpreadCopiesRemainingBurnAndPlasmaHitsTheArea()
    {
        var spread = new SimulationWorld(GameRulesTests.Rules(), CombatTests.Battle(CombatTests.Unit(1, "fire", 50, garrison: false), CombatTests.Unit(1, "wind", 50, garrison: false), CombatTests.Unit(2, "earth", 51.5f), CombatTests.Unit(2, "earth", 54)), 1);
        spread.Step(); spread.Step();
        Assert.Equal(1, spread.Metrics.Reactions[(int)ReactionKind.BurnSpread]);
        Assert.True(CombatTests.Find(spread, 4).Health < CombatTests.Find(spread, 4).MaxHealth);
        var plasma = new SimulationWorld(GameRulesTests.Rules(), CombatTests.Battle(CombatTests.Unit(1, "smoke", 50, garrison: false), CombatTests.Unit(1, "lightning", 50, garrison: false), CombatTests.Unit(2, "earth", 53.5f), CombatTests.Unit(2, "earth", 55)), 1);
        plasma.Step();
        Assert.Equal(1, plasma.Metrics.Reactions[(int)ReactionKind.PlasmaBurst]);
        var rules = GameRulesTests.Rules();
        float chain = 4.8f * rules.ArmorMultiplier(rules.ElementIndex("lightning"), rules.ElementIndex("earth"));
        Assert.True(CombatTests.Find(plasma, 4).Health < CombatTests.Find(plasma, 4).MaxHealth - chain);
    }

    [Fact]
    public void StatusFromAnotherLegionDoesNotTriggerReaction()
    {
        // 번개를 1번 분대 대장으로 둬 분대 중심이 멀리 있는 물 쪽으로 옮겨 가지 않게 한다.
        var setup = CombatTests.Battle(CombatTests.Unit(3, "water", 55, 55, garrison: false), CombatTests.Unit(1, "lightning", 47, garrison: false), CombatTests.Unit(1, "water", 50, 80, garrison: false), CombatTests.Unit(-1, "earth", 53));
        setup.Players[0] = new PlayerSpawn(1, "water", new Vector2(300, 300), new Vector2(47, 50), 4);
        setup.Players.Add(new PlayerSpawn(3, "water", new Vector2(1000, 1000), new Vector2(55, 55), 4));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.Step();
        var rules = GameRulesTests.Rules();
        int earth = rules.ElementIndex("earth");
        // 다른 군단의 젖음이라 감전 없이 물 7.2 + 번개 9.6이 각각 방어·관통 배율로 들어간다.
        Assert.Equal(CombatTests.Find(world, 4).MaxHealth - 7.2f * rules.ArmorMultiplier(rules.ElementIndex("water"), earth) -
            9.6f * rules.ArmorMultiplier(rules.ElementIndex("lightning"), earth), CombatTests.Find(world, 4).Health, 3);
        Assert.Equal(0, world.Metrics.Reactions[(int)ReactionKind.Electrocute]);
    }

    [Theory]
    [InlineData("water", "lightning", ReactionKind.Electrocute, 53)]
    [InlineData("smoke", "lightning", ReactionKind.PlasmaBurst, 53)]
    [InlineData("earth", "wind", ReactionKind.Sandstorm, 51)]
    public void GarrisonEffectsDoNotBecomeLegionReactionSources(string first, string trigger, ReactionKind reaction, float targetX)
    {
        var setup = CombatTests.Battle(CombatTests.Unit(1, first, 50), CombatTests.Unit(1, first, 50, 80, garrison: false), CombatTests.Unit(1, trigger, 50, garrison: false), CombatTests.Unit(2, "earth", targetX));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.Step();
        Assert.Equal(0, world.Metrics.Reactions[(int)reaction]);
    }

    [Fact]
    public void JoiningLaterDoesNotRetroactivelyQualifyAnExistingWetStatus()
    {
        // 수비대 대장(생명)은 집결하지 않으므로 젖음을 건 수비대 물(2번)을 따로 둔다. 번개를 1번 분대 대장으로 둔다.
        var setup = CombatTests.Battle(CombatTests.Unit(1, "life", 44, 55), CombatTests.Unit(1, "water", 50), CombatTests.Unit(1, "lightning", 50, garrison: false), CombatTests.Unit(1, "water", 50, 80, garrison: false), CombatTests.Unit(2, "earth", 53));
        setup.Players[0] = new PlayerSpawn(1, "water", new Vector2(50, 60), new Vector2(50, 50), 4);
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.Step();
        Assert.True(CombatTests.Find(world, 2).Garrison);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Rally(1)));
        world.Step();
        Assert.False(CombatTests.Find(world, 2).Garrison);
        for (int tick = 0; tick < 16; tick++) world.Step();
        Assert.Equal(0, world.Metrics.Reactions[(int)ReactionKind.Electrocute]);
    }

    [Fact]
    public void GarrisonSquadHitsReactLikeAnyOtherSquadButNotAcrossSquads()
    {
        // 4번 분대(수비대)도 일반 분대라 같은 분대의 흙·바람은 모래폭풍을 일으킨다.
        var same = CombatTests.Battle(CombatTests.Unit(1, "earth", 50), CombatTests.Unit(1, "wind", 50), CombatTests.Unit(2, "earth", 51));
        var world = new SimulationWorld(GameRulesTests.Rules(), same, 1);
        world.Step();
        Assert.Equal(1, world.Metrics.Reactions[(int)ReactionKind.Sandstorm]);

        // 군단 흙 표식 뒤에 수비대 흙이 표식을 덮으면, 군단 바람은 다른 분대 표식이라 반응하지 않는다.
        var crossed = CombatTests.Battle(CombatTests.Unit(1, "earth", 50, garrison: false), CombatTests.Unit(1, "earth", 50), CombatTests.Unit(1, "wind", 50, garrison: false), CombatTests.Unit(2, "earth", 51));
        world = new SimulationWorld(GameRulesTests.Rules(), crossed, 1);
        world.Step();
        Assert.Equal(0, world.Metrics.Reactions[(int)ReactionKind.Sandstorm]);
    }

    [Theory]
    [InlineData(false, false, 1, 0.599999, true)]
    [InlineData(false, false, 1, 0.6, false)]
    [InlineData(false, true, 1, 0.799999, true)]
    [InlineData(false, true, 1, 0.8, false)]
    [InlineData(true, false, 1, 0, false)]
    [InlineData(false, false, 0, 0, false)]
    public void ConversionBoundaryAndForbiddenCases(bool tower, bool neutral, int space, double roll, bool expected)
    {
        Assert.Equal(expected, ConversionRules.ShouldConvert(GameRulesTests.Rules(), tower, neutral, space, roll));
    }

    [Fact]
    public void ConversionRestoresHealthKeepsElementAndActsOnNextTick()
    {
        // 2번 진영 대장은 물의 사거리(6) 밖에 둔다. 사거리 안 적 대장이 있으면 그쪽을 먼저 노리기 때문이다.
        // 2번 진영 생명은 원형 진형 칸(동쪽)으로 빠르게 물러나므로, 흙의 서쪽 위에서 출발해 다음 틱에 흙 옆을 지나가게 둔다.
        // 그래야 전향한 흙의 사거리(1.5) 안에 남는다.
        var world = new SimulationWorld(CertainConversion(), CombatTests.Battle(CombatTests.Unit(1, "water", 50), CombatTests.Unit(-1, "earth", 51, hp: 1),
            CombatTests.Unit(2, "life", 57.5f), CombatTests.Unit(2, "life", 50.5f, 51.2f)), 1);
        world.Step();
        var converted = CombatTests.Find(world, 2);
        Assert.Equal(1, converted.OwnerId);
        Assert.Equal(GameRulesTests.Rules().ElementIndex("earth"), converted.Element);
        Assert.Equal(converted.MaxHealth, converted.Health);
        Assert.True(converted.Converted);
        Assert.Equal(1, world.Metrics.Attacks);
        world.Step();
        Assert.True(world.Metrics.Attacks >= 2);
    }

    [Fact]
    public void FailedConversionDropsUndiscountedFlooredCoresOnlyOnce()
    {
        // 이미 전향한 원소도 다시 추첨하므로(2026-12-10) 드롭은 추첨 실패(확률 0)로 만든다.
        var root = GameRulesTests.Data().Root;
        root["economy"]!["conversionChance"] = 0;
        var world = new SimulationWorld(new GameRules(new GameDataDocument(root.ToString())),
            CombatTests.Battle(CombatTests.Unit(1, "water", 100), CombatTests.Unit(2, "decay", 101, hp: 1, converted: true)), 1);
        WorldView winner = world.GetView(1);
        long initialCores = winner.CoreBalance;
        world.Step();
        Assert.Equal(1, world.Metrics.Deaths);
        Assert.Equal(1, world.Metrics.Drops);
        Assert.Equal(0, world.Metrics.Conversions);
        // 붕괴 17 × coreDropRatio 1.0 = 17.
        int drop = GameRulesTests.Rules().DropAmount(GameRulesTests.Rules().ElementIndex("decay"));
        Assert.Equal(17, drop);
        Assert.Equal(drop, Assert.Single(winner.Events, item => item.Kind == SimEventKind.CoreDropped).Amount);
        Assert.Equal(drop, Assert.Single(winner.Events, item => item.Kind == SimEventKind.CorePickedUp).Amount);
        Assert.Equal(initialCores + drop, winner.CoreBalance);
        Assert.Empty(winner.Cores);
        world.Step();
        Assert.Equal(1, world.Metrics.Drops);
        Assert.Equal(1, world.Metrics.Pickups);
    }

    [Fact]
    public void CorePickupUsesDistanceThenPlayerIdAndExpiryPreventsLatePickup()
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(800, 800), new Vector2(50, 50)));
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200, 200), new Vector2(50, 50)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(50, 50)));
        setup.Units.Add(new UnitSpawn(2, "water", new Vector2(50, 50)));
        setup.Cores.Add(new CoreSpawn(new Vector2(50, 50), 8));
        setup.Cores.Add(new CoreSpawn(new Vector2(1500, 1500), 5));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.Step();
        Assert.Equal(8, world.GetView(1).CoreBalance);
        Assert.Equal(0, world.GetView(2).CoreBalance);
        for (int i = 0; i < 1200; i++) world.Step();
        Assert.Equal(0, world.Metrics.DroppedCores);
        Assert.Equal(1, world.Metrics.Pickups);
    }

    [Fact]
    public void LethalHitOwnsConversionAndLaterQueuedHitsCannotOverwriteIt()
    {
        var setup = CombatTests.Battle(CombatTests.Unit(1, "water", 50), CombatTests.Unit(2, "lightning", 60), CombatTests.Unit(3, "earth", 55, hp: 6), CombatTests.Unit(1, "wind", 50, 49));
        // 3번 진영 흙은 대장이라 체력이 배율만큼 커진다(6→12).
        setup.Players.Add(new PlayerSpawn(3, "water", new Vector2(55, 70), new Vector2(1200, 1200), 4));
        var world = new SimulationWorld(CertainConversion(instant: true), setup, 1);
        world.Step();
        Assert.Equal(2, CombatTests.Find(world, 3, observer: 2).OwnerId);
        Assert.False(world.HasConversionCandidates);
        Assert.Equal(2, world.Metrics.Attacks);
        Assert.Equal(1, world.Metrics.Conversions);
        Assert.Equal(1, world.Metrics.Deaths);
    }

    [Fact]
    public void OwnedDotDoesNotRevealADeathOutsideCurrentVision()
    {
        // 이미 전향한 원소도 다시 추첨하므로(2026-12-10) 사망을 확정하려고 처치 전향 확률을 0으로 둔다.
        var root = GameRulesTests.Data().Root;
        root["economy"]!["conversionChance"] = 0;
        var world = new SimulationWorld(new GameRules(new GameDataDocument(root.ToString())),
            CombatTests.Battle(CombatTests.Unit(1, "fire", 50, hp: 1, garrison: false), CombatTests.Unit(2, "earth", 51, hp: 4, converted: true)), 1);
        // 대장 체력은 배율만큼 커지므로(4→8) 첫 타격과 불꽃 지속 피해로 40틱 안에 쓰러진다.
        for (int tick = 0; tick < 40; tick++)
        {
            world.Step();
            Assert.DoesNotContain(world.GetView(1).Events, item => item.Kind is SimEventKind.Death or SimEventKind.CoreDropped);
        }
        Assert.True(world.Metrics.Deaths >= 2);
    }

    [Fact]
    public void SameTickDeathsFreeCapacityBeforeConversion()
    {
        // 각 진영 대장(첫 원소)은 교전 사거리 밖에 둔다. 사거리 안 적 대장이 있으면 그쪽을 먼저 노리기 때문이다.
        GameRules rules = CertainConversion(instant: true);
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(50, 70), new Vector2(50, 50), 1));
        // 일반 원소가 따라잡기 거리(8) 안에 있어야 바로 교전하고 표적은 진형 칸 기준으로 고르므로,
        // 대장은 그 안이되 적 사거리 밖, 그리고 노릴 적이 진형 칸에서 가장 가깝도록 둔다.
        setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(800, 800), new Vector2(51, 44), 4));
        setup.Players.Add(new PlayerSpawn(3, "water", new Vector2(55, 70), new Vector2(51, 58), 4));
        setup.Units.Add(CombatTests.Unit(1, "fire", 44, 49));
        setup.Units.Add(CombatTests.Unit(1, "fire", 50));
        setup.Units.Add(CombatTests.Unit(1, "life", 50, 51.5f, hp: 1));
        setup.Units.Add(CombatTests.Unit(2, "earth", 51, 44, garrison: false));
        setup.Units.Add(CombatTests.Unit(2, "earth", 51, hp: 1, garrison: false));
        setup.Units.Add(CombatTests.Unit(3, "gravity", 51, 58, garrison: false));
        setup.Units.Add(CombatTests.Unit(3, "gravity", 51, 51.5f, garrison: false));
        // 인구를 상한까지 채워 같은 틱 사망이 비운 자리로만 전향이 들어가게 한다.
        int extra = rules.PopulationCap(1) - 3;
        for (int i = 0; i < extra; i++) setup.Units.Add(CombatTests.Unit(1, "earth", 500 + i % 30, 500 + i / 30, garrison: false));
        var world = new SimulationWorld(rules, setup, 1);
        Assert.Equal(rules.PopulationCap(1), world.GetView(1).Population);
        world.Step();
        Assert.Equal(rules.PopulationCap(1), world.GetView(1).Population);
        Assert.Equal(0, world.GetView(1).ReservedPopulation);
        // 생명(3번)은 같은 틱에 중력에게 쓰러져 3번 진영으로 전향되고, 그 빈자리로 흙(5번)이 1번 진영에 전향된다.
        Assert.Equal(3, CombatTests.Find(world, 3).OwnerId);
        Assert.Equal(1, CombatTests.Find(world, 5).OwnerId);
    }
}

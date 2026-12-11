using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>원소 효과·공격 주기·오라와 중복 피해 방지를 확인한다.</summary>
public sealed class CombatTests
{
    internal static WorldSetup Battle(params UnitSpawn[] units)
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(300, 300), new Vector2(50, 50), 4, 100, true, true));
        setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(800, 800), new Vector2(800, 800), 4));
        for (int index = 0; index < setup.Players.Count; index++)
        {
            var player = setup.Players[index];
            var guard = units.FirstOrDefault(unit => unit.OwnerId == player.Id && unit.Garrison);
            if (guard == null) continue;
            // 전투 원소는 기존 자리에 두고 수비대의 본진만 25m 안에 배치한다.
            var home = guard.Position + new Vector2(0, player.Id == 1 ? 20 : -20);
            setup.Players[index] = new PlayerSpawn(player.Id, player.MainElement, home, player.LegionPosition,
                player.BaseLevel, player.Cores, player.NatureForge, player.EnergyForge);
        }
        setup.Units.AddRange(units);
        return setup;
    }
    internal static UnitSpawn Unit(int owner, string element, float x, float y = 50, float? hp = null, bool converted = false, bool garrison = true) => new(owner, element, new Vector2(x, y), hp, converted, owner >= 0 && garrison);
    internal static UnitView Find(SimulationWorld world, int id, int observer = 1) => world.GetView(observer).Units.Single(unit => unit.Id == id);

    [Fact]
    public void NearestTargetUsesIdForEqualDistances()
    {
        // 분대 진형으로 움직이지 않는 중립 둘을 같은 거리에 둔다. 같은 거리면 ID가 작은 쪽을 친다.
        var world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, "water", 50), Unit(-1, "water", 52, 49), Unit(-1, "water", 52, 51)), 1);
        world.Step();
        Assert.True(Find(world, 2).Health < Find(world, 2).MaxHealth);
        Assert.Equal(Find(world, 3).MaxHealth, Find(world, 3).Health);
    }

    [Theory]
    [InlineData("lightning", 9.6f, 4.8f)]
    [InlineData("gravity", 11.2f, 11.2f)]
    public void ChainAndSplashHitEachVictimOnlyOnce(string element, float primary, float secondary)
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, element, 50), Unit(2, "earth", 52), Unit(2, "earth", 54)), 1);
        world.Step();
        var rules = GameRulesTests.Rules();
        float armor = rules.ArmorMultiplier(rules.ElementIndex(element), rules.ElementIndex("earth"));
        // 2번은 상대 분대 대장이라 최대 체력이 배율만큼 크다. 피해는 상성 뒤 방어·관통 배율을 곱한다.
        Assert.Equal(Find(world, 2).MaxHealth - primary * armor, Find(world, 2).Health, 3);
        Assert.Equal(Find(world, 3).MaxHealth - secondary * armor, Find(world, 3).Health, 3);
    }

    [Fact]
    public void PierceIncludesPrimaryInLimitAndRejectsOffAxisTargets()
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, "light", 50), Unit(2, "earth", 52), Unit(2, "earth", 54), Unit(2, "earth", 56), Unit(2, "earth", 58), Unit(2, "earth", 54, 52)), 1);
        world.Step();
        var rules = GameRulesTests.Rules();
        float hit = rules.Elements[rules.ElementIndex("light")].Attack * rules.ArmorMultiplier(rules.ElementIndex("light"), rules.ElementIndex("earth"));
        for (int id = 2; id <= 4; id++) Assert.Equal(Find(world, id).MaxHealth - hit, Find(world, id).Health, 3);
        Assert.Equal(Find(world, 5).MaxHealth, Find(world, 5).Health);
        Assert.Equal(Find(world, 6).MaxHealth, Find(world, 6).Health);
    }

    [Fact]
    public void BurnUsesFixedDeltaAndDoesNotDoubleOnReapplication()
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, "fire", 50), Unit(2, "earth", 51)), 1);
        world.Step();
        float health = Find(world, 2).Health;
        world.Step();
        var rules = GameRulesTests.Rules();
        Assert.Equal(health - 2f * 0.05f * 0.8f * rules.ArmorMultiplier(rules.ElementIndex("fire"), rules.ElementIndex("earth")), Find(world, 2).Health, 3);
    }

    [Fact]
    public void RadiationContinuesAfterItsSourceDiesAndExpires()
    {
        var setup = Battle(Unit(1, "decay", 50, hp: 1), Unit(2, "earth", 51));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.Step();
        float health = Find(world, 2, 2).Health;
        for (int i = 0; i < 100; i++) world.Step();
        float after = Find(world, 2, 2).Health;
        Assert.True(after < health);
        for (int i = 0; i < 10; i++) world.Step();
        Assert.Equal(after, Find(world, 2, 2).Health, 3);
    }

    [Fact]
    public void LifestealUsesActualHealthDamageRatherThanOverkill()
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, "dark_matter", 50, hp: 50), Unit(2, "earth", 51, hp: 1, converted: true)), 1);
        world.Step();
        // 두 유닛 모두 분대 대장이라 시작 체력이 배율만큼 커진다(50→100, 1→2). 흡혈은 실제로 깎인 2의 20%다.
        var rules = GameRulesTests.Rules();
        float multiplier = rules.CaptainHealthMultiplier;
        Assert.Equal(50 * multiplier + 0.2f * multiplier, Find(world, 1).Health, 3);
    }

    [Fact]
    public void ShieldsRefreshOnIntervalAndDuplicateAurasDoNotStack()
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, "magnetism", 50), Unit(1, "magnetism", 50, 51), Unit(2, "water", 54)), 1);
        world.Step();
        Assert.Equal(Find(world, 1).MaxHealth, Find(world, 1).Health);
        var rules = GameRulesTests.Rules();
        float shield = 20 - 9 * rules.ArmorMultiplier(rules.ElementIndex("water"), rules.ElementIndex("magnetism"));
        Assert.Equal(shield, Find(world, 1).Shield, 3);
        world.Step();
        Assert.Equal(shield, Find(world, 1).Shield, 3);
        Assert.Equal(20, Find(world, 2).Shield);
    }

    [Fact]
    public void SmokeAndHasteAurasUseStrongestSingleContribution()
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, "crystal", 50), Unit(1, "crystal", 50, 51), Unit(1, "smoke", 50, 49), Unit(1, "smoke", 50, 49), Unit(2, "water", 53)), 1);
        world.Step();
        Assert.Equal(1.1f, Find(world, 1).AttackSpeedMultiplier, 3);
        Assert.Equal(0.8f, Find(world, 5).RangeMultiplier, 3);
    }

    [Fact]
    public void ReapplyingBurnRefreshesDurationWithoutAddingAnotherDot()
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, "fire", 50), Unit(2, "life", 51)), 1);
        for (int tick = 0; tick < 25; tick++) world.Step();
        float before = Find(world, 2).Health;
        world.Step();
        Assert.Equal(before - 0.1f, Find(world, 2).Health, 3);
    }

    [Fact]
    public void AuraBonusesAreRemovedAfterSourceDiesOrChangesOwner()
    {
        // 오라 원천이 대장이면 대장 사망으로 분대 전체가 전향 가능이 되므로, 사거리 밖에 별도 대장을 먼저 둔다.
        // 원소는 진형 칸으로 빠르게 따라가므로, 물이 수정을 가장 가까운 적으로 고르도록 바람은 조금 떨어뜨려 둔다.
        var world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, "earth", 44, 45), Unit(1, "crystal", 50, hp: 1), Unit(1, "wind", 49, 52), Unit(2, "water", 54)), 1);
        world.Step();
        Assert.Equal(1.1f, Find(world, 3).AttackSpeedMultiplier, 3);
        world.Step();
        Assert.Equal(1, Find(world, 3).AttackSpeedMultiplier);
        world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, "earth", 44, 45), Unit(1, "smoke", 50, hp: 1), Unit(2, "water", 53)), 1);
        world.Step(); world.Step();
        Assert.Equal(1, Find(world, 3, 2).RangeMultiplier);
    }

    [Fact]
    public void LifeHealsItselfAndCapsAtMaxHealth()
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, "life", 50, hp: 78)), 1);
        world.Step();
        // 유일한 원소라 대장이다. 시작 체력 78은 배율로 156이 되고, 치유 10은 최대 체력에서 멈춘다.
        Assert.Equal(Find(world, 1).MaxHealth, Find(world, 1).Health);
    }

    [Fact]
    public void EveryNeutralElementAttacksPlayerUnitsIncludingLife()
    {
        var rules = GameRulesTests.Rules();
        for (int index = 0; index < rules.Elements.Count; index++)
        {
            var setup = Battle(Unit(1, "earth", 50), Unit(-1, rules.Elements[index].Id, 51));
            var world = new SimulationWorld(rules, setup, 1);
            world.Step();
            Assert.Contains(world.GetView(1).Events, item => item.Kind == SimEventKind.Attack &&
                item.OwnerId == -1 && item.SourceId == 2 && item.TargetId == 1 && item.Element == index && item.Amount > 0);
        }
    }

    [Fact]
    public void WorldSpawnedNeutralLifePursuesAndAttacksOutsideItsInitialRange()
    {
        var data = GameRulesTests.Data().Root;
        data["world"]!["visionRadius"] = 130;
        data["neutral"]!["walkSpacingSeconds"] = 30;
        data["neutral"]!["energyZoneFraction"] = 0.1;
        data["neutral"]!["energyGroupRatio"] = 0.5;
        data["neutral"]!["soloChance"] = 1;
        var rules = new GameRules(new GameDataDocument(data.ToString()));
        int life = rules.ElementIndex("life");
        Vector2 center = new Vector2(rules.MapSize / 2);
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "earth", new Vector2(672), center));
        setup.Units.Add(new UnitSpawn(1, "earth", center));
        var world = new SimulationWorld(rules, setup, 2);
        world.EnableEcology(300);
        var observer = world.GetView(1);
        UnitView neutral = observer.Units.First(unit => unit.OwnerId < 0 && unit.Element == life &&
            Vector2.Distance(unit.Position, center) > rules.NeutralAggroRadius + rules.Elements[life].Range);
        Vector2 bait = neutral.Position + Vector2.UnitY * (rules.NeutralAggroRadius - 1);
        Assert.True(world.TryAddPlayer(new PlayerSpawn(2, "earth", new Vector2(1008), bait)));
        Assert.All(world.GetView(2).Units.Where(unit => unit.OwnerId == 2), unit =>
            Assert.True(Vector2.Distance(unit.Position, neutral.Position) > rules.Elements[life].Range));

        bool attacked = false;
        for (int tick = 0; tick < rules.TickRate * 2 && !attacked; tick++)
        {
            world.Step();
            attacked = observer.Events.Any(e => e.Kind == SimEventKind.Attack && e.SourceId == neutral.Id && e.Amount > 0);
        }
        Assert.True(attacked);
        Assert.NotEqual(neutral.Position, Find(world, neutral.Id).Position);
    }

    [Fact]
    public void NonIntegralAttackIntervalKeepsFractionalRemainder()
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), Battle(Unit(1, "wind", 50), Unit(2, "life", 52)), 1);
        for (int i = 0; i < 400; i++) world.Step();
        Assert.InRange(world.Metrics.Attacks, 36, 37);
    }
}

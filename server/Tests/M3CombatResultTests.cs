using System.Numerics;
using ElementalLegion.Shared.Sim;
using Xunit;

namespace ElementalLegion.Tests;

public sealed class M3CombatResultTests
{
    [Fact]
    public void SecondaryChainImpactIsConfirmedAtItsActualVictim()
    {
        var world=new SimulationWorld(GameRulesTests.Rules(),CombatTests.Battle(CombatTests.Unit(1,"lightning",50),CombatTests.Unit(2,"earth",52),CombatTests.Unit(2,"earth",54)),1);
        world.Step();var impact=Assert.Single(world.GetView(1).Events,e=>e.Kind==SimEventKind.Impact&&e.TargetId==3);
        // 3번은 대장(2번) 옆 진형 칸으로 움직이는 중이므로 이번 틱의 실제 위치에서 확정된다.
        Assert.Equal(CombatTests.Find(world,3).Position,impact.Position);var rules=GameRulesTests.Rules();int lightning=rules.ElementIndex("lightning"),earth=rules.ElementIndex("earth");
        // 연쇄 피해 = 공격력 × 연쇄 비율(0.5) × 상성 × 방어 배율.
        Assert.Equal(rules.Elements[lightning].Attack*0.5f*rules.Matchup(lightning,earth)*rules.ArmorMultiplier(lightning,earth),impact.Amount,3);Assert.Equal(1,impact.SourceId);
    }
    [Fact]
    public void LifestealReportsOnlyTheHealthActuallyRestored()
    {
        var world=new SimulationWorld(GameRulesTests.Rules(),CombatTests.Battle(CombatTests.Unit(1,"dark_matter",50,hp:50),CombatTests.Unit(2,"earth",51,hp:1,converted:true)),1);
        world.Step();var heal=Assert.Single(world.GetView(1).Events,e=>e.Kind==SimEventKind.Healed&&e.TargetId==1);
        // 상대 대장은 체력 1이 대장 배율만큼 커진 상태로 시작하므로 실제 입힌 피해는 1×배율이다.
        Assert.Equal(0.2f*GameRulesTests.Rules().CaptainHealthMultiplier,heal.Amount,3);Assert.Equal(new Vector2(50),heal.Position);
    }
}

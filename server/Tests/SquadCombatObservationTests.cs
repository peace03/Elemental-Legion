using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using Xunit;

namespace ElementalLegion.Tests;

public sealed class SquadCombatObservationTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(-1)]
    public void LethalPrimaryAttackUpdatesTheOwnSquadsBeforeTheVictimDisappears(int attacker)
    {
        var rules = GameRulesTests.Rules();
        var setup = CombatTests.Battle(
            CombatTests.Unit(attacker, "light", 50),
            CombatTests.Unit(1, "life", 52, hp: 1));
        // 전투가 보이는 제3자에게도 관측에는 자기 분대의 틱만 들어온다.
        setup.Players.Add(new PlayerSpawn(3, "water", new Vector2(63, 50), new Vector2(63, 50), 4));
        var world = new SimulationWorld(rules, setup, 1);

        Assert.All(world.GetView(1).Squads, squad => Assert.Equal(0L, squad.LastCombatTick));
        world.Step();

        WorldView defender = world.GetView(1);
        Assert.Equal(0, defender.Squads[3].MemberCount);
        Assert.Equal(1L, defender.Squads[3].LastCombatTick);
        Assert.All(defender.Squads.Take(3), squad => Assert.Equal(0L, squad.LastCombatTick));
        Assert.All(world.GetView(3).Squads, squad => Assert.Equal(0L, squad.LastCombatTick));
        if (attacker >= 0)
            Assert.Equal(1L, world.GetView(attacker).Squads[3].LastCombatTick);

        world.Step();
        Assert.Equal(1L, defender.Squads[3].LastCombatTick);

        var writer = new NetDataWriter();
        GameplayCodec.WriteBody(writer, defender, Array.Empty<NetworkEvent>(), 0);
        var frame = new GameplayFrame(rules);
        Assert.True(GameplayCodec.ReadBody(new NetDataReader(writer.CopyData()), rules, frame, defender.Tick, 1, 1));
        Assert.Equal(1L, frame.Squads[3].LastCombatTick);
    }

    [Fact]
    public void ChainHitUpdatesTheSecondaryTargetsOwnSquad()
    {
        var setup = CombatTests.Battle(
            CombatTests.Unit(1, "lightning", 50),
            CombatTests.Unit(2, "life", 52),
            CombatTests.Unit(2, "life", 54, garrison: false));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);

        world.Step();

        WorldView defender = world.GetView(2);
        Assert.Contains(defender.Events, item => item.Kind == SimEventKind.Impact && item.TargetId == 3);
        Assert.Equal(1L, defender.Squads[3].LastCombatTick);
        Assert.Equal(1L, defender.Squads[0].LastCombatTick);
    }

    [Fact]
    public void SiegeAttackUpdatesTheAttackingSquadButNoSquadAtTheTargetBase()
    {
        Vector2 targetBase = new(200);
        Vector2 attackerPosition = targetBase + new Vector2(7, 0);
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "earth", new Vector2(400), attackerPosition));
        setup.Players.Add(new PlayerSpawn(2, "water", targetBase, targetBase + new Vector2(0, 30)));
        setup.Units.Add(new UnitSpawn(1, "earth", attackerPosition));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);

        world.Step();

        Assert.Contains(world.GetView(1).Events, item =>
            item.Kind == SimEventKind.Attack && item.TargetKind == ObservedEntityKind.Building);
        Assert.Equal(1L, world.GetView(1).Squads[0].LastCombatTick);
        Assert.All(world.GetView(2).Squads, squad => Assert.Equal(0L, squad.LastCombatTick));
    }

    [Fact]
    public void TowerAttackUpdatesTheReinforcementDestinationOnTheDeathTick()
    {
        var rules = GameRulesTests.Rules();
        // 4번 분대 대장(1번)은 탑 사거리 밖에 남고, 옮겨 가던 2번 원소가 탑에 쓰러진다.
        var setup = CombatTests.Battle(CombatTests.Unit(1, "life", 46), CombatTests.Unit(1, "life", 50, hp: 1));
        var world = new SimulationWorld(rules, setup, 1);
        var state = (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(world)!;
        state.AddBuilding(state.PlayerById[2], BuildingKind.NatureTower, new Vector2(54, 50), rules.ElementIndex("lightning"));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(1, 4, 2)));

        world.Step();

        WorldView view = world.GetView(1);
        Assert.Equal(1, view.Population);
        Assert.Equal(1L, view.Squads[1].LastCombatTick);
        Assert.Equal(0L, view.Squads[3].LastCombatTick);
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(3L)]
    public void ObservationRejectsInvalidSquadCombatTicks(long invalidTick)
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        world.Step();
        world.Step();
        WorldView view = world.GetView(1);
        SquadView squad = view.Squads[0];
        view.SquadBuffer[0] = new SquadView(squad.Id, squad.Position, squad.Direction, squad.Heading,
            squad.Destination, squad.Order, squad.AppliedSequence, squad.JoinedCount, squad.ReinforcingCount,
            squad.ReservedPopulation, squad.MovementRevision, invalidTick);
        var writer = new NetDataWriter();
        GameplayCodec.WriteBody(writer, view, Array.Empty<NetworkEvent>(), 0);
        Assert.False(GameplayCodec.ReadBody(new NetDataReader(writer.CopyData()), rules,
            new GameplayFrame(rules), view.Tick, 1, 1));
    }
}

using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using Xunit;
using Xunit.Abstractions;

namespace ElementalLegion.Tests;

/// <summary>같은 24기 대 12기 전투에서 수비 명령에 따른 서버 관측을 비교한다.</summary>
public sealed class EvacuationBattleTests(ITestOutputHelper output)
{
    [Fact]
    public void DefenseChoicesChangeTheOutcomeOfA24Against12Assault()
    {
        var held = Assault(Response.Defend);
        var moved = Assault(Response.Evacuate);
        var ignored = Assault(Response.Ignore);
        var occupied = Assault(Response.EvacuateBlocked);

        Assert.True(held.Survived);
        Assert.True(held.OldSiteFacilities > 0);
        Assert.True(moved.Survived && moved.Evacuated);
        Assert.True(moved.OldSiteRuins > 0);
        Assert.Equal(moved.CastTicks, moved.ResolutionTick - moved.CastStartTick);
        Assert.False(ignored.Survived);
        Assert.False(occupied.Survived);
        Assert.Equal(CommandFailure.InvalidPlacement, occupied.Failure);
        Assert.Equal(1, ignored.SiegeWins);
        Assert.Equal(1, occupied.SiegeWins);
        Assert.Equal(0, moved.SiegeWins);
        Assert.Equal(ignored.FirstAlarmTick, moved.FirstAlarmTick);
        Assert.Equal(ignored.FirstHullWarningTick, moved.FirstHullWarningTick);
        Assert.Equal(ignored.WarningTicks, ignored.WarningEndTick - ignored.FirstHullWarningTick);
        Assert.True(ignored.FirstHullDamageTick >= ignored.WarningEndTick);
    }

    private Result Assault(Response response)
    {
        bool blocked = response == Response.EvacuateBlocked;
        GameRules rules = GameRulesTests.Rules().ForRoom(blocked ? 3 : 2);
        var layout = WorldMapLayout.Create(rules);
        var start = layout.SettlementSites[0];
        var other = layout.SettlementSites[2];
        var retreat = layout.RetreatSites[0];
        var setup = new WorldSetup { MapLayoutVersion = WorldMapLayout.CurrentVersion };
        Vector2 attackerStage = start.Position + new Vector2(53, 0);
        Vector2 defenderStage = retreat.Position + new Vector2(19, 0);
        setup.Players.Add(new PlayerSpawn(1, "water", start.Position, defenderStage, baseLevel: 4, cores: 250, natureForge: true));
        setup.Players.Add(new PlayerSpawn(2, "fire", other.Position, attackerStage, baseLevel: 4));
        AddUnits(setup, 1, "lightning", defenderStage, 12);
        AddUnits(setup, 2, "fire", attackerStage, 24);
        if (blocked)
        {
            Vector2 blockingPosition = retreat.Position - new Vector2(14, 0);
            setup.Players.Add(new PlayerSpawn(3, "earth", layout.SettlementSites[4].Position, blockingPosition));
            setup.Units.Add(new UnitSpawn(3, "earth", blockingPosition));
        }

        var world = new SimulationWorld(rules, setup, 6341);
        var defender = world.GetView(1);
        var attacker = world.GetView(2);
        Assert.Equal(12, defender.Population);
        Assert.Equal(24, attacker.Population);
        ulong sequence = 0;
        foreach (Vector2 offset in new[] { new Vector2(18, 4), new Vector2(18, -4), new Vector2(-18, 0) })
        {
            Vector2 position = start.Position + offset;
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Build(++sequence, BuildingKind.NatureTower,
                (int)(position.X / rules.BuildGridSize), (int)(position.Y / rules.BuildGridSize), rules.ElementIndex("lightning"))));
        }
        world.Step();
        Assert.All(defender.Events, evt => Assert.True(evt.Kind != SimEventKind.CommandRejected,
            $"Construction command {evt.Sequence} was rejected: {(CommandFailure)evt.Detail}"));
        long constructionEnd = defender.Tick + rules.BuildingConstructionTicks(BuildingKind.NatureTower);
        while (defender.Tick < constructionEnd) world.Step();
        Assert.Equal(3, defender.Buildings.Count(building => building.Kind == BuildingKind.NatureTower && !building.IsUnderConstruction));
        Assert.True((defender.Evacuation.ScoutedSites & EvacuationSystem.SiteMask(retreat.Id)) != 0);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(2, SimCommand.MoveTo(1, 1, start.Position)));

        long began = defender.Tick;
        long firstAlarm = 0, firstWarning = 0, warningEnd = 0, firstHullDamage = 0, castStart = 0, resolution = 0;
        float startHealth = defender.Buildings.Single(building => building.OwnerId == 1 && building.Kind == BuildingKind.Base).Health;
        CommandFailure failure = CommandFailure.None;
        bool ordered = false, counterattacked = false;
        long end = began + 150 * rules.TickRate;
        while (attacker.Tick < end && world.TryGetView(1, out _))
        {
            world.Step();
            if (firstAlarm == 0 && defender.Events.Any(evt => evt.Kind == SimEventKind.BaseUnderAttack))
                firstAlarm = defender.Tick;
            if (firstWarning == 0 && defender.Evacuation.WarningEndTick != 0)
            {
                firstWarning = defender.Tick;
                warningEnd = defender.Evacuation.WarningEndTick;
                Assert.Contains(defender.Events, evt => evt.Kind == SimEventKind.BaseUnderAttack && evt.Position == start.Position && evt.Amount == 0);
            }
            if (firstHullDamage == 0 && defender.Buildings.Any(building =>
                building.OwnerId == 1 && building.Kind == BuildingKind.Base && building.Health < startHealth))
                firstHullDamage = defender.Tick;
            if (!ordered && (response == Response.Defend ? firstAlarm != 0 : firstWarning != 0))
            {
                if (response == Response.Defend)
                    Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Recall(++sequence, 1)));
                if (response == Response.Evacuate || blocked)
                    Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Evacuate(++sequence, retreat.Id)));
                ordered = true;
            }
            if (response == Response.Defend && ordered && !counterattacked && defender.RecallSquad == 0 && defender.RecallReadyTick != 0)
            {
                Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.MoveTo(++sequence, 1, start.Position + new Vector2(11, 7))));
                counterattacked = true;
            }
            if (castStart == 0 && defender.Evacuation.EndTick != 0) castStart = defender.Tick;
            if (resolution == 0 && defender.Evacuation.Used) resolution = defender.Tick;
            foreach (SimEvent evt in defender.Events)
                if (evt.Kind == SimEventKind.CommandRejected) failure = (CommandFailure)evt.Detail;
        }

        bool survived = world.TryGetView(1, out _);
        int ruins = defender.Buildings.Count(building => building.OwnerId == 1 && building.Abandoned);
        int facilities = defender.Buildings.Count(building => building.OwnerId == 1 && building.Kind != BuildingKind.Base && !building.Abandoned);
        float hp = survived ? defender.Buildings.Single(building => building.OwnerId == 1 && building.Kind == BuildingKind.Base).Health : 0;
        output.WriteLine(FormattableString.Invariant($"{response}: tickRate={rules.TickRate} attackStart={began} firstAlarm={firstAlarm} firstWarning={firstWarning} warningEnd={warningEnd} firstHullDamage={firstHullDamage} castStart={castStart} relocation={resolution} outcomeTick={attacker.Tick} survived={survived} hp={hp} lastDefenderViewTick={defender.Tick} cores={defender.CoreBalance} defenders={defender.Population} attackers={attacker.Population} facilities={facilities} ruins={ruins} attackWins={attacker.BattleWins} failure={failure}"));
        return new Result(survived, defender.Evacuation.Used, facilities, ruins, attacker.BattleWins, failure,
            firstAlarm, firstWarning, warningEnd, firstHullDamage, rules.SiegeWarningTicks, castStart, resolution, rules.EvacuationCastTicks);
    }

    private static void AddUnits(WorldSetup setup, int owner, string element, Vector2 center, int count)
    {
        for (int index = 0; index < count; index++)
        {
            Vector2 spread = new((index % 4 - 1.5f) * 1.5f, (index / 4 - (count / 4 - 1) * 0.5f) * 1.5f);
            setup.Units.Add(new UnitSpawn(owner, element, center + spread));
        }
    }

    private enum Response { Defend, Evacuate, Ignore, EvacuateBlocked }

    private readonly record struct Result(bool Survived, bool Evacuated, int OldSiteFacilities, int OldSiteRuins,
        long SiegeWins, CommandFailure Failure, long FirstAlarmTick, long FirstHullWarningTick, long WarningEndTick,
        long FirstHullDamageTick, long WarningTicks, long CastStartTick, long ResolutionTick, long CastTicks);
}

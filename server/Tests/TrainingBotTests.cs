using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>양성 예약·수비대·공용 봇과 시드 재현성을 확인한다.</summary>
public sealed class TrainingBotTests
{
    [Fact]
    public void TrainingReservesFundsAndPopulationThenCreatesGarrison()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        RuleTestSupport.GrantRoster(world);
        var view = world.GetView(1);
        int water = rules.ElementIndex("water"), fire = rules.ElementIndex("fire"), light = rules.ElementIndex("light");
        world.TryEnqueue(1, SimCommand.Train(1, "water"));
        world.TryEnqueue(1, SimCommand.Train(2, "fire"));
        world.TryEnqueue(1, SimCommand.Train(3, "light"));
        world.Step();
        Assert.Equal(100 - 5 - 10 - 17, view.CoreBalance);
        Assert.Equal(3, view.ReservedPopulation);
        // 응집로(물·불)와 점화로(빛)는 각자 대기열에서 동시에 양성한다.
        Assert.Equal(water, view.TrainingLanes[0].Element);
        Assert.Equal(light, view.TrainingLanes[1].Element);
        Assert.Equal(1, view.TrainingLanes[1].StartTick);
        Assert.Equal(new[] { fire }, view.TrainingQueue.Select(order => order.Element));
        Assert.Equal(1 + 6 * rules.TickRate, view.TrainingLanes[0].EndTick);
        while (view.Tick < view.TrainingLanes[0].EndTick - 1) world.Step();
        Assert.Equal(0, view.Population);
        world.Step();
        Assert.Equal(fire, view.TrainingLanes[0].Element);
        Assert.Equal(8 * rules.TickRate, view.TrainingLanes[0].EndTick - view.TrainingLanes[0].StartTick);
        while (view.IsTraining) world.Step();
        Assert.Equal(100 - 5 - 10 - 17, view.CoreBalance);
        Assert.Equal(0, view.ReservedPopulation);
        Assert.Equal(new[] { water, fire, light }.OrderBy(element => element), view.Units.Select(unit => unit.Element).OrderBy(element => element));
        Assert.All(view.Units, unit => Assert.True(unit.Garrison));
    }

    [Fact]
    public void CancelRefundsOnlyTheSelectedWaitingOrder()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        RuleTestSupport.GrantRoster(world);
        var view = world.GetView(1);
        world.TryEnqueue(1, SimCommand.Train(1, "water"));
        world.TryEnqueue(1, SimCommand.Train(2, "fire"));
        world.TryEnqueue(1, SimCommand.Train(3, "fire"));
        world.Step();
        long due = view.TrainingLanes[0].EndTick;

        world.TryEnqueue(1, SimCommand.CancelTraining(4, 3));
        world.TryEnqueue(1, SimCommand.CancelTraining(5, 3));
        world.TryEnqueue(1, SimCommand.CancelTraining(6, 1));
        world.Step();
        Assert.Equal(100 - 5 - 10, view.CoreBalance);
        Assert.Equal(2, view.ReservedPopulation);
        Assert.Equal(2UL, Assert.Single(view.TrainingQueue).Id);
        Assert.Equal(due, view.TrainingLanes[0].EndTick);
        Assert.Equal(2, view.Events.Count(e => e.Kind == SimEventKind.CommandRejected &&
            e.Detail == (int)CommandFailure.TrainingNotWaiting));
    }

    [Theory]
    [InlineData(0, 4, "water", CommandFailure.InsufficientCores)]
    [InlineData(100, 1, "light", CommandFailure.NotUnlocked)]
    public void TrainingRejectionsPreserveFunds(int cores, int level, string element, CommandFailure reason)
    {
        var world = new SimulationWorld(GameRulesTests.Rules(), WorldCoreTests.Setup(cores: cores, level: level), 1);
        RuleTestSupport.GrantRoster(world);
        world.TryEnqueue(1, SimCommand.Train(1, element));
        world.Step();
        Assert.Equal(cores, world.GetView(1).CoreBalance);
        Assert.Equal(0, world.GetView(1).ReservedPopulation);
        Assert.Equal(reason, (CommandFailure)Assert.Single(world.GetView(1).Events).Detail);
    }

    [Fact]
    public void TrainingReservationPreventsConversionFromTakingItsSlot()
    {
        var setup = CombatTests.Battle(CombatTests.Unit(1, "water", 50, garrison: false), CombatTests.Unit(2, "earth", 51, hp: 1));
        setup.Players[0] = new PlayerSpawn(1, "water", new Vector2(300, 300), new Vector2(50, 50), 1, 100, true);
        // 수비 상한과 별개로 총 인구의 예약이 전향을 막는지 확인한다.
        var rules = ReactionEconomyTests.CertainConversion();
        for (int i = 0; i < rules.PopulationCap(1) - 3; i++) setup.Units.Add(CombatTests.Unit(1, "earth", 500 + i, 500, garrison: false));
        var world = new SimulationWorld(rules, setup, 1);
        RuleTestSupport.GrantRoster(world);
        world.TryEnqueue(1, SimCommand.Train(1, "water"));
        world.TryEnqueue(1, SimCommand.Train(2, "fire"));
        world.TryEnqueue(1, SimCommand.Train(3, "earth"));
        world.Step();
        var view = world.GetView(1);
        Assert.Equal(rules.PopulationCap(1) - 2, view.Population);
        Assert.Equal(2, view.ReservedPopulation);
        // 물 5 + 불 10을 내고, 전향된 흙이 떨어뜨린 핵을 줍는다.
        Assert.Equal(100 - 5 - 10 + rules.DropAmount(rules.ElementIndex("earth")), view.CoreBalance);
        Assert.Contains(view.Events, e => e.Sequence == 3 && e.Detail == (int)CommandFailure.PopulationCap);
        Assert.Equal(0, world.Metrics.Conversions);
        Assert.Equal(1, world.Metrics.Drops);
        Assert.Equal(1, world.Metrics.Pickups);
        Assert.True(world.BeginGhost(1));
        // 유령 전환은 진행·대기 주문을 모두 환불하므로 주운 핵만 남는다.
        Assert.Equal(100 + rules.DropAmount(rules.ElementIndex("earth")), view.CoreBalance);
        Assert.Equal(0, view.ReservedPopulation);
        Assert.False(view.IsTraining);
        Assert.Empty(view.TrainingQueue);
    }

    [Fact]
    public void NearbyGarrisonWaitsForRallyThenMovesAtItsConfiguredSpeed()
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200, 200), new Vector2(200, 218)));
        // 수비대 대장(1번)은 분대를 떠나지 않으므로 집결할 예비 병력(2번)을 따로 둔다.
        setup.Units.Add(CombatTests.Unit(1, "earth", 190, 200));
        setup.Units.Add(CombatTests.Unit(1, "earth", 200, 207.5f));
        // 집결 대상 1번 분대에도 대장(3번)이 있어야 분대 중심이 존재한다.
        setup.Units.Add(CombatTests.Unit(1, "water", 200, 218, garrison: false));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.Step();
        UnitView Reserve() => Assert.Single(world.GetView(1).Units, unit => unit.Id == 2);
        Assert.True(Reserve().Garrison);
        Assert.False(world.GetView(1).IsRallying);
        Vector2 waiting = Reserve().Position;
        world.TryEnqueue(1, SimCommand.Rally(1)); world.Step();
        var unit = Reserve();
        Assert.Equal(7f * 1.3f * 0.05f, Vector2.Distance(waiting, unit.Position), 3);
        Assert.True(unit.Garrison);
        Assert.True(world.GetView(1).IsRallying);
        for (int tick = 0; tick < 40 && world.GetView(1).IsRallying; tick++) world.Step();
        Assert.False(Reserve().Garrison);
        Assert.Equal(1, world.GetView(1).GarrisonArrivals);
    }

    [Fact]
    public void DistantRallyingGarrisonWaitsUntilItReachesTheLegion()
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200, 200), new Vector2(500, 500)));
        setup.Units.Add(CombatTests.Unit(1, "earth", 190, 200));
        setup.Units.Add(CombatTests.Unit(1, "earth", 200, 207.5f));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(500, 500)));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        world.TryEnqueue(1, SimCommand.Rally(1));
        world.Step();
        Assert.True(Assert.Single(world.GetView(1).Units, unit => unit.Id == 2).Garrison);
        Assert.True(world.GetView(1).IsRallying);
    }

    [Fact]
    public void TrainingPlacesNewReservesInFreeSlots()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, WorldCoreTests.Setup(), 1);
        var view = world.GetView(1);
        for (ulong sequence = 1; sequence <= 3; sequence++)
        {
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(sequence, "water")));
            for (int tick = 0; tick < rules.TickRate * 10 && view.TrainedCount < (long)sequence; tick++) world.Step();
            Assert.Equal((long)sequence, view.TrainedCount);
            Assert.Equal((int)sequence, view.GarrisonCount);
            UnitView newUnit = view.Units[^1];
            foreach (UnitView unit in view.Units)
                if (unit.Id != newUnit.Id)
                    Assert.True(Vector2.Distance(unit.Position, newUnit.Position) >= rules.MinimumSeparation);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RallyOnlySendsReservesThatAlreadyExisted(bool hasReserve)
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        var basePosition = new Vector2(200, 200);
        var reservePosition = basePosition + new Vector2(0, rules.BaseRadius + rules.SlotSpacing);
        setup.Players.Add(new PlayerSpawn(1, "water", basePosition, new Vector2(200, 500), 1, 100, true));
        // 수비대 대장은 반대편에 둔다. 대장도 집결 대상이지만 일반 원소를 먼저 보내므로 1기만 집결시켜 대장을 남긴다.
        setup.Units.Add(new UnitSpawn(1, "earth", basePosition - new Vector2(0, rules.BaseRadius + rules.SlotSpacing), garrison: true));
        if (hasReserve) setup.Units.Add(new UnitSpawn(1, "earth", reservePosition, garrison: true));
        setup.Units.Add(new UnitSpawn(1, "wind", new Vector2(200, 500)));
        var world = new SimulationWorld(rules, setup, 1);

        if (hasReserve) Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Rally(1, 1, 1)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(2, "water")));
        int ticks = (int)Math.Ceiling(rules.NatureTrainSeconds * rules.TickRate) + 4;
        for (int tick = 0; tick < ticks; tick++) world.Step();

        WorldView view = world.GetView(1);
        UnitView trained = Assert.Single(view.Units, unit => unit.Element == rules.ElementIndex("water"));
        Assert.True(trained.Garrison);
        // 새 예비 병력은 수비대 대장 주변 빈 자리에 놓인다.
        Assert.InRange(Vector2.Distance(trained.Position, basePosition), 0, rules.GarrisonRadius);
        Vector2 trainedPosition = trained.Position;
        Assert.Equal(hasReserve, view.IsRallying);
        Assert.Equal(hasReserve ? 1 : 0, view.RallyingCount);
        Assert.Equal(2, view.GarrisonCount - view.RallyingCount);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Rally(3, 1, 1)));
        // 집결 출발 틱에는 아직 걷지 않는다. 원형 진형에서는 새 원소가 이미 제자리에 서 있으므로 한 틱 더 본다.
        world.Step();
        world.Step();
        Assert.NotEqual(trainedPosition, Assert.Single(view.Units, unit => unit.Id == trained.Id).Position);
        Assert.Equal(hasReserve ? 2 : 1, view.RallyingCount);
        Assert.Equal(view.GarrisonCount - 1, view.RallyingCount);
    }

    [Fact]
    public void BotUsesOnlyItsViewAndNormalCommandAdmission()
    {
        var rules = GameRulesTests.Rules();
        var setup = WorldCoreTests.Setup();
        setup.Units.Add(CombatTests.Unit(1, "water", 50, garrison: false));
        setup.Units.Add(CombatTests.Unit(-1, "earth", 60));
        var world = new SimulationWorld(rules, setup, 1);
        var bot = new BotBrain(rules, 1);
        SimCommand command = bot.Decide(world.GetView(1))!.Value;
        Assert.Equal(CommandKind.MoveDir, command.Kind);
        Assert.True(command.Direction.X > 0);
        Assert.Null(bot.Decide(world.GetView(1)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, command));
    }

    [Fact]
    public void MatchBotApproachesVisibleNeutralWhenNoCoreOrForgeExists()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200), new Vector2(200, 220)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(200, 220)));
        setup.Units.Add(new UnitSpawn(-1, "earth", new Vector2(224, 220)));
        var world = new SimulationWorld(rules, setup, 1);
        WorldView view = world.GetView(1);
        Assert.Empty(view.Cores);
        Assert.Contains(view.Units, unit => unit.OwnerId < 0);
        Assert.Equal(Vector2.UnitX, new BotBrain(rules, 1, playMatch: true).Decide(view)!.Value.Direction);
    }

    [Fact]
    public void MatchBotUsesAnUnlockedNextCollectorRank()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(143, 100), new Vector2(143, 100),
            baseLevel: 2, cores: 100, natureForge: true));
        var world = new SimulationWorld(rules, setup, 1);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Build(1, BuildingKind.Collector, 128, 100)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(2, "water")));
        for (int tick = 0; tick < rules.TickRate * 7; tick++) world.Step();
        WorldView view = world.GetView(1);
        BuildingView collector = Assert.Single(view.Buildings, building => building.Kind == BuildingKind.Collector);
        Assert.False(collector.IsUnderConstruction);
        SimCommand command = new BotBrain(rules, 1, playMatch: true).Decide(view)!.Value;
        Assert.Equal(CommandKind.UpgradeFacility, command.Kind);
        Assert.Equal(collector.Id, command.BuildingId);
        Assert.Equal(FacilityUpgradeBranch.A, command.UpgradeBranch);
        Assert.Equal((byte)1, command.TargetRank);
    }

    [Fact]
    public void SameSeedAndInputsProduceSameObservableStateAndEvents()
    {
        var rules = GameRulesTests.Rules();
        var setup = CombatTests.Battle(CombatTests.Unit(1, "water", 50, garrison: false), CombatTests.Unit(1, "lightning", 50, garrison: false), CombatTests.Unit(2, "earth", 53));
        var first = new SimulationWorld(rules, setup, 42);
        var second = new SimulationWorld(rules, setup, 42);
        for (int tick = 0; tick < 300; tick++)
        {
            first.Step(); second.Step();
            Assert.Equal(first.GetView(1).Units.ToArray(), second.GetView(1).Units.ToArray());
            Assert.Equal(first.GetView(1).Events.ToArray(), second.GetView(1).Events.ToArray());
            Assert.Equal(first.GetView(1).CoreBalance, second.GetView(1).CoreBalance);
        }
    }
}

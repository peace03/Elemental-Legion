using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Sim;
using ElementalLegion.Shared.Data;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>M3가 전송할 자기 상태·관측 건물·전투 출처의 실제 시뮬레이션 계약을 검사한다.</summary>
public sealed class M3ObservationTests
{
    [Fact]
    public void SharedObservationPreservesOrderPrivateSquadFieldsAndLastSeenEventIdentity()
    {
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        Vector2 contact = new(220, 200);
        setup.Players.Add(new PlayerSpawn(20, "water", new Vector2(200), contact));
        setup.Players.Add(new PlayerSpawn(7, "earth", new Vector2(240, 200), contact));
        setup.Players.Add(new PlayerSpawn(9, "fire", new Vector2(900), new Vector2(900)));
        setup.Units.Add(new UnitSpawn(7, "earth", contact));
        setup.Units.Add(new UnitSpawn(20, "water", contact));
        setup.Units.Add(new UnitSpawn(7, "earth", new Vector2(900)));
        var world = new SimulationWorld(rules, setup, 1);
        WorldState state = State(world);
        UnitState departing = state.Units[0], transfer = state.Units[1], unknown = state.Units[2];
        transfer.SquadId = 0;
        transfer.DestinationSquadId = 2;
        transfer.IsReinforcing = transfer.IsSquadTransfer = true;
        transfer.Haste = 1;
        departing.Position = unknown.Position;
        state.Events.Add(new SimEvent(SimEventKind.Attack, 7, departing.Id, transfer.Id, contact,
            element: departing.Element, sourcePosition: contact, hasSourcePosition: true));
        state.Events.Add(new SimEvent(SimEventKind.Attack, 7, unknown.Id, transfer.Id, contact,
            element: unknown.Element, sourcePosition: contact, hasSourcePosition: true));
        state.Events.Add(new SimEvent(SimEventKind.CommandApplied, 20, 0, 0, contact, sequence: 3));

        VisibilitySystem.Refresh(state);

        WorldView ownView = world.GetView(20);
        Assert.Equal(new[] { transfer.Id }, ownView.Units.Select(unit => unit.Id));
        Assert.Equal(new[] { departing.Id, transfer.Id, unknown.Id }, world.GetView(7).Units.Select(unit => unit.Id));
        Assert.True(ownView.Units.Single().IsSquadTransfer);
        Assert.Equal((byte)2, ownView.Units.Single().DestinationSquadId);
        UnitView observed = world.GetView(7).Units.Single(unit => unit.Id == transfer.Id);
        Assert.True(observed.IsReinforcing);
        Assert.False(observed.IsSquadTransfer);
        Assert.Equal((byte)0, observed.DestinationSquadId);
        Assert.Equal((ushort)(1 << 7), observed.StatusMask);
        Assert.Equal(observed.StatusMask, ownView.Units.Single().StatusMask);
        Assert.Collection(ownView.Events,
            seen => { Assert.Equal(departing.Id, seen.SourceId); Assert.True(seen.HasSourcePosition); Assert.Equal(contact, seen.SourcePosition); },
            hidden => { Assert.Equal(0, hidden.SourceId); Assert.Equal(-1, hidden.OwnerId); Assert.Equal(-1, hidden.Element); Assert.False(hidden.HasSourcePosition); },
            receipt => { Assert.Equal(SimEventKind.CommandApplied, receipt.Kind); Assert.Equal(3UL, receipt.Sequence); });
        Assert.DoesNotContain(world.GetView(7).Events, item => item.Kind == SimEventKind.CommandApplied);
        Assert.Empty(world.GetView(9).Events);

        VisibilitySystem.Refresh(state);

        Assert.Equal(0, ownView.Events[0].SourceId);
        Assert.False(ownView.Events[0].HasSourcePosition);
    }

    [Fact]
    public void ReusedPlayerIdAndSlotDoNotInheritTheDepartedPlayersObservation()
    {
        Vector2 contact = new(200);
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", contact, contact));
        setup.Units.Add(new UnitSpawn(-1, "earth", contact));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        WorldState state = State(world);
        PlayerState departed = state.Players[0];
        UnitState source = state.Units[0];
        Assert.Contains(departed.View.Units, unit => unit.Id == source.Id);
        departed.BaseDestroyed = true;
        PlayerLifecycle.Resolve(state, new EconomySystem());
        source.Position = new Vector2(900);
        state.Events.Add(AttackFromPreviousPosition(source, contact));

        Assert.True(world.TryAddPlayer(new PlayerSpawn(departed.Id, "water", contact, contact)));

        Assert.Equal(departed.Slot, state.Players[0].Slot);
        AssertHiddenSource(world.GetView(departed.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoreOnlyRemembersObservationsMadeAfterRestoring(bool migrate)
    {
        Vector2 contact = new(200);
        var rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", contact, contact));
        setup.Units.Add(new UnitSpawn(-1, "earth", contact));
        var original = new SimulationWorld(rules, setup, 1);
        WorldState state = State(original);
        UnitState source = state.Units[0];
        Assert.Contains(original.GetView(1).Units, unit => unit.Id == source.Id);
        source.Position = new Vector2(900);
        SimulationWorld restored = migrate
            ? SimulationWorld.RestoreMigrationState(rules, original.CaptureMigrationState())
            : SimulationWorld.RestoreCheckpoint(rules, original.CaptureCheckpoint());
        WorldState restoredState = State(restored);
        restoredState.Events.Add(AttackFromPreviousPosition(source, contact));
        VisibilitySystem.Refresh(restoredState);
        AssertHiddenSource(restored.GetView(1));

        state.Events.Add(AttackFromPreviousPosition(source, contact));
        VisibilitySystem.Refresh(state);
        Assert.Equal(source.Id, Assert.Single(original.GetView(1).Events).SourceId);
    }

    [Fact]
    public void OwnBuildingsTrainingAndCompositionAreReadOnlyObservations()
    {
        var rules=GameRulesTests.Rules();var setup=new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1,"water",new Vector2(100),new Vector2(120),3,100,true,true));
        setup.Players.Add(new PlayerSpawn(2,"fire",new Vector2(1400),new Vector2(1400)));
        setup.Units.Add(new UnitSpawn(1,"water",new Vector2(120),garrison:true));
        var world=new SimulationWorld(rules,setup,1);var view=world.GetView(1);
        Assert.Equal(3,view.Buildings.Count);Assert.All(view.Buildings,b=>Assert.Equal(1,b.OwnerId));
        Assert.Equal(3,view.Buildings.Select(b=>b.Id).Distinct().Count());
        Assert.Equal(1,view.GarrisonCount);Assert.Equal(1,view.ElementCounts[rules.ElementIndex("water")]);
        Assert.True(view.CanSeePoint(new Vector2(120)));Assert.False(view.CanSeePoint(new Vector2(1400)));
        world.TryEnqueue(1,SimCommand.Train(1,"water"));world.Step();
        Assert.Equal(rules.ElementIndex("water"),view.TrainingLanes[0].Element);Assert.Equal(1,view.TrainingLanes[0].StartTick);
        Assert.Equal(1+(long)(rules.TrainingSeconds(view.TrainingLanes[0].Element,view.MainElement)*rules.TickRate),view.TrainingLanes[0].EndTick);
        Assert.Equal(0,view.TrainedCount);Assert.Equal(0,view.ConvertedCount);
        for(int i=0;i<(int)(rules.NatureTrainSeconds*rules.TickRate);i++)world.Step();
        Assert.Equal(1,view.TrainedCount);Assert.Equal(2,view.Population);
    }

    [Fact]
    public void HealingHasConfirmedAmountAndObservedSourcePosition()
    {
        var rules=GameRulesTests.Rules();var setup=new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1,"water",new Vector2(1000),new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1,"life",new Vector2(100)));
        setup.Units.Add(new UnitSpawn(1,"water",new Vector2(101,100),health:1));
        var world=new SimulationWorld(rules,setup,1);world.Step();var view=world.GetView(1);
        var heal=Assert.Single(view.Events,e=>e.Kind==SimEventKind.Healed);
        Assert.True(heal.Amount>0);Assert.True(heal.HasSourcePosition);
        Assert.Equal(rules.ElementIndex("life"),heal.Element);
        Assert.Equal(view.Units.Single(u=>u.Id==heal.SourceId).Position,heal.SourcePosition);
    }

    [Fact]
    public void DroppedCoreEventReferencesActualCoreRatherThanVictim()
    {
        var data=GameRulesTests.Data();data.Root["economy"]!["conversionChance"]=0;
        var rules=new GameRules(new GameDataDocument(data.Root.ToString()));var setup=CombatTests.Battle(
            // 4번 분대도 일반 분대라 중심이 핵을 줍는다. 줍기 반경 밖(사거리 5 안)에 피해자를 둔다.
            CombatTests.Unit(1,"gravity",50),CombatTests.Unit(2,"fire",54,hp:1));
        var world=new SimulationWorld(rules,setup,1);world.Step();var view=world.GetView(1);
        var drop=Assert.Single(view.Events,e=>e.Kind==SimEventKind.CoreDropped);
        Assert.Equal(ObservedEntityKind.Core,drop.EntityKind);
        Assert.Contains(view.Cores,core=>core.Id==drop.EntityId);Assert.NotEqual(drop.TargetId,drop.EntityId);
    }

    private static WorldState State(SimulationWorld world) =>
        (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;

    private static SimEvent AttackFromPreviousPosition(UnitState source, Vector2 position) =>
        new SimEvent(SimEventKind.Attack, source.OwnerId, source.Id, 0, position, element: source.Element,
            sourcePosition: position, hasSourcePosition: true);

    private static void AssertHiddenSource(WorldView view)
    {
        SimEvent attack = Assert.Single(view.Events, item => item.Kind == SimEventKind.Attack);
        Assert.Equal(0, attack.SourceId);
        Assert.Equal(-1, attack.Element);
        Assert.False(attack.HasSourcePosition);
        Assert.Equal(Vector2.Zero, attack.SourcePosition);
    }
}

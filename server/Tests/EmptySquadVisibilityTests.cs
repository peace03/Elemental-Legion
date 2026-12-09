using System.Linq;
using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Sim;
using Newtonsoft.Json;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>
/// 빈 분대의 가상 중심으로 숨은 건물을 탐지하지 못하는지 검증한다. 전향 중심 개편 뒤 대장 없는 분대는 이동 명령을 따르지 않고
/// 양성 원소가 그 자리에서 대장이 되므로, 빈 분대 중심을 옮겨 두는 시나리오(증원 합류·첫 수비대)는 SquadCommandTests로 옮겼다.
/// </summary>
public sealed class EmptySquadVisibilityTests
{
    private static readonly Vector2 HiddenBase = new Vector2(220, 107.5f);
    private static WorldState State(SimulationWorld world) => (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
    private static SimulationWorld World(bool onPath)
    {
        var setup = new WorldSetup { CameraVisibility = true };
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 110)));
        setup.Players.Add(new PlayerSpawn(2, "earth", onPath ? HiddenBase : new Vector2(220, 300), new Vector2(220, 310)));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 110)));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 31);
        var squad = State(world).Players[0].Squads[1];
        squad.Position = squad.Destination = new Vector2(100, 107.5f);
        VisibilitySystem.Refresh(State(world));
        return world;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HiddenBuildingDoesNotChangeEmptySquadPoseOrBecomeObserved(bool moveTo)
    {
        var onPath = World(true); var elsewhere = World(false);
        var command = moveTo ? SimCommand.MoveTo(1, 2, HiddenBase + new Vector2(40, 0)) : SimCommand.Move(1, 2, Vector2.UnitX);
        foreach (var world in new[] { onPath, elsewhere })
        {
            world.TryEnqueue(1, command);
            world.TryEnqueue(1, SimCommand.Focus(2, 2));
        }
        for (int tick = 0; tick < 500; tick++)
        {
            onPath.Step(); elsewhere.Step();
            var actual = onPath.GetView(1); var expected = elsewhere.GetView(1);
            Assert.Equal(expected.Squads[1].Position, actual.Squads[1].Position);
            Assert.Equal(expected.Squads[1].Direction, actual.Squads[1].Direction);
            Assert.Equal(expected.Squads[1].Heading, actual.Squads[1].Heading);
            Assert.DoesNotContain(actual.Buildings, building => building.OwnerId == 2);
            Assert.DoesNotContain(actual.Units, unit => unit.OwnerId == 2);
            Assert.False(actual.CanSeePoint(HiddenBase));
        }
        var resumed = SimulationWorld.RestoreMigrationState(State(onPath).Rules,
            JsonConvert.DeserializeObject<MigrationWorldState>(JsonConvert.SerializeObject(onPath.CaptureMigrationState()))!);
        onPath.Step(); resumed.Step();
        Assert.Equal(onPath.GetView(1).Squads[1].Position, resumed.GetView(1).Squads[1].Position);
        Assert.DoesNotContain(resumed.GetView(1).Buildings, building => building.OwnerId == 2);
    }




}

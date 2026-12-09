using System.Linq;
using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using Newtonsoft.Json;
using Xunit;

namespace ElementalLegion.Tests
{
    /// <summary>야전 병력의 수비대 복귀와 이동 중 수비 인구 예약을 확인한다.</summary>
    public sealed class GuardReturnTests
    {
        [Fact]
        public void DistantFieldMembersWalkHomeBeforeJoiningGuards()
        {
            var world = World(2);
            var ids = Members(world.GetView(1)).Select(unit => unit.Id).ToArray();
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Transfer(1, 1, 4, 2)));
            world.Step();
            var view = world.GetView(1);
            Assert.Equal(2, view.Squads[3].ReinforcingCount);
            // 4번 분대에는 수비대 대장만 합류해 있다.
            Assert.Equal(1, view.Squads[3].JoinedCount);
            Assert.All(Members(view), unit => Assert.True(unit.IsReinforcing));
            Assert.All(Members(view), unit => Assert.Equal((byte)4, unit.DestinationSquadId));
            Assert.All(Members(view), unit => Assert.True(Vector2.Distance(unit.Position, view.BasePosition) > 40));
            for (int tick = 0; tick < 600 && view.Squads[3].JoinedCount < 3; tick++) world.Step();
            Assert.Equal(3, view.Squads[3].JoinedCount);
            Assert.Equal(0, view.Squads[3].ReinforcingCount);
            Assert.Equal(ids, Members(view).Select(unit => unit.Id));
            Assert.All(Members(view), unit => Assert.True(unit.Garrison && !unit.IsReinforcing));
            Assert.All(Members(view), unit => Assert.InRange(Vector2.Distance(unit.Position, view.BasePosition), 0, GameRulesTests.Rules().GarrisonRadius + .001f));
        }



        [Fact]
        public void MigrationPreservesAnInProgressReturnExactly()
        {
            var world = World(3);
            world.TryEnqueue(1, SimCommand.Transfer(1, 1, 4, 3));
            world.Step();
            Assert.Equal(3, world.GetView(1).Squads[3].ReinforcingCount);
            var restored = SimulationWorld.RestoreMigrationState(GameRulesTests.Rules(), JsonConvert.DeserializeObject<MigrationWorldState>(JsonConvert.SerializeObject(world.CaptureMigrationState()))!);
            for (int tick = 0; tick < 220; tick++)
            {
                world.Step(); restored.Step();
                Assert.Equal(JsonConvert.SerializeObject(world.CaptureMigrationState()), JsonConvert.SerializeObject(restored.CaptureMigrationState()));
            }
        }

        [Fact]
        public void NeutralConversionOutsideBaseKeepsWalkingInsteadOfTeleportingIntoGuardRadius()
        {
            var world = World(1);
            world.TryEnqueue(1, SimCommand.Transfer(1, 1, 4, 1)); world.Step();
            var state = State(world);
            var source = state.Units.Single(unit => !unit.Captain);
            var neutral = state.AddUnit(-1, state.Rules.ElementIndex("earth"), source.Position + new Vector2(1, 0));
            state.Random.RestoreState(new StatefulRandom(1).CaptureState());
            CombatSystem.Damage(state, neutral, 100000, 1, source.Id, source.Element, impact: false);
            world.Step();
            var converted = world.GetView(1).Units.Single(unit => unit.Id == neutral.Id);
            Assert.True(converted.Converted);
            Assert.True(converted.IsReinforcing);
            Assert.Equal((byte)4, converted.DestinationSquadId);
            Vector2 before = converted.Position;
            world.Step();
            converted = world.GetView(1).Units.Single(unit => unit.Id == neutral.Id);
            Assert.InRange(Vector2.Distance(before, converted.Position), 0, 1);
            Assert.True(Vector2.Distance(converted.Position, world.GetView(1).BasePosition) > 40);
            SimulationWorld.RestoreMigrationState(state.Rules, world.CaptureMigrationState());
        }


        [Fact]
        public void DiskRestorePausesReturningGuardsAndResumeContinuesTheirJourney()
        {
            var world = World(2);
            world.TryEnqueue(1, SimCommand.Transfer(1, 1, 4, 2)); world.Step();
            world = SimulationWorld.RestoreCheckpoint(GameRulesTests.Rules(), world.CaptureCheckpoint());
            Assert.Equal(2, world.GetView(1).Squads[3].ReinforcingCount);
            int traveller = Members(world.GetView(1)).First().Id;
            Vector2 before = CombatTests.Find(world, traveller).Position;
            world.Step();
            Assert.Equal(before, CombatTests.Find(world, traveller).Position);
            Assert.True(world.TryResumeGhost(1));
            world.Step();
            Assert.True(Vector2.Distance(before, CombatTests.Find(world, traveller).Position) > 0);
        }

        private static WorldState State(SimulationWorld world) => (WorldState)typeof(SimulationWorld)
            .GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;

        /// <summary>대장을 뺀 원소. 대장은 분대를 떠나지 않으므로 복귀 대상이 아니다.</summary>
        private static System.Collections.Generic.IEnumerable<UnitView> Members(WorldView view) => view.Units.Where(unit => !unit.Captain);

        private static SimulationWorld World(int members)
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(160, 100), cores: 200, natureForge: true));
            // 1번 분대 대장(군단 중심)과 4번 분대 대장(본진 앞)을 먼저 둔다. 복귀 원소는 그 뒤 ID다.
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(160, 104)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 110), garrison: true));
            for (int index = 0; index < members; index++)
                setup.Units.Add(new UnitSpawn(1, "water", new Vector2(160 + index % 3 * 2, 100 + index / 3 * 2)));
            return new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        }
    }
}

using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using Xunit;

namespace ElementalLegion.Tests
{
    public sealed class SquadCommandTests
    {
        private static GameRules Rules() => GameRulesTests.Rules();
        private static SimulationWorld World()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 110)));
            for (int i = 0; i < 3; i++) setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100 + i * 2, 110)));
            return new SimulationWorld(Rules(), setup, 9);
        }

        // 합류 일반 원소가 모자라 대장까지 떠나는 경우는 PlaytestFeedbackTests의 대장 이동 테스트가 검사한다.
        [Theory]
        [InlineData(2, 3)]
        [InlineData(3, 3)]
        [InlineData(5, 3)]
        public void QuickTransferPrioritizesLivingReinforcementsAndFillsFromJoinedMembers(int available, int expected)
        {
            GameRules rules = Rules();
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 180)));
            setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(300), new Vector2(300, 310)));
            setup.Units.Add(new UnitSpawn(2, "water", new Vector2(300, 310)));
            // 첫 원소는 분대 대장이다. 일반 원소가 충분하면 대장은 남는다. 검증할 원소는 그 뒤에 둔다.
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 180)));
            for (int i = 0; i < available + 2; i++)
                setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100 + i * 2, 182)));
            var world = new SimulationWorld(rules, setup, 1);
            var state = State(world);
            var own = state.Units.Where(unit => unit.OwnerId == 1 && !unit.Captain).ToArray();
            int water = rules.ElementIndex("water");
            CombatSystem.Damage(state, own[0], 10000, -1, 0, water, impact: false);
            own[1].SquadId = 0; own[1].DestinationSquadId = 1; own[1].IsReinforcing = true;
            // 이동 중인 증원을 먼저 보내고 부족한 수만 합류 인원에서 보충한다.
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(1, 1, Vector2.UnitY)));
            var command = SimCommand.QuickTransfer(2, 1, 2);
            Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.QuickTransfer(2, 1, 1)));
            Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.QuickTransfer(2, 5, 1)));
            Assert.Equal(CommandAdmission.UnknownPlayer, world.TryEnqueue(3, command));
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, command));
            Assert.Equal(CommandAdmission.StaleSequence, world.TryEnqueue(1, command));
            Vector2 center = world.GetView(1).Squads[0].Position;
            world.Step();

            var view = world.GetView(1);
            Assert.Equal(available + 2, view.Population);
            // 대장 없는 2분대로 보낸 첫 원소(ID 최소)는 그 자리에서 대장이 되고 나머지는 그 대장에게 걸어간다.
            Assert.Equal(expected - 1, view.Squads[1].ReinforcingCount);
            Assert.Equal(expected, view.Squads[1].MemberCount);
            Assert.Equal(1, view.Squads[1].JoinedCount);
            Assert.Equal((byte)1, view.FocusAnchor);
            Assert.Equal(SquadOrderKind.MoveDir, view.Squads[0].Order);
            Assert.True(view.Squads[0].Position.Y > center.Y);
            Assert.Equal(1, world.GetView(2).Squads[0].JoinedCount);
            var moved = view.Units.Where(unit => unit.DestinationSquadId == 2).ToArray();
            int[] sent = own.Skip(1).Take(expected).Select(unit => unit.Id).ToArray();
            Assert.Equal(sent.Min(), view.Units.Single(unit => unit.Captain && unit.SquadId == 2).Id);
            Assert.Equal(sent.Where(id => id != sent.Min()).OrderBy(id => id), moved.Select(unit => unit.Id));
            Assert.All(moved, unit =>
            {
                Assert.True(unit.IsReinforcing);
                Assert.True(unit.IsSquadTransfer);
                Assert.Equal((byte)0, unit.SquadId);
                Assert.Equal(rules.Elements[water].Hp, unit.Health);
                Assert.InRange(Vector2.Distance(unit.Position, view.BasePosition), 75, 90);
            });
            var result = Assert.Single(view.Events, item => item.Sequence == 2);
            Assert.Equal(SimEventKind.CommandApplied, result.Kind);
            Assert.Equal((int)CommandKind.QuickTransfer, result.Detail);
            Assert.Equal(expected, result.Amount);
            Assert.DoesNotContain(world.GetView(2).Events, item => item.Sequence == 2);
        }

        [Fact]
        public void GuardTransferStillRunsWhileTheFirstSquadUsesEveryMovementTick()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 180)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 180)));
            for (int index = 0; index < 4; index++)
                setup.Units.Add(new UnitSpawn(1, "water", new Vector2(96 + index * 2, 110), garrison: true));
            GameRules rules = Rules();
            var world = new SimulationWorld(rules, setup, 1);
            ulong sequence = 0;
            var view = world.GetView(1);
            for (int tick = 0; tick < rules.TickRate - 1; tick++)
            {
                Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(++sequence, 1, Vector2.UnitY)));
                world.Step();
            }
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Move(++sequence, 1, Vector2.UnitY)));
            ulong transfer = ++sequence;
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(transfer, 4, 1)));
            world.Step();

            Assert.Equal(1, view.FocusAnchor);
            Assert.Equal(SquadOrderKind.MoveDir, view.Squads[0].Order);
            Assert.Equal(4, view.Squads[0].MemberCount);
            Assert.Equal(1, view.Squads[3].MemberCount);
            Assert.Contains(view.Events, item => item.Kind == SimEventKind.CommandApplied && item.Sequence == transfer && item.Amount == 3);
        }

        [Fact]
        public void EmptySourceRejectsTheTransferWithoutChangingFocusOrOtherSquads()
        {
            var world = World();
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Focus(1, 2)));
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(2, 4, 1)));
            world.Step();

            WorldView view = world.GetView(1);
            Assert.Equal(2, view.FocusAnchor);
            Assert.Equal(3, view.Squads[0].JoinedCount);
            Assert.Equal(0, view.Squads[3].MemberCount);
            var result = Assert.Single(view.Events, item => item.Sequence == 2);
            Assert.Equal(SimEventKind.CommandRejected, result.Kind);
            Assert.Equal((int)CommandFailure.Busy, result.Detail);
        }

        [Theory]
        [InlineData(4, 0)]
        [InlineData(4, 1)]
        [InlineData(1, 4)]
        [InlineData(1, 2)]
        public void EverySquadMemberCanPickUpACoreAtItsPosition(int source, int target)
        {
            var setup = new WorldSetup();
            var home = new Vector2(100, 100);
            var field = new Vector2(100, 180);
            var position = source == 4 ? home + new Vector2(0, 10) : field;
            setup.Players.Add(new PlayerSpawn(1, "water", home, field));
            // 대장도 전송 대상이다(빠른 전송은 최대 3기라 대장까지 함께 떠난다). 검증할 원소 앞에 대장을 따로 둔다.
            setup.Units.Add(new UnitSpawn(1, "water", position + new Vector2(4, 0), garrison: source == 4));
            setup.Units.Add(new UnitSpawn(1, "water", position, garrison: source == 4));
            setup.Cores.Add(new CoreSpawn(position, 5));
            var world = new SimulationWorld(Rules(), setup, 1);
            if (target != 0)
                Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(1, (byte)source, (byte)target)));

            world.Step();

            WorldView view = world.GetView(1);
            if (target != 0)
                Assert.Equal(2, view.Squads[target - 1].MemberCount);
            Assert.Equal(5, view.CoreBalance);
            Assert.Empty(view.Cores);
            Assert.Single(view.Events, item => item.Kind == SimEventKind.CorePickedUp);
            world.Step();
            Assert.Equal(5, view.CoreBalance);
            Assert.Equal(1, world.Metrics.Pickups);
        }

        [Fact]
        public void QuickTransferRetargetsExistingTravelersBeforeLowerIdJoinedMembers()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 180)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 180)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(102, 180)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(99, 109), garrison: true));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(101, 109), garrison: true));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(103, 109), garrison: true));
            var world = new SimulationWorld(Rules(), setup, 1);
            int[] ids = world.GetView(1).Units.Select(unit => unit.Id).ToArray();
            var destination = State(world).PlayerById[1].Squads[1];
            destination.Position = destination.Destination = new Vector2(165, 180);

            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(1, 4, 1)));
            world.Step();
            var view = world.GetView(1);
            // 4분대의 일반 원소 둘을 먼저, 모자란 한 자리는 대장이 일반 원소로 바뀌어 채운다(4분대는 사라진다).
            Assert.Equal(3, view.Squads[0].ReinforcingCount);
            Assert.Equal(0, State(world).PlayerById[1].Squads[3].CaptainId);

            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(2, 1, 2)));
            world.Step();
            Assert.Equal(0, view.Squads[0].ReinforcingCount);
            Assert.Equal(2, view.Squads[0].JoinedCount);
            // 이동 중인 세 원소를 합류 원소보다 먼저 보낸다. 대장 없는 2분대에서는 ID 최소 원소가 대장이 된다.
            Assert.Equal(2, view.Squads[1].ReinforcingCount);
            Assert.Equal(1, view.Squads[1].JoinedCount);
            Assert.Equal(ids[2], view.Units.Single(unit => unit.Captain && unit.SquadId == 2).Id);
            Assert.Equal(5, view.Population);
            Assert.Equal(new[] { ids[3], ids[4] }, view.Units
                .Where(unit => unit.DestinationSquadId == 2).Select(unit => unit.Id));
        }

        [Fact]
        public void RedirectingOnlyTravelersPreservesRecallAndReleasesGuardSlots()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 180)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 180)));
            for (int i = 0; i < 4; i++)
                setup.Units.Add(new UnitSpawn(1, "water", new Vector2(98 + i * 2, 109), garrison: true));
            var world = new SimulationWorld(Rules(), setup, 1);
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(1, 4, 1)));
            world.Step();
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Recall(2, 1)));
            world.Step();
            Assert.Equal((byte)1, world.GetView(1).RecallSquad);

            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(3, 1, 4)));
            world.Step();
            var state = State(world);
            var player = state.PlayerById[1];
            // 4분대 대장 1 + 되돌아가는 3기
            Assert.Equal(4, TrainingSystem.GarrisonSlotsUsed(state, player));
            Assert.Equal((byte)1, world.GetView(1).RecallSquad);

            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(4, 4, 2)));
            world.Step();
            Assert.Equal(1, TrainingSystem.GarrisonSlotsUsed(state, player));
            Assert.Equal(3, world.GetView(1).Squads[1].MemberCount);
        }

        [Fact]
        public void TravelingTransferSurvivesCheckpointAndClearsOnArrival()
        {
            GameRules rules = Rules();
            var world = World();
            Vector2 target = new Vector2(100, 160);
            // 2분대를 먼저 만들고(첫 전송 원소가 대장) 멀리 옮긴 뒤 남은 원소와 1분대 대장(일반 원소로 바뀜)을 보낸다.
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 1)));
            world.Step();
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.MoveTo(2, 2, target)));
            for (int i = 0; i < 160; i++) world.Step();
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.QuickTransfer(3, 1, 2)));
            world.Step();

            var saved = Newtonsoft.Json.Linq.JObject.FromObject(world.CaptureCheckpoint());
            var restored = SimulationWorld.RestoreCheckpoint(rules, saved.ToObject<WorldCheckpoint>()!);
            Assert.Equal(2, restored.GetView(1).Units.Count(unit => unit.IsReinforcing));
            Assert.All(restored.GetView(1).Units.Where(unit => unit.IsReinforcing), unit => Assert.True(unit.IsSquadTransfer));

            var migration = Newtonsoft.Json.Linq.JObject.FromObject(world.CaptureMigrationState());
            var live = SimulationWorld.RestoreMigrationState(rules, migration.ToObject<MigrationWorldState>()!);
            Assert.All(live.GetView(1).Units.Where(unit => unit.IsReinforcing), unit => Assert.True(unit.IsSquadTransfer));

            foreach (Newtonsoft.Json.Linq.JObject unit in saved["Units"]!)
                unit.Remove("IsSquadTransfer");
            var legacy = SimulationWorld.RestoreCheckpoint(rules, saved.ToObject<WorldCheckpoint>()!);
            Assert.All(legacy.GetView(1).Units.Where(unit => unit.IsReinforcing), unit => Assert.False(unit.IsSquadTransfer));

            Assert.True(restored.TryResumeGhost(1));
            for (int i = 0; i < 220; i++) restored.Step();
            Assert.Equal(3, restored.GetView(1).Squads[1].JoinedCount);
            Assert.All(restored.GetView(1).Units, unit => Assert.False(unit.IsSquadTransfer));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(4)]
        public void QuickTransferCancelsSourceRecallWhenAnyMembersDepart(int count)
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 180)));
            // 첫 원소는 대장이다. 일반 원소가 모자라면 대장도 일반 원소로 바뀌어 함께 떠난다.
            for (int index = 0; index <= count; index++)
                setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100 + index * 2, 180)));
            var world = new SimulationWorld(Rules(), setup, 1);
            world.TryEnqueue(1, SimCommand.Recall(1, 1)); world.Step();
            var view = world.GetView(1);
            Assert.Equal((byte)1, view.RecallSquad);

            world.TryEnqueue(1, SimCommand.QuickTransfer(2, 1, 2)); world.Step();
            Assert.Equal((byte)0, view.RecallSquad);
            Assert.Equal(0, view.RecallReadyTick);
            Assert.Equal(count + 1 - Math.Min(count + 1, 3), view.Squads[0].JoinedCount);
            Assert.Contains(view.Events, result => result.Sequence == 1 && result.Kind == SimEventKind.CommandRejected &&
                result.Detail == (int)CommandFailure.RecallInterrupted);
            Assert.Contains(view.Events, result => result.Sequence == 2 && result.Kind == SimEventKind.CommandApplied &&
                result.Amount == Math.Min(count + 1, 3));
        }


        [Fact]
        public void QuickTransferFollowsDestinationAfterRecallWithoutTeleporting()
        {
            GameRules rules = Rules();
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 240)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 240)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 110)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(102, 240)));
            var world = new SimulationWorld(rules, setup, 1);
            var view = world.GetView(1);
            // 첫 원소는 1분대 대장, 둘째는 2분대를 만들며 대장이 되고, 셋째가 뒤따라 보내는 원소다(1분대 대장도 일반 원소로 함께 간다).
            int dispatchedId = view.Units[2].Id;
            world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 1)); world.Step();
            world.TryEnqueue(1, SimCommand.MoveTo(2, 2, new Vector2(100, 125))); world.Step();
            Assert.Equal(SquadOrderKind.MoveTo, view.Squads[1].Order);
            world.TryEnqueue(1, SimCommand.Recall(3, 2));
            world.TryEnqueue(1, SimCommand.QuickTransfer(4, 1, 2)); world.Step();
            Assert.Equal(2, view.Squads[1].ReinforcingCount);
            Assert.Equal((byte)2, view.RecallSquad);
            Vector2 previous = view.Units.Single(unit => unit.Id == dispatchedId).Position;
            for (int tick = 0; tick < rules.RecallCastTicks; tick++) world.Step();
            var dispatched = view.Units.Single(unit => unit.Id == dispatchedId);
            Assert.True(dispatched.IsReinforcing);
            Assert.Equal((byte)2, dispatched.DestinationSquadId);
            Assert.Equal(0U, dispatched.MovementRevision);
            // 2분대 생성(대장 승격)과 이동 명령이 각각 이동 판을 올린다.
            Assert.Equal(2U, view.Squads[1].MovementRevision);
            Assert.True(dispatched.Position.Y < previous.Y);
            Assert.True(Vector2.Distance(dispatched.Position, view.BasePosition) > 70);
            for (int tick = 0; tick < 600 && view.Squads[1].ReinforcingCount > 0; tick++) world.Step();
            Assert.Equal(3, view.Squads[1].JoinedCount);
            Assert.Equal(3, view.Population);
            Assert.Equal((byte)2, view.Units.Single(unit => unit.Id == dispatchedId).SquadId);
        }

        [Fact]
        public void QuickTransferMembersCanBeHitAndLoseMembershipWhenKilled()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(60, 180)));
            setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(250), new Vector2(100, 181)));
            // 대장은 적 사거리 밖 분대 중심에 두고, 전송할 1체력 원소만 적 옆에 둔다.
            setup.Units.Add(new UnitSpawn(1, "earth", new Vector2(60, 180)));
            setup.Units.Add(new UnitSpawn(1, "earth", new Vector2(100, 180), health: 1));
            setup.Units.Add(new UnitSpawn(2, "water", new Vector2(100, 181)));
            var world = new SimulationWorld(Rules(), setup, 1);
            world.TryEnqueue(1, SimCommand.QuickTransfer(1, 1, 4)); world.Step();
            var view = world.GetView(1);
            // 1체력 원소와 대장(일반 원소로 바뀜)이 함께 떠나고, 1체력 원소만 쓰러진다.
            Assert.Contains(view.Events, item => item.Kind == SimEventKind.CommandApplied && item.Sequence == 1 && item.Amount == 2);
            Assert.Equal(1, view.Population);
            Assert.Equal(1, view.Squads[3].ReinforcingCount);
            Assert.Equal(0, view.Squads[3].JoinedCount);
            Assert.Equal(0, view.GarrisonArrivals);
        }

        [Fact]
        public void QuickTransferGuardReturnEndsWithItsBase()
        {
            GameRules rules = Rules();
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 110), cores: 100, natureForge: true));
            setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(250), new Vector2(250, 260)));
            for (int index = 0; index < 3; index++)
                setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100 + index * 2, 110)));
            setup.Units.Add(new UnitSpawn(2, "water", new Vector2(250, 260)));
            for (int index = 0; index < 3; index++)
                setup.Units.Add(new UnitSpawn(1, "water", new Vector2(94 + index * 2, 115), garrison: true));
            var world = new SimulationWorld(rules, setup, 1);
            var view = world.GetView(1);
            // 1분대 대장을 남기고 두 원소로 2분대를 만든다(첫 원소가 2분대 대장).
            world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 2)); world.Step();
            world.TryEnqueue(1, SimCommand.MoveTo(2, 2, new Vector2(40, 110)));
            for (int tick = 0; tick < 200; tick++) world.Step();
            var field = Assert.Single(view.Units, unit => unit.SquadId == 2 && !unit.Captain);
            Assert.True(Vector2.Distance(field.Position, view.BasePosition) > rules.GarrisonRadius,
                $"병력 {field.Position}, 분대 중심 {view.Squads[1].Position}");
            world.TryEnqueue(1, SimCommand.QuickTransfer(3, 2, 4)); world.Step();

            // 2분대의 일반 원소와 대장(일반 원소로 바뀜)이 함께 본진으로 돌아간다.
            var travelers = view.Units.Where(unit => unit.IsReinforcing).ToArray();
            Assert.Equal(2, travelers.Length);
            Assert.All(travelers, unit => Assert.Equal((byte)4, unit.DestinationSquadId));
            var returning = travelers.First(unit => Vector2.Distance(unit.Position, view.BasePosition) > rules.GarrisonRadius);

            var state = State(world);
            var core = Assert.Single(state.Buildings, building => building.OwnerId == 1 && building.Kind == BuildingKind.Base);
            core.Health = 1;
            SiegeSystem.Attack(state, Assert.Single(state.Units, unit => unit.OwnerId == 2), core, 10);
            world.Step();
            Assert.False(world.TryGetView(1, out _));
            Assert.DoesNotContain(state.Units, unit => unit.Id == returning.Id);
            Assert.Equal(1, world.GetView(2).Population);
        }

        private static WorldState State(SimulationWorld world) =>
            (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(world)!;

        [Fact]
        public void GuardOrdersStayWithinBaseRadius()
        {
            var setup = new WorldSetup { CameraVisibility = true };
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 110)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 107.5f), garrison: true));
            var world = new SimulationWorld(Rules(), setup, 1);
            Vector2 start = Assert.Single(world.GetView(1).Units).Position;
            Assert.True(Vector2.Distance(world.GetView(1).Squads[3].Position, new Vector2(100)) > Rules().BaseRadius);
            world.TryEnqueue(1, SimCommand.Focus(1, 4));
            world.TryEnqueue(1, SimCommand.MoveTo(2, 8, new Vector2(100, 500)));
            world.Step();
            Assert.True(Assert.Single(world.GetView(1).Units).Position.Y > start.Y);
            Assert.InRange(Vector2.Distance(start, Assert.Single(world.GetView(1).Units).Position), 0, 1);
            for (int i = 0; i < 200; i++)
            {
                world.Step();
                Assert.InRange(Vector2.Distance(world.GetView(1).Squads[3].Position, new Vector2(100)), 0, 25.0001f);
                Assert.InRange(Vector2.Distance(Assert.Single(world.GetView(1).Units).Position, new Vector2(100)), 0, 25.0001f);
            }
            Assert.InRange(world.GetView(1).Squads[3].Position.Y, 124.99f, 125.0001f);
            Assert.False(world.GetView(1).CanSeePoint(new Vector2(100, 500)));
            world.TryEnqueue(1, SimCommand.Move(3, 8, Vector2.UnitX)); world.Step();
            Assert.True(world.GetView(1).Squads[3].Position.X > 100);
        }
        [Fact]
        public void RallyMovesOnlyRequestedCountAndAllowsAnotherWave()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 110)));
            for (int i = 0; i < 4; i++) setup.Units.Add(new UnitSpawn(1, "water", new Vector2(115, 100 + i), garrison: true));
            var world = new SimulationWorld(Rules(), setup, 1);
            // 4분대 대장은 남는다. 대장 없는 2분대로 간 첫 원소는 그 자리에서 대장이 되고 나머지가 뒤따른다.
            world.TryEnqueue(1, SimCommand.Rally(1, 2, 2)); world.Step();
            Assert.Equal(2, world.GetView(1).Squads[3].JoinedCount);
            Assert.Equal(2, world.GetView(1).Squads[1].MemberCount);
            Assert.Equal(1, world.GetView(1).Units.Count(x => x.Captain && x.SquadId == 2));
            world.TryEnqueue(1, SimCommand.Rally(2, 3, 1)); world.Step();
            Assert.Equal(1, world.GetView(1).Squads[3].JoinedCount);
            Assert.Equal(1, world.GetView(1).Squads[2].MemberCount);
            world.TryEnqueue(1, SimCommand.Rally(3, 2, 2)); world.Step();
            Assert.Contains(world.GetView(1).Events, x => x.Kind == SimEventKind.CommandRejected && x.Detail == (int)CommandFailure.Busy);
            for (int i = 0; i < 100; i++) world.Step();
            Assert.Equal(2, world.GetView(1).Squads[1].JoinedCount);
            Assert.Equal(1, world.GetView(1).Squads[2].JoinedCount);
            Assert.Equal(4, world.GetView(1).Population);
        }
        [Fact]
        public void SquadWithoutCaptainIgnoresMoveUntilATransferCreatesIt()
        {
            // 대장 없는 분대는 존재하지 않는 분대다. 이동 명령은 거절 없이 무시되고, 전송하면 보낸 원소 자리에서 생긴다.
            var world = World();
            Vector2 center = world.GetView(1).Squads[3].Position;
            world.TryEnqueue(1, SimCommand.MoveTo(1, 8, new Vector2(500))); world.Step();
            for (int i = 0; i < 5; i++) world.Step();
            Assert.Equal(center, world.GetView(1).Squads[3].Position);
            Assert.DoesNotContain(world.GetView(1).Events, x => x.Kind == SimEventKind.CommandRejected && x.Sequence == 1);
            world.TryEnqueue(1, SimCommand.Transfer(2, 1, 2, 1)); world.Step();
            var view = world.GetView(1);
            var captain = view.Units.Single(x => x.Captain && x.SquadId == 2);
            Assert.Equal(captain.Position, view.Squads[1].Position);
            Assert.True(Vector2.Distance(captain.Position, view.Squads[0].Position) < 10);
            Vector2 created = view.Squads[1].Position;
            world.TryEnqueue(1, SimCommand.Move(3, 2, Vector2.UnitY)); world.Step();
            Assert.True(world.GetView(1).Squads[1].Position.Y > created.Y);
            Assert.Equal(world.GetView(1).Squads[1].Position, world.GetView(1).Units.Single(x => x.Id == captain.Id).Position);
        }
        [Fact]
        public void GuardMovementCannotCrossBaseAndNeverLeavesMap()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(10), new Vector2(10, 17.5f)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(10, 17.5f), garrison: true));
            var world = new SimulationWorld(Rules(), setup, 1);
            world.TryEnqueue(1, SimCommand.MoveTo(1, 8, new Vector2(10, 0)));
            for (int i = 0; i < 100; i++)
            {
                Vector2 before = Assert.Single(world.GetView(1).Units).Position;
                world.Step();
                var view = world.GetView(1);
                Assert.InRange(Vector2.Distance(view.Squads[3].Position, new Vector2(10)), 5.999f, 25.001f);
                Assert.InRange(Vector2.Distance(before, Assert.Single(view.Units).Position), 0, 1);
                Assert.InRange(Assert.Single(view.Units).Position.Y, 0, Rules().MapSize);
            }
            world.TryEnqueue(1, SimCommand.Move(2, 8, -Vector2.UnitX));
            for (int i = 0; i < 200; i++) world.Step();
            Assert.InRange(world.GetView(1).Squads[3].Position.X, 0, 0.001f);
            Assert.InRange(Assert.Single(world.GetView(1).Units).Position.X, 0, Rules().MapSize);
        }
        [Fact]
        public void CaptainStaysOnTheSquadCenterThroughMoveAndHold()
        {
            // 대장은 분대 중심 그 자체다. 이동·정지 명령 어디서도 중심에서 떨어지지 않는다.
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 110)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(115, 110), garrison: true));
            var world = new SimulationWorld(Rules(), setup, 1);
            Vector2 center = world.GetView(1).Squads[3].Position;
            Assert.Equal(center, Assert.Single(world.GetView(1).Units).Position);
            world.TryEnqueue(1, SimCommand.MoveTo(1, 8, new Vector2(100, 125)));
            for (int i = 0; i < 50; i++)
            {
                world.Step();
                Assert.Equal(world.GetView(1).Squads[3].Position, Assert.Single(world.GetView(1).Units).Position);
            }
            world.TryEnqueue(1, SimCommand.Move(2, 8, Vector2.Zero)); world.Step();
            Vector2 stopped = Assert.Single(world.GetView(1).Units).Position;
            world.Step();
            Assert.Equal(stopped, Assert.Single(world.GetView(1).Units).Position);
            Assert.Equal(SquadOrderKind.Hold, world.GetView(1).Squads[3].Order);
        }
        [Fact]
        public void GuardFormationAtRadiusStopsOrderAndExplicitHoldStopsCatchup()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 110)));
            for (int i = 0; i < 9; i++) setup.Units.Add(new UnitSpawn(1, "water", new Vector2(97 + i, 109), garrison: true));
            var world = new SimulationWorld(Rules(), setup, 1);
            world.TryEnqueue(1, SimCommand.MoveTo(1, 8, new Vector2(100, 125)));
            for (int i = 0; i < 150; i++) world.Step();
            Assert.Equal(SquadOrderKind.Hold, world.GetView(1).Squads[3].Order);
            Assert.All(world.GetView(1).Units, x => Assert.InRange(Vector2.Distance(x.Position, new Vector2(100)), 0, 25.001f));
            world.TryEnqueue(1, SimCommand.MoveTo(2, 8, new Vector2(110, 110))); world.Step();
            world.TryEnqueue(1, SimCommand.Move(3, 8, Vector2.Zero)); world.Step();
            Assert.Equal(SquadOrderKind.Hold, world.GetView(1).Squads[3].Order);
            Assert.Equal(Vector2.Zero, world.GetView(1).Squads[3].Direction);
        }
        [Fact]
        public void ReinforcementDeathDoesNotJoinOrReserveAnotherRallySlot()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100), new Vector2(100, 110)));
            setup.Players.Add(new PlayerSpawn(2, "earth", new Vector2(300), new Vector2(115, 101)));
            // 4분대 대장은 적 사거리 밖에 서고, 집결시킬 1체력 원소만 적 옆에 둔다.
            setup.Units.Add(new UnitSpawn(1, "earth", new Vector2(85, 100), garrison: true));
            setup.Units.Add(new UnitSpawn(1, "earth", new Vector2(115, 100), health: 1, garrison: true));
            setup.Units.Add(new UnitSpawn(2, "water", new Vector2(115, 101)));
            var world = new SimulationWorld(Rules(), setup, 1);
            world.TryEnqueue(1, SimCommand.Rally(1, 2, 1)); world.Step();
            Assert.Equal(1, world.GetView(1).Population);
            Assert.Equal(0, world.GetView(1).Squads[1].JoinedCount);
            Assert.Equal(0, world.GetView(1).Squads[1].ReinforcingCount);
            Assert.Equal(0, world.GetView(1).GarrisonArrivals);
            // 대장만 남은 4분대도 집결하면 대장이 일반 원소로 바뀌어 떠나고 4분대는 사라진다.
            world.TryEnqueue(1, SimCommand.Rally(2, 2, 1)); world.Step();
            Assert.DoesNotContain(world.GetView(1).Events, x => x.Kind == SimEventKind.CommandRejected && x.Sequence == 2);
            Assert.Equal(1, world.GetView(1).Squads[1].MemberCount);
            Assert.Equal(0, State(world).PlayerById[1].Squads[3].CaptainId);
            world.TryEnqueue(1, SimCommand.Rally(3, 2, 1)); world.Step();
            Assert.Contains(world.GetView(1).Events, x => x.Kind == SimEventKind.CommandRejected && x.Detail == (int)CommandFailure.Busy);
        }
        [Fact]
        public void SquadsKeepIndependentOrders()
        {
            var world = World();
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 1)));
            world.Step();
            world.TryEnqueue(1, SimCommand.MoveTo(2, 2, new Vector2(140, 115)));
            world.TryEnqueue(1, SimCommand.Move(3, 1, Vector2.UnitY));
            world.Step();
            var view = world.GetView(1);
            Assert.Equal(SquadOrderKind.MoveDir, view.Squads[0].Order);
            Assert.Equal(SquadOrderKind.MoveTo, view.Squads[1].Order);
            Assert.Equal(SquadOrderKind.Hold, view.Squads[3].Order);
            Assert.Equal(2, view.Squads[0].JoinedCount);
            Assert.Equal(1, view.Squads[1].JoinedCount);
            Assert.Equal(3UL, view.Squads[0].AppliedSequence);
            Assert.Equal(2UL, view.Squads[1].AppliedSequence);
        }
        [Fact]
        public void MoveToStopsAndHolds()
        {
            var world = World();
            Vector2 destination = world.GetView(1).LegionPosition + Vector2.UnitY;
            world.TryEnqueue(1, SimCommand.MoveTo(1, 7, destination));
            for (int i = 0; i < 30; i++) world.Step();
            var view = world.GetView(1);
            Assert.Equal(destination, view.Squads[0].Position);
            Assert.Equal(Vector2.Zero, view.Squads[0].Direction);
            Assert.Equal(SquadOrderKind.Hold, view.Squads[0].Order);
            Assert.Equal(0UL, view.Squads[3].AppliedSequence);
            Assert.Equal(CommandAdmission.UnknownPlayer, world.TryEnqueue(2, SimCommand.Move(1, 1, Vector2.UnitX)));
        }
        [Fact]
        public void InvalidIntentDoesNotConsumeSequenceOrChangeOrders()
        {
            var world = World();
            Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.Move(1, 0, Vector2.UnitX)));
            Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.Move(1, 16, Vector2.UnitX)));
            Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.MoveTo(1, 1, new Vector2(float.NaN, 3))));
            Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.MoveTo(1, 1, new Vector2(1, float.PositiveInfinity))));
            Assert.Equal(CommandAdmission.InvalidInput, world.TryEnqueue(1, SimCommand.Transfer(1, 1, 4, -1)));
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Focus(1, 2)));
            world.Step();
            Assert.Equal((byte)2, world.GetView(1).FocusAnchor);
        }
        [Fact]
        public void TransferPreservesIdentityHealthAndPopulation()
        {
            var world = World();
            var before = world.GetView(1).Units.ToDictionary(x => x.Id, x => x.Health);
            var captains = world.GetView(1).Units.Where(x => x.Captain).Select(x => x.Id).ToHashSet();
            world.TryEnqueue(1, SimCommand.Transfer(1, 1, 4, 2)); world.Step();
            for (int i = 0; i < 100; i++) world.Step();
            var view = world.GetView(1);
            Assert.Equal(3, view.Population);
            Assert.Equal(2, view.Units.Count(x => x.SquadId == 4));
            // 새로 대장이 된 원소만 체력 비율을 유지한 채 최대 체력이 늘어난다.
            Assert.All(view.Units, x => Assert.Equal(before[x.Id] * (x.Captain && !captains.Contains(x.Id) ? Rules().CaptainHealthMultiplier : 1), x.Health));
            Assert.All(view.Units.Where(x => x.SquadId == 4), x => Assert.InRange(Vector2.Distance(x.Position, view.BasePosition), 0, Rules().GarrisonRadius + 0.001f));
        }
        [Fact]
        public void GuardSquadHasNoCapacityLimit()
        {
            // 4분대(본진)는 일반 분대다. 레벨별 수비대 상한 없이 인구 상한 안에서 얼마든지 받는다.
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 110)));
            int cap = Rules().GarrisonCap(1);
            for (int i = 0; i < cap; i++) setup.Units.Add(new UnitSpawn(1, "water", new Vector2(90 + i, 110), garrison: true));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 150)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(102, 150)));
            var world = new SimulationWorld(Rules(), setup, 1);
            world.TryEnqueue(1, SimCommand.Transfer(1, 1, 4, 1)); world.Step();
            Assert.Equal(1, world.GetView(1).Squads[3].ReinforcingCount);
            Assert.Equal(cap, world.GetView(1).Squads[3].JoinedCount);
            Assert.DoesNotContain(world.GetView(1).Events, x => x.Kind == SimEventKind.CommandRejected);
        }
        [Fact]
        public void RallyHasDestinationBeforeJoiningAndNeverDoubleCountsPopulation()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 110)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 110)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(102, 110)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(85, 100), garrison: true));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(115, 100), garrison: true));
            var world = new SimulationWorld(Rules(), setup, 1);
            // 2분대는 1분대에서 보낸 대장으로 먼저 만든다. 대장 있는 분대로 집결하면 원소는 걸어서 합류한다.
            world.TryEnqueue(1, SimCommand.Transfer(9, 1, 2, 1)); world.Step();
            Assert.Equal(1, world.GetView(1).Squads[1].JoinedCount);
            world.TryEnqueue(1, SimCommand.Rally(10, 2, 1)); world.Step();
            var moving = Assert.Single(world.GetView(1).Units, x => x.IsReinforcing);
            Assert.True(moving.IsReinforcing);
            Assert.Equal((byte)0, moving.SquadId);
            Assert.Equal((byte)2, moving.DestinationSquadId);
            Assert.Equal(1, world.GetView(1).Squads[1].JoinedCount);
            Assert.Equal(1, world.GetView(1).Squads[1].ReinforcingCount);
            Assert.Equal(4, world.GetView(1).Population);
            for (int i = 0; i < 200; i++) world.Step();
            var joined = world.GetView(1).Units.Single(x => x.Id == moving.Id);
            Assert.False(joined.IsReinforcing);
            Assert.Equal((byte)2, joined.SquadId);
            Assert.Equal(4, world.GetView(1).Population);
            Assert.Equal(2, world.GetView(1).Squads[1].JoinedCount);
        }
        [Fact]
        public void EmptyFocusUsesBaseCameraAndGuardRemainsInsideRadiusAfterSeparation()
        {
            var setup = new WorldSetup { CameraVisibility = true };
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(500, 500)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(125, 100), garrison: true));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(125, 100), garrison: true));
            var world = new SimulationWorld(Rules(), setup, 1);
            world.TryEnqueue(1, SimCommand.MoveTo(1, 7, new Vector2(500, 500)));
            world.TryEnqueue(1, SimCommand.Focus(2, 2)); world.Step();
            Assert.False(world.GetView(1).CanSeePoint(new Vector2(500, 500)));
            Assert.All(world.GetView(1).Units, unit => Assert.InRange(Vector2.Distance(unit.Position, new Vector2(100, 100)), 0, Rules().GarrisonRadius + 0.0001f));
        }
        [Fact]
        public void TransferOutsideBaseRejectsWholeCountAndCannotTakeOtherOwnersUnits()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 110)));
            setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(200, 200), new Vector2(100, 110)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 110)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 150)));
            setup.Units.Add(new UnitSpawn(2, "water", new Vector2(100, 110)));
            var world = new SimulationWorld(Rules(), setup, 1);
            world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 2)); world.Step();
            Assert.Equal(2, world.GetView(1).Squads[0].JoinedCount);
            Assert.Equal(0, world.GetView(1).Squads[1].JoinedCount);
            Assert.Equal((byte)1, world.GetView(2).Units.Single(x => x.OwnerId == 2).SquadId);
            Assert.Contains(world.GetView(1).Events, x => x.Kind == SimEventKind.CommandRejected);
        }
        [Fact]
        public void ReinforcementDestinationIsPrivateToItsOwner()
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 112)));
            setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(200, 200), new Vector2(125, 100)));
            // 분대 전송은 본진 반경 안에서만 되므로 1분대를 본진 가까이에 둔다.
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 112)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(102, 112)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(85, 100), garrison: true));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(115, 100), garrison: true));
            setup.Units.Add(new UnitSpawn(2, "water", new Vector2(125, 100)));
            var world = new SimulationWorld(Rules(), setup, 1);
            world.TryEnqueue(1, SimCommand.Transfer(1, 1, 2, 1)); world.Step();
            world.TryEnqueue(1, SimCommand.Rally(2, 2, 1)); world.Step();
            var moving = world.GetView(1).Units.Single(x => x.OwnerId == 1 && x.IsReinforcing);
            Assert.Equal((byte)2, moving.DestinationSquadId);
            Assert.Equal((byte)0, world.GetView(2).Units.Single(x => x.Id == moving.Id).DestinationSquadId);
        }
        [Theory]
        [InlineData((byte)2)]
        [InlineData((byte)4)]
        public void ConstructionCannotCoverAnotherJoinedSquadsCenter(byte squadId)
        {
            var setup = new WorldSetup();
            setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(100, 100), new Vector2(100, 110), 4, 100));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100, 110)));
            setup.Units.Add(new UnitSpawn(1, "water", new Vector2(102, 110)));
            var world = new SimulationWorld(Rules(), setup, 1);
            world.TryEnqueue(1, SimCommand.Transfer(1, 1, squadId, 1));
            for (int i = 0; i < 200 && world.GetView(1).Squads[squadId - 1].JoinedCount == 0; i++) world.Step();
            Assert.Equal(1, world.GetView(1).Squads[squadId - 1].JoinedCount);
            var json = Newtonsoft.Json.Linq.JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(world.CaptureMigrationState()));
            json["World"]!["Players"]![0]!["Squads"]![squadId - 1]!["Position"]!["X"] = 116;
            json["World"]!["Players"]![0]!["Squads"]![squadId - 1]!["Position"]!["Y"] = 100;
            // 대장은 다음 틱에 분대 중심으로 고정되므로 중심과 떨어진 자리에 둔다.
            var captain = json["World"]!["Units"]!.Single(unit => (int)unit["SquadId"]! == squadId);
            captain["Position"]!["X"] = 130;
            captain["Position"]!["Y"] = 100;
            world = SimulationWorld.RestoreMigrationState(Rules(), json.ToObject<MigrationWorldState>()!);
            world.TryEnqueue(1, SimCommand.Build(2, BuildingKind.Collector, (int)(116 / Rules().BuildGridSize), (int)(100 / Rules().BuildGridSize)));
            world.Step();
            Assert.DoesNotContain(world.GetView(1).Buildings, x => x.Kind == BuildingKind.Collector);
            Assert.Equal(100, world.GetView(1).CoreBalance);
            Assert.Contains(world.GetView(1).Events, x => x.Kind == SimEventKind.CommandRejected && x.Detail == (int)CommandFailure.InvalidPlacement);
        }
    }
}

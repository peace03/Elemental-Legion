using System;
using System.Collections.Generic;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>
    /// 튜토리얼 단계 게이트와 안전장치다. 로컬 세션(서버 역할)이 접수한 명령과 틱마다의 월드 상태·사건으로 목표를 판정하고,
    /// 단계에 맞춰 핵·중립을 놓거나 실패·전멸 뒤 다시 채운다. 일반·멀티플레이 월드에는 만들어지지 않는다.
    /// </summary>
    internal sealed class TutorialDirector
    {
        // 아래 값은 튜토리얼 배치·연출 값이며 게임 밸런스가 아니다. 일반 전장 규칙에는 쓰지 않는다.
        /// <summary>단계 시작 때 분대 앞에 핵을 놓는 거리(m).</summary>
        private const float CoreDistance = 22;
        /// <summary>단계 시작 때 분대 앞에 중립을 놓는 거리(m).</summary>
        private const float NeutralDistance = 35;
        /// <summary>중립을 상대 본진에서 떨어뜨려 놓아 전투 중 공성이 먼저 시작되지 않게 하는 최소 거리(m).</summary>
        private const float NeutralOpponentClearance = 45;
        private const int CoreBundles = 3, NeutralCount = 3;
        private const float BundleSpacing = 3;
        /// <summary>다 쓰거나 전멸한 뒤 다시 놓기까지 기다리는 시간(초).</summary>
        private const double RespawnSeconds = 2;
        /// <summary>야전 병력이 모두 쓰러진 뒤 다음 보충까지의 최소 간격(초).</summary>
        private const double ReinforceSeconds = 3;

        private readonly NetworkWorld network;
        private readonly TutorialScenario scenario;
        private readonly List<(ulong Sequence, TutorialObjective Objective)> pending = new List<(ulong, TutorialObjective)>();
        private readonly List<int> cores = new List<int>();
        private readonly List<int> neutrals = new List<int>();
        private readonly HashSet<int> spawnedNeutrals = new HashSet<int>();
        private ulong done;
        private int stage;
        private long respawnTick, reinforceTick;

        internal TutorialDirector(NetworkWorld network, TutorialScenario scenario)
        {
            this.network = network ?? throw new ArgumentNullException(nameof(network));
            this.scenario = scenario ?? throw new ArgumentNullException(nameof(scenario));
            // 공성 단계 전에는 상대 원시핵을 칠 수 없게 해 공성 예고·파괴가 앞 단계에서 먼저 일어나지 않게 한다.
            network.World.TutorialShield(TutorialScenario.OpponentId, true);
        }

        internal TutorialStatus Status => new TutorialStatus(stage, done);
        /// <summary>공성 단계에 들어서기 전에는 상대가 사라져도 승리를 보내지 않는다.</summary>
        internal bool AllowsVictory => stage >= TutorialStages.Siege;
        private WorldState State => network.World.TutorialState;
        private GameRules Rules => network.Rules;

        /// <summary>세션이 접수한 사람 명령을 기록한다. 다음 틱에 거절 사건이 없으면 해당 목표를 채운다.</summary>
        internal void OnCommandAccepted(SimCommand command)
        {
            switch (command.Kind)
            {
                case CommandKind.MoveDir when command.Direction != Vector2.Zero: Track(command, TutorialObjective.MoveKeys); break;
                case CommandKind.MoveTo: Track(command, command.Route == RouteMode.Replace ? TutorialObjective.MoveClick : TutorialObjective.Waypoint); break;
                case CommandKind.QuickTransfer: Track(command, TutorialObjective.QuickTransfer); break;
                case CommandKind.Rally: Track(command, TutorialObjective.Rally); break;
                case CommandKind.Build when command.BuildingKind == BuildingKind.Collector: Track(command, TutorialObjective.BuildCollector); break;
                case CommandKind.Build when command.BuildingKind == BuildingKind.NatureForge: Track(command, TutorialObjective.BuildForge); break;
                case CommandKind.Demolish: Track(command, TutorialObjective.Demolish); break;
                case CommandKind.UpgradeBase: Track(command, TutorialObjective.UpgradeBase); break;
                case CommandKind.UpgradeFacility: Track(command, TutorialObjective.UpgradeFacility); break;
                // 한 번의 Shift 양성으로 두 목표가 함께 채워지지 않게 일반 양성과 전체 양성을 따로 판정한다.
                case CommandKind.Train:
                    Track(command, command.BuildingId == TrainingForgeChoice.EachForge ? TutorialObjective.TrainEachForge : TutorialObjective.Train);
                    break;
            }
        }

        private void Track(SimCommand command, TutorialObjective objective) => pending.Add((command.Sequence, objective));

        /// <summary>클라이언트만 볼 수 있는 표현 조작을 기록한다. 월드 결과로 판정하는 목표는 받지 않는다.</summary>
        internal bool Report(TutorialObjective objective)
        {
            if (!TutorialStages.IsClientReported(objective)) return false;
            Mark(objective);
            Advance();
            return true;
        }

        /// <summary>현재 단계를 완료 처리한다. 승리 판정이 걸린 공성 단계는 건너뛰지 않는다.</summary>
        internal bool Skip()
        {
            if (stage >= TutorialStages.Siege) return false;
            done |= TutorialStages.Mask(stage);
            Advance();
            return true;
        }

        /// <summary>월드 한 틱이 끝난 뒤 호출한다. 이번 틱의 사건과 현재 상태로 목표를 판정하고 안전장치를 적용한다.</summary>
        internal void AfterStep()
        {
            WorldState world = State;
            foreach (SimEvent item in world.Events)
            {
                if (item.OwnerId != TutorialScenario.HumanId) continue;
                if (item.Kind == SimEventKind.CommandRejected) pending.RemoveAll(entry => entry.Sequence == item.Sequence);
                else if (item.Kind == SimEventKind.CorePickedUp) Mark(TutorialObjective.PickupCores);
                else if (item.Kind == SimEventKind.Death && spawnedNeutrals.Contains(item.TargetId)) Mark(TutorialObjective.DefeatNeutral);
                else if (item.Kind == SimEventKind.Converted && spawnedNeutrals.Contains(item.TargetId)) Mark(TutorialObjective.Convert);
            }
            // 명령은 접수 직후 틱에 적용되므로 거절되지 않고 남은 기록은 실제로 적용된 조작이다.
            foreach (var entry in pending) Mark(entry.Objective);
            pending.Clear();

            if (world.PlayerById.TryGetValue(TutorialScenario.HumanId, out PlayerState human))
            {
                if (human.BaseLevel >= 2) Mark(TutorialObjective.UpgradeBase);
                // 귀환 대기는 귀환이 완료될 때만 설정된다. 피격 등으로 취소된 시전은 인정하지 않는다.
                if (human.RecallReadyTick > 0) Mark(TutorialObjective.Recall);
                if (human.EvacuationUsed) Mark(TutorialObjective.Evacuate);
            }
            // 공성 목표는 공성 단계에서만 판정한다. 보호가 있어 앞 단계에서 상대가 사라질 수 없지만,
            // 그렇게 되더라도 공성 단계를 앞당겨 채우지 않는다.
            if (stage >= TutorialStages.Siege)
            {
                if (!world.PlayerById.TryGetValue(TutorialScenario.OpponentId, out PlayerState opponent))
                {
                    Mark(TutorialObjective.SiegeWarning);
                    Mark(TutorialObjective.DestroyBase);
                }
                else if (opponent.RaidWarningEndTick != 0) Mark(TutorialObjective.SiegeWarning);
            }
            Advance();
            if (human != null) Maintain(world, human);
        }

        private void Mark(TutorialObjective objective) => done |= TutorialStages.Bit(objective);

        private void Advance()
        {
            while (stage < TutorialStages.Count)
            {
                ulong mask = TutorialStages.Mask(stage);
                if ((done & mask) != mask) return;
                stage++;
                Enter(stage);
            }
        }

        private void Enter(int next)
        {
            respawnTick = 0;
            if (next == TutorialStages.Siege) network.World.TutorialShield(TutorialScenario.OpponentId, false);
            if (!State.PlayerById.TryGetValue(TutorialScenario.HumanId, out PlayerState human)) return;
            if (next == TutorialStages.Cores) SpawnCores(human);
            else if (next == TutorialStages.Combat) SpawnNeutrals(human);
            else if (next == TutorialStages.Construction || next == TutorialStages.Growth) TopUp(human);
        }

        // ---- 안전장치 ----

        private void Maintain(WorldState world, PlayerState human)
        {
            if (stage == TutorialStages.Cores && !IsDone(TutorialObjective.PickupCores))
            {
                cores.RemoveAll(id => !world.Cores.Exists(core => core.Id == id));
                if (cores.Count == 0 && Due(world)) SpawnCores(human);
            }
            else if (stage == TutorialStages.Combat && !IsDone(TutorialObjective.Convert))
            {
                neutrals.RemoveAll(id => !world.UnitById.TryGetValue(id, out UnitState unit) || unit.Health <= 0);
                if (neutrals.Count == 0 && Due(world)) SpawnNeutrals(human);
            }
            else if (stage == TutorialStages.Construction || stage == TutorialStages.Growth) TopUp(human);
            // 4단계에서 수비대를 모두 내보내 G 집결을 할 수 없게 되면 본진 앞 수비대를 다시 채운다.
            else if (stage == TutorialStages.Reinforce && !IsDone(TutorialObjective.Rally) && GarrisonUnits(world) == 0 && world.Tick >= reinforceTick)
            {
                reinforceTick = world.Tick + (long)Math.Ceiling(ReinforceSeconds * Rules.TickRate);
                Vector2 garrisonOffset = scenario.GarrisonPosition - scenario.HumanBase;
                network.World.TutorialReinforceGarrison(TutorialScenario.HumanId, Rules.QuickTransferCount, human.BasePosition + garrisonOffset);
            }

            if (stage >= TutorialStages.Combat && stage < TutorialStages.Count && FieldUnits(world) == 0 && world.Tick >= reinforceTick)
            {
                reinforceTick = world.Tick + (long)Math.Ceiling(ReinforceSeconds * Rules.TickRate);
                Vector2 legionOffset = scenario.Setup.Players[0].LegionPosition - scenario.HumanBase;
                network.World.TutorialReinforceField(TutorialScenario.HumanId, Rules.StartFieldUnitCount, human.BasePosition + legionOffset);
            }
        }

        /// <summary>다시 놓을 대상이 사라진 첫 틱에 대기를 시작하고, 대기가 끝난 틱에 true를 돌려준다.</summary>
        private bool Due(WorldState world)
        {
            if (respawnTick == 0) respawnTick = world.Tick + (long)Math.Ceiling(RespawnSeconds * Rules.TickRate);
            if (world.Tick < respawnTick) return false;
            respawnTick = 0;
            return true;
        }

        private bool IsDone(TutorialObjective objective) => (done & TutorialStages.Bit(objective)) != 0;

        private static int FieldUnits(WorldState world)
        {
            int count = 0;
            foreach (UnitState unit in world.Units)
                if (unit.OwnerId == TutorialScenario.HumanId && unit.Health > 0 && !unit.Garrison) count++;
            return count;
        }

        /// <summary>집결에 보낼 수 있는 수비대(4번 분대에 머무는 병력) 수다.</summary>
        private static int GarrisonUnits(WorldState world)
        {
            int count = 0;
            foreach (UnitState unit in world.Units)
                if (unit.OwnerId == TutorialScenario.HumanId && unit.Health > 0 && unit.Garrison && unit.SquadId == 4 && !unit.IsReinforcing && !unit.Captain) count++;
            return count;
        }

        private void SpawnCores(PlayerState human)
        {
            cores.Clear();
            Vector2 anchor = FieldAnchor(human, out Vector2 forward);
            Vector2 side = new Vector2(-forward.Y, forward.X);
            for (int index = 0; index < CoreBundles; index++)
                cores.Add(network.World.TutorialSpawnCore(anchor + forward * CoreDistance + side * ((index - 1) * BundleSpacing),
                    Rules.OpeningCoreBundleSize));
        }

        private void SpawnNeutrals(PlayerState human)
        {
            neutrals.Clear();
            int element = WeakNeutral(human.MainElement);
            Vector2 anchor = FieldAnchor(human, out Vector2 forward);
            Vector2 center = anchor + forward * NeutralDistance;
            if (Vector2.Distance(center, scenario.OpponentBase) < NeutralOpponentClearance)
                center = anchor + new Vector2(-forward.Y, forward.X) * NeutralDistance;
            Vector2 side = new Vector2(-forward.Y, forward.X);
            for (int index = 0; index < NeutralCount; index++)
            {
                int id = network.World.TutorialSpawnNeutral(element, center + side * ((index - 1) * Rules.SlotSpacing * 2));
                if (id == 0) continue;
                neutrals.Add(id);
                spawnedNeutrals.Add(id);
            }
        }

        /// <summary>주력 원소가 유리한 시작 원소를 고른다. 상성 소개를 실제 전투로 보여 주기 위한 선택이다.</summary>
        private int WeakNeutral(int main)
        {
            foreach (int element in Rules.StartingElements)
                if (element != main && Rules.Matchup(main, element) > 1 && Rules.Matchup(element, main) < 1) return element;
            return main;
        }

        /// <summary>합류 병력이 가장 많은 야전 분대의 중심과 상대 본진 쪽 방향을 돌려준다.</summary>
        private Vector2 FieldAnchor(PlayerState human, out Vector2 forward)
        {
            var counts = new int[3];
            foreach (UnitState unit in State.Units)
                if (unit.OwnerId == human.Id && unit.Health > 0 && !unit.IsReinforcing && unit.SquadId >= 1 && unit.SquadId <= 3)
                    counts[unit.SquadId - 1]++;
            int best = 0;
            for (int index = 1; index < counts.Length; index++) if (counts[index] > counts[best]) best = index;
            Vector2 anchor = counts[best] > 0 ? human.Squads[best].Position : human.BasePosition;
            Vector2 toward = scenario.OpponentBase - anchor;
            forward = toward.LengthSquared() > 1e-4f ? Vector2.Normalize(toward) : Vector2.UnitX;
            return anchor;
        }

        /// <summary>현재 단계에서 남은 건설·강화·양성 비용만큼 원소핵을 채워 비용 부족으로 막히지 않게 한다.</summary>
        private void TopUp(PlayerState human)
        {
            long need = 0;
            WorldState world = State;
            if (stage == TutorialStages.Construction)
            {
                if (!IsDone(TutorialObjective.BuildCollector)) need += Rules.BuildingCost(BuildingKind.Collector);
                if (!IsDone(TutorialObjective.BuildForge))
                    need += Rules.BuildingCost(BuildingKind.NatureForge, ConstructionSystem.CountOwned(world, human, BuildingKind.NatureForge));
            }
            else if (stage == TutorialStages.Growth)
            {
                if (human.BaseLevel < 2) need += Rules.UpgradeCost(2);
                if (!IsDone(TutorialObjective.UpgradeFacility)) need += FirstFacilityUpgradeCost();
                long batch = (long)Rules.TrainingCost(human.MainElement, human.MainElement) * Rules.MaxTrainingBatchCount;
                if (!IsDone(TutorialObjective.Train)) need += batch;
                if (!IsDone(TutorialObjective.TrainEachForge))
                    need += batch * Math.Max(1, ConstructionSystem.CountOwned(world, human, BuildingKind.NatureForge));
            }
            if (need > 0) network.World.TutorialTopUpCores(human.Id, need);
        }

        private int FirstFacilityUpgradeCost()
        {
            int cost = 0;
            foreach (BuildingKind kind in new[] { BuildingKind.NatureForge, BuildingKind.Collector })
                for (int branch = 0; branch < 3; branch++)
                    if (Rules.TryGetFacilityUpgrade(kind, FacilityUpgradeRanks.Branch(branch), 1, out FacilityUpgrade upgrade))
                        cost = Math.Max(cost, upgrade.Cost);
            return cost;
        }
    }
}

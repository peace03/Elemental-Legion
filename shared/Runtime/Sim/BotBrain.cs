using System;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>시야 안의 중립·핵을 찾고 양성한 뒤 적에게 접근하는 공용 봇이다. 월드 수정 권한은 갖지 않는다.</summary>
    public sealed class BotBrain
    {
        private readonly GameRules rules;
        private readonly int playerId;
        private readonly bool playMatch;
        private readonly long decisionTicks;
        private bool retreating;
        public AiDifficulty Difficulty { get; }
        private ulong sequence;
        private long lastTick = -1;
        private Vector2 previousDirection;
        private bool hasDirection;
        private int patrol;
        private long defenseUntilTick;
        private byte destinationSquad = 1;
        private int candidateId;

        public BotBrain(GameRules rules, int playerId, bool playMatch = false, AiDifficulty difficulty = AiDifficulty.Normal)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            if (playerId < 0) throw new ArgumentOutOfRangeException(nameof(playerId));
            if (difficulty > AiDifficulty.Hard) throw new ArgumentOutOfRangeException(nameof(difficulty));
            this.playerId = playerId; patrol = playerId % 4;
            this.playMatch = playMatch;
            Difficulty = difficulty;
            decisionTicks = playMatch ? rules.AiDecisionTicks(difficulty) : 1;
        }

        /// <summary>판단 틱과 명령 순번을 포함한 독립된 승계 상태를 만든다.</summary>
        public BotBrainState CaptureState() => new BotBrainState
        {
            PlayerId = playerId, PlayMatch = playMatch, Sequence = sequence, LastTick = lastTick,
            PreviousDirection = previousDirection, HasDirection = hasDirection, Patrol = patrol,
            Difficulty = Difficulty, Retreating = retreating, DefenseUntilTick = defenseUntilTick,
            DestinationSquad = destinationSquad, CandidateId = candidateId
        };

        public static BotBrain RestoreState(GameRules rules, BotBrainState snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            WorldCheckpoint.Check(snapshot.PlayerId >= 0 && snapshot.LastTick >= -1 && snapshot.Difficulty <= AiDifficulty.Hard &&
                WorldCheckpoint.Finite(snapshot.PreviousDirection.X) && WorldCheckpoint.Finite(snapshot.PreviousDirection.Y) &&
                snapshot.PreviousDirection.LengthSquared() <= 1.001f && snapshot.Patrol >= 0 && snapshot.Patrol < 4 &&
                snapshot.DefenseUntilTick >= 0 && snapshot.DestinationSquad >= 1 && snapshot.DestinationSquad <= 3 && snapshot.CandidateId >= 0,
                "봇 상태");
            return new BotBrain(rules, snapshot.PlayerId, snapshot.PlayMatch, snapshot.Difficulty)
            {
                sequence = snapshot.Sequence, lastTick = snapshot.LastTick,
                previousDirection = snapshot.PreviousDirection, hasDirection = snapshot.HasDirection, patrol = snapshot.Patrol,
                retreating = snapshot.Retreating, defenseUntilTick = snapshot.DefenseUntilTick,
                destinationSquad = snapshot.DestinationSquad, candidateId = snapshot.CandidateId
            };
        }

        /// <summary>설정된 판단 주기마다 최대 한 명령을 생성한다. 같은 관측을 중복 호출하면 명령을 만들지 않는다.</summary>
        public SimCommand? Decide(WorldView view)
        {
            if (view == null || view.PlayerId != playerId) throw new ArgumentException("봇 소유자의 관측이 아닙니다.", nameof(view));
            if (playMatch)
                foreach (SimEvent item in view.Events)
                    if (item.Kind == SimEventKind.BaseUnderAttack && item.OwnerId == playerId)
                        defenseUntilTick = Math.Max(defenseUntilTick, view.Tick + rules.DefenseAlarmRepeatTicks);
            if (view.Tick <= lastTick || lastTick >= 0 && view.Tick - lastTick < decisionTicks) return null;
            lastTick = view.Tick;
            if (playMatch && view.RecallSquad != 0) return null;
            if (playMatch && defenseUntilTick > view.Tick)
            {
                candidateId = 0;
                destinationSquad = FirstFieldSquad(view);
                float home = rules.BaseRadius + rules.CorePickupRadius;
                if (Vector2.DistanceSquared(SquadPosition(view), view.BasePosition) > home * home)
                {
                    if (view.RecallReadyTick <= view.Tick && view.Squads[destinationSquad - 1].JoinedCount > 0)
                        return SimCommand.Recall(++sequence, destinationSquad);
                    return Move(view, view.BasePosition);
                }
                return Move(view, SquadPosition(view));
            }
            destinationSquad = 1;
            if (playMatch && ShouldRetreat(view)) return Move(view, view.BasePosition);
            if (playMatch && RecoveryTarget(view) is ConversionCandidateView recovery)
            {
                candidateId = recovery.Id;
                return Move(view, recovery.Position);
            }
            candidateId = 0;
            if (playMatch && Develop(view) is SimCommand order) return order;
            CoreView? nearestCore = NearestCore(view);
            if (playMatch && view.TrainedCount == 0 && nearestCore.HasValue)
                return Move(view, nearestCore.Value.Position);
            UnitView? neutral = null, enemy = null;
            float neutralDistance = float.PositiveInfinity, enemyDistance = float.PositiveInfinity;
            foreach (UnitView unit in view.Units)
            {
                if (unit.OwnerId == playerId) continue;
                float distance = Vector2.DistanceSquared(unit.Position, view.LegionPosition);
                if (unit.OwnerId < 0 && (distance < neutralDistance || distance == neutralDistance && (!neutral.HasValue || unit.Id < neutral.Value.Id)))
                { neutral = unit; neutralDistance = distance; }
                else if (unit.OwnerId >= 0 && (distance < enemyDistance || distance == enemyDistance && (!enemy.HasValue || unit.Id < enemy.Value.Id)))
                { enemy = unit; enemyDistance = distance; }
            }
            // 양성으로 첫 증원을 마친 뒤 공성한다. 중립 전향만으로 초반 경제를 건너뛰지 않는다.
            if (playMatch && view.TrainedCount > 0)
                foreach (BuildingView building in view.Buildings)
                    if (building.OwnerId != playerId && building.Kind == BuildingKind.Base)
                        return Move(view, building.Position);
            if (neutral.HasValue) return Move(view, neutral.Value.Position);
            if (nearestCore.HasValue) return Move(view, nearestCore.Value.Position);
            if (!view.IsTraining && view.NatureForge && view.Population + view.ReservedPopulation < view.PopulationCap && view.CoreBalance >= TrainingPrice(view, view.MainElement))
                return SimCommand.Train(++sequence, rules.Elements[view.MainElement].Id);
            if (enemy.HasValue) return Move(view, enemy.Value.Position);
            if (playMatch)
                foreach (BuildingView building in view.Buildings)
                    if (building.OwnerId != playerId && building.Kind == BuildingKind.Base)
                        return Move(view, building.Position);
            if (playMatch && view.TrainedCount == 0 && rules.OpeningNearbyBundlesPerMinute > 0)
                return Move(view, view.BasePosition + new Vector2(0, rules.BaseRadius + rules.SlotSpacing * (rules.StartFieldUnitCount + 1)));
            // 경유점은 맵 사분면의 중심이며 새로운 이동속도나 게임 수치를 만들지 않는다.
            Vector2 point = new Vector2((patrol == 0 || patrol == 3 ? 0.25f : 0.75f) * rules.MapSize, (patrol < 2 ? 0.25f : 0.75f) * rules.MapSize);
            if (Vector2.DistanceSquared(point, view.LegionPosition) <= rules.CorePickupRadius * rules.CorePickupRadius) patrol = (patrol + 1) % 4;
            return Move(view, point);
        }

        private static CoreView? NearestCore(WorldView view)
        {
            CoreView? nearest = null;
            float nearestDistance = float.PositiveInfinity;
            foreach (CoreView candidate in view.Cores)
            {
                float distance = Vector2.DistanceSquared(candidate.Position, view.LegionPosition);
                if (distance < nearestDistance || distance == nearestDistance && (!nearest.HasValue || candidate.Id < nearest.Value.Id))
                {
                    nearest = candidate;
                    nearestDistance = distance;
                }
            }
            return nearest;
        }

        private SimCommand? Develop(WorldView view)
        {
            int available = view.GarrisonCount - view.RallyingCount;
            int guards = (rules.StartGarrisonUnitCount + 1) / 2;
            if (available > guards) return SimCommand.Rally(++sequence, 1, available - guards);
            if (Build(view, BuildingKind.Collector) is SimCommand collector) return collector;
            if (Build(view, BuildingKind.NatureForge) is SimCommand forge) return forge;
            if (view.Population == view.PopulationCap && view.BaseLevel < rules.MaxBaseLevel &&
                view.CoreBalance >= rules.UpgradeCost(view.BaseLevel + 1))
                return SimCommand.UpgradeBase(++sequence);
            if (view.TrainedCount > 0 && UpgradeFacility(view) is SimCommand upgrade) return upgrade;
            int element = TrainingElement(view);
            if (view.NatureForge && !view.IsTraining && view.Population + view.ReservedPopulation < view.PopulationCap &&
                view.CoreBalance >= TrainingPrice(view, element))
                return SimCommand.Train(++sequence, rules.Elements[element].Id);
            return null;
        }

        private SimCommand? UpgradeFacility(WorldView view)
        {
            int reserve = TrainingPrice(view, view.MainElement);
            int selectedId = 0;
            FacilityUpgradeBranch selectedBranch = FacilityUpgradeBranch.None;
            byte selectedRank = 0;
            foreach (BuildingView building in view.Buildings)
            {
                if (building.OwnerId != playerId || building.IsUnderConstruction || building.GhostEndTick != 0) continue;
                // 갈래는 독립적으로 오르므로 A부터 살 수 있는 다음 단계를 찾는다.
                for (int index = 0; index < FacilityUpgradeRanks.BranchCount; index++)
                {
                    FacilityUpgradeBranch branch = FacilityUpgradeRanks.Branch(index);
                    byte rank = (byte)(building.UpgradeRanks[branch] + 1);
                    if (rank > GameRules.MaxFacilityUpgradeRank ||
                        !rules.TryGetFacilityUpgrade(building.Kind, branch, rank, out FacilityUpgrade upgrade) ||
                        view.BaseLevel < GameRules.FacilityUpgradeRequiredLevel(rank) ||
                        view.CoreBalance < upgrade.Cost + (long)reserve) continue;
                    if (building.Kind == BuildingKind.Collector)
                        return SimCommand.UpgradeFacility(++sequence, building.Id, branch, rank);
                    if (selectedId == 0) (selectedId, selectedBranch, selectedRank) = (building.Id, branch, rank);
                    break;
                }
            }
            return selectedId == 0 ? (SimCommand?)null : SimCommand.UpgradeFacility(++sequence, selectedId, selectedBranch, selectedRank);
        }

        private int TrainingPrice(WorldView view, int element)
        {
            BuildingKind kind = rules.Elements[element].Group == ElementGroup.Nature ? BuildingKind.NatureForge : BuildingKind.EnergyForge;
            foreach (BuildingView building in view.Buildings)
                if (building.OwnerId == playerId && building.Kind == kind && !building.IsUnderConstruction)
                    return rules.TrainingCost(element, view.MainElement, building.UpgradeRanks);
            return rules.TrainingCost(element, view.MainElement);
        }

        private bool ShouldRetreat(WorldView view)
        {
            float threshold = rules.AiRetreatHealthRatio(Difficulty);
            float home = rules.BaseRadius + rules.CorePickupRadius;
            if (threshold <= 0 || Vector2.DistanceSquared(view.LegionPosition, view.BasePosition) <= home * home)
                return retreating = false;
            if (retreating) return true;
            double health = 0, maximum = 0;
            bool threat = false;
            foreach (UnitView unit in view.Units)
            {
                if (unit.OwnerId != playerId) { threat = true; continue; }
                if (unit.Garrison) continue;
                health += unit.Health; maximum += unit.MaxHealth;
            }
            return retreating = threat && maximum > 0 && health / maximum < threshold;
        }

        private int TrainingElement(WorldView view)
        {
            int best = view.MainElement;
            if (Difficulty != AiDifficulty.Hard) return best;
            double bestScore = CounterScore(view, best);
            for (int element = 0; element < rules.Elements.Count; element++)
            {
                ElementDefinition definition = rules.Elements[element];
                // 봇도 사람과 같이 양성 가능 목록(주력 + 전향으로 얻은 원소)만 양성한다.
                if (definition.Effect == EffectKind.Heal || !view.InRoster(element) ||
                    (definition.Group == ElementGroup.Nature ? !view.NatureForge : !view.EnergyForge) ||
                    view.CoreBalance < TrainingPrice(view, element)) continue;
                double score = CounterScore(view, element);
                if (score > bestScore) { best = element; bestScore = score; }
            }
            return best;
        }

        private double CounterScore(WorldView view, int element)
        {
            double score = 0;
            foreach (UnitView unit in view.Units)
                if (unit.OwnerId != playerId) score += rules.Matchup(element, unit.Element) * unit.Health / unit.MaxHealth;
            return score;
        }

        private SimCommand? Build(WorldView view, BuildingKind kind)
        {
            if (view.CoreBalance < rules.BuildingCost(kind) || !rules.IsBuildingUnlocked(view.BaseLevel, kind)) return null;
            foreach (BuildingView building in view.Buildings)
                if (building.OwnerId == playerId && building.Kind == kind) return null;

            float radius = rules.BuildingRadius(kind);
            float distance = (rules.BaseRadius + rules.BuildRadius) * 0.5f;
            float grid = rules.BuildGridSize;
            for (int slot = 0; slot < 8; slot++)
            {
                double angle = slot * Math.PI / 4;
                Vector2 candidate = view.BasePosition + new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * distance;
                int x = (int)Math.Round(candidate.X / grid), z = (int)Math.Round(candidate.Y / grid);
                Vector2 point = new Vector2(x, z) * grid;
                float reach = rules.BuildRadius - radius;
                if (reach < 0 || point.X < radius || point.Y < radius || point.X > rules.MapSize - radius ||
                    point.Y > rules.MapSize - radius || Vector2.DistanceSquared(point, view.BasePosition) > reach * reach) continue;
                if (!CanBuildAt(view, point, radius)) continue;
                return SimCommand.Build(++sequence, kind, x, z);
            }
            return null;
        }

        private static bool CanBuildAt(WorldView view, Vector2 point, float radius)
        {
            if (view.MapLayout?.OverlapsObstacle(point, radius) == true) return false;
            foreach (BuildingView building in view.Buildings)
            {
                float clearance = building.Radius + radius;
                if (building.BlocksMovement && Vector2.DistanceSquared(building.Position, point) < clearance * clearance) return false;
            }
            float squared = radius * radius;
            if (Vector2.DistanceSquared(view.LegionPosition, point) < squared) return false;
            foreach (UnitView unit in view.Units)
                if (Vector2.DistanceSquared(unit.Position, point) < squared) return false;
            return true;
        }

        private SimCommand? Move(WorldView view, Vector2 target)
        {
            Vector2 origin = SquadPosition(view);
            Vector2 delta = target - origin;
            Vector2 direction = delta.LengthSquared() <= rules.CorePickupRadius * rules.CorePickupRadius ? Vector2.Zero : Vector2.Normalize(delta);
            if (direction != Vector2.Zero && view.MapLayout != null)
                foreach (MapObstacle obstacle in view.MapLayout.Obstacles)
                {
                    if (CircleCollision.Limit(origin, delta, obstacle.Position, obstacle.Radius) == 1) continue;
                    var squad = view.Squads[destinationSquad - 1];
                    if (squad.Order == SquadOrderKind.MoveTo && squad.Destination == target) return null;
                    return SimCommand.MoveTo(++sequence, (byte)(1 << (destinationSquad - 1)), target);
                }
            if (playMatch && direction != Vector2.Zero)
                foreach (BuildingView building in view.Buildings)
                {
                    if (!building.BlocksMovement || building.Position == target ||
                        CircleCollision.Limit(origin, direction * rules.SlotSpacing, building.Position, building.Radius) == 1) continue;
                    Vector2 outward = Vector2.Normalize(origin - building.Position);
                    Vector2 tangent = new Vector2(-outward.Y, outward.X);
                    direction = Vector2.Dot(tangent, direction) < 0 ? -tangent : tangent;
                    break;
                }
            if (hasDirection && direction == previousDirection && view.Squads[destinationSquad - 1].Direction == direction) return null;
            hasDirection = true; previousDirection = direction;
            return SimCommand.Move(++sequence, (byte)(1 << (destinationSquad - 1)), direction);
        }

        private Vector2 SquadPosition(WorldView view) => playMatch ? view.Squads[destinationSquad - 1].Position : view.LegionPosition;

        private static byte FirstFieldSquad(WorldView view)
        {
            foreach (SquadView squad in view.Squads)
                if (squad.Id <= 3 && squad.JoinedCount > 0) return squad.Id;
            return 1;
        }

        private ConversionCandidateView? RecoveryTarget(WorldView view)
        {
            ConversionCandidateView? best = null;
            float nearest = float.PositiveInfinity;
            foreach (ConversionCandidateView candidate in view.Candidates)
            {
                if (candidate.Role == RecoveryRole.Observer || candidate.EndTick <= view.Tick) continue;
                if (candidate.Id == candidateId) return candidate;
                float distance = Vector2.DistanceSquared(candidate.Position, view.LegionPosition);
                if (distance < nearest || distance == nearest && (!best.HasValue || candidate.Id < best.Value.Id))
                { best = candidate; nearest = distance; }
            }
            return best;
        }
    }
}

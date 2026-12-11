using System;
using System.Collections.Generic;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>시스템들이 한 스레드에서 수정하는 월드의 내부 저장소다.</summary>
    internal sealed class WorldState
    {
        internal readonly GameRules Rules;
        internal readonly WorldMapLayout MapLayout;
        internal readonly BuildingState[] Terrain;
        internal readonly int Seed;
        internal readonly StatefulRandom Random;
        internal readonly List<PlayerState> Players = new List<PlayerState>();
        internal readonly Dictionary<int, PlayerState> PlayerById = new Dictionary<int, PlayerState>();
        internal readonly List<UnitState> Units = new List<UnitState>();
        internal readonly List<ConversionCandidateState> Candidates = new List<ConversionCandidateState>();
        internal readonly Dictionary<int, UnitState> UnitById = new Dictionary<int, UnitState>();
        internal readonly List<BuildingState> Buildings = new List<BuildingState>();
        internal readonly Dictionary<int, BuildingState> BuildingById = new Dictionary<int, BuildingState>();
        internal readonly List<CoreState> Cores = new List<CoreState>();
        internal readonly List<SimEvent> Events = new List<SimEvent>();
        internal readonly List<QueuedCommand> Commands = new List<QueuedCommand>();
        internal readonly List<AreaState> Areas = new List<AreaState>();
        internal readonly List<UnitState> Query = new List<UnitState>();
        // 진형을 다시 짤 때 쓰는 임시 칸 목록이다.
        internal readonly List<FormationSlot> FormationSlots = new List<FormationSlot>();
        internal readonly List<PlayerStanding> Standings = new List<PlayerStanding>();
        internal readonly Dictionary<int, ulong> PreviousObservedUnits = new Dictionary<int, ulong>();
        internal readonly Dictionary<int, ulong> PreviousObservedBuildings = new Dictionary<int, ulong>();
        internal ulong PreviousObservationSlots;
        internal readonly System.Collections.ObjectModel.ReadOnlyCollection<PlayerStanding> StandingView;
        internal readonly SpatialGrid Grid;
        internal readonly WorldMetrics Metrics = new WorldMetrics();
        internal readonly bool CollectTimings;
        internal bool CameraVisibility;
        internal int NextId = 1;
        internal int NextBuildingId = 1, NextAreaId = 1;
        internal long Tick;
        internal int GhostCount;
        // 이번 틱에 경로 탐색을 요청한 원소와 그 목표다. 이동이 끝난 뒤 한꺼번에 나눠 처리하고 비운다(저장하지 않음).
        internal readonly List<(UnitState Unit, Vector2 Goal)> RouteRequests = new List<(UnitState Unit, Vector2 Goal)>();
        // 원소 우회 경로가 쓰는 주변 건물 임시 목록이다.
        internal readonly List<BuildingState> NavigationObstacles = new List<BuildingState>();
        internal int ReservedUnitSlots { get; private set; }
        internal int AvailableUnitSlots => Net.Protocol.MaxUnits - Units.Count - ReservedUnitSlots;

        /// <summary>작업이 소유할 슬롯을 확보한다. 호출자는 완료·취소 때 정확히 한 번 소비하거나 반환한다.</summary>
        internal bool TryReserveUnitSlots(int count)
        {
            if (count <= 0 || count > Net.Protocol.MaxUnits) throw new ArgumentOutOfRangeException(nameof(count));
            if (count > AvailableUnitSlots) return false;
            ReservedUnitSlots += count;
            return true;
        }

        internal void ReleaseUnitSlots(int count)
        {
            if (count <= 0 || count > ReservedUnitSlots) throw new ArgumentOutOfRangeException(nameof(count));
            ReservedUnitSlots -= count;
        }
        internal bool ProtectionEnabled;
        internal double Time => Tick * Rules.DeltaTime;
        internal WorldState(GameRules rules, int seed, bool timings, long? restoredTick = null, byte layoutVersion = 0)
        {
            Rules = rules; Seed = seed; Tick = restoredTick ?? 0; CollectTimings = timings; Grid = new SpatialGrid(rules.MapSize, rules.CellSize);
            if (layoutVersion != 0 && layoutVersion != WorldMapLayout.CurrentVersion)
                throw new ArgumentOutOfRangeException(nameof(layoutVersion));
            MapLayout = layoutVersion == 0 ? null : WorldMapLayout.Create(rules);
            Terrain = MapLayout == null ? Array.Empty<BuildingState>() : new BuildingState[MapLayout.Obstacles.Count];
            for (int index = 0; index < Terrain.Length; index++)
                Terrain[index] = new BuildingState(-index - 1, MapLayout.Obstacles[index]);
            // 재시작 후 난수는 저장한 시드와 틱에서 새로 시작한다.
            int randomSeed = restoredTick.HasValue ? unchecked(((seed * 397) ^ (int)Tick) * 397 ^ (int)(Tick >> 32)) : seed;
            Random = new StatefulRandom(randomSeed);
            StandingView = Standings.AsReadOnly();
        }

        internal int ObstacleCount => Buildings.Count + Terrain.Length;
        internal BuildingState ObstacleAt(int index) => index < Buildings.Count ? Buildings[index] : Terrain[index - Buildings.Count];
        internal UnitState AddUnit(int ownerId, int element, Vector2 position, bool converted = false, bool garrison = false, float? health = null,
            bool consumeReservation = false, bool freeOrigin = false)
        {
            if (consumeReservation ? ReservedUnitSlots == 0 : AvailableUnitSlots == 0)
                throw new ArgumentException("월드 유닛 상한을 넘었습니다.");
            var unit = new UnitState(NextId++, ownerId, element, position, Rules.Elements[element].Hp, converted, garrison, ownerId < 0, Rules.Elements.Count)
            { Health = health ?? Rules.Elements[element].Hp, MaxHealth = Rules.Elements[element].Hp, Role = Rules.Elements[element].Role, FreeOrigin = freeOrigin };
            InsertUnit(unit, consumeReservation);
            return unit;
        }

        internal void InsertUnit(UnitState unit, bool consumeReservation = false)
        {
            if (consumeReservation) ReleaseUnitSlots(1);
            else if (AvailableUnitSlots == 0) throw new ArgumentException("월드 유닛 상한을 넘었습니다.");
            Units.Add(unit); UnitById.Add(unit.Id, unit);
            if (unit.OwnerId >= 0)
            {
                PlayerState owner = PlayerById[unit.OwnerId];
                owner.Population++; owner.FormationDirty = true;
                owner.Roster |= 1UL << unit.Element;
            }
        }
        internal void AddBuilding(PlayerState player, BuildingKind kind, Vector2 position, int towerElement = -1,
            long constructionEndTick = 0, bool freeOrigin = false, long paidCores = 0)
        {
            var building = new BuildingState(NextBuildingId++, player.Id, kind, position, Rules, towerElement)
            {
                ConstructionEndTick = constructionEndTick, FreeOrigin = freeOrigin, PaidCores = paidCores
            };
            Buildings.Add(building);
            BuildingById.Add(building.Id, building);
            if (!building.IsUnderConstruction)
            {
                ActivateBuilding(player, building);
                EconomySystem.BeginProduction(this, building);
            }
        }

        internal static void ActivateBuilding(PlayerState player, BuildingState building)
        {
            building.ConstructionEndTick = 0;
            if (building.Kind != BuildingKind.Base) player.BuildingCount++;
            if (ConstructionSystem.IsForge(building.Kind)) player.AddTrainingLane(building);
            if (building.Kind == BuildingKind.Dome) player.Dome = building;
        }
    }

    /// <summary>양성소 하나의 대기열과 진행 타이머다. 첫 주문이 양성 중이다.</summary>
    internal sealed class TrainingLane
    {
        internal readonly BuildingState Forge;
        internal TrainingLane(BuildingState forge) { Forge = forge; }
        internal ElementGroup Group => Forge.Kind == BuildingKind.NatureForge ? ElementGroup.Nature : ElementGroup.Energy;
        internal readonly List<(ulong Id, int Element, int Cost, byte TargetSquad, float AttackBonus)> Queue =
            new List<(ulong Id, int Element, int Cost, byte TargetSquad, float AttackBonus)>();
        internal long StartTick, EndTick, PausedAtTick = -1;
        internal int Element => Queue.Count == 0 ? -1 : Queue[0].Element;
    }

    /// <summary>플레이어가 소유한 자원·군단·양성 예약과 명령 수명을 관리한다.</summary>
    internal sealed class PlayerState
    {
        internal string Nickname;
        internal int Id, Slot, ColorId, MainElement, BaseLevel, Population, PopulationCap;
        internal int SettlementRegionId;
        internal long Cores;
        internal JourneyTotals JourneyTotal, JourneyAcknowledged;
        internal JourneyResultView Journey => new JourneyResultView(Id, JourneyTotal, JourneyTotal.Since(JourneyAcknowledged));
        internal void GainCores(long amount)
        {
            long actual = Math.Min(long.MaxValue - Cores, amount);
            Cores += actual;
            JourneyTotal = JourneyTotal.Add(coresIn: actual);
        }
        internal void SpendCores(long amount)
        {
            Cores -= amount;
            JourneyTotal = JourneyTotal.Add(coresSpent: amount);
        }
        internal long GhostEndTick, ProtectionEndTick, NextDefenseAlarmTick;
        internal long RaidWarningEndTick, SiegeEndTick, EvacuationEndTick;
        internal ulong EvacuationSequence;
        internal bool EvacuationUsed;
        internal Vector2 BasePosition;
        internal readonly SquadState[] Squads = { new SquadState(1), new SquadState(2), new SquadState(3), new SquadState(4) };
        internal byte FocusAnchor = 1;
        internal byte RecallSquad;
        internal long RecallEndTick, RecallReadyTick;
        internal ulong RecallSequence;
        internal System.Collections.ObjectModel.ReadOnlyCollection<Vector2> RecallArrivalSlots;
        internal Vector2 LegionPosition { get => Squads[0].Position; set => Squads[0].Position = value; }
        internal Vector2 Direction { get => Squads[0].Direction; set => Squads[0].Direction = value; }
        internal Vector2 Heading { get => Squads[0].Heading; set => Squads[0].Heading = value; }
        internal bool FormationDirty { get => Squads[0].FormationDirty; set { foreach (var squad in Squads) squad.FormationDirty = value; } }
        // 완공되어 가동 중인 양성소가 그 계열에 하나라도 있는지다. 양성 줄 목록에서 계산한다.
        internal bool NatureForge => HasForge(ElementGroup.Nature);
        internal bool EnergyForge => HasForge(ElementGroup.Energy);
        internal bool HasForge(ElementGroup group)
        {
            foreach (TrainingLane lane in TrainingLanes) if (lane.Group == group) return true;
            return false;
        }
        // 응집로·점화로에서 산 공용 분대 이동속도 단계다. 체력이 남은 양성소가 하나도 없으면 0으로 돌아간다.
        internal byte MoveSpeedRank;
        // 양성할 수 있는 원소 비트마스크다. 주력 원소와 전향으로 얻은 원소 종류가 쌓인다.
        internal ulong Roster;
        // 분열 스킬: 큰 분대를 대장까지 잃으면 해금, 해금 뒤 양성 원소가 분대에 배치되면 무장, 사용 후 재사용 틱까지 대기.
        internal bool SplitUnlocked, SplitArmed;
        // 원형 진형에서 원소를 놓는 방식이다. 플레이어가 고르며 네 분대에 함께 적용한다.
        internal FormationMode Formation;
        internal long SplitReadyTick;
        internal bool BaseDestroyed;
        internal int BuildingCount, BattleWins;
        // 완공된 응집로·점화로마다 대기열과 타이머가 하나씩 있어 병렬로 양성한다. 건물 ID 오름차순(먼저 지은 순)이다.
        internal readonly List<TrainingLane> TrainingLanes = new List<TrainingLane>();
        internal int TrainingCount
        {
            get
            {
                int count = 0;
                foreach (TrainingLane lane in TrainingLanes) count += lane.Queue.Count;
                return count;
            }
        }

        internal TrainingLane AddTrainingLane(BuildingState forge)
        {
            int index = TrainingLanes.Count;
            while (index > 0 && TrainingLanes[index - 1].Forge.Id > forge.Id) index--;
            var lane = new TrainingLane(forge);
            TrainingLanes.Insert(index, lane);
            return lane;
        }

        internal TrainingLane LaneOf(int buildingId)
        {
            foreach (TrainingLane lane in TrainingLanes) if (lane.Forge.Id == buildingId) return lane;
            return null;
        }
        internal int CandidateReservations;
        internal readonly int[] CandidateSquadReservations = new int[4];
        internal int ReservedPopulation => TrainingCount + CandidateReservations;
        internal BuildingState Dome;
        // 획득 비율용 합계가 long 한계에 닿아도 실제 획득·양성은 계속하고 통계 증가만 멈춘다.
        internal long TrainedCount, ConvertedCount, GarrisonArrivals;
        internal ulong NextTrainingOrderId = 1;
        internal int RallyThroughUnitId;
        internal bool Rallies(UnitState unit) => unit.IsReinforcing;
        internal ulong LastSequence;
        internal ulong AppliedSequence { get => Squads[0].AppliedSequence; set => Squads[0].AppliedSequence = value; }
        internal long RateWindow = -1;
        internal int CommandsInWindow, MovementCommandsInWindow;
        internal List<UnitState> Legion => Squads[0].Units;
        internal readonly List<UnitState> OwnedUnits = new List<UnitState>();
        internal readonly List<Vector2> VisionSources = new List<Vector2>();
        internal readonly WorldView View = new WorldView();
        internal VisionGrid Vision;
        internal ulong ElementMask { get => Squads[0].ElementMask; set => Squads[0].ElementMask = value; }
    }

    /// <summary>공유 원소 정의와 분리된 개별 유닛의 전투 상태다.</summary>
    internal sealed class UnitState
    {
        internal readonly int Id;
        internal int OwnerId, Element;
        internal UnitRole Role;
        internal Vector2 Position, Slot, Home;
        internal Vector2 MoveStart, Separation;
        internal float MoveStep;
        internal BuildingState Detour;
        internal int DetourSide;
        // 건물에 막혀 경로 탐색으로 찾은 다음 경유점과 그 경유점을 따르는 마지막 틱(이 틱 전까지 유효)이다.
        // 순간 이동·전향처럼 MovementRevision이 바뀌거나, 분대 소속·증원 목적지·대장 여부(RouteKey)가 바뀌면 버린다.
        internal Vector2 Guide;
        internal long GuideUntilTick;
        // 경로 탐색이 경유점을 찾지 못했을 때 다시 찾지 않는 마지막 틱(이 틱 전까지)이다. 실패한 원소가 매 틱 예산을 쓰지 않게 한다.
        internal long RouteRetryTick;
        internal uint GuideRevision;
        internal int GuideKey;
        internal int RouteKey => SquadId | DestinationSquadId << 3 | (IsReinforcing ? 1 << 6 : 0) | (Captain ? 1 << 7 : 0);
        private bool RouteCurrent => GuideRevision == MovementRevision && GuideKey == RouteKey;
        internal bool HasGuide(long tick) => GuideUntilTick > tick && RouteCurrent;
        internal bool RouteDeferred(long tick) => RouteRetryTick > tick && RouteCurrent;
        internal void ClearRoute() { GuideUntilTick = 0; RouteRetryTick = 0; }
        internal float Health, Shield, SpeedMultiplier = 1, RangeMultiplier = 1;
        // 대장은 원소 기본 체력의 배율만큼 최대 체력이 늘어난다. 그 외에는 원소 기본 체력이다.
        internal float MaxHealth;
        // 분대 중심점인 대장이다. 분대마다 하나다.
        internal bool Captain;
        // 대장을 잃은 분대의 원소가 소유자 없이 접촉을 기다리는 전향 가능 상태다. 공격·이동·피해 대상에서 빠진다.
        internal bool Dormant;
        internal long DormantEndTick;
        internal int DormantFrom = -1;
        // 접촉 전향으로 넘어온 원소가 속했던 전향 가능 묶음(같은 붕괴: 이전 주인·중립화 틱)이다.
        // 그 묶음이 남아 있는 동안 이 원소는 같은 묶음의 원소를 접촉으로 가져가지 못한다(연쇄 전향 방지, 2026-12-11 오너 피드백).
        internal long ContactBatchEndTick;
        internal int ContactBatchFrom = -1;
        /// <summary>처치 전향·대장 사망처럼 주인이 다시 바뀌면 지난 접촉 묶음 기록은 더 막지 않는다.</summary>
        internal void ClearContactBatch() { ContactBatchEndTick = 0; ContactBatchFrom = -1; }
        // 양성소에서 나와 아직 분대에 배치되지 않은 원소다. 분열 무장 조건에 쓴다.
        internal bool FromForge;
        // 분열 돌진(직진)과 도착 뒤 자유 교전의 종료 틱, 방향과 교전 기준점이다.
        internal long DashEndTick, EngageEndTick;
        internal Vector2 DashDirection, EngageAnchor;
        internal float TrainingAttackBonus;
        internal float Haste, SmokeDebuff, SteamDebuff, SandDebuff;
        internal float AreaDamage;
        internal int AreaOwner, AreaSource, AreaElement;
        internal ulong SmokeOwners, VisibleTo;
        internal bool Converted, Garrison, WasNeutral, Dead, CatchingUp, Ghost, Protected;
        internal bool FreeOrigin;
        internal bool RescuedOnce;
        internal byte SquadId, DestinationSquadId;
        internal bool IsReinforcing, IsSquadTransfer;
        internal uint MovementRevision;
        internal bool EcologyNeutral, NeutralReturning;
        internal double AttackRemaining, ShieldRemaining;
        internal UnitState Target;
        internal BuildingState BuildingTarget;
        internal readonly TimedStatus[] Statuses = new TimedStatus[(int)StatusKind.Count];
        internal readonly double[] LastHitTimes;
        internal readonly int[] LastHitOwners;
        internal readonly byte[] LastHitSquads;
        internal byte KillerSquad, AreaSquad;
        internal ulong SmokeOwners2, SmokeOwners3, SmokeOwners4;
        internal int KillerOwner = -1, KillerSource, KillerElement;
        internal bool KillerTower;
        internal long ImpactTick=-1;
        internal int ImpactIndex=-1;
        internal UnitState(int id, int owner, int element, Vector2 position, float hp, bool converted, bool garrison, bool neutral, int elementCount)
        {
            Id = id; OwnerId = owner; Element = element; Position = position; Health = MaxHealth = hp; Converted = converted; Garrison = garrison; WasNeutral = neutral;
            SquadId = owner < 0 ? (byte)0 : garrison ? (byte)4 : (byte)1;
            LastHitSquads = new byte[elementCount];
            LastHitTimes = new double[elementCount]; LastHitOwners = new int[elementCount];
            for (int i = 0; i < elementCount; i++) { LastHitTimes[i] = double.NegativeInfinity; LastHitOwners[i] = -1; }
        }
    }

    /// <summary>상태의 만료·효과·부여 당시 피해 귀속을 저장한다.</summary>
    internal struct TimedStatus
    {
        internal double Expires;
        internal float Amount, Dps;
        internal int Owner, Source, Element, LegionOwner;
        internal byte SourceSquad;
    }

    /// <summary>건물의 충돌·체력과 타워 공격 주기를 보존한다.</summary>
    internal sealed class BuildingState
    {
        internal readonly int Id;
        internal readonly BuildingKind Kind;
        internal readonly int OwnerId;
        internal Vector2 Position;
        internal readonly float Radius;
        internal readonly float MaxHealth;
        internal readonly int TowerElement;
        internal float Health;
        // 틱 경계에서만 저장·승계하며 다음 Step은 틱을 증가시키므로 이 예산은 저장하지 않는다.
        internal long BaseDamageBudgetTick = -1;
        internal float BaseDamageBudgetRemaining;
        internal double AttackRemaining;
        internal long ConstructionEndTick;
        // 무상 지급분을 제외하고 건설과 강화에 실제로 차감한 비용을 누적한다.
        internal long PaidCores;
        // 갈래별 강화 단계다. 갈래끼리는 독립적으로 오른다.
        internal FacilityUpgradeRanks UpgradeRanks;
        internal long NextProductionTick, ProductionPausedAtTick = -1;
        internal bool FreeOrigin, Abandoned;
        internal bool IsUnderConstruction => ConstructionEndTick != 0;
        internal int KillerOwner = -1, KillerSource, KillerElement;
        internal byte KillerSquad;
        internal bool BlocksMovement => Kind != BuildingKind.Dome;

        // 고정 지형은 충돌에서만 건물과 같은 원으로 처리하며 건물 목록에 등록하지 않는다.
        internal BuildingState(int id, MapObstacle obstacle)
        { Id = id; OwnerId = -1; Position = obstacle.Position; Radius = obstacle.Radius; Health = MaxHealth = float.PositiveInfinity; TowerElement = -1; }

        internal BuildingState(int id, int owner, BuildingKind kind, Vector2 position, GameRules rules, int towerElement)
        {
            Id = id; Kind = kind; OwnerId = owner; Position = position; TowerElement = towerElement;
            Radius = rules.BuildingRadius(kind);
            Health = MaxHealth = rules.BuildingHealth(kind);
        }
    }

    /// <summary>핵은 소유자가 없는 월드 개체이며 지급 즉시 제거한다.</summary>
    internal sealed class CoreState
    {
        internal int Id, Amount;
        internal Vector2 Position;
        internal double Expires;
        internal bool MapSpawn;
    }

    /// <summary>반응이 만든 고정 영역이다. 같은 반응·발동 대상·소유자는 갱신해 중첩 폭증을 막는다.</summary>
    internal sealed class AreaState
    {
        internal int Id;
        internal ReactionDefinition Definition;
        internal int Owner, Source, Element, Target;
        internal byte SourceSquad;
        internal Vector2 Position;
        internal double Expires;
    }

    /// <summary>인증된 소유자와 명령을 한 틱의 순서로 묶는다.</summary>
    internal readonly struct QueuedCommand
    {
        internal readonly int Player;
        internal readonly SimCommand Command;
        internal QueuedCommand(int player, SimCommand command) { Player = player; Command = command; }
    }
}

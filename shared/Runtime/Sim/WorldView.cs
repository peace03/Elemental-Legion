using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Numerics;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>현재 시야에서 관측한 유닛 값이다. 가변 월드 객체를 노출하지 않는다.</summary>
    public readonly struct UnitView
    {
        public int Id { get; }
        public int OwnerId { get; }
        public int Element { get; }
        public Vector2 Position { get; }
        public float Health { get; }
        public float MaxHealth { get; }
        public float Shield { get; }
        public bool Converted { get; }
        public bool Garrison { get; }
        public bool Ghost { get; }
        public byte SquadId { get; }
        public byte DestinationSquadId { get; }
        public bool IsReinforcing { get; }
        public bool IsSquadTransfer { get; }
        public uint MovementRevision { get; }
        public float AttackSpeedMultiplier { get; }
        public float RangeMultiplier { get; }
        public ushort StatusMask { get; }
        /// <summary>양자 이동을 시전 중인 분대의 원소다. 시야 안 관측자 모두에게 공개하며 종료 틱·목적지는 담지 않는다.</summary>
        public bool QuantumCasting { get; }
        /// <summary>분대 중심점인 대장이다.</summary>
        public bool Captain { get; }
        /// <summary>대장을 잃어 소유자 없이 접촉을 기다리는 전향 가능 원소다.</summary>
        public bool Dormant { get; }
        internal UnitView(UnitState unit, float maxHealth, ushort statusMask, bool own = false, bool quantumCasting = false)
        {
            Id = unit.Id; OwnerId = unit.OwnerId; Element = unit.Element; Position = unit.Position;
            Health = unit.Health; MaxHealth = maxHealth; Shield = unit.Shield; Converted = unit.Converted;
            Garrison = unit.Garrison; AttackSpeedMultiplier = unit.SpeedMultiplier; RangeMultiplier = unit.RangeMultiplier;
            Ghost = unit.Ghost;
            SquadId = unit.SquadId; DestinationSquadId = own ? unit.DestinationSquadId : (byte)0; IsReinforcing = unit.IsReinforcing; MovementRevision = unit.MovementRevision;
            IsSquadTransfer = own && unit.IsSquadTransfer;
            StatusMask = statusMask;
            QuantumCasting = quantumCasting;
            Captain = unit.Captain; Dormant = unit.Dormant;
        }

        internal static ushort ReadStatusMask(UnitState unit, double time)
        {
            int statuses=0;
            for(int index=0;index<unit.Statuses.Length;index++) if(unit.Statuses[index].Expires>time) statuses|=1<<index;
            if(unit.Haste>0) statuses|=1<<7;
            if(unit.SmokeDebuff<0) statuses|=1<<6;
            if(unit.SteamDebuff<0) statuses|=1<<8;
            if(unit.SandDebuff<0) statuses|=1<<9;
            // 분열 돌진·교전 중인 원소다(표시 전용).
            if(unit.DashEndTick>0||unit.EngageEndTick>0) statuses|=1<<10;
            return (ushort)statuses;
        }
    }

    /// <summary>현재 시야에 있는 핵의 값만 전달한다.</summary>
    public readonly struct CoreView
    {
        public int Id { get; }
        public int Amount { get; }
        public Vector2 Position { get; }
        public long EndTick { get; }
        public CoreView(int id,int amount,Vector2 position,long endTick) {Id=id;Amount=amount;Position=position;EndTick=endTick;}
        internal CoreView(CoreState core,int tickRate) : this(core.Id,core.Amount,core.Position,(long)Math.Ceiling(core.Expires*tickRate)) { }
    }

    /// <summary>자기 상태와 시야 안의 정보만 담는다. 내용은 다음 Step에서 갱신된다.</summary>
    public sealed class WorldView
    {
        internal WorldMapLayout MapLayout { get; set; }
        internal readonly List<UnitView> UnitBuffer = new List<UnitView>();
        internal readonly List<CoreView> CoreBuffer = new List<CoreView>();
        internal readonly List<SimEvent> EventBuffer = new List<SimEvent>();
        internal readonly List<BuildingView> BuildingBuffer = new List<BuildingView>();
        internal readonly List<AreaView> AreaBuffer = new List<AreaView>();
        internal readonly List<ConversionCandidateView> CandidateBuffer = new List<ConversionCandidateView>();
        internal readonly List<OwnerColorView> OwnerColorBuffer = new List<OwnerColorView>();
        internal readonly List<TrainingOrderView> TrainingQueueBuffer = new List<TrainingOrderView>();
        internal readonly SquadView[] SquadBuffer = new SquadView[4];
        /// <summary>분대별 경유점 사본이다. 분대 i는 i * (MaxRoutePoints - 1)부터 쓴다.</summary>
        internal readonly Vector2[] WaypointBuffer = new Vector2[4 * (SquadView.MaxRoutePoints - 1)];
        public ReadOnlyCollection<SquadView> Squads { get; }
        public byte FocusAnchor { get; internal set; } = 1;
        /// <summary>응집로·점화로에서 산 공용 분대 이동속도 단계(0~4)다.</summary>
        public byte MoveSpeedRank { get; internal set; }
        /// <summary>양성할 수 있는 원소 비트마스크다(주력 원소 + 전향·투입으로 얻은 원소).</summary>
        public ulong Roster { get; internal set; }
        public bool SplitUnlocked { get; internal set; }
        public bool SplitArmed { get; internal set; }
        public long SplitReadyTick { get; internal set; }
        public bool InRoster(int element) => element >= 0 && element < 64 && (Roster & (1UL << element)) != 0;
        public byte RecallSquad { get; internal set; }
        public long RecallEndTick { get; internal set; }
        public long RecallReadyTick { get; internal set; }
        public EvacuationView Evacuation { get; internal set; }
        public ReadOnlyCollection<Vector2> RecallArrivalSlots { get; internal set; } = Array.AsReadOnly(Array.Empty<Vector2>());
        internal int[] ElementBuffer = Array.Empty<int>();
        private List<Vector2> visionSources;
        private CameraSight? cameraSight;
        private float radiusSquared, mapSize;
        private Vector2 sourceMinimum, sourceMaximum;
        public ReadOnlyCollection<UnitView> Units { get; }
        public ReadOnlyCollection<CoreView> Cores { get; }
        public ReadOnlyCollection<SimEvent> Events { get; }
        public ReadOnlyCollection<BuildingView> Buildings { get; }
        public ReadOnlyCollection<AreaView> Areas { get; }
        public ReadOnlyCollection<ConversionCandidateView> Candidates { get; }
        public ReadOnlyCollection<int> ElementCounts { get; private set; }
        public int GarrisonCount { get; internal set; }
        public int RallyingCount { get; internal set; }
        public bool IsRallying => RallyingCount > 0;
        public long GarrisonArrivals { get; internal set; }
        internal readonly List<TrainingLaneView> TrainingLaneBuffer = new List<TrainingLaneView>();
        /// <summary>완공된 양성소마다의 현재 양성이다. 건물 ID 오름차순이다.</summary>
        public ReadOnlyCollection<TrainingLaneView> TrainingLanes { get; }
        /// <summary>양성소들의 대기 주문이다. TrainingLanes 순서대로, 양성소 안에서는 접수 순서대로 담는다.</summary>
        public ReadOnlyCollection<TrainingOrderView> TrainingQueue { get; }
        public long TrainedCount { get; internal set; }
        public long ConvertedCount { get; internal set; }
        public JourneyResultView Journey { get; internal set; }
        public int PlayerId { get; internal set; }
        public long Tick { get; internal set; }
        public Vector2 LegionPosition { get; internal set; }
        public Vector2 Direction { get; internal set; }
        public ulong AppliedSequence { get; internal set; }
        public Vector2 BasePosition { get; internal set; }
        public VisionGrid Vision { get; internal set; }
        public int MainElement { get; internal set; }
        public int Population { get; internal set; }
        public int PopulationCap { get; internal set; }
        public int ReservedPopulation { get; internal set; }
        public long CoreBalance { get; internal set; }
        public bool IsTraining { get; internal set; }
        public bool NatureForge { get; internal set; }
        public bool EnergyForge { get; internal set; }
        public int BaseLevel { get; internal set; }
        public int OwnBuildingCount { get; internal set; }
        public long BattleWins { get; internal set; }
        public IReadOnlyList<OwnerColorView> OwnerColors { get; }
        public IReadOnlyList<PlayerStanding> Standings { get; internal set; } = Array.Empty<PlayerStanding>();
        internal WorldView()
        {
            Units=UnitBuffer.AsReadOnly(); Cores=CoreBuffer.AsReadOnly(); Events=EventBuffer.AsReadOnly();
            Buildings=BuildingBuffer.AsReadOnly(); Areas=AreaBuffer.AsReadOnly(); ElementCounts=Array.AsReadOnly(ElementBuffer);
            Candidates = CandidateBuffer.AsReadOnly();
            TrainingQueue = TrainingQueueBuffer.AsReadOnly();
            TrainingLanes = TrainingLaneBuffer.AsReadOnly();
            OwnerColors = OwnerColorBuffer.AsReadOnly();
            Squads = Array.AsReadOnly(SquadBuffer);
        }
        internal void ConfigureObservation(ElementalLegion.Shared.Data.GameRules rules,List<Vector2> sources, CameraSight? sight)
        {
            visionSources=sources;radiusSquared=rules.VisionRadius*rules.VisionRadius;mapSize=rules.MapSize;
            cameraSight = sight;
            sourceMinimum = sourceMaximum = sources.Count == 0 ? Vector2.Zero : sources[0];
            foreach (Vector2 source in sources)
            { sourceMinimum = Vector2.Min(sourceMinimum, source); sourceMaximum = Vector2.Max(sourceMaximum, source); }
            if(ElementBuffer.Length==rules.Elements.Count)return;
            ElementBuffer=new int[rules.Elements.Count];ElementCounts=Array.AsReadOnly(ElementBuffer);
        }
        /// <summary>격자 보간 없이 서버의 카메라와 원형 시야를 조회한다.</summary>
        public bool CanSeePoint(Vector2 point)
        {
            if(!(point.X>=0&&point.Y>=0&&point.X<=mapSize&&point.Y<=mapSize)||visionSources==null)return false;
            if (cameraSight.HasValue && cameraSight.Value.Contains(point)) return true;
            if (visionSources.Count == 0) return false;
            // 원천 AABB까지의 거리는 어느 원천까지의 거리보다 클 수 없다. 경계는 기존 원 판정으로 남긴다.
            if (Vector2.DistanceSquared(point, Vector2.Clamp(point, sourceMinimum, sourceMaximum)) > radiusSquared) return false;
            foreach(Vector2 source in visionSources)if(Vector2.DistanceSquared(source,point)<=radiusSquared)return true;
            return false;
        }
    }

    /// <summary>서버 전용 집계다. 봇 관측이나 네트워크 전송 자료로 사용하지 않는다.</summary>
    public sealed class WorldMetrics
    {
        internal readonly long[] StageBuffer = new long[8];
        internal readonly long[] ReactionBuffer = new long[(int)Data.ReactionKind.StellarFlash + 1];
        public ReadOnlyCollection<long> StageTicks { get; }
        public ReadOnlyCollection<long> Reactions { get; }
        public long Tick { get; internal set; }
        public int PlayerUnits { get; internal set; }
        public int NeutralUnits { get; internal set; }
        public int ReservedUnitSlots { get; internal set; }
        public int Candidates { get; internal set; }
        public int Ghosts { get; internal set; }
        public int EcologyNeutralUnits { get; internal set; }
        public long EcologyRespawns { get; internal set; }
        public long EcologyCoreSpawns { get; internal set; }
        public long PrepareAuraTicks { get; internal set; }
        public long SelectTargetTicks { get; internal set; }
        public int DroppedCores { get; internal set; }
        public long Attacks { get; internal set; }
        public long Deaths { get; internal set; }
        public long Conversions { get; internal set; }
        public long Drops { get; internal set; }
        public long Pickups { get; internal set; }
        public long Trained { get; internal set; }
        internal WorldMetrics() { StageTicks = System.Array.AsReadOnly(StageBuffer); Reactions = System.Array.AsReadOnly(ReactionBuffer); }
    }
}

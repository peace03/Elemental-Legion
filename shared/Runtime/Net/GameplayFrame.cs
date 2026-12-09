using System;
using System.Collections.Generic;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;

namespace ElementalLegion.Shared.Net
{
    /// <summary>종류별 ID 공간을 구분한다. 건물·영역의 ID가 유닛과 같아도 충돌하지 않는다.</summary>
    public readonly struct ObservedEntityId : IEquatable<ObservedEntityId>
    {
        public ObservedEntityKind Kind { get; }
        public int Id { get; }
        public ObservedEntityId(ObservedEntityKind kind,int id) { Kind=kind;Id=id; }
        public bool Equals(ObservedEntityId other)=>Kind==other.Kind&&Id==other.Id;
        public override bool Equals(object value)=>value is ObservedEntityId other&&Equals(other);
        public override int GetHashCode()=>unchecked(Id*397^(int)Kind);
    }

    /// <summary>연결별 중복 방지 번호와 확정 틱을 가진, 이미 시야로 거른 사건이다.</summary>
    public readonly struct NetworkEvent
    {
        public ulong Serial { get; }
        public long Tick { get; }
        public SimEvent Data { get; }
        internal NetworkEvent(ulong serial,long tick,SimEvent data) { Serial=serial;Tick=tick;Data=data; }
    }

    /// <summary>재사용 수신 프레임이다. 구독자는 다음 적용 전에 필요한 값을 소비한다.</summary>
    public sealed class GameplayFrame
    {
        internal readonly int[] Composition;
        internal readonly BuildingView[] BuildingBuffer=new BuildingView[GameplayCodec.MaxBuildings];
        internal readonly CoreView[] CoreBuffer=new CoreView[GameplayCodec.MaxObjects];
        internal readonly AreaView[] AreaBuffer=new AreaView[GameplayCodec.MaxObjects];
        internal readonly ConversionCandidateView[] CandidateBuffer=new ConversionCandidateView[GameplayCodec.MaxCandidates];
        internal readonly NetworkEvent[] EventBuffer=new NetworkEvent[GameplayCodec.MaxEvents];
        internal readonly List<PlayerStanding> StandingBuffer;
        internal readonly List<OwnerColorView> OwnerColorBuffer;
        internal readonly List<TrainingOrderView> TrainingQueueBuffer = new List<TrainingOrderView>();
        // 대기 주문 번호의 중복 검사에 쓰는 재사용 버퍼다.
        internal readonly ulong[] OrderIdScratch;
        internal readonly SquadView[] SquadBuffer = new SquadView[4];
        internal readonly System.Numerics.Vector2[] WaypointBuffer = new System.Numerics.Vector2[4 * (SquadView.MaxRoutePoints - 1)];
        internal readonly System.Numerics.Vector2[] RecallSlotBuffer;
        internal int RecallSlotCount;
        internal int BuildingCount,CoreCount,AreaCount,CandidateCount,EventCount;
        public long Tick { get; internal set; }=-1;
        public int PlayerId { get; internal set; }=-1;
        public uint Revision { get; internal set; }
        public bool SpatialReady { get; internal set; }
        public System.Numerics.Vector2 BasePosition { get; internal set; }
        public int MainElement { get; internal set; }
        public int BaseLevel { get; internal set; }
        public long CoreBalance { get; internal set; }
        public int Population { get; internal set; }
        public int ReservedPopulation { get; internal set; }
        public int PopulationCap { get; internal set; }
        public int GarrisonCount { get; internal set; }
        public int RallyingCount { get; internal set; }
        public int WaitingGarrisonCount => GarrisonCount - RallyingCount;
        public bool IsRallying => RallyingCount > 0;
        public long GarrisonArrivals { get; internal set; }
        internal readonly List<TrainingLaneView> TrainingLaneBuffer = new List<TrainingLaneView>();
        /// <summary>완공된 양성소마다의 현재 양성이다. 건물 ID 오름차순이다.</summary>
        public IReadOnlyList<TrainingLaneView> TrainingLanes { get; }
        public bool IsTraining
        {
            get
            {
                foreach (TrainingLaneView lane in TrainingLaneBuffer) if (lane.Active) return true;
                return false;
            }
        }
        public long TrainedCount { get; internal set; }
        public long ConvertedCount { get; internal set; }
        public int OwnBuildingCount { get; internal set; }
        public long BattleWins { get; internal set; }
        public JourneyResultView Journey { get; internal set; }
        public byte FocusAnchor { get; internal set; } = 1;
        /// <summary>응집로·점화로에서 산 공용 분대 이동속도 단계(0~4)다. 이동 예측에 같은 배율을 쓴다.</summary>
        public byte MoveSpeedRank { get; internal set; }
        /// <summary>양성할 수 있는 원소 비트마스크다(주력 원소 + 전향·투입으로 얻은 원소).</summary>
        public ulong Roster { get; internal set; }
        public bool SplitUnlocked { get; internal set; }
        public bool SplitArmed { get; internal set; }
        public long SplitReadyTick { get; internal set; }
        public bool InRoster(int element) => element >= 0 && element < 64 && (Roster & (1UL << element)) != 0;
        public ReadOnlySpan<SquadView> Squads => SquadBuffer;
        public byte RecallSquad { get; internal set; }
        public long RecallEndTick { get; internal set; }
        public long RecallReadyTick { get; internal set; }
        public EvacuationView Evacuation { get; internal set; }
        public ReadOnlySpan<System.Numerics.Vector2> RecallArrivalSlots => RecallSlotBuffer.AsSpan(0,RecallSlotCount);
        public IReadOnlyList<PlayerStanding> Standings { get; }
        public IReadOnlyList<OwnerColorView> OwnerColors { get; }
        public IReadOnlyList<TrainingOrderView> TrainingQueue { get; }
        public double? ConvertedShare=>TrainedCount+ConvertedCount==0?(double?)null:(double)ConvertedCount/(TrainedCount+ConvertedCount);
        public ReadOnlySpan<int> ElementCounts=>Composition;
        public ReadOnlySpan<BuildingView> Buildings=>BuildingBuffer.AsSpan(0,BuildingCount);
        public ReadOnlySpan<CoreView> Cores=>CoreBuffer.AsSpan(0,CoreCount);
        public ReadOnlySpan<AreaView> Areas=>AreaBuffer.AsSpan(0,AreaCount);
        public ReadOnlySpan<ConversionCandidateView> Candidates=>CandidateBuffer.AsSpan(0,CandidateCount);
        public ReadOnlySpan<NetworkEvent> Events=>EventBuffer.AsSpan(0,EventCount);
        internal GameplayFrame(GameRules rules)
        {
            Composition = new int[rules.Elements.Count];
            OrderIdScratch = new ulong[rules.MaxPopulation];
            RecallSlotBuffer = new System.Numerics.Vector2[rules.RecallReservedSlotCount];
            OwnerColorBuffer = new List<OwnerColorView>(rules.MaxPlayers);
            OwnerColors = OwnerColorBuffer.AsReadOnly();
            StandingBuffer = new List<PlayerStanding>(rules.MaxPlayers);
            Standings = StandingBuffer.AsReadOnly();
            TrainingQueue = TrainingQueueBuffer.AsReadOnly();
            TrainingLanes = TrainingLaneBuffer.AsReadOnly();
        }
        internal void Clear()
        {
            Tick=-1;PlayerId=-1;Revision=0;SpatialReady=false;BasePosition=default;MainElement=BaseLevel=0;CoreBalance=0;Population=ReservedPopulation=PopulationCap=GarrisonCount=0;
            RallyingCount=0;GarrisonArrivals=0;TrainingLaneBuffer.Clear();TrainedCount=ConvertedCount=0;BuildingCount=CoreCount=AreaCount=CandidateCount=EventCount=0;
            OwnBuildingCount=0;BattleWins=0;FocusAnchor=1;MoveSpeedRank=0;Roster=0;SplitUnlocked=SplitArmed=false;SplitReadyTick=0;StandingBuffer.Clear();OwnerColorBuffer.Clear();TrainingQueueBuffer.Clear();
            Journey=default;
            Array.Clear(SquadBuffer,0,SquadBuffer.Length);
            RecallSquad=0;RecallEndTick=RecallReadyTick=0;RecallSlotCount=0;Evacuation=default;
            Array.Clear(Composition,0,Composition.Length);
        }
    }
}

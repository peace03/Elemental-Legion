using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    public enum CommandKind { MoveDir, Train, Rally, Build, UpgradeBase, CancelTraining, MoveTo, Transfer, Focus, Recall, AcknowledgeJourney = 10, QuickTransfer = 11, UpgradeFacility = 12, Evacuate = 13, Demolish = 14, CancelEvacuation = 15, Split = 16, Formation = 17 }
    public enum CommandAdmission { Accepted, UnknownPlayer, InvalidInput, StaleSequence, RateLimited, QueueFull }
    public enum CommandFailure { None, InsufficientCores, PopulationCap, Busy, NotUnlocked, InvalidPlacement, BuildingLimit, MaxLevel, TrainingNotWaiting, RecallInterrupted, WaypointLimit, NotInRoster, SplitUnavailable }
    public enum SimEventKind { CommandRejected, Attack, Reaction, Death, Converted, CoreDropped, CorePickedUp, Trained, Healed, ShieldPulse, Impact, CommandApplied, BaseUnderAttack, Rescued, CoresProduced,
        QuantumDeparted, QuantumArrived,
        // 대장 사망으로 분대가 무너졌다(Detail = 분대 번호, Amount = 전향 가능이 된 원소 수). 시야 안 관측자에게 보낸다.
        CaptainFallen,
        // 전향 가능 원소가 시간이 지나 중립이 됐다.
        Neutralized,
        // 분열이 해금됐다(본인만).
        SplitUnlocked,
        // 분열 돌진을 시작했다(Amount = 돌진 원소 수, Detail = 분대 번호).
        SplitDash }

    /// <summary>Converted 사건의 Detail 값이다. 접촉 전향은 대장을 잃은 분대 원소를 먼저 닿은 쪽이 가져간 경우다.</summary>
    public enum ConversionCause { Kill, Contact }

    /// <summary>QuantumDeparted·QuantumArrived의 Detail 값이다. 시전자 소유자에게는 보내지 않고, 각 위치가 시야 안인 관측자에게만 보낸다.</summary>
    public enum QuantumMotionKind { Recall, Evacuation }

    /// <summary>
    /// 대장을 중심으로 한 원형 진형에서 원소를 놓는 방식이다. 플레이어마다 하나이고 네 분대에 함께 적용한다.
    /// FrontBack: 원 모양은 그대로 두고, 전열 점수가 높은 원소를 진행 방향 앞쪽, 낮은 원소를 뒤쪽에 둔다(기본값).
    /// OuterInner: 전열 점수가 높은 원소를 바깥 고리, 낮은 원소를 대장 가까운 안쪽 고리에 둔다.
    /// </summary>
    public enum FormationMode : byte { FrontBack = 0, OuterInner = 1 }

    /// <summary>지점 이동이 분대 경로를 바꾸는 방식이다. Shift 우클릭은 경유점을 추가하고, 누른 채 끌면 마지막 경유점만 옮긴다.</summary>
    public enum RouteMode : byte { Replace, Append, ReplaceLast }

    /// <summary>위치나 결과 대신 의도만 전달한다. 소유자는 호출자가 인증한 세션에서 따로 전달한다.</summary>
    public readonly struct SimCommand
    {
        public CommandKind Kind { get; }
        public ulong Sequence { get; }
        public Vector2 Direction { get; }
        public string Element { get; }
        public BuildingKind BuildingKind { get; }
        public int CellX { get; }
        public int CellZ { get; }
        public int TowerElement { get; }
        public ulong TrainingOrderId { get; }
        public byte SquadMask { get; }
        public byte FromSquad { get; }
        public byte TargetSquad { get; }
        public int Count { get; }
        public int BuildingId { get; }
        public FacilityUpgradeBranch UpgradeBranch { get; }
        public byte TargetRank { get; }
        public RouteMode Route { get; }
        private SimCommand(CommandKind kind, ulong sequence, Vector2 direction, string element, BuildingKind buildingKind = default, int cellX = 0, int cellZ = 0, int towerElement = -1, ulong trainingOrderId = 0, byte squadMask = 0, byte fromSquad = 0, byte targetSquad = 0, int count = 0,
            int buildingId = 0, FacilityUpgradeBranch upgradeBranch = default, byte targetRank = 0, RouteMode route = RouteMode.Replace)
        {
            Kind = kind; Sequence = sequence; Direction = direction; Element = element;
            BuildingKind = buildingKind; CellX = cellX; CellZ = cellZ; TowerElement = towerElement;
            TrainingOrderId = trainingOrderId;
            SquadMask = squadMask; FromSquad = fromSquad; TargetSquad = targetSquad; Count = count;
            BuildingId = buildingId; UpgradeBranch = upgradeBranch; TargetRank = targetRank; Route = route;
        }
        public static SimCommand Move(ulong sequence, Vector2 direction) => Move(sequence, 1, direction);
        public static SimCommand Move(ulong sequence, byte mask, Vector2 direction) => new SimCommand(CommandKind.MoveDir, sequence, direction, null, squadMask: mask);
        public static SimCommand MoveTo(ulong sequence, byte mask, Vector2 destination, RouteMode route = RouteMode.Replace)
            => new SimCommand(CommandKind.MoveTo, sequence, destination, null, squadMask: mask, route: route);
        public static SimCommand Transfer(ulong sequence, byte from, byte to, int count) => new SimCommand(CommandKind.Transfer, sequence, Vector2.Zero, null, fromSquad: from, targetSquad: to, count: count);
        /// <summary>서버가 정한 한도까지 출발 분대의 합류 병력을 목적 분대로 보낸다.</summary>
        public static SimCommand QuickTransfer(ulong sequence, byte from, byte to)
            => new SimCommand(CommandKind.QuickTransfer, sequence, Vector2.Zero, null, fromSquad: from, targetSquad: to);
        public static SimCommand Focus(ulong sequence, byte anchor) => new SimCommand(CommandKind.Focus, sequence, Vector2.Zero, null, targetSquad: anchor);
        public static SimCommand Recall(ulong sequence, byte squad) => new SimCommand(CommandKind.Recall, sequence, Vector2.Zero, null, targetSquad: squad);
        public static SimCommand Evacuate(ulong sequence) =>
            new SimCommand(CommandKind.Evacuate, sequence, Vector2.Zero, null);
        public static SimCommand CancelEvacuation(ulong sequence) =>
            new SimCommand(CommandKind.CancelEvacuation, sequence, Vector2.Zero, null);
        public static SimCommand AcknowledgeJourney(ulong sequence) => new SimCommand(CommandKind.AcknowledgeJourney, sequence, Vector2.Zero, null);
        public static SimCommand Train(ulong sequence, string element) => Train(sequence, element, 1, 4);
        /// <summary>forge는 <see cref="TrainingForgeChoice"/>의 자동(0)·전체(-1) 값이거나 주문을 넣을 내 양성소 ID다. BuildingId에 담는다.</summary>
        public static SimCommand Train(ulong sequence, string element, int count, byte targetSquad, int forge = TrainingForgeChoice.Auto)
            => new SimCommand(CommandKind.Train, sequence, Vector2.Zero, element, targetSquad: targetSquad, count: count, buildingId: forge);
        public static SimCommand CancelTraining(ulong sequence, ulong orderId)
            => new SimCommand(CommandKind.CancelTraining, sequence, Vector2.Zero, null, trainingOrderId: orderId);
        public static SimCommand Rally(ulong sequence) => Rally(sequence, 1, 0);
        public static SimCommand Rally(ulong sequence, byte target, int count) => new SimCommand(CommandKind.Rally, sequence, Vector2.Zero, null, targetSquad: target, count: count);
        public static SimCommand Build(ulong sequence, BuildingKind kind, int cellX, int cellZ, int towerElement = -1)
            => new SimCommand(CommandKind.Build, sequence, Vector2.Zero, null, kind, cellX, cellZ, towerElement);
        public static SimCommand UpgradeBase(ulong sequence) => new SimCommand(CommandKind.UpgradeBase, sequence, Vector2.Zero, null);
        public static SimCommand UpgradeFacility(ulong sequence, int buildingId, FacilityUpgradeBranch branch, byte targetRank)
            => new SimCommand(CommandKind.UpgradeFacility, sequence, Vector2.Zero, null,
                buildingId: buildingId, upgradeBranch: branch, targetRank: targetRank);
        /// <summary>분열: 분대 일반 원소의 절반을 목표점 방향으로 돌진시킨다. 목표점은 Direction에 담는다.</summary>
        public static SimCommand Split(ulong sequence, byte squad, Vector2 target)
            => new SimCommand(CommandKind.Split, sequence, target, null, targetSquad: squad);
        /// <summary>진형 방식을 바꾼다. 방식 값은 Count에 담는다.</summary>
        public static SimCommand Formation(ulong sequence, FormationMode mode)
            => new SimCommand(CommandKind.Formation, sequence, Vector2.Zero, null, count: (int)mode);
        public static SimCommand Demolish(ulong sequence, int buildingId)
            => new SimCommand(CommandKind.Demolish, sequence, Vector2.Zero, null, buildingId: buildingId);
    }

    /// <summary>확정된 한 틱의 결과다. 시야 조회에서는 숨겨진 원인 유닛 ID를 제거한다.</summary>
    public readonly struct SimEvent
    {
        public SimEventKind Kind { get; }
        public int OwnerId { get; }
        public int SourceId { get; }
        public int TargetId { get; }
        public Vector2 Position { get; }
        public float Amount { get; }
        public int Detail { get; }
        public ulong Sequence { get; }
        public int Element { get; }
        public Vector2 SourcePosition { get; }
        public bool HasSourcePosition { get; }
        public int EntityId { get; }
        public ObservedEntityKind EntityKind { get; }
        public ObservedEntityKind SourceKind { get; }
        public ObservedEntityKind TargetKind { get; }
        internal SimEvent(SimEventKind kind, int owner, int source, int target, Vector2 position, float amount = 0, int detail = 0, ulong sequence = 0,
            int element=-1,Vector2 sourcePosition=default,bool hasSourcePosition=false,int entityId=0,ObservedEntityKind entityKind=ObservedEntityKind.Unit,
            ObservedEntityKind sourceKind=ObservedEntityKind.Unit,ObservedEntityKind targetKind=ObservedEntityKind.Unit)
        {
            Kind=kind;OwnerId=owner;SourceId=source;TargetId=target;Position=position;Amount=amount;Detail=detail;Sequence=sequence;
            Element=element;SourcePosition=sourcePosition;HasSourcePosition=hasSourcePosition;EntityId=entityId;EntityKind=entityKind;
            SourceKind=sourceKind;TargetKind=targetKind;
        }
    }
}

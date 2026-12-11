using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Numerics;
using ElementalLegion.Shared.Sim;
using Newtonsoft.Json.Linq;

namespace ElementalLegion.Shared.Data
{
    public enum ElementGroup { Nature, Energy }
    public enum UnitRole { Melee, Mid, Ranged }
    public enum EffectKind { None, Chill, Burn, SmokeAura, Wet, Chain, Lifesteal, ShieldAura, HasteAura, Splash, Pierce, Radiation, Heal }
    public enum ReactionKind { Electrocute, Freeze, Steam, BurnSpread, Sandstorm, PlasmaBurst, Fission, Crystallize, StellarFlash }

    /// <summary>반응 종류가 공유하는 처리 방식이다. 새 시너지는 기존 처리기 중 하나를 쓴다.</summary>
    public enum ReactionBehavior { Amplify, Slow, Zone, Spread, Burst }
    public enum StatusKind { Wet, Chill, Burn, Radiation, Freeze, EarthMark, Smoke, Count }
    /// <summary>
    /// 업그레이드 갈래다. A·B는 시설마다 따로 오르는 단계이고, C는 응집로·점화로에서 사는 플레이어 공용 분대 이동속도 단계다.
    /// </summary>
    public enum FacilityUpgradeBranch : byte { None, A, B, C }

    /// <summary>
    /// 시설의 갈래별 업그레이드 단계다. 서로 다른 갈래는 독립적으로 오르고, 같은 갈래는 1단계씩 순서대로 오른다.
    /// 갈래를 추가할 때는 속성, 생성자, 인덱서, <see cref="With"/>와 <see cref="BranchCount"/>를 함께 늘린다.
    /// </summary>
    public readonly struct FacilityUpgradeRanks : IEquatable<FacilityUpgradeRanks>
    {
        public const int BranchCount = 2;
        public byte A { get; }
        public byte B { get; }

        public FacilityUpgradeRanks(byte a, byte b)
        {
            A = a;
            B = b;
        }

        /// <summary>갈래 번호(1부터)에 해당하는 단계다. 범위 밖 갈래는 0이다.</summary>
        public byte this[FacilityUpgradeBranch branch] => branch == FacilityUpgradeBranch.A ? A : branch == FacilityUpgradeBranch.B ? B : (byte)0;

        public FacilityUpgradeRanks With(FacilityUpgradeBranch branch, byte rank) => branch switch
        {
            FacilityUpgradeBranch.A => new FacilityUpgradeRanks(rank, B),
            FacilityUpgradeBranch.B => new FacilityUpgradeRanks(A, rank),
            _ => throw new ArgumentOutOfRangeException(nameof(branch))
        };

        /// <summary>모든 갈래에서 지금까지 올린 단계 수의 합이다.</summary>
        public int Total => A + B;

        public static FacilityUpgradeBranch Branch(int index) => (FacilityUpgradeBranch)(index + 1);
        public bool Equals(FacilityUpgradeRanks other) => A == other.A && B == other.B;
        public override bool Equals(object obj) => obj is FacilityUpgradeRanks other && Equals(other);
        public override int GetHashCode() => A | B << 8;
        public static bool operator ==(FacilityUpgradeRanks left, FacilityUpgradeRanks right) => left.Equals(right);
        public static bool operator !=(FacilityUpgradeRanks left, FacilityUpgradeRanks right) => !left.Equals(right);
        public override string ToString() => $"A{A}/B{B}";
    }

    public readonly struct FacilityUpgrade
    {
        public int Cost { get; }
        public double Effect { get; }

        internal FacilityUpgrade(int cost, double effect)
        {
            Cost = cost;
            Effect = effect;
        }
    }

    /// <summary>월드마다 공유하는 불변 원소 정의다. JSON은 로딩 때만 읽는다.</summary>
    public sealed class ElementDefinition
    {
        public string Id { get; internal set; }
        public ElementGroup Group { get; internal set; }
        public UnitRole Role { get; internal set; }
        public float Hp { get; internal set; }
        public float Attack { get; internal set; }
        public float AttacksPerSecond { get; internal set; }
        public float Range { get; internal set; }
        /// <summary>받는 피해를 100 / (100 + max(0, 방어 − 관통))배로 줄이는 방어력이다.</summary>
        public float Armor { get; internal set; }
        /// <summary>공격 대상의 방어력에서 빼는 관통력이다.</summary>
        public float Penetration { get; internal set; }
        public EffectKind Effect { get; internal set; }
        public float Amount { get; internal set; }
        public float Duration { get; internal set; }
        public float Radius { get; internal set; }
        public float DamagePerSecond { get; internal set; }
        public float Ratio { get; internal set; }
        public float Interval { get; internal set; }
        public float Absorb { get; internal set; }
        public float Heal { get; internal set; }
        public float Width { get; internal set; }
        public int ExtraTargets { get; internal set; }
        public int MaxTargets { get; internal set; }
    }

    /// <summary>반응의 원소·상태 참조를 정수 인덱스로 검증해 보관한다.</summary>
    public sealed class ReactionDefinition
    {
        public string Id { get; internal set; }
        public ReactionKind Kind { get; internal set; }
        public ReactionBehavior Behavior { get; internal set; }
        public string DisplayName { get; internal set; }
        public int Trigger { get; internal set; }
        public ulong RequiredMask { get; internal set; }
        public StatusKind Status { get; internal set; }
        public int PreviousHitElement { get; internal set; } = -1;
        public float Window { get; internal set; }
        public float DamageMultiplier { get; internal set; } = 1;
        public float ChainBonus { get; internal set; }
        public float SpeedDebuff { get; internal set; }
        public float RangeDebuff { get; internal set; }
        public float Duration { get; internal set; }
        public float Radius { get; internal set; }
        public float Damage { get; internal set; }
        public float DamagePerSecond { get; internal set; }
    }

    /// <summary>M0에서 사용하는 데이터만 검증하고 틱 중 재사용할 형태로 변환한다.</summary>
    public sealed class GameRules
    {
        public const int MaxFacilityUpgradeRank = 4;
        private const int MaxExactCoreAmount = 1 << 24;
        private readonly Dictionary<string, int> elementIndices = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly float[,] matchups;
        private readonly Dictionary<int, int> populationCaps = new Dictionary<int, int>();
        private readonly Dictionary<int, int> garrisonCaps = new Dictionary<int, int>();
        private readonly Dictionary<int, HashSet<string>> unlocks = new Dictionary<int, HashSet<string>>();
        private readonly Dictionary<int, int> upgradeCosts = new Dictionary<int, int>();
        private readonly Dictionary<int, int> towerSlots = new Dictionary<int, int>();
        private static readonly string[] FacilityKeys = { "base", "forge_nature", "forge_energy", "collector", "tower_nature", "tower_energy", "dome" };
        private readonly int[] buildingCosts = new int[FacilityKeys.Length];
        // 양성소 종류별 n번째 채(0부터)의 건설비 배율이다. 배열 길이가 최대 채수이며 양성소가 아닌 시설은 null이다.
        private readonly int[][] buildingCostMultipliers = new int[FacilityKeys.Length][];
        private readonly float[] buildingRadii = new float[FacilityKeys.Length];
        private readonly float[] buildingHealth = new float[FacilityKeys.Length];
        private readonly long[] buildingConstructionTicks = new long[FacilityKeys.Length];
        private const int UpgradeBranchCount = 3;
        private readonly FacilityUpgrade[,][] facilityUpgrades = new FacilityUpgrade[FacilityKeys.Length, UpgradeBranchCount][];
        // 이동속도 단계별 배율이다. 0단계는 1이며 틱마다 다시 계산하지 않도록 로딩 때 만든다.
        private readonly float[] moveSpeedMultipliers = new float[MaxFacilityUpgradeRank + 1];
        private readonly long[] collectorProductionTicks = new long[MaxFacilityUpgradeRank];
        private readonly int scoreBuilding, scoreBaseLevel, scoreUnit, scoreBattleWin;
        private readonly long[] aiDecisionTicks = new long[3];
        private readonly float[] aiRetreatHealthRatios = new float[3];
        public ReadOnlyCollection<ElementDefinition> Elements { get; }
        public ReadOnlyCollection<ReactionDefinition> Reactions { get; }
        public string DataHash { get; }
        public int TickRate { get; }
        public double DeltaTime => 1.0 / TickRate;
        public float MapSize { get; private set; }
        public int RoomPlayers { get; private set; }
        public float RoomMinBaseDistance { get; }
        public float MainMapSettlementOffset { get; }
        public float MainMapRetreatOffset { get; }
        public float MainMapObstacleOffsetRatio { get; }
        public float MainMapObstacleRadius { get; }
        public bool HasMainMap => MainMapSettlementOffset > 0;
        private readonly float worldMapSize, roomMapSizeAtTwoPlayers, roomGroupsPerSquareKm;
        public float LegionSpeed { get; }
        public float VisionRadius { get; }
        public Vector2 CameraVisionHalfSize { get; }
        public float CameraVisionPadding { get; }
        public float CellSize { get; }
        public float SlotSpacing { get; }
        public float MinimumSeparation { get; }
        public float CatchUpDistance { get; }
        public float CatchUpSpeedMultiplier { get; }
        /// <summary>자리를 벗어난 원소의 최대 추종 속도 배율(분대 이동속도 기준). legion.formation.follow.speedMultiplier.</summary>
        public float FollowSpeedMultiplier { get; }
        /// <summary>원소마다 추종 속도를 달리 하는 폭(±비율). ID로 고정한다.</summary>
        public float FollowSpeedVariance { get; }
        /// <summary>자리까지 남은 거리에 곱하는 접근 속도(1/초). 가까울수록 느려져 자연스럽게 멈춘다.</summary>
        public float FollowResponse { get; }
        /// <summary>멈춘 분대에서 자리로 다가가는 최소 속도(분대 이동속도 대비 비율)다.</summary>
        public float FollowSettleMinimum { get; }
        /// <summary>분대 이동 중 원소가 좌우로 흔들리는 폭(m)과 주기(초)다.</summary>
        public float FollowSwayAmplitude { get; }
        public float FollowSwayPeriodSeconds { get; }
        /// <summary>
        /// 원형 진형에서 원소를 앞(바깥)·뒤(안쪽)에 놓는 성향 가중치다. legion.formation.traits.
        /// 내구(체력×방어)는 앞으로, 사거리는 뒤로 민다. 치유는 뒤로, 아군 오라는 가운데 쪽으로, 적 오라·흡혈은 앞으로 민다.
        /// </summary>
        public float FormationDurabilityWeight { get; }
        public float FormationRangeWeight { get; }
        public float FormationHealerPull { get; }
        public float FormationAllyAuraPull { get; }
        public float FormationEnemyAuraPush { get; }
        public float FormationLifestealPush { get; }
        private float[] formationScores;
        public float LeashDistance { get; }
        public float RallySpeedMultiplier { get; }
        public float BaseRadius { get; }
        public float NatureForgeRadius { get; }
        public float EnergyForgeRadius { get; }
        public int MaxPlayers { get; }
        public int MaxPopulation { get; }
        public int MaxBaseLevel { get; }
        // 저장된 본진 배치와 건설 공간을 지키기 위해 기존 귀환 전용 구역(100칸)을 유지한다.
        // 밸런스 수치가 아닌 저장 배치 형식이므로 인구 상한이 올라가도 칸 수를 늘리지 않는다.
        private const int SavedRecallLayoutSlots = 100;
        public int RecallReservedSlotCount => Math.Min(SavedRecallLayoutSlots, PopulationCap(Math.Min(MaxBaseLevel, 4)));
        public int CommandRateLimit { get; }
        public int StartUnitCount { get; }
        public int StartFieldUnitCount { get; }
        public int StartGarrisonUnitCount { get; }
        public int FieldSquadCount { get; }
        public int QuickTransferCount { get; }
        public float GarrisonRadius { get; }
        public int MaxTrainingBatchCount { get; }
        /// <summary>양성소 종류별 최대 채수의 기술 상한이다. 프레임의 양성 줄 수와 저장 검증이 이 값을 넘지 않는다.</summary>
        public const int MaxForgesPerKind = 8;
        public long RecallCastTicks { get; }
        public long RecallCooldownTicks { get; }
        public bool RecallCancelOnHit { get; }
        public long DefenseAlarmRepeatTicks { get; }
        public long SiegeWarningTicks { get; }
        public long EvacuationCastTicks { get; }
        public float EvacuationMinimumDistance { get; }
        public float BaseIncomingDamagePerSecond { get; }
        public bool PvpConversionInstant { get; }
        public long PvpRecoveryLifetimeTicks { get; }
        public long PvpRecoverySecureTicks { get; }
        public float PvpRecoveryRadius { get; }
        public float PvpRecoveryConvertedHealthRatio { get; }
        public float PvpRecoveryRescuedHealthRatio { get; }
        public float OpeningFirstNatureMinDistance { get; }
        public float OpeningFirstNatureMaxDistance { get; }
        public float OpeningNextGroupMinDistance { get; }
        public float OpeningNextGroupMaxDistance { get; }
        public float OpeningFirstCoreMinDistance { get; }
        public float OpeningFirstCoreMaxDistance { get; }
        public int OpeningCoreBundleSize { get; }
        public int OpeningNearbyBundlesPerMinute { get; }
        public int OpeningSharedBundlesPerMinute { get; }
        public int ExplorationBundlesPerMinute { get; }
        public double ExplorationCoreLifetime { get; }
        public int StartingCores { get; }
        public ReadOnlyCollection<int> StartingElements { get; }
        public int NatureCost { get; }
        public int EnergyCost { get; }
        public decimal MainDiscount { get; }
        public double ConversionChance { get; }
        public double TargetConvertedShare { get; }
        public double NeutralConversionChance { get; }
        public decimal DropRatio { get; }
        public float ConvertedHealthRatio { get; }
        public float CorePickupRadius { get; }
        public double CoreLifetime { get; }
        public double NatureTrainSeconds { get; }
        public double EnergyTrainSeconds { get; }
        private readonly double mainElementTimeDiscountSeconds;
        public float NeutralAttackMultiplier { get; }
        public float ConvertedNeutralAttackMultiplier { get; }
        public float NeutralGroupsPerSquareKm { get; }
        public float NeutralWorldGroupsPerSquareKm { get; private set; }
        public float NeutralAggroRadius { get; }
        public float NeutralLeashRadius { get; }
        public float NeutralMoveSpeedMultiplier { get; }
        public double NeutralWalkSpacingSeconds { get; }
        public int NeutralMaxGroupSize { get; }
        public int NeutralBenchmarkMaxGroupSize { get; }
        public int NeutralMinGroupSize { get; }
        public int NeutralSoloSize { get; }
        public double NeutralRespawnSeconds { get; }
        public double NeutralSoloChance { get; }
        public double NeutralEnergyGroupRatio { get; }
        public float NeutralEnergyZoneFraction { get; }
        public int MapCoreSpawnPerPlayerPerMinute { get; }
        public double MapCoreWalkSpacingSeconds { get; }
        public float BuildRadius { get; }
        public float BuildGridSize { get; }
        public decimal DemolitionRefundRatio { get; }
        public float CollectRadius { get; }
        public int CollectorSlots { get; }
        public long CollectorIntervalTicks { get; }
        public int CollectorCoresPerCycle { get; }
        public float TowerRange { get; }
        public float TowerDamageMultiplier { get; }
        public double SpawnProtectionSeconds { get; }
        public float SpawnMinEnemyUnitDistance { get; }
        public long GhostDecayTicks { get; }
        public decimal GhostUnitCoreRatio { get; }
        public int GhostBuildingCoreFlat { get; }
        public float TowerPenetration { get; }
        /// <summary>대장의 최대 체력 배율이다.</summary>
        public float CaptainHealthMultiplier { get; }
        /// <summary>전향 가능 원소를 가져가는 접촉 거리(m)다.</summary>
        public float ConversionContactRadius { get; }
        /// <summary>전향 가능 상태가 중립으로 바뀌기까지의 틱이다.</summary>
        public long DormantTicks { get; }
        public int SplitUnlockSquadSize { get; }
        public float SplitSpeedMultiplier { get; }
        public long SplitDashTicks { get; }
        public long SplitEngageTicks { get; }
        public float SplitEngageLeash { get; }
        public long SplitCooldownTicks { get; }
        /// <summary>온라인 계정의 기본 해금 주력 원소다.</summary>
        public ReadOnlyCollection<int> ProgressionDefaultUnlocked { get; }
        public int ProgressionUnlockCost { get; }
        public int ProgressionXpPerMinute { get; }
        public int ProgressionXpPerMatchCap { get; }
        public int ProgressionMatchBonus { get; }
        public int ProgressionMinimumMinutes { get; }

        public GameRules(GameDataDocument document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            JObject root = document.Root;
            DataHash = document.Sha256;
            TickRate = Integer(root, "world.tickRate", 1);
            string[] difficulties = { "easy", "normal", "hard" };
            for (int index = 0; index < difficulties.Length; index++)
            {
                string path = "ai." + difficulties[index];
                double ticks = Math.Ceiling(NonnegativeSeconds(root, path + ".decisionSeconds", TickRate) * TickRate);
                if (ticks > int.MaxValue) throw Invalid(path + ".decisionSeconds", "판단 주기의 틱 수가 너무 큽니다.");
                aiDecisionTicks[index] = Math.Max(1, (long)ticks);
                aiRetreatHealthRatios[index] = (float)Ratio(root, path + ".retreatHealthRatio");
            }
            MapSize = worldMapSize = Positive(root, "world.mapSize");
            roomMapSizeAtTwoPlayers = Positive(root, "world.roomMapSizeAtTwoPlayers");
            RoomMinBaseDistance = Positive(root, "spawn.roomMinBaseDistance");
            if (root["mainWorldLayout"] != null)
            {
                MainMapSettlementOffset = Positive(root, "mainWorldLayout.settlementOffset");
                MainMapRetreatOffset = Positive(root, "mainWorldLayout.retreatOffset");
                MainMapObstacleOffsetRatio = (float)Ratio(root, "mainWorldLayout.obstacleOffsetRatio");
                MainMapObstacleRadius = Positive(root, "mainWorldLayout.obstacleRadius");
                if (MainMapSettlementOffset >= MainMapRetreatOffset || MainMapObstacleOffsetRatio <= 0 || MainMapObstacleOffsetRatio >= .5f)
                    throw Invalid("mainWorldLayout", "뒤쪽 후보는 정착지 밖에 있어야 하며 장애물은 맵 중앙과 경계 사이에 있어야 합니다.");
            }
            LegionSpeed = Positive(root, "world.legionSpeed");
            VisionRadius = Positive(root, "world.visionRadius");
            CameraVisionHalfSize = new Vector2(Positive(root, "world.battleCameraVision.halfWidth"),
                Positive(root, "world.battleCameraVision.halfDepth"));
            CameraVisionPadding = Positive(root, "world.battleCameraVision.padding");
            if (CameraVisionPadding >= Math.Min(CameraVisionHalfSize.X, CameraVisionHalfSize.Y))
                throw Invalid("world.battleCameraVision.padding", "여유 폭은 카메라 시야의 반폭과 반깊이보다 작아야 합니다.");
            CellSize = Positive(root, "world.visionCellSize");
            if (MapSize / CellSize > 4096) throw Invalid("world.visionCellSize", "격자 크기가 월드에 비해 너무 작습니다.");
            SlotSpacing = Positive(root, "legion.formation.slotSpacing");
            MinimumSeparation = Positive(root, "legion.formation.minimumSeparation");
            if (MinimumSeparation > SlotSpacing)
                throw Invalid("legion.formation.minimumSeparation", "진형 슬롯 간격보다 클 수 없습니다.");
            CatchUpDistance = Positive(root, "legion.formation.catchUpDistance");
            if (CatchUpDistance <= 0 || CatchUpDistance > MapSize)
                throw Invalid("legion.formation.catchUpDistance", "0보다 크고 맵 크기 이하여야 합니다.");
            CatchUpSpeedMultiplier = Positive(root, "legion.formation.catchUpSpeedMultiplier");
            if (CatchUpSpeedMultiplier <= 1 || float.IsInfinity(LegionSpeed * CatchUpSpeedMultiplier))
                throw Invalid("legion.formation.catchUpSpeedMultiplier", "1보다 크고 적용 속도가 유한해야 합니다.");
            FollowSpeedMultiplier = Positive(root, "legion.formation.follow.speedMultiplier");
            if (FollowSpeedMultiplier < 1 || FollowSpeedMultiplier > 10)
                throw Invalid("legion.formation.follow.speedMultiplier", "1~10이어야 합니다.");
            FollowSpeedVariance = NonNegative(root, "legion.formation.follow.speedVariance", 0.5f);
            FollowResponse = Positive(root, "legion.formation.follow.response");
            if (FollowResponse > TickRate) throw Invalid("legion.formation.follow.response", "틱 속도 이하여야 합니다.");
            FollowSettleMinimum = Positive(root, "legion.formation.follow.settleMinimum");
            if (FollowSettleMinimum > 1) throw Invalid("legion.formation.follow.settleMinimum", "0보다 크고 1 이하여야 합니다.");
            FollowSwayAmplitude = NonNegative(root, "legion.formation.follow.swayAmplitude", SlotSpacing * 0.5f);
            FollowSwayPeriodSeconds = Positive(root, "legion.formation.follow.swayPeriodSeconds");
            FormationDurabilityWeight = NonNegative(root, "legion.formation.traits.durability", 10);
            FormationRangeWeight = NonNegative(root, "legion.formation.traits.range", 10);
            FormationHealerPull = NonNegative(root, "legion.formation.traits.healer", 10);
            FormationAllyAuraPull = NonNegative(root, "legion.formation.traits.allyAura", 10);
            FormationEnemyAuraPush = NonNegative(root, "legion.formation.traits.enemyAura", 10);
            FormationLifestealPush = NonNegative(root, "legion.formation.traits.lifesteal", 10);
            LeashDistance = Positive(root, "legion.leashDistance");
            RallySpeedMultiplier = Positive(root, "legion.rally.speedMultiplier");
            for (int index = 0; index < FacilityKeys.Length; index++)
            {
                string path = index == (int)BuildingKind.NatureTower || index == (int)BuildingKind.EnergyTower ? "towers" : "buildings." + FacilityKeys[index];
                buildingCosts[index] = Integer(root, path + ".cost", index == 0 ? 0 : 1);
                buildingRadii[index] = Positive(root, path + ".radius");
                buildingHealth[index] = Positive(root, path + ".hp");
                if (index == (int)BuildingKind.NatureForge || index == (int)BuildingKind.EnergyForge)
                {
                    int maxCount = Integer(root, path + ".maxCount", 1, MaxForgesPerKind);
                    JArray multipliers = Array(root, path + ".costMultipliers");
                    if (multipliers.Count != maxCount) throw Invalid(path + ".costMultipliers", "최대 채수와 길이가 같아야 합니다.");
                    buildingCostMultipliers[index] = new int[maxCount];
                    for (int count = 0; count < maxCount; count++)
                    {
                        int multiplier = Integer(root, $"{path}.costMultipliers[{count}]", 1);
                        if ((long)multiplier * buildingCosts[index] > int.MaxValue) throw Invalid(path + ".costMultipliers", "건설비가 너무 큽니다.");
                        buildingCostMultipliers[index][count] = multiplier;
                    }
                }
                if (index != (int)BuildingKind.Base)
                {
                    double ticks = Math.Ceiling(NonnegativeSeconds(root, path + ".buildSeconds", TickRate) * TickRate);
                    if (ticks > int.MaxValue) throw Invalid(path + ".buildSeconds", "건설 시간의 틱 수가 너무 큽니다.");
                    buildingConstructionTicks[index] = (long)ticks;
                }
            }
            scoreBuilding = Integer(root, "score.building", 0, ushort.MaxValue);
            scoreBaseLevel = Integer(root, "score.baseLevel", 0, ushort.MaxValue);
            scoreUnit = Integer(root, "score.unit", 0, ushort.MaxValue);
            scoreBattleWin = Integer(root, "score.battleWin", 0, ushort.MaxValue);
            BaseRadius = BuildingRadius(BuildingKind.Base);
            NatureForgeRadius = BuildingRadius(BuildingKind.NatureForge);
            EnergyForgeRadius = BuildingRadius(BuildingKind.EnergyForge);
            BuildRadius = Positive(root, "construction.buildRadius");
            BuildGridSize = Positive(root, "construction.gridSize");
            if (BuildGridSize <= 0 || MapSize / BuildGridSize >= int.MaxValue)
                throw Invalid("construction.gridSize", "맵의 칸 수가 정수 범위 안이어야 합니다.");
            const string demolitionRefund = "construction.demolitionRefundRatio";
            if (root.SelectToken(demolitionRefund) != null) DemolitionRefundRatio = (decimal)Ratio(root, demolitionRefund);
            CollectRadius = Positive(root, "buildings.collector.collectRadius");
            CollectorIntervalTicks = PositiveTicks(root, "buildings.collector.production.intervalSeconds", TickRate);
            CollectorCoresPerCycle = Integer(root, "buildings.collector.production.coresPerCycle", 1, MaxExactCoreAmount);
            TowerRange = Positive(root, "towers.range");
            TowerDamageMultiplier = Positive(root, "towers.dpsInUnitsOfSameElement");
            TowerPenetration = NonNegative(root, "towers.penetration", 1000);
            CaptainHealthMultiplier = Positive(root, "captain.healthMultiplier");
            if (CaptainHealthMultiplier < 1 || CaptainHealthMultiplier > 100) throw Invalid("captain.healthMultiplier", "1~100이어야 합니다.");
            ConversionContactRadius = Positive(root, "conversion.contactRadius");
            DormantTicks = PositiveTicks(root, "conversion.dormantSeconds", TickRate);
            SplitUnlockSquadSize = Integer(root, "split.unlockSquadSize", 2, Net.Protocol.MaxUnits);
            SplitSpeedMultiplier = Positive(root, "split.speedMultiplier");
            if (SplitSpeedMultiplier < 1 || SplitSpeedMultiplier > 20) throw Invalid("split.speedMultiplier", "1~20이어야 합니다.");
            SplitDashTicks = PositiveTicks(root, "split.dashSeconds", TickRate);
            SplitEngageTicks = PositiveTicks(root, "split.engageSeconds", TickRate);
            SplitEngageLeash = Positive(root, "split.engageLeash");
            SplitCooldownTicks = PositiveTicks(root, "split.cooldownSeconds", TickRate);
            ProgressionUnlockCost = Integer(root, "progression.unlockCost", 1, 1_000_000);
            ProgressionXpPerMinute = Integer(root, "progression.xpPerMinute", 0, 1_000_000);
            ProgressionXpPerMatchCap = Integer(root, "progression.xpPerMatchCap", 0, 1_000_000);
            ProgressionMatchBonus = Integer(root, "progression.matchBonus", 0, 1_000_000);
            ProgressionMinimumMinutes = Integer(root, "progression.minimumMinutes", 0, 1440);
            SpawnProtectionSeconds = NonnegativeSeconds(root, "spawn.protectionSeconds", TickRate);
            SpawnMinEnemyUnitDistance = Positive(root, "spawn.minEnemyUnitDistance");
            GhostDecayTicks = (long)Math.Ceiling(NonnegativeSeconds(root, "ghost.decaySeconds", TickRate) * TickRate);
            GhostUnitCoreRatio = (decimal)Ratio(root, "ghost.unitCoreRatio");
            GhostBuildingCoreFlat = Integer(root, "ghost.buildingCoreFlat", 0);
            MapCoreSpawnPerPlayerPerMinute = Integer(root, "economy.mapCoreSpawnPerPlayerPerMinute", 0, (int)Math.Min(int.MaxValue, 60L * TickRate));
            MapCoreWalkSpacingSeconds = Number(root, "economy.mapCoreWalkSpacingSeconds");
            if (MapCoreWalkSpacingSeconds <= 0 || MapCoreWalkSpacingSeconds * LegionSpeed > float.MaxValue)
                throw Invalid("economy.mapCoreWalkSpacingSeconds", "이동 시간이 양수이고 환산 거리가 유한해야 합니다.");
            MaxPlayers = Integer(root, "server.maxPlayers", 1, 63);
            CommandRateLimit = Integer(root, "server.commandRateLimitPerSecond", 1);
            MaxPopulation = Integer(root, "population.max", 1, Net.Protocol.MaxUnits);
            StartUnitCount = Integer(root, "start.unitCount", 0, MaxPopulation);
            StartFieldUnitCount = Integer(root, "start.fieldUnitCount", 0, StartUnitCount);
            StartGarrisonUnitCount = Integer(root, "start.garrisonUnitCount", 0, StartUnitCount);
            if (StartFieldUnitCount + StartGarrisonUnitCount != StartUnitCount)
                throw Invalid("start", "야전과 수비의 시작 수량 합계가 전체 수량과 달라서는 안 됩니다.");
            FieldSquadCount = Integer(root, "legion.squads.fieldCount", 3, 3);
            QuickTransferCount = Integer(root, "legion.squads.quickTransferCount", 1, MaxPopulation);
            GarrisonRadius = Distance(root, "legion.garrisonRadius", MapSize);
            MaxTrainingBatchCount = Integer(root, "training.maxBatchCount", 1, 4);
            RecallCastTicks = PositiveTicks(root, "legion.recall.castSeconds", TickRate);
            RecallCooldownTicks = PositiveTicks(root, "legion.recall.cooldownSeconds", TickRate);
            JToken cancelOnHit = Token(root, "legion.recall.cancelOnHit");
            if (cancelOnHit.Type != JTokenType.Boolean) throw Invalid("legion.recall.cancelOnHit", "불리언이 필요합니다.");
            RecallCancelOnHit = cancelOnHit.Value<bool>();
            DefenseAlarmRepeatTicks = PositiveTicks(root, "legion.defenseAlarm.repeatSeconds", TickRate);
            const string warningSeconds = "legion.defenseAlarm.firstWarningSeconds";
            const string evacuationSeconds = "legion.evacuation.castSeconds";
            const string evacuationDistance = "legion.evacuation.minimumDistance";
            SiegeWarningTicks = HasMainMap || root.SelectToken(warningSeconds) != null ? PositiveTicks(root, warningSeconds, TickRate) : 0;
            EvacuationCastTicks = HasMainMap || root.SelectToken(evacuationSeconds) != null ? PositiveTicks(root, evacuationSeconds, TickRate) : 0;
            if (root.SelectToken(evacuationDistance) != null)
            {
                EvacuationMinimumDistance = Positive(root, evacuationDistance);
                if (EvacuationCastTicks == 0) throw Invalid(evacuationSeconds, "양자 철수 시전 시간이 필요합니다.");
            }
            BaseIncomingDamagePerSecond = Positive(root, "buildings.base.incomingDamagePerSecond");
            const string instantPath = "economy.pvpRecovery.instant";
            JToken instant = root.SelectToken(instantPath);
            if (instant != null && instant.Type != JTokenType.Boolean) throw Invalid(instantPath, "불리언이 필요합니다.");
            PvpConversionInstant = instant?.Value<bool>() ?? false;
            PvpRecoveryLifetimeTicks = PositiveTicks(root, "economy.pvpRecovery.lifetimeSeconds", TickRate);
            PvpRecoverySecureTicks = PositiveTicks(root, "economy.pvpRecovery.secureSeconds", TickRate);
            if (PvpRecoverySecureTicks > PvpRecoveryLifetimeTicks)
                throw Invalid("economy.pvpRecovery.secureSeconds", "확보 시간은 후보 수명 이하여야 합니다.");
            PvpRecoveryRadius = Distance(root, "economy.pvpRecovery.radius", MapSize);
            PvpRecoveryConvertedHealthRatio = (float)Ratio(root, "economy.pvpRecovery.convertedHealthRatio");
            PvpRecoveryRescuedHealthRatio = (float)Ratio(root, "economy.pvpRecovery.rescuedHealthRatio");
            if (PvpRecoveryConvertedHealthRatio <= 0 || PvpRecoveryRescuedHealthRatio <= 0)
                throw Invalid("economy.pvpRecovery", "복귀 체력 비율은 0보다 커야 합니다.");
            OpeningFirstNatureMinDistance = Distance(root, "neutral.opening.firstNatureMinDistance", MapSize);
            OpeningFirstNatureMaxDistance = Distance(root, "neutral.opening.firstNatureMaxDistance", MapSize);
            OpeningNextGroupMinDistance = Distance(root, "neutral.opening.nextGroupMinDistance", MapSize);
            OpeningNextGroupMaxDistance = Distance(root, "neutral.opening.nextGroupMaxDistance", MapSize);
            OpeningFirstCoreMinDistance = Distance(root, "economy.opening.firstCoreMinDistance", MapSize);
            OpeningFirstCoreMaxDistance = Distance(root, "economy.opening.firstCoreMaxDistance", MapSize);
            if (OpeningFirstNatureMinDistance > OpeningFirstNatureMaxDistance ||
                OpeningNextGroupMinDistance > OpeningNextGroupMaxDistance || OpeningFirstCoreMinDistance > OpeningFirstCoreMaxDistance)
                throw Invalid("opening", "최소 거리가 최대 거리보다 클 수 없습니다.");
            OpeningCoreBundleSize = Integer(root, "economy.opening.bundleSize", 1, int.MaxValue);
            OpeningNearbyBundlesPerMinute = Integer(root, "economy.opening.nearbyBundlesPerMinute", 0);
            OpeningSharedBundlesPerMinute = Integer(root, "economy.opening.sharedBundlesPerMinute", 0);
            if (((long)OpeningNearbyBundlesPerMinute + OpeningSharedBundlesPerMinute) * OpeningCoreBundleSize != MapCoreSpawnPerPlayerPerMinute)
                throw Invalid("economy.opening", "묶음별 분당 공급의 합계가 기존 맵 핵 공급과 같아야 합니다.");
            const string explorationRate = "economy.opening.explorationBundlesPerMinute";
            const string explorationLifetime = "economy.opening.explorationCoreLifetimeSeconds";
            if (root.SelectToken(explorationRate) != null || root.SelectToken(explorationLifetime) != null)
            {
                ExplorationBundlesPerMinute = Integer(root, explorationRate, 0,
                    (int)Math.Min(int.MaxValue, 60L * TickRate));
                ExplorationCoreLifetime = PositiveTicks(root, explorationLifetime, TickRate) / (double)TickRate;
                if (Math.Ceiling(ExplorationBundlesPerMinute * ExplorationCoreLifetime / 60) * MaxPlayers > Net.GameplayCodec.MaxObjects)
                    throw Invalid(explorationRate, "출현 빈도와 유지 시간으로 생성되는 탐색 핵이 월드 상한을 넘습니다.");
            }
            StartingCores = Integer(root, "start.startingCores", 0);
            NatureCost = Integer(root, "economy.natureUnitCost", 1);
            EnergyCost = Integer(root, "economy.energyUnitCost", 1);
            MainDiscount = (decimal)Ratio(root, "economy.mainElementDiscount");
            ConversionChance = Ratio(root, "economy.conversionChance");
            TargetConvertedShare=Ratio(root,"economy.targetNewUnitShare.converted");
            NeutralConversionChance = Ratio(root, "neutral.conversionChance");
            DropRatio = (decimal)Ratio(root, "economy.coreDropRatio");
            ConvertedHealthRatio = (float)Ratio(root, "economy.convertedHealthRatio");
            if (ConvertedHealthRatio <= 0) throw Invalid("economy.convertedHealthRatio", "0보다 커야 합니다.");
            CorePickupRadius = Positive(root, "economy.corePickupRadius");
            CoreLifetime = Positive(root, "economy.droppedCoreLifetimeSeconds");
            if (ExplorationBundlesPerMinute > 0 &&
                BaseRadius + (double)SlotSpacing * (StartFieldUnitCount + 1) + LegionSpeed * ExplorationCoreLifetime <=
                Math.Max(BuildRadius, BaseRadius + MinimumSeparation))
                throw Invalid(explorationLifetime, "현재 유지 시간으로는 본진 건설 구역 밖에 탐색 핵을 배치할 수 없습니다.");
            NatureTrainSeconds = NonnegativeSeconds(root, "training.natureTrainSeconds", TickRate);
            EnergyTrainSeconds = NonnegativeSeconds(root, "training.energyTrainSeconds", TickRate);
            if (NatureTrainSeconds <= 0 || EnergyTrainSeconds <= 0 ||
                NatureTrainSeconds * TickRate > int.MaxValue || EnergyTrainSeconds * TickRate > int.MaxValue)
                throw Invalid("training", "양성 시간은 양수이며 틱 범위 안이어야 합니다.");
            mainElementTimeDiscountSeconds = NonnegativeSeconds(root, "training.mainElementTimeDiscountSeconds", TickRate);
            if (mainElementTimeDiscountSeconds >= NatureTrainSeconds)
                throw Invalid("training.mainElementTimeDiscountSeconds", "자연 원소 양성 시간보다 짧아야 합니다.");
            NeutralAttackMultiplier = Positive(root, "neutral.attackMultiplier");
            ConvertedNeutralAttackMultiplier = Positive(root, "neutral.attackMultiplierAfterConversion");
            NeutralGroupsPerSquareKm = Positive(root, "neutral.groupsPerSquareKm");
            NeutralWorldGroupsPerSquareKm = Positive(root, "neutral.worldGroupsPerSquareKm");
            roomGroupsPerSquareKm = Positive(root, "neutral.roomGroupsPerSquareKm");
            NeutralAggroRadius = Positive(root, "neutral.aggroRadius");
            NeutralLeashRadius = Positive(root, "neutral.leashRadius");
            NeutralMoveSpeedMultiplier = Positive(root, "neutral.moveSpeedMultiplier");
            if (NeutralLeashRadius < NeutralAggroRadius || NeutralLeashRadius > MapSize)
                throw Invalid("neutral.leashRadius", "감지 반경 이상, 맵 크기 이하여야 합니다.");
            if (float.IsInfinity(NeutralMoveSpeedMultiplier * LegionSpeed))
                throw Invalid("neutral.moveSpeedMultiplier", "적용 속도가 유한해야 합니다.");
            NeutralMaxGroupSize = Integer(root, "neutral.groupSizeMax", 1);
            if ((long)MaxPlayers * MaxPopulation + NeutralMaxGroupSize > Net.Protocol.MaxUnits)
                throw Invalid("population.max", "최대 참가 인구와 중립 무리 한 곳을 월드 원소 한도에 담을 수 없습니다.");
            NeutralWalkSpacingSeconds = Number(root, "neutral.walkSpacingSeconds");
            if (NeutralWalkSpacingSeconds <= 0 || NeutralWalkSpacingSeconds * LegionSpeed > float.MaxValue)
                throw Invalid("neutral.walkSpacingSeconds", "이동 시간이 양수이고 환산 거리가 유한해야 합니다.");
            NeutralBenchmarkMaxGroupSize = Integer(root, "neutral.benchmarkGroupSizeMax", 1);
            NeutralMinGroupSize = Integer(root, "neutral.groupSizeMin", 1, NeutralMaxGroupSize);
            NeutralSoloSize = Integer(root, "neutral.groupSizeSolo", 1, NeutralMaxGroupSize);
            NeutralRespawnSeconds = NonnegativeSeconds(root, "neutral.respawnSeconds", TickRate);
            NeutralSoloChance = Ratio(root, "neutral.soloChance");
            NeutralEnergyGroupRatio = Ratio(root, "neutral.energyGroupRatio");
            NeutralEnergyZoneFraction = (float)Ratio(root, "neutral.energyZoneFraction");
            if (NeutralEnergyZoneFraction <= 0 || NeutralEnergyZoneFraction >= 1)
                throw Invalid("neutral.energyZoneFraction", "0 초과 1 미만이어야 합니다.");
            Require(root, "economy.coreDropRounding", "floor");
            Require(root, "economy.mainElementDiscountAppliesTo", "nature");
            Require(root, "economy.conversionOwner", "last_hit");
            Require(root, "economy.convertedUnitAlwaysDropsCore", true);
            Require(root, "economy.towerKillsConvert", false);
            Require(root, "economy.overPopulationBecomesCore", true);
            Require(root, "legion.formation.meleeFront", true);

            var definitions = new List<ElementDefinition>();
            foreach (JToken token in Array(root, "elements"))
            {
                string id = Text(token, "id");
                if (elementIndices.ContainsKey(id) || definitions.Count >= 63) throw Invalid("elements", "원소 ID 중복 또는 개수 초과: " + id);
                var definition = new ElementDefinition
                {
                    Id = id,
                    Group = ParseGroup(Text(token, "group")),
                    Role = ParseRole(Text(token, "role")),
                    Hp = Positive(token, "hp"), Attack = Positive(token, "attack"),
                    AttacksPerSecond = Positive(token, "attacksPerSecond"), Range = Positive(token, "range"),
                    Armor = NonNegative(token, "armor", 1000), Penetration = NonNegative(token, "penetration", 1000)
                };
                JToken effectToken = token["effect"] ?? throw Invalid(id, "effect가 누락됐습니다.");
                if (effectToken is JObject effect) ReadEffect(definition, effect);
                else if (effectToken.Type != JTokenType.Null) throw Invalid(id, "effect는 객체 또는 null이어야 합니다.");
                if (token["targeting"] != null && Text(token, "targeting") != "nearest_injured_ally") throw Invalid(id, "알 수 없는 표적 방식입니다.");
                if (definition.Effect == EffectKind.Heal && token.Value<string>("targeting") != "nearest_injured_ally") throw Invalid(id, "회복 표적 방식이 누락됐습니다.");
                elementIndices.Add(id, definitions.Count);
                definitions.Add(definition);
            }
            if (definitions.Count == 0) throw Invalid("elements", "원소가 비어 있습니다.");
            Elements = definitions.AsReadOnly();
            matchups = BuildMatchups(root);
            ValidateTowerDamage(TowerDamageMultiplier, "towers.dpsInUnitsOfSameElement");
            ReadFacilityUpgrades(root);
            var starting = new List<int>();
            foreach (JToken id in Array(root, "start.allowedElements"))
            {
                int index = ElementIndex((string)id);
                if (Elements[index].Group != ElementGroup.Nature || starting.Contains(index)) throw Invalid("start.allowedElements", "자연 원소를 중복 없이 지정해야 합니다.");
                starting.Add(index);
            }
            if (starting.Count == 0) throw Invalid("start.allowedElements", "시작 원소가 없습니다.");
            StartingElements = starting.AsReadOnly();
            var unlocked = new List<int>();
            foreach (JToken id in Array(root, "progression.defaultUnlocked"))
            {
                int index = ElementIndex((string)id);
                if (!starting.Contains(index) || unlocked.Contains(index)) throw Invalid("progression.defaultUnlocked", "허용된 시작 원소를 중복 없이 지정해야 합니다.");
                unlocked.Add(index);
            }
            if (unlocked.Count == 0) throw Invalid("progression.defaultUnlocked", "기본 해금 원소가 없습니다.");
            ProgressionDefaultUnlocked = unlocked.AsReadOnly();

            var inherited = new HashSet<string>(StringComparer.Ordinal);
            // 건물 프레임에는 본진, 양성소 두 종류의 최대 채수, 자기권과 포집기 최소 한 대의 자리를 남긴다.
            int buildingCapacity = Net.GameplayCodec.MaxBuildings / MaxPlayers;
            int previousCap = 0, previousLevel = 0, maximumTowerSlots = 0;
            foreach (JToken level in Array(root, "baseLevels"))
            {
                int number = Integer(level, "level", 1);
                int cap = Integer(level, "populationCap", 1, MaxPopulation);
                if (number != previousLevel + 1 || cap < previousCap) throw Invalid("baseLevels", "레벨과 인구 상한이 순서대로 증가해야 합니다.");
                foreach (JToken name in Array(level, "unlocks")) inherited.Add((string)name);
                populationCaps.Add(number, cap);
                garrisonCaps.Add(number, Integer(level, "garrisonCap", 0, cap));
                upgradeCosts.Add(number, Integer(level, "upgradeCost", 0));
                int slots = Integer(root, $"baseLevels[{number - 1}].towerSlots", 0, buildingCapacity - 5);
                towerSlots.Add(number, slots);
                maximumTowerSlots = Math.Max(maximumTowerSlots, slots);
                unlocks.Add(number, new HashSet<string>(inherited, StringComparer.Ordinal));
                previousLevel = number;
                previousCap = cap;
            }
            if (previousLevel == 0 || previousCap != MaxPopulation) throw Invalid("baseLevels", "최대 인구 레벨이 없습니다.");
            MaxBaseLevel = previousLevel;
            // 철수 전후의 시설 두 세트와 본진 한 개가 참가자별 프레임 몫에 들어가게 한다.
            int forgeSlots = ForgeLimit(BuildingKind.NatureForge) + ForgeLimit(BuildingKind.EnergyForge);
            CollectorSlots = Math.Max(1, (buildingCapacity - 1) / 2 - 1 - forgeSlots - maximumTowerSlots);
            if (StartUnitCount > PopulationCap(1) || StartGarrisonUnitCount > GarrisonCap(1))
                throw Invalid("start", "시작 수량은 레벨 1의 인구와 수비 수용량 이하여야 합니다.");
            var reactions = new List<ReactionDefinition>();
            var reactionIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (JToken reaction in Array(root, "reactions"))
            {
                var parsed = ReadReaction(reaction);
                if (!reactionIds.Add(parsed.Id)) throw Invalid("reactions", "반응 ID가 중복됐습니다.");
                reactions.Add(parsed);
            }
            Reactions = reactions.AsReadOnly();
        }

        /// <summary>대기실 시작 인원으로 면적을 정하고 공유 데이터 해시는 유지한다.</summary>
        public GameRules ForRoom(int players)
        {
            if (players == RoomPlayers) return this;
            if (RoomPlayers != 0 || players < 2 || players > MaxPlayers) throw new ArgumentOutOfRangeException(nameof(players));
            return ForRoom(players, Math.Min(worldMapSize, (float)Math.Round(roomMapSizeAtTwoPlayers * Math.Sqrt(players / 2.0))));
        }

        /// <summary>같은 데이터의 규칙을 유지하며 저장된 방의 맵 크기를 복원한다.</summary>
        public GameRules ForRoom(int players, float mapSize)
        {
            if ((players != 0 && (players < 2 || players > MaxPlayers)) || (RoomPlayers != 0 && players != RoomPlayers))
                throw new ArgumentOutOfRangeException(nameof(players));
            if (!(mapSize > 0) || mapSize > worldMapSize) throw new ArgumentOutOfRangeException(nameof(mapSize));
            if (players == RoomPlayers && mapSize == MapSize) return this;
            var room = (GameRules)MemberwiseClone();
            room.RoomPlayers = players;
            room.MapSize = mapSize;
            if (players != 0) room.NeutralWorldGroupsPerSquareKm = roomGroupsPerSquareKm;
            return room;
        }

        public int ElementIndex(string id)
        {
            if (id == null || !elementIndices.TryGetValue(id, out int index)) throw Invalid("element", "없는 원소: " + id);
            return index;
        }

        public bool TryElementIndex(string id, out int index)
        {
            index = -1;
            return id != null && elementIndices.TryGetValue(id, out index);
        }

        public float Matchup(int attacker, int defender) => matchups[attacker, defender];

        /// <summary>방어·관통을 반영한 피해 배율이다. 방어가 관통 이하이면 1이다.</summary>
        public static float ArmorMultiplier(float armor, float penetration) => 100f / (100f + Math.Max(0f, armor - penetration));

        /// <summary>원소 공격자(attacker &lt; 0이면 관통 0)가 원소 방어자에게 주는 방어 배율이다.</summary>
        public float ArmorMultiplier(int attacker, int defender, bool tower = false)
            => ArmorMultiplier(Elements[defender].Armor, tower ? TowerPenetration : attacker >= 0 ? Elements[attacker].Penetration : 0);
        public long AiDecisionTicks(AiDifficulty difficulty) => difficulty <= AiDifficulty.Hard
            ? aiDecisionTicks[(int)difficulty] : throw new ArgumentOutOfRangeException(nameof(difficulty));
        public float AiRetreatHealthRatio(AiDifficulty difficulty) => difficulty <= AiDifficulty.Hard
            ? aiRetreatHealthRatios[(int)difficulty] : throw new ArgumentOutOfRangeException(nameof(difficulty));
        public int PopulationCap(int level) => populationCaps.TryGetValue(level, out int cap) ? cap : throw Invalid("baseLevel", "없는 레벨입니다.");
        public int GarrisonCap(int level) => garrisonCaps.TryGetValue(level, out int cap) ? cap : throw Invalid("baseLevel", "없는 레벨입니다.");
        public bool IsUnlocked(int level, string item) => unlocks.TryGetValue(level, out HashSet<string> names) && names.Contains(item);
        public bool IsBuildingUnlocked(int level, BuildingKind kind) => kind > BuildingKind.Base && kind <= BuildingKind.Dome && IsUnlocked(level, FacilityKeys[(int)kind]);
        public int UpgradeCost(int destinationLevel) => upgradeCosts[destinationLevel];
        public int TowerSlots(int level) => towerSlots[level];
        /// <summary>그 종류의 첫 채 건설비다. 양성소의 추가 채 비용은 <see cref="BuildingCost(BuildingKind,int)"/>로 구한다.</summary>
        public int BuildingCost(BuildingKind kind) => buildingCosts[(int)kind];
        /// <summary>이미 보유·건설 중인 같은 종류 수(existing)를 기준으로 다음 한 채의 건설비를 반환한다.</summary>
        public int BuildingCost(BuildingKind kind, int existing)
        {
            int[] multipliers = buildingCostMultipliers[(int)kind];
            if (multipliers == null || existing <= 0) return buildingCosts[(int)kind];
            return buildingCosts[(int)kind] * multipliers[Math.Min(existing, multipliers.Length - 1)];
        }
        /// <summary>응집로·점화로의 종류별 최대 채수다. 다른 시설(위성·포집기 제외)은 1이다.</summary>
        public int ForgeLimit(BuildingKind kind) => buildingCostMultipliers[(int)kind]?.Length ?? 1;
        public float BuildingRadius(BuildingKind kind) => buildingRadii[(int)kind];
        public float BuildingHealth(BuildingKind kind) => buildingHealth[(int)kind];
        public long BuildingConstructionTicks(BuildingKind kind) => buildingConstructionTicks[(int)kind];
        public float BuildingConstructionSeconds(BuildingKind kind) => (float)(BuildingConstructionTicks(kind) * DeltaTime);
        public static int FacilityUpgradeRequiredLevel(int rank) => rank >= 1 && rank <= MaxFacilityUpgradeRank
            ? rank + 1 : throw new ArgumentOutOfRangeException(nameof(rank));

        public bool TryGetFacilityUpgrade(BuildingKind kind, FacilityUpgradeBranch branch, int rank, out FacilityUpgrade upgrade)
        {
            upgrade = default;
            if ((int)kind >= FacilityKeys.Length || rank < 1 || rank > MaxFacilityUpgradeRank ||
                branch < FacilityUpgradeBranch.A || branch > FacilityUpgradeBranch.C) return false;
            FacilityUpgrade[] ranks = facilityUpgrades[(int)kind, (int)branch - 1];
            if (ranks == null) return false;
            upgrade = ranks[rank - 1];
            return true;
        }

        /// <summary>
        /// 저장·수신한 갈래별 단계가 이 시설에 있는 단계이고 원시핵 레벨 잠금을 지키는지 확인한다. 0단계 갈래는 항상 허용한다.
        /// </summary>
        public bool ValidFacilityUpgradeRanks(BuildingKind kind, FacilityUpgradeRanks ranks, int baseLevel)
        {
            for (int index = 0; index < FacilityUpgradeRanks.BranchCount; index++)
            {
                FacilityUpgradeBranch branch = FacilityUpgradeRanks.Branch(index);
                byte rank = ranks[branch];
                if (rank != 0 && (!TryGetFacilityUpgrade(kind, branch, rank, out _) || FacilityUpgradeRequiredLevel(rank) > baseLevel))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// 플레이어 공용 이동속도 단계의 배율이다. 분대 중심과 소유 유닛 이동에만 곱하며 중립·생태 간격 계산에는 쓰지 않는다.
        /// 범위 밖 단계는 1이다.
        /// </summary>
        public float MoveSpeedMultiplier(int rank) => rank >= 1 && rank <= MaxFacilityUpgradeRank ? moveSpeedMultipliers[rank] : 1f;

        /// <summary>포집기 생성 주기(틱)다. 주기 갈래(A) 단계만 반영한다.</summary>
        public long CollectorProductionTicks(FacilityUpgradeRanks ranks) =>
            ranks.A >= 1 && ranks.A <= MaxFacilityUpgradeRank ? collectorProductionTicks[ranks.A - 1] : CollectorIntervalTicks;

        /// <summary>포집기 1회 생성량이다. 생산량 갈래(B) 단계만 반영한다.</summary>
        public int CollectorProductionAmount(FacilityUpgradeRanks ranks) =>
            TryGetFacilityUpgrade(BuildingKind.Collector, FacilityUpgradeBranch.B, ranks.B, out FacilityUpgrade upgrade)
                ? (int)upgrade.Effect : CollectorCoresPerCycle;

        internal long PlayerScore(int buildings, int baseLevel, int units, int wins)
            => (long)buildings * scoreBuilding + (long)baseLevel * scoreBaseLevel + (long)units * scoreUnit + (long)wins * scoreBattleWin;
        public int TrainingCost(int element, int mainElement) => (int)(BaseCost(element) * (Elements[element].Group == ElementGroup.Nature && element == mainElement ? 1 - MainDiscount : 1));
        /// <summary>양성소 할인 갈래(A) 단계를 반영한 1기 양성 비용이다.</summary>
        public int TrainingCost(int element, int mainElement, FacilityUpgradeRanks forgeRanks)
        {
            int cost = TrainingCost(element, mainElement);
            BuildingKind kind = Elements[element].Group == ElementGroup.Nature ? BuildingKind.NatureForge : BuildingKind.EnergyForge;
            if (!TryGetFacilityUpgrade(kind, FacilityUpgradeBranch.A, forgeRanks.A, out FacilityUpgrade upgrade)) return cost;
            return Math.Max(1, (int)(((long)cost * (100 - (int)upgrade.Effect) + 99) / 100));
        }

        /// <summary>양성 주문에 저장하는 공격력 보너스다. 공격력 갈래(B) 단계만 반영한다.</summary>
        public float TrainingAttackBonus(BuildingKind forge, FacilityUpgradeRanks forgeRanks)
            => TryGetFacilityUpgrade(forge, FacilityUpgradeBranch.B, forgeRanks.B, out FacilityUpgrade upgrade)
                ? (float)(upgrade.Effect / 100) : 0;

        /// <summary>수호 위성의 사거리(A 갈래)와 상성·방어 적용 전 타격 피해(B 갈래 배율)를 반환한다.</summary>
        public void GetTowerCombatStats(BuildingKind kind, int element, FacilityUpgradeRanks ranks,
            out float range, out float damage)
        {
            range = TryGetFacilityUpgrade(kind, FacilityUpgradeBranch.A, ranks.A, out FacilityUpgrade rangeUpgrade)
                ? (float)rangeUpgrade.Effect : TowerRange;
            float multiplier = TryGetFacilityUpgrade(kind, FacilityUpgradeBranch.B, ranks.B, out FacilityUpgrade damageUpgrade)
                ? (float)damageUpgrade.Effect : TowerDamageMultiplier;
            damage = Elements[element].Attack * multiplier;
        }

        public double TrainingSeconds(int element, int mainElement) => Elements[element].Group == ElementGroup.Energy
            ? EnergyTrainSeconds : NatureTrainSeconds - (element == mainElement ? mainElementTimeDiscountSeconds : 0);
        public int BaseCost(int element) => Elements[element].Group == ElementGroup.Nature ? NatureCost : EnergyCost;
        public int DropAmount(int element) => (int)decimal.Floor(BaseCost(element) * DropRatio);

        private void ReadFacilityUpgrades(JObject root)
        {
            var collectorInterval = ReadFacilityBranch(root, "collector.a", CollectorIntervalTicks,
                (rank, path) => PositiveTicks(rank, path, TickRate), decreasing: true, useTicks: true);
            var collectorAmount = ReadFacilityBranch(root, "collector.b", CollectorCoresPerCycle, (rank, path) => Integer(rank, path, 1, MaxExactCoreAmount));
            var towerRange = ReadFacilityBranch(root, "tower.a", TowerRange, (rank, path) => Distance(rank, path, MapSize));
            var towerDamage = ReadFacilityBranch(root, "tower.b", TowerDamageMultiplier,
                (rank, path) => ValidateTowerDamage(Positive(rank, path), path));
            facilityUpgrades[(int)BuildingKind.Collector, 0] = collectorInterval;
            facilityUpgrades[(int)BuildingKind.Collector, 1] = collectorAmount;
            facilityUpgrades[(int)BuildingKind.NatureTower, 0] = facilityUpgrades[(int)BuildingKind.EnergyTower, 0] = towerRange;
            facilityUpgrades[(int)BuildingKind.NatureTower, 1] = facilityUpgrades[(int)BuildingKind.EnergyTower, 1] = towerDamage;
            foreach (BuildingKind forge in new[] { BuildingKind.NatureForge, BuildingKind.EnergyForge })
            {
                string key = FacilityKeys[(int)forge];
                facilityUpgrades[(int)forge, 0] = ReadFacilityBranch(root, key + ".a", 0, (rank, path) => Integer(rank, path, 1, 99));
                facilityUpgrades[(int)forge, 1] = ReadFacilityBranch(root, key + ".b", 0, (rank, path) => Integer(rank, path, 1, 100));
            }
            // 이동속도는 두 양성소가 같은 표를 공유한다. 어디서 사도 플레이어 단계 하나가 오른다.
            FacilityUpgrade[] moveSpeed = ReadFacilityBranch(root, "forgeMoveSpeed.c", 0, (rank, path) => Integer(rank, path, 1, 100));
            facilityUpgrades[(int)BuildingKind.NatureForge, 2] = facilityUpgrades[(int)BuildingKind.EnergyForge, 2] = moveSpeed;
            moveSpeedMultipliers[0] = 1f;
            for (int rank = 1; rank <= MaxFacilityUpgradeRank; rank++)
                moveSpeedMultipliers[rank] = (float)(1 + moveSpeed[rank - 1].Effect / 100);
        }

        private float ValidateTowerDamage(float multiplier, string path)
        {
            for (int attacker = 0; attacker < Elements.Count; attacker++)
            {
                float damage = Elements[attacker].Attack * multiplier;
                for (int defender = 0; defender < Elements.Count; defender++)
                    if (float.IsInfinity(damage * matchups[attacker, defender]))
                        throw Invalid(path, "원소 공격력과 상성을 적용한 피해가 유한해야 합니다.");
            }
            return multiplier;
        }

        private FacilityUpgrade[] ReadFacilityBranch(JObject root, string key, double previous,
            Func<JToken, string, double> readEffect, bool decreasing = false, bool useTicks = false)
        {
            string path = "facilityUpgrades." + key;
            JArray entries = Array(root, path);
            if (entries.Count != MaxFacilityUpgradeRank) throw Invalid(path, $"업그레이드는 정확히 {MaxFacilityUpgradeRank}단계여야 합니다.");
            var ranks = new FacilityUpgrade[MaxFacilityUpgradeRank];
            for (int index = 0; index < ranks.Length; index++)
            {
                string itemPath = $"{path}[{index}]";
                double effect = readEffect(root, itemPath + ".effect");
                if (decreasing ? effect >= previous : effect <= previous)
                    throw Invalid(itemPath + ".effect", "기본 또는 이전 단계보다 효과가 개선되어야 합니다.");
                previous = effect;
                if (useTicks) collectorProductionTicks[index] = (long)effect;
                ranks[index] = new FacilityUpgrade(Integer(root, itemPath + ".cost", 0), Number(root, itemPath + ".effect"));
            }
            return ranks;
        }

        private float[,] BuildMatchups(JObject root)
        {
            var result = new float[Elements.Count, Elements.Count];
            var positions = new int[Elements.Count];
            var seen = new HashSet<int>();
            var ringSizes = new int[2];
            for (int group = 0; group < 2; group++)
            {
                JArray ring = Array(root, group == 0 ? "rings.nature" : "rings.energy");
                if (ring.Count < 1) throw Invalid("rings", "빈 고리입니다.");
                ringSizes[group] = ring.Count;
                for (int position = 0; position < ring.Count; position++)
                {
                    int element = ElementIndex((string)ring[position]);
                    if ((int)Elements[element].Group != group || !seen.Add(element)) throw Invalid("rings", "원소 그룹 불일치 또는 중복입니다.");
                    positions[element] = position;
                }
            }
            if (seen.Count != Elements.Count) throw Invalid("rings", "고리에 없는 원소가 있습니다.");
            var beats = new HashSet<int>();
            foreach (JToken offset in Array(root, "matchups.beatsOffsets"))
            {
                int value = offset.Value<int>();
                if (value < 1 || value >= Math.Min(ringSizes[0], ringSizes[1]) || !beats.Add(value)) throw Invalid("matchups.beatsOffsets", "잘못된 고리 오프셋입니다.");
            }
            float advantage = Positive(root, "matchups.sameGroupAdvantage"), disadvantage = Positive(root, "matchups.sameGroupDisadvantage");
            float counter = Positive(root, "matchups.energyVsCounterNature"), other = Positive(root, "matchups.energyVsOtherNature"), nature = Positive(root, "matchups.natureVsEnergy");
            for (int a = 0; a < Elements.Count; a++)
            {
                int counterElement = -1;
                if (Elements[a].Group == ElementGroup.Energy)
                {
                    counterElement = ElementIndex(Text(root, "crossCounters." + Elements[a].Id));
                    if (Elements[counterElement].Group != ElementGroup.Nature) throw Invalid("crossCounters", "자연 원소를 지정해야 합니다.");
                }
                for (int b = 0; b < Elements.Count; b++)
                {
                    if (a == b) result[a, b] = 1;
                    else if (Elements[a].Group == Elements[b].Group)
                    {
                        int size = ringSizes[(int)Elements[a].Group];
                        int offset = (positions[b] - positions[a] + size) % size;
                        bool forward = beats.Contains(offset), backward = beats.Contains(size - offset);
                        if (forward == backward) throw Invalid("matchups.beatsOffsets", "모든 고리 쌍의 우열이 하나로 정해져야 합니다.");
                        result[a, b] = forward ? advantage : disadvantage;
                    }
                    else result[a, b] = Elements[a].Group == ElementGroup.Nature ? nature : b == counterElement ? counter : other;
                }
            }
            return result;
        }

        private static void ReadEffect(ElementDefinition definition, JObject effect)
        {
            string type = Text(effect, "type");
            switch (type)
            {
                case "on_hit_attack_speed_debuff": definition.Effect = EffectKind.Chill; definition.Amount = Debuff(effect, "amount"); definition.Duration = Positive(effect, "durationSeconds"); Require(effect, "appliesStatus", "chill"); break;
                case "burn": definition.Effect = EffectKind.Burn; definition.DamagePerSecond = Positive(effect, "damagePerSecond"); definition.Duration = Positive(effect, "durationSeconds"); Require(effect, "appliesStatus", "burn"); break;
                case "enemy_range_aura": definition.Effect = EffectKind.SmokeAura; definition.Amount = Debuff(effect, "amount"); definition.Radius = Positive(effect, "radius"); Require(effect, "appliesStatus", "smoke"); break;
                case "apply_status": definition.Effect = EffectKind.Wet; definition.Duration = Positive(effect, "durationSeconds"); Require(effect, "appliesStatus", "wet"); break;
                case "chain": definition.Effect = EffectKind.Chain; definition.ExtraTargets = Integer(effect, "extraTargets", 0); definition.Ratio = (float)Ratio(effect, "damageRatio"); definition.Radius = Positive(effect, "radius"); break;
                case "lifesteal": definition.Effect = EffectKind.Lifesteal; definition.Ratio = (float)Ratio(effect, "ratio"); break;
                case "ally_shield_aura": definition.Effect = EffectKind.ShieldAura; definition.Absorb = Positive(effect, "absorb"); definition.Interval = Positive(effect, "intervalSeconds"); definition.Radius = Positive(effect, "radius"); break;
                case "ally_attack_speed_aura": definition.Effect = EffectKind.HasteAura; definition.Amount = Positive(effect, "amount"); definition.Radius = Positive(effect, "radius"); break;
                case "splash": definition.Effect = EffectKind.Splash; definition.Radius = Positive(effect, "radius"); break;
                case "pierce": definition.Effect = EffectKind.Pierce; definition.MaxTargets = Integer(effect, "maxTargets", 1); definition.Width = Positive(effect, "width"); break;
                case "radiation_dot": definition.Effect = EffectKind.Radiation; definition.DamagePerSecond = Positive(effect, "damagePerSecond"); definition.Duration = Positive(effect, "durationSeconds"); Require(effect, "stacks", false); break;
                case "heal_nearest_injured_ally": definition.Effect = EffectKind.Heal; definition.Heal = Positive(effect, "healAmount"); break;
                default: throw Invalid("effect.type", "알 수 없는 효과: " + type);
            }
        }

        private ReactionDefinition ReadReaction(JToken token)
        {
            string id = Text(token, "id");
            var definition = new ReactionDefinition { Id = id, Trigger = ElementIndex(Text(token, "triggerElement")), Status = StatusKind.Count };
            foreach (JToken required in Array(token, "requiresInLegion")) definition.RequiredMask |= 1UL << ElementIndex((string)required);
            if (definition.RequiredMask == 0 || (definition.RequiredMask & (1UL << definition.Trigger)) == 0) throw Invalid(id, "발동 원소가 조합에 없습니다.");
            JToken effect = token["effect"] ?? throw Invalid(id, "효과가 없습니다.");
            string status = token.Value<string>("status");
            if (status != null) definition.Status = status switch
            {
                "wet" => StatusKind.Wet, "burn" => StatusKind.Burn, "smoke" => StatusKind.Smoke,
                "chill" => StatusKind.Chill, "radiation" => StatusKind.Radiation,
                _ => throw Invalid(id, "알 수 없는 상태입니다.")
            };
            definition.DisplayName = token.Value<string>("displayName") ?? id;
            switch (id)
            {
                case "electrocute": definition.Kind = ReactionKind.Electrocute; definition.Behavior = ReactionBehavior.Amplify; definition.DamageMultiplier = Positive(effect, "triggerDamageMultiplier"); definition.ChainBonus = Positive(effect, "chainRadiusBonus"); break;
                case "stellar_flash": definition.Kind = ReactionKind.StellarFlash; definition.Behavior = ReactionBehavior.Amplify; definition.DamageMultiplier = Positive(effect, "triggerDamageMultiplier"); break;
                case "freeze": definition.Kind = ReactionKind.Freeze; definition.Behavior = ReactionBehavior.Slow; definition.SpeedDebuff = Debuff(effect, "attackSpeedDebuff"); definition.Duration = Positive(effect, "durationSeconds"); break;
                case "crystallize": definition.Kind = ReactionKind.Crystallize; definition.Behavior = ReactionBehavior.Slow; definition.SpeedDebuff = Debuff(effect, "attackSpeedDebuff"); definition.Duration = Positive(effect, "durationSeconds"); break;
                case "steam": definition.Kind = ReactionKind.Steam; definition.Behavior = ReactionBehavior.Zone; definition.RangeDebuff = Debuff(effect, "areaRangeDebuff"); definition.Duration = Positive(effect, "durationSeconds"); definition.Radius = Positive(effect, "radius"); break;
                case "burn_spread": definition.Kind = ReactionKind.BurnSpread; definition.Behavior = ReactionBehavior.Spread; Require(effect, "spreadStatus", "burn"); definition.Radius = Positive(effect, "radius"); break;
                case "sandstorm": definition.Kind = ReactionKind.Sandstorm; definition.Behavior = ReactionBehavior.Zone; definition.PreviousHitElement = ElementIndex(Text(token, "triggerAfterHitBy")); definition.Window = Positive(token, "triggerWindowSeconds"); definition.Duration = Positive(effect, "durationSeconds"); definition.Radius = Positive(effect, "radius"); definition.DamagePerSecond = Positive(effect, "damagePerSecond"); definition.RangeDebuff = Debuff(effect, "areaRangeDebuff"); break;
                case "plasma_burst": definition.Kind = ReactionKind.PlasmaBurst; definition.Behavior = ReactionBehavior.Burst; definition.Damage = Positive(effect, "damage"); definition.Radius = Positive(effect, "radius"); break;
                case "fission": definition.Kind = ReactionKind.Fission; definition.Behavior = ReactionBehavior.Burst; definition.Damage = Positive(effect, "damage"); definition.Radius = Positive(effect, "radius"); break;
                default: throw Invalid("reactions", "알 수 없는 반응: " + id);
            }
            if (definition.PreviousHitElement < 0 && definition.Status == StatusKind.Count) throw Invalid(id, "발동 상태가 없습니다.");
            return definition;
        }

        private static ElementGroup ParseGroup(string value) => value == "nature" ? ElementGroup.Nature : value == "energy" ? ElementGroup.Energy : throw Invalid("group", value);
        private static UnitRole ParseRole(string value) => value == "melee" ? UnitRole.Melee : value == "mid" ? UnitRole.Mid : value == "ranged" ? UnitRole.Ranged : throw Invalid("role", value);
        private static JToken Token(JToken root, string path) => root.SelectToken(path) ?? throw Invalid(path, "필수 값이 없습니다.");
        private static string Text(JToken root, string path)
        {
            JToken value = Token(root, path);
            if (value.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)value)) throw Invalid(path, "문자열이 필요합니다.");
            return (string)value;
        }
        private static JArray Array(JToken root, string path) => Token(root, path) as JArray ?? throw Invalid(path, "배열이 필요합니다.");
        private static double Number(JToken root, string path)
        {
            JToken token = Token(root, path);
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float) throw Invalid(path, "숫자가 필요합니다.");
            double value = token.Value<double>();
            if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > float.MaxValue) throw Invalid(path, "유한한 수가 필요합니다.");
            return value;
        }
        private static int Integer(JToken root, string path, int min, int max = int.MaxValue)
        {
            double value = Number(root, path);
            if (value < min || value > max || value != Math.Truncate(value)) throw Invalid(path, "정수 범위를 벗어났습니다.");
            return (int)value;
        }
        /// <summary>
        /// 원소의 전열 점수다. 클수록 원형 진형의 앞쪽(앞뒤 방식) 또는 바깥 고리(바깥안 방식)에 선다.
        /// 내구 = 체력×(1+방어/100)을 원소 중 최댓값으로 나눈 값, 사거리도 최댓값으로 나눈 값으로 맞춘 뒤 가중치를 곱한다.
        /// </summary>
        public float FormationScore(int element)
        {
            float[] scores = formationScores;
            if (scores == null)
            {
                scores = new float[Elements.Count];
                float durable = 0, reach = 0;
                foreach (ElementDefinition item in Elements)
                {
                    durable = Math.Max(durable, item.Hp * (1 + item.Armor / 100f));
                    reach = Math.Max(reach, item.Range);
                }
                for (int index = 0; index < scores.Length; index++)
                {
                    ElementDefinition item = Elements[index];
                    float score = FormationDurabilityWeight * item.Hp * (1 + item.Armor / 100f) / Math.Max(1e-6f, durable) -
                        FormationRangeWeight * item.Range / Math.Max(1e-6f, reach);
                    score += item.Effect switch
                    {
                        EffectKind.Heal => -FormationHealerPull,
                        EffectKind.ShieldAura or EffectKind.HasteAura => -FormationAllyAuraPull,
                        EffectKind.SmokeAura => FormationEnemyAuraPush,
                        EffectKind.Lifesteal => FormationLifestealPush,
                        _ => 0
                    };
                    scores[index] = score;
                }
                formationScores = scores;
            }
            return element >= 0 && element < scores.Length ? scores[element] : 0;
        }

        private static float Positive(JToken root, string path)
        {
            double value = Number(root, path);
            if (value <= 0) throw Invalid(path, "0보다 커야 합니다.");
            return (float)value;
        }
        private static float NonNegative(JToken root, string path, float max)
        {
            double value = Number(root, path);
            if (value < 0 || value > max) throw Invalid(path, $"0~{max}이어야 합니다.");
            return (float)value;
        }
        private static double Ratio(JToken root, string path)
        {
            double value = Number(root, path);
            if (value < 0 || value > 1) throw Invalid(path, "0~1이어야 합니다.");
            return value;
        }
        private static float Distance(JToken root, string path, float mapSize)
        {
            float value = Positive(root, path);
            if (value > mapSize) throw Invalid(path, "맵 크기 이하여야 합니다.");
            return value;
        }
        private static long PositiveTicks(JToken root, string path, int tickRate)
        {
            double ticks = Math.Ceiling(NonnegativeSeconds(root, path, tickRate) * tickRate);
            if (ticks < 1 || ticks > int.MaxValue) throw Invalid(path, "양수이며 정수 틱 범위 안의 시간이 필요합니다.");
            return (long)ticks;
        }
        private static double NonnegativeSeconds(JToken root, string path, int tickRate)
        {
            double value = Number(root, path);
            if (value < 0 || value * tickRate >= long.MaxValue) throw Invalid(path, "틱 범위에 들어가는 0 이상의 시간이 필요합니다.");
            return value;
        }
        private static float Debuff(JToken root, string path)
        {
            double value = Number(root, path);
            if (value <= -1 || value > 0) throw Invalid(path, "-1 초과 0 이하여야 합니다.");
            return (float)value;
        }
        private static void Require(JToken root, string path, object expected)
        {
            if (!JToken.DeepEquals(Token(root, path), JToken.FromObject(expected))) throw Invalid(path, "M0에서 지원하지 않는 규칙입니다.");
        }
        private static ArgumentException Invalid(string path, string message) => new ArgumentException(path + ": " + message);
    }
}

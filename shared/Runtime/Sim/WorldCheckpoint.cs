using System;
using System.Collections.Generic;
using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using Newtonsoft.Json;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>서버 저장용 틱 복사본이다. 명령 큐, 현재 시야, 전송 상태와 런타임 참조는 저장하지 않는다.</summary>
    [JsonObject(MemberSerialization.OptIn)]
    public sealed class WorldCheckpoint
    {
        public const int CurrentSchema = 7;
        [JsonProperty(Required = Required.Always)] public int SchemaVersion { get; private set; }
        [JsonProperty(Required = Required.Always)] public string DataHash { get; private set; }
        [JsonProperty(Required = Required.Always)] public long Tick { get; private set; }
        [JsonProperty] public int RoomPlayers { get; private set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public byte LayoutVersion { get; private set; }
        [JsonProperty(Required = Required.Always)] public float MapSize { get; private set; }
        public int MaxPlayerId
        {
            get
            {
                int maximum = Players.Length == 0 ? -1 : Players[Players.Length - 1].Id;
                if (Candidates != null)
                    foreach (CandidateData candidate in Candidates)
                        if (candidate != null) maximum = Math.Max(maximum, Math.Max(candidate.PreviousOwner, candidate.SecureOwner));
                return maximum;
            }
        }
        [JsonProperty(Required = Required.Always)] private int NextId, NextBuildingId, NextAreaId;
        [JsonProperty(Required = Required.Always)] private int Seed;
        [JsonProperty(Required = Required.Always)] private PlayerData[] Players;
        [JsonProperty(Required = Required.Always)] private UnitData[] Units;
        [JsonProperty(Required = Required.Always)] private BuildingData[] Buildings;
        [JsonProperty(Required = Required.Always)] private CoreData[] Cores;
        [JsonProperty(Required = Required.Always)] private AreaData[] Areas;
        [JsonProperty(Required = Required.Always)] private CandidateData[] Candidates;
        [JsonProperty(Required = Required.AllowNull)] internal EcologyData Ecology;

        [JsonConstructor]
        private WorldCheckpoint() { }

        internal static WorldCheckpoint Capture(WorldState world, WorldEcology ecology)
        {
            var snapshot = new WorldCheckpoint
            {
                SchemaVersion = CurrentSchema, DataHash = world.Rules.DataHash, Tick = world.Tick,
                RoomPlayers = world.Rules.RoomPlayers, MapSize = world.Rules.MapSize, Seed = world.Seed,
                LayoutVersion = world.MapLayout == null ? (byte)0 : WorldMapLayout.CurrentVersion,
                NextId = world.NextId, NextBuildingId = world.NextBuildingId, NextAreaId = world.NextAreaId,
                Players = new PlayerData[world.Players.Count], Units = new UnitData[world.Units.Count],
                Buildings = new BuildingData[world.Buildings.Count], Cores = new CoreData[world.Cores.Count],
                Areas = new AreaData[world.Areas.Count], Candidates = new CandidateData[world.Candidates.Count], Ecology = ecology?.Capture()
            };
            for (int index = 0; index < snapshot.Players.Length; index++)
            {
                PlayerState player = world.Players[index];
                var lanes = new TrainingLaneData[player.TrainingLanes.Count];
                for (int laneIndex = 0; laneIndex < lanes.Length; laneIndex++)
                {
                    TrainingLane lane = player.TrainingLanes[laneIndex];
                    var orders = new TrainingData[lane.Queue.Count];
                    for (int order = 0; order < orders.Length; order++)
                    {
                        var item = lane.Queue[order];
                        orders[order] = new TrainingData { Id = item.Id, Element = item.Element, Cost = item.Cost, TargetSquad = item.TargetSquad, AttackBonus = item.AttackBonus };
                    }
                    lanes[laneIndex] = new TrainingLaneData { BuildingId = lane.Forge.Id, Orders = orders, StartTick = lane.StartTick, EndTick = lane.EndTick, PausedAtTick = lane.PausedAtTick };
                }
                snapshot.Players[index] = new PlayerData
                {
                    Id = player.Id, Nickname = player.Nickname, ColorId = player.ColorId, Slot = player.Slot, MainElement = player.MainElement,
                    BaseLevel = player.BaseLevel, BasePosition = player.BasePosition, LegionPosition = player.LegionPosition,
                    // 구형 전장에서 철수하기 전에는 본진 좌표만으로 정착 권역을 복원할 수 있다.
                    SettlementRegionId = world.MapLayout == null && !player.EvacuationUsed ? 0 : player.SettlementRegionId,
                    Heading = player.Heading, Cores = player.Cores, GhostEndTick = player.GhostEndTick,
                    BattleWins = player.BattleWins, Trained = player.TrainedCount, Converted = player.ConvertedCount,
                    JourneyTotal = new JourneyData(player.JourneyTotal), JourneyAcknowledged = new JourneyData(player.JourneyAcknowledged),
                    GarrisonArrivals = player.GarrisonArrivals, Explored = player.Vision.Explored.ToArray(), TrainingLanes = lanes,
                    NextTrainingOrderId = player.NextTrainingOrderId,
                    NextDefenseAlarmTick = player.NextDefenseAlarmTick,
                    RaidWarningEndTick = player.RaidWarningEndTick, SiegeEndTick = player.SiegeEndTick,
                    EvacuationEndTick = player.EvacuationEndTick, EvacuationSequence = player.EvacuationSequence,
                    EvacuationUsed = player.EvacuationUsed, MoveSpeedRank = player.MoveSpeedRank,
                    FocusAnchor = player.FocusAnchor, Squads = CaptureSquads(player),
                    RecallSquad = player.RecallSquad, RecallEndTick = player.RecallEndTick, RecallReadyTick = player.RecallReadyTick,
                    RecallSequence = player.RecallSequence, RecallArrivalSlots = CopyRecallSlots(player),
                    Roster = player.Roster, SplitUnlocked = player.SplitUnlocked, SplitArmed = player.SplitArmed, SplitReadyTick = player.SplitReadyTick,
                    Formation = player.Formation
                };
            }
            for (int index = 0; index < snapshot.Units.Length; index++)
            {
                UnitState unit = world.Units[index];
                var statuses = new StatusData[unit.Statuses.Length];
                for (int status = 0; status < statuses.Length; status++)
                {
                    TimedStatus value = unit.Statuses[status];
                    statuses[status] = new StatusData
                    {
                        Expires = value.Expires, Amount = value.Amount, Dps = value.Dps, Owner = value.Owner,
                        Source = value.Source, Element = value.Element, LegionOwner = value.LegionOwner, SourceSquad = value.SourceSquad
                    };
                }
                snapshot.Units[index] = new UnitData
                {
                    Id = unit.Id, Owner = unit.OwnerId, Element = unit.Element, Position = unit.Position, Home = unit.Home,
                    Health = unit.Health, Shield = unit.Shield, AttackRemaining = unit.AttackRemaining,
                    ShieldRemaining = unit.ShieldRemaining, RangeMultiplier = unit.RangeMultiplier, SpeedMultiplier = unit.SpeedMultiplier,
                    Haste = unit.Haste, SmokeDebuff = unit.SmokeDebuff, SteamDebuff = unit.SteamDebuff, SandDebuff = unit.SandDebuff,
                    Converted = unit.Converted, RescuedOnce = unit.RescuedOnce, Garrison = unit.Garrison, WasNeutral = unit.WasNeutral, FreeOrigin = unit.FreeOrigin,
                    TrainingAttackBonus = unit.TrainingAttackBonus,
                    EcologyNeutral = unit.EcologyNeutral, NeutralReturning = unit.NeutralReturning, CatchingUp = unit.CatchingUp,
                    Target = unit.Target?.Id ?? 0, BuildingTarget = unit.BuildingTarget?.Id ?? 0,
                    Detour = unit.Detour?.Id ?? 0, DetourSide = unit.DetourSide,
                    GuideUntilTick = unit.HasGuide(world.Tick) ? unit.GuideUntilTick : 0,
                    Guide = unit.HasGuide(world.Tick) ? unit.Guide : Vector2.Zero,
                    RouteRetryTick = unit.RouteDeferred(world.Tick) ? unit.RouteRetryTick : 0,
                    Statuses = statuses, LastHitTimes = (double[])unit.LastHitTimes.Clone(),
                    LastHitOwners = (int[])unit.LastHitOwners.Clone(),
                    KillerOwner = unit.KillerOwner, KillerSource = unit.KillerSource, KillerElement = unit.KillerElement,
                    KillerTower = unit.KillerTower, KillerSquad = unit.KillerSquad,
                    SquadId = unit.SquadId, DestinationSquadId = unit.DestinationSquadId, IsReinforcing = unit.IsReinforcing, MovementRevision = unit.MovementRevision,
                    IsSquadTransfer = unit.IsSquadTransfer,
                    LastHitSquads = (byte[])unit.LastHitSquads.Clone(),
                    Captain = unit.Captain, Dormant = unit.Dormant, DormantEndTick = unit.DormantEndTick,
                    DormantFrom = unit.Dormant ? unit.DormantFrom : (int?)null, FromForge = unit.FromForge,
                    // 접촉 전향 묶음은 그 묶음이 아직 남아 있을 때만 의미가 있다.
                    ContactBatchEndTick = unit.ContactBatchEndTick > world.Tick ? unit.ContactBatchEndTick : 0,
                    ContactBatchFrom = unit.ContactBatchEndTick > world.Tick ? unit.ContactBatchFrom : (int?)null,
                    DashEndTick = unit.DashEndTick, EngageEndTick = unit.EngageEndTick, DashDirection = unit.DashDirection, EngageAnchor = unit.EngageAnchor
                };
            }
            for (int index = 0; index < snapshot.Buildings.Length; index++)
            {
                BuildingState building = world.Buildings[index];
                snapshot.Buildings[index] = new BuildingData
                {
                    Id = building.Id, Owner = building.OwnerId, Kind = building.Kind, Position = building.Position,
                    TowerElement = building.TowerElement, Health = building.Health, AttackRemaining = building.AttackRemaining,
                    UpgradeRankA = building.UpgradeRanks.A, UpgradeRankB = building.UpgradeRanks.B,
                    NextProductionTick = building.NextProductionTick, ProductionPausedAtTick = building.ProductionPausedAtTick,
                    ConstructionEndTick = building.ConstructionEndTick, KillerOwner = building.KillerOwner,
                    KillerSource = building.KillerSource, KillerElement = building.KillerElement, KillerSquad = building.KillerSquad,
                    FreeOrigin = building.FreeOrigin, Abandoned = building.Abandoned,
                    PaidCores = building.Kind == BuildingKind.Base ? (long?)null : building.PaidCores
                };
            }
            for (int index = 0; index < snapshot.Cores.Length; index++)
            {
                CoreState core = world.Cores[index];
                snapshot.Cores[index] = new CoreData { Id = core.Id, Amount = core.Amount, Position = core.Position,
                    Expires = core.Expires, MapSpawn = core.MapSpawn ? true : (bool?)null };
            }
            for (int index = 0; index < snapshot.Areas.Length; index++)
            {
                AreaState area = world.Areas[index];
                snapshot.Areas[index] = new AreaData
                {
                    Id = area.Id, Reaction = world.Rules.Reactions.IndexOf(area.Definition), Owner = area.Owner,
                    Source = area.Source, SourceSquad = area.SourceSquad, Element = area.Element, Target = area.Target, Position = area.Position, Expires = area.Expires
                };
            }
            for (int index = 0; index < snapshot.Candidates.Length; index++)
            {
                ConversionCandidateState item = world.Candidates[index];
                snapshot.Candidates[index] = new CandidateData
                {
                    Id = item.Id, Element = item.Element, PreviousOwner = item.PreviousOwner, SecureOwner = item.SecureOwner,
                    Source = item.Source, SecureSquad = item.SecureSquad, Position = item.Position,
                    CreatedTick = item.CreatedTick, EndTick = item.EndTick, SecureProgress = item.SecureProgress,
                    TrainingAttackBonus = item.TrainingAttackBonus, FreeOrigin = item.FreeOrigin,
                    RescueProgress = item.RescueProgress, Converted = item.Converted, RescuedOnce = item.RescuedOnce,
                    WasNeutral = item.WasNeutral, SecureAuthorityLost = item.SecureAuthorityLost, MovementRevision = item.MovementRevision
                };
            }
            return snapshot;
        }

        internal WorldState Restore(GameRules rules, bool collectTimings)
        {
            Check(SchemaVersion == CurrentSchema, "월드 스키마 버전");
            Check(string.Equals(rules.DataHash, DataHash, StringComparison.Ordinal), "게임 데이터 해시");
            rules = rules.ForRoom(RoomPlayers, MapSize);
            Check(Tick >= 0 && Tick < long.MaxValue / 2 && NextId > 0 && NextBuildingId > 0 && NextAreaId > 0, "틱 또는 다음 개체 번호");
            Check(Players != null && Players.Length <= rules.MaxPlayers &&
                Units != null && Units.Length <= Protocol.MaxUnits &&
                Buildings != null && Buildings.Length <= GameplayCodec.MaxBuildings &&
                Cores != null && Cores.Length <= GameplayCodec.MaxObjects &&
                Areas != null && Areas.Length <= GameplayCodec.MaxObjects && Candidates != null && Candidates.Length <= Protocol.MaxUnits, "개체 수");
            Check(LayoutVersion == 0 || LayoutVersion == WorldMapLayout.CurrentVersion && rules.HasMainMap, "전장 배치 버전");
            var world = new WorldState(rules, Seed, collectTimings, Tick, LayoutVersion)
            {
                NextId = NextId, NextBuildingId = NextBuildingId, NextAreaId = NextAreaId,
                ProtectionEnabled = Ecology != null
            };
            RestorePlayers(world);
            RestoreBuildings(world);
            RestoreTraining(world);
            RestoreRecall(world);
            RestoreUnits(world);
            // 빈 수비 중심은 숨은 건물과 겹칠 수 있으나 자기 건물과 정식 수비대의 충돌은 거부한다.
            foreach (PlayerState player in world.Players)
            {
                bool joinedGuards = SquadSystem.JoinedCount(world, player, 4) > 0;
                Check(world.MapLayout?.OverlapsObstacle(player.Squads[3].Position, 0) != true, "수비대 중심 지형 충돌");
                foreach (BuildingState building in world.Buildings)
                    Check(!building.BlocksMovement || !joinedGuards && building.OwnerId != player.Id ||
                        Vector2.DistanceSquared(player.Squads[3].Position, building.Position) >=
                        building.Radius * building.Radius - 0.001f, "수비대 중심 충돌");
            }
            for (int player = 0; player < Players.Length; player++)
                for (int squad = 0; squad < 4; squad++)
                    world.Players[player].Squads[squad].FormationDirty = Players[player].Squads[squad].FormationDirty;
            foreach (PlayerState player in world.Players)
                if (player.TrainingCount > 0)
                    Check(world.TryReserveUnitSlots(player.TrainingCount), "양성 전역 예약 용량");

            RestoreCandidates(world);
            int previous = 0;
            foreach (CoreData saved in Cores)
            {
                Check(saved.Id > previous && saved.Id < NextId && !world.UnitById.ContainsKey(saved.Id) && !world.Candidates.Exists(candidate => candidate.Id == saved.Id) && saved.Amount > 0 &&
                    Inside(rules, saved.Position) && Finite(saved.Expires) && saved.Expires > world.Time, "핵");
                world.Cores.Add(new CoreState { Id = saved.Id, Amount = saved.Amount, Position = saved.Position, Expires = saved.Expires,
                    MapSpawn = saved.MapSpawn ?? false });
                previous = saved.Id;
            }
            previous = 0;
            foreach (AreaData saved in Areas)
            {
                Check(saved.Id > previous && saved.Id < NextAreaId && saved.Reaction >= 0 && saved.Reaction < rules.Reactions.Count &&
                    world.PlayerById.ContainsKey(saved.Owner) && saved.Source > 0 && saved.Source < NextId &&
                    saved.Target > 0 && saved.Target < NextId && Element(rules, saved.Element) && Inside(rules, saved.Position) &&
                    Finite(saved.Expires) && saved.Expires > world.Time - rules.DeltaTime && saved.SourceSquad >= 1 && saved.SourceSquad <= 4, "반응 영역");
                ReactionDefinition reaction = rules.Reactions[saved.Reaction];
                Check(reaction.Kind == ReactionKind.Steam || reaction.Kind == ReactionKind.Sandstorm, "영역 반응 종류");
                world.Areas.Add(new AreaState
                {
                    Id = saved.Id, Definition = reaction, Owner = saved.Owner, Source = saved.Source, SourceSquad = saved.SourceSquad,
                    Element = saved.Element, Target = saved.Target, Position = saved.Position, Expires = saved.Expires
                });
                previous = saved.Id;
            }
            return world;
        }

        private void RestorePlayers(WorldState world)
        {
            GameRules rules = world.Rules;
            int previous = -1;
            ulong slots = 0;
            int usedColors = 0;
            foreach (PlayerData saved in Players)
                if (saved?.ColorId != null)
                {
                    Check(PlayerPalette.IsValid(saved.ColorId.Value) && (usedColors & (1 << saved.ColorId.Value)) == 0, "소유 색");
                    usedColors |= 1 << saved.ColorId.Value;
                }
            foreach (PlayerData saved in Players)
            {
                Check(saved != null && saved.Id > previous && saved.Slot >= 0 && saved.Slot < rules.MaxPlayers &&
                    (slots & (1UL << saved.Slot)) == 0 && PlayerNickname.IsValid(saved.Nickname) &&
                    rules.StartingElements.Contains(saved.MainElement) && saved.BaseLevel >= 1 && saved.BaseLevel <= rules.MaxBaseLevel &&
                    Inside(rules, saved.BasePosition) && Inside(rules, saved.LegionPosition) && saved.Heading.LengthSquared() <= 1.001f &&
                    saved.Cores >= 0 && saved.BattleWins >= 0 && saved.Trained >= 0 && saved.Converted >= 0 && saved.GarrisonArrivals >= 0 &&
                    saved.Trained <= long.MaxValue - saved.Converted &&
                    saved.NextDefenseAlarmTick >= 0 && saved.NextDefenseAlarmTick <= Tick + rules.DefenseAlarmRepeatTicks &&
                    (saved.GhostEndTick == 0 || saved.GhostEndTick >= Tick &&
                        (saved.GhostEndTick - Tick <= rules.GhostDecayTicks || Tick == 0 && saved.GhostEndTick == 1)), "플레이어");
                int colorId = saved.ColorId ?? 0;
                int settlementRegions = world.MapLayout?.RetreatSites.Count ?? Ecology?.Sites?.Length ?? 0;
                Check(saved.SettlementRegionId >= 0 && saved.SettlementRegionId <= settlementRegions, "정착 권역");
                Check(saved.JourneyTotal != null && saved.JourneyAcknowledged != null, "여정 결과 누락");
                JourneyTotals total = saved.JourneyTotal.Restore(), acknowledged = saved.JourneyAcknowledged.Restore();
                Check(total.Contains(acknowledged), "여정 확인 기준");
                if (!saved.ColorId.HasValue)
                {
                    while (colorId < PlayerPalette.Count && (usedColors & (1 << colorId)) != 0) colorId++;
                    Check(PlayerPalette.IsValid(colorId), "소유 색 부족");
                    usedColors |= 1 << colorId;
                }
                var player = new PlayerState
                {
                    ColorId = colorId, Id = saved.Id, Nickname = saved.Nickname, Slot = saved.Slot, MainElement = saved.MainElement, BaseLevel = saved.BaseLevel,
                    BasePosition = saved.BasePosition, LegionPosition = saved.LegionPosition, Heading = saved.Heading,
                    SettlementRegionId = saved.SettlementRegionId,
                    Cores = saved.Cores, GhostEndTick = saved.GhostEndTick, BattleWins = saved.BattleWins, NextDefenseAlarmTick = saved.NextDefenseAlarmTick,
                    TrainedCount = saved.Trained, ConvertedCount = saved.Converted, GarrisonArrivals = saved.GarrisonArrivals,
                    JourneyTotal = total, JourneyAcknowledged = acknowledged,
                    RaidWarningEndTick = saved.RaidWarningEndTick, SiegeEndTick = saved.SiegeEndTick,
                    EvacuationEndTick = saved.EvacuationEndTick, EvacuationSequence = saved.EvacuationSequence,
                    EvacuationUsed = saved.EvacuationUsed,
                    MoveSpeedRank = saved.MoveSpeedRank,
                    Roster = saved.Roster | 1UL << saved.MainElement,
                    SplitUnlocked = saved.SplitUnlocked, SplitArmed = saved.SplitArmed, SplitReadyTick = saved.SplitReadyTick,
                    Formation = saved.Formation,
                    PopulationCap = rules.PopulationCap(saved.BaseLevel), Vision = new VisionGrid(rules.MapSize, rules.CellSize)
                };
                Check((saved.Roster >> rules.Elements.Count) == 0 && (!saved.SplitArmed || saved.SplitUnlocked) &&
                    saved.SplitReadyTick >= 0 && saved.SplitReadyTick <= Tick + rules.SplitCooldownTicks, "양성 목록·분열 상태");
                Check(saved.Formation is FormationMode.FrontBack or FormationMode.OuterInner, "진형 방식");
                Check(saved.MoveSpeedRank == 0 || saved.MoveSpeedRank <= GameRules.MaxFacilityUpgradeRank &&
                    GameRules.FacilityUpgradeRequiredLevel(saved.MoveSpeedRank) <= saved.BaseLevel, "공용 이동속도 단계");
                RestoreSquads(world, player, saved);
                Check(player.Vision.TryRestoreExplored(saved.Explored), "탐색 비트맵");
                Check(saved.TrainingLanes != null && saved.NextTrainingOrderId > 0, "양성 대기열");
                player.NextTrainingOrderId = saved.NextTrainingOrderId;
                world.Players.Add(player);
                world.PlayerById.Add(saved.Id, player);
                if (saved.GhostEndTick != 0) world.GhostCount++;
                slots |= 1UL << saved.Slot;
                previous = saved.Id;
            }
        }

        private static Vector2[] CopyRecallSlots(PlayerState player)
        {
            var slots = new Vector2[player.RecallArrivalSlots.Count];
            player.RecallArrivalSlots.CopyTo(slots, 0);
            return slots;
        }

        private void RestoreRecall(WorldState world)
        {
            for (int i = 0; i < Players.Length; i++)
            {
                PlayerData saved = Players[i];
                PlayerState player = world.Players[i];
                Vector2[] slots;
                Check(saved.RecallSquad.HasValue && saved.RecallEndTick.HasValue && saved.RecallReadyTick.HasValue &&
                    saved.RecallSequence.HasValue, "귀환 상태 누락");
                slots = saved.RecallArrivalSlots;
                Check(RecallSystem.ValidLayout(world, player.BasePosition, slots), "귀환 구역");
                player.RecallSquad = saved.RecallSquad.Value; player.RecallEndTick = saved.RecallEndTick.Value;
                player.RecallReadyTick = saved.RecallReadyTick.Value; player.RecallSequence = saved.RecallSequence.Value;
                Check(player.RecallSquad <= 3 && player.RecallReadyTick >= 0 &&
                    player.RecallReadyTick <= world.Tick + world.Rules.RecallCooldownTicks &&
                    (player.RecallSquad == 0 ? player.RecallEndTick == 0 && player.RecallSequence == 0 :
                        player.RecallSequence > 0 && player.GhostEndTick == 0 && player.RecallReadyTick <= world.Tick &&
                        player.RecallEndTick > world.Tick && player.RecallEndTick <= world.Tick + world.Rules.RecallCastTicks), "귀환 타이머");
                if (player.RecallSquad != 0)
                {
                    SquadState squad = player.Squads[player.RecallSquad - 1];
                    Check(squad.Direction == Vector2.Zero && squad.Order == SquadOrderKind.Hold, "시전 분대 이동");
                }
                slots = (Vector2[])slots.Clone();
                player.RecallArrivalSlots = Array.AsReadOnly(slots);
                ValidateEvacuation(world, player, saved);
            }
        }

        private static void ValidateEvacuation(WorldState world, PlayerState player, PlayerData saved)
        {
            int count = world.MapLayout?.RetreatSites.Count ?? 0;
            bool legacyCast = saved.EvacuationSite != 0;
            Check(saved.ScoutedRetreatSites >> count == 0 && (!legacyCast ||
                (saved.EvacuationSite > 0 && saved.EvacuationSite <= count && player.RaidWarningEndTick != 0 &&
                 (saved.ScoutedRetreatSites & (1UL << (saved.EvacuationSite - 1))) != 0 && player.EvacuationEndTick != 0)),
                "이전 양자 철수 정찰");
            Check(player.RaidWarningEndTick >= 0 && player.RaidWarningEndTick <= world.Tick + world.Rules.SiegeWarningTicks &&
                player.SiegeEndTick >= 0 && player.SiegeEndTick <= world.Tick + world.Rules.DefenseAlarmRepeatTicks &&
                (player.RaidWarningEndTick != 0 ? world.MapLayout != null : player.SiegeEndTick == 0), "공성 예고");
            Check(player.EvacuationEndTick == 0 ? player.EvacuationSequence == 0 :
                (world.Rules.EvacuationMinimumDistance > 0 || legacyCast) && player.GhostEndTick == 0 &&
                player.RecallSquad == 0 && !player.EvacuationUsed && player.EvacuationSequence > 0 &&
                player.EvacuationEndTick > world.Tick && player.EvacuationEndTick <= world.Tick + world.Rules.EvacuationCastTicks,
                "양자 철수 타이머");
            if (!player.EvacuationUsed) return;
            float radius = world.Rules.BaseRadius;
            Vector2 position = player.BasePosition;
            Check(position.X >= radius && position.Y >= radius && position.X <= world.Rules.MapSize - radius &&
                position.Y <= world.Rules.MapSize - radius, "철수한 본진 위치");
        }

        /// <summary>완공 양성소의 줄이 생긴 뒤 저장된 줄을 건물 ID로 맞춰 채운다. 저장의 줄은 완공 양성소마다 하나씩 ID 오름차순이다.</summary>
        private void RestoreTraining(WorldState world)
        {
            GameRules rules = world.Rules;
            for (int playerIndex = 0; playerIndex < Players.Length; playerIndex++)
            {
                PlayerData saved = Players[playerIndex];
                PlayerState player = world.Players[playerIndex];
                Check(saved.TrainingLanes.Length == player.TrainingLanes.Count, "양성소별 대기열 수");
                var orderIds = new HashSet<ulong>();
                for (int laneIndex = 0; laneIndex < player.TrainingLanes.Count; laneIndex++)
                {
                    TrainingLaneData savedLane = saved.TrainingLanes[laneIndex];
                    TrainingLane lane = player.TrainingLanes[laneIndex];
                    Check(savedLane?.Orders != null && savedLane.BuildingId == lane.Forge.Id &&
                        player.TrainingCount + savedLane.Orders.Length <= player.PopulationCap, "양성 대기열");
                    ulong order = 0;
                    foreach (TrainingData item in savedLane.Orders)
                    {
                        // 각 양성소 대기열에는 그 양성소 계열의 원소만 들어간다.
                        // 주문 번호는 플레이어 공용이라 다른 양성소 대기열의 번호와도 겹치지 않는다.
                        Check(item.Id > order && item.Id < saved.NextTrainingOrderId && Element(rules, item.Element) &&
                            orderIds.Add(item.Id) && rules.Elements[item.Element].Group == lane.Group &&
                            ValidTrainingOrder(rules, player, item) && item.TargetSquad >= 1 && item.TargetSquad <= 4, "양성 예약");
                        lane.Queue.Add((item.Id, item.Element, item.Cost, item.TargetSquad, item.AttackBonus));
                        order = item.Id;
                    }
                    lane.StartTick = savedLane.StartTick;
                    lane.EndTick = savedLane.EndTick;
                    lane.PausedAtTick = savedLane.PausedAtTick;
                }
                ValidateTrainingTimer(world, player);
            }
        }

        private void RestoreBuildings(WorldState world)
        {
            GameRules rules = world.Rules;
            var bases = new Dictionary<int, int>();
            int previous = 0;
            foreach (BuildingData saved in Buildings)
            {
                Check(saved.Id > previous && saved.Id < NextBuildingId && saved.Kind <= BuildingKind.Dome &&
                    world.PlayerById.ContainsKey(saved.Owner) && Inside(rules, saved.Position) &&
                    ConstructionSystem.ValidTowerElement(rules, saved.Kind, saved.TowerElement) &&
                    saved.Health > 0 && saved.Health <= rules.BuildingHealth(saved.Kind) && Finite(saved.AttackRemaining) &&
                    saved.KillerOwner >= -1 && saved.KillerSquad <= 4 && saved.KillerSource >= 0 && saved.KillerSource < NextId && Element(rules, saved.KillerElement),
                    "건물");
                PlayerState player = world.PlayerById[saved.Owner];
                Check(saved.ConstructionEndTick == 0 || (saved.ConstructionEndTick > Tick &&
                    saved.ConstructionEndTick - Tick <= rules.BuildingConstructionTicks(saved.Kind) && player.GhostEndTick == 0),
                    "건설 타이머");
                if (saved.Kind == BuildingKind.Base)
                    Check(saved.ConstructionEndTick == 0 && saved.Position == player.BasePosition && bases.TryAdd(player.Id, saved.Id), "본진");
                Check(!saved.Abandoned || saved.Kind != BuildingKind.Base && player.EvacuationUsed &&
                    saved.ConstructionEndTick == 0 && saved.AttackRemaining == 0, "철수한 시설");
                ValidateFacility(rules, player, saved);
                long paidCores = saved.PaidCores ?? RecoverPaidCores(rules, player, saved,
                    LayoutVersion == 0 && Ecology == null && bases.TryGetValue(player.Id, out int baseId) ? baseId : 0);
                Check(paidCores >= 0 && paidCores <= (saved.Ranks.Total + 1L) * int.MaxValue &&
                    (saved.Kind != BuildingKind.Base || paidCores == 0), "시설 실지불 비용");
                var building = new BuildingState(saved.Id, saved.Owner, saved.Kind, saved.Position, rules, saved.TowerElement)
                {
                    Health = saved.Health, AttackRemaining = saved.AttackRemaining, ConstructionEndTick = saved.ConstructionEndTick,
                    UpgradeRanks = saved.Ranks,
                    NextProductionTick = saved.NextProductionTick, ProductionPausedAtTick = saved.ProductionPausedAtTick,
                    KillerOwner = saved.KillerOwner, KillerSource = saved.KillerSource, KillerElement = saved.KillerElement, KillerSquad = saved.KillerSquad,
                    FreeOrigin = saved.FreeOrigin, Abandoned = saved.Abandoned, PaidCores = paidCores
                };
                world.Buildings.Add(building);
                world.BuildingById.Add(building.Id, building);
                if (!building.IsUnderConstruction && !building.Abandoned) WorldState.ActivateBuilding(player, building);
                previous = saved.Id;
            }
            Check(bases.Count == Players.Length, "본진 수");
            foreach (PlayerState player in world.Players)
                Check(player.MoveSpeedRank == 0 || ConstructionSystem.HasMoveSpeedForge(world, player), "이동속도를 유지할 양성소");
        }

        private void RestoreUnits(WorldState world)
        {
            GameRules rules = world.Rules;
            int previous = 0;
            foreach (UnitData saved in Units)
            {
                Check(saved != null && saved.Id > previous && saved.Id < NextId && Element(rules, saved.Element) &&
                    (saved.Owner == -1 && !saved.Garrison || world.PlayerById.ContainsKey(saved.Owner)) &&
                    ValidTrainingAttackBonus(saved.TrainingAttackBonus) && (saved.Owner >= 0 || saved.TrainingAttackBonus == 0) &&
                    Inside(rules, saved.Position) && Finite(saved.Home.X) && Finite(saved.Home.Y) &&
                    saved.Health > 0 && saved.Health <= rules.Elements[saved.Element].Hp * (saved.Captain ? rules.CaptainHealthMultiplier : 1) &&
                    (!saved.Captain || saved.Owner >= 0 && !saved.IsReinforcing && saved.SquadId >= 1 && saved.SquadId <= 4 && !saved.Dormant) &&
                    (saved.Dormant ? saved.Owner == -1 && saved.DormantFrom >= 0 && saved.DormantEndTick > Tick && saved.DormantEndTick <= Tick + rules.DormantTicks
                        : saved.DormantEndTick == 0 && saved.DormantFrom == null) &&
                    (saved.ContactBatchEndTick == 0 ? saved.ContactBatchFrom == null
                        : saved.ContactBatchFrom >= 0 && saved.ContactBatchEndTick > Tick && saved.ContactBatchEndTick <= Tick + rules.DormantTicks) &&
                    saved.DashEndTick >= 0 && saved.EngageEndTick >= saved.DashEndTick &&
                    saved.EngageEndTick <= Tick + rules.SplitDashTicks + rules.SplitEngageTicks &&
                    (saved.EngageEndTick == 0 || saved.Owner >= 0 && !saved.Captain) &&
                    Finite(saved.DashDirection.X) && Finite(saved.DashDirection.Y) && saved.DashDirection.LengthSquared() <= 1.001f &&
                    (saved.EngageEndTick == 0 || Inside(rules, saved.EngageAnchor)) &&
                    Finite(saved.Shield) && saved.Shield >= 0 && Finite(saved.RangeMultiplier) && saved.RangeMultiplier >= 0 &&
                    Finite(saved.SpeedMultiplier) && saved.SpeedMultiplier >= 0 && Finite(saved.Haste) && saved.Haste >= 0 &&
                    Debuff(saved.SmokeDebuff) && Debuff(saved.SteamDebuff) && Debuff(saved.SandDebuff) &&
                    Finite(saved.AttackRemaining) && Finite(saved.ShieldRemaining) &&
                    saved.Target >= 0 && saved.Target < NextId && saved.BuildingTarget >= 0 && saved.BuildingTarget < NextBuildingId &&
                    (saved.Detour >= 0 || LayoutVersion == 1 && saved.Detour >= -2) && saved.Detour < NextBuildingId && saved.DetourSide >= -1 && saved.DetourSide <= 1 &&
                    (saved.GuideUntilTick == 0 ? saved.Guide == Vector2.Zero
                        : saved.Owner >= 0 && saved.GuideUntilTick > Tick && saved.GuideUntilTick <= Tick + MovementSystem.GuideTicks && Inside(rules, saved.Guide)) &&
                    (saved.RouteRetryTick == 0 || saved.Owner >= 0 && saved.RouteRetryTick > Tick && saved.RouteRetryTick <= Tick + MovementSystem.RouteRetryTicks) &&
                    saved.KillerOwner >= -1 && saved.KillerSource >= 0 && saved.KillerSource < (saved.KillerTower ? NextBuildingId : NextId) &&
                    Element(rules, saved.KillerElement), "유닛");
                var unit = new UnitState(saved.Id, saved.Owner, saved.Element, saved.Position, saved.Health, saved.Converted,
                    saved.Garrison, saved.WasNeutral, rules.Elements.Count)
                {
                    Role = rules.Elements[saved.Element].Role, Home = saved.Home, Shield = saved.Shield,
                    AttackRemaining = saved.AttackRemaining, ShieldRemaining = saved.ShieldRemaining,
                    TrainingAttackBonus = saved.TrainingAttackBonus,
                    RangeMultiplier = saved.RangeMultiplier, SpeedMultiplier = saved.SpeedMultiplier, Haste = saved.Haste,
                    SmokeDebuff = saved.SmokeDebuff, SteamDebuff = saved.SteamDebuff, SandDebuff = saved.SandDebuff,
                    EcologyNeutral = saved.EcologyNeutral, NeutralReturning = saved.NeutralReturning, CatchingUp = saved.CatchingUp,
                    DetourSide = saved.Detour < 0 ? 0 : saved.DetourSide, KillerOwner = saved.KillerOwner, KillerSource = saved.KillerSource,
                    KillerElement = saved.KillerElement, KillerTower = saved.KillerTower, KillerSquad = saved.KillerSquad, FreeOrigin = saved.FreeOrigin, RescuedOnce = saved.RescuedOnce,
                    SquadId = saved.SquadId, DestinationSquadId = saved.DestinationSquadId, IsReinforcing = saved.IsReinforcing, MovementRevision = saved.MovementRevision,
                    IsSquadTransfer = saved.IsSquadTransfer,
                    MaxHealth = rules.Elements[saved.Element].Hp * (saved.Captain ? rules.CaptainHealthMultiplier : 1),
                    Captain = saved.Captain, Dormant = saved.Dormant, DormantEndTick = saved.DormantEndTick, DormantFrom = saved.DormantFrom ?? -1,
                    ContactBatchEndTick = saved.ContactBatchEndTick, ContactBatchFrom = saved.ContactBatchFrom ?? -1,
                    FromForge = saved.FromForge, DashEndTick = saved.DashEndTick, EngageEndTick = saved.EngageEndTick,
                    DashDirection = saved.DashDirection, EngageAnchor = saved.EngageAnchor,
                    Guide = saved.Guide, GuideUntilTick = saved.GuideUntilTick, RouteRetryTick = saved.RouteRetryTick, GuideRevision = saved.MovementRevision
                };
                // 저장한 경유점·재탐색 대기는 저장 시점에 유효했던 것만 남으므로 지금 소속을 그 열쇠로 삼는다.
                unit.GuideKey = unit.RouteKey;
                Check(saved.Statuses != null && saved.Statuses.Length == unit.Statuses.Length &&
                    saved.LastHitTimes != null && saved.LastHitTimes.Length == unit.LastHitTimes.Length &&
                    saved.LastHitOwners != null && saved.LastHitOwners.Length == unit.LastHitOwners.Length &&
                    saved.LastHitSquads != null && saved.LastHitSquads.Length == unit.LastHitSquads.Length, "전투 상태 길이");
                Check(saved.KillerSquad <= 4 && (!unit.IsSquadTransfer || unit.OwnerId > 0 && unit.IsReinforcing) && (unit.OwnerId < 0
                    ? unit.SquadId == 0 && !unit.IsReinforcing && unit.DestinationSquadId == 0
                    : unit.IsReinforcing ? unit.SquadId == 0 && unit.DestinationSquadId >= 1 && unit.DestinationSquadId <= 4
                    : unit.SquadId >= 1 && unit.SquadId <= 4 && unit.DestinationSquadId == 0 && unit.Garrison == (unit.SquadId == 4)), "분대 소속");
                for (int index = 0; index < unit.Statuses.Length; index++)
                {
                    StatusData status = saved.Statuses[index];
                    Check(Finite(status.Expires) && status.Expires >= 0 && Finite(status.Amount) && Finite(status.Dps) && status.Dps >= 0 &&
                        status.Owner >= -1 && status.LegionOwner >= -1 && status.SourceSquad <= 4 &&
                        (status.Expires <= world.Time || status.LegionOwner == -1 ||
                            status.SourceSquad >= 1 && status.SourceSquad <= 4 && status.LegionOwner == status.Owner) && status.Source >= 0 && status.Source < NextId &&
                        Element(rules, status.Element), "상태 이상");
                    unit.Statuses[index] = new TimedStatus
                    {
                        Expires = status.Expires, Amount = status.Amount, Dps = status.Dps, Owner = status.Owner,
                        Source = status.Source, Element = status.Element, LegionOwner = status.LegionOwner, SourceSquad = status.SourceSquad
                    };
                }
                for (int index = 0; index < unit.LastHitTimes.Length; index++)
                {
                    double hit = saved.LastHitTimes[index];
                    Check((double.IsNegativeInfinity(hit) || Finite(hit) && hit >= 0 && hit <= world.Time) &&
                        saved.LastHitOwners[index] >= -1 && saved.LastHitSquads[index] <= 4 &&
                        (saved.LastHitOwners[index] < 0 ? saved.LastHitSquads[index] == 0 : saved.LastHitSquads[index] >= 1), "공격 귀속");
                    unit.LastHitTimes[index] = hit;
                    unit.LastHitOwners[index] = saved.LastHitOwners[index];
                    unit.LastHitSquads[index] = saved.LastHitSquads[index];
                }
                world.InsertUnit(unit);
                if (unit.OwnerId >= 0)
                {
                    PlayerState player = world.PlayerById[unit.OwnerId];
                    unit.Ghost = player.GhostEndTick != 0;
                }
                previous = saved.Id;
            }
            for (int index = 0; index < Units.Length; index++)
            {
                UnitData saved = Units[index];
                UnitState unit = world.Units[index];
                world.UnitById.TryGetValue(saved.Target, out unit.Target);
                world.BuildingById.TryGetValue(saved.BuildingTarget, out unit.BuildingTarget);
                // 배치 1의 삭제된 두 지형을 우회하던 저장은 목표 참조만 해제한다.
                if (saved.Detour >= 0) world.BuildingById.TryGetValue(saved.Detour, out unit.Detour);
                if (unit.OwnerId < 0 && unit.EcologyNeutral && saved.Target != 0 && unit.Target == null)
                    unit.NeutralReturning = true;
            }
            foreach (PlayerState player in world.Players)
                Check(player.Population + player.TrainingCount <= player.PopulationCap, "예약 인구");
            RestoreCaptains(world);
        }

        /// <summary>
        /// 저장된 대장 참조가 실제 대장 원소와 일치하는지 확인한다. 대장 정보가 없는 이전 저장은 각 분대의 첫 원소를 대장으로 세운다.
        /// </summary>
        private static void RestoreCaptains(WorldState world)
        {
            // 분대 참조와 어긋난 대장 표시는 일반 원소로 되돌린다. 체력 비율은 유지하므로 저장을 고쳐 얻는 이득이 없다.
            foreach (UnitState unit in world.Units)
                if (unit.Captain && world.PlayerById[unit.OwnerId].Squads[unit.SquadId - 1].CaptainId != unit.Id)
                    CaptainSystem.SetCaptainHealth(world, unit, false);
            foreach (PlayerState player in world.Players)
            {
                foreach (SquadState squad in player.Squads)
                    if (squad.CaptainId != 0 && CaptainSystem.Captain(world, player, squad) == null) squad.CaptainId = 0;
                foreach (UnitState unit in world.Units) if (unit.OwnerId == player.Id) player.Roster |= 1UL << unit.Element;
                CaptainSystem.InitializeCaptains(world, player);
            }
        }

        private void RestoreCandidates(WorldState world)
        {
            int previous = 0;
            foreach (CandidateData item in Candidates)
            {
                Check(item != null && item.Id > previous && item.Id < NextId && !world.UnitById.ContainsKey(item.Id) &&
                    Element(world.Rules, item.Element) && Inside(world.Rules, item.Position) && item.PreviousOwner >= 0 &&
                    ValidTrainingAttackBonus(item.TrainingAttackBonus) &&
                    item.SecureOwner >= 0 && item.SecureOwner != item.PreviousOwner && item.Source > 0 && item.Source < NextId &&
                    item.SecureSquad >= 1 && item.SecureSquad <= 4 && item.CreatedTick >= 0 && item.CreatedTick <= Tick &&
                    item.EndTick == item.CreatedTick + world.Rules.PvpRecoveryLifetimeTicks && item.EndTick > Tick &&
                    !item.Converted && item.SecureProgress >= 0 && item.SecureProgress <= world.Rules.PvpRecoverySecureTicks &&
                    item.RescueProgress >= 0 && item.RescueProgress <= world.Rules.PvpRecoverySecureTicks &&
                    item.SecureProgress <= Tick - item.CreatedTick && item.RescueProgress <= Tick - item.CreatedTick &&
                    (!item.RescuedOnce || item.RescueProgress == 0) &&
                    (!item.SecureAuthorityLost || item.SecureProgress == 0), "전향 후보");
                Check(world.AvailableUnitSlots > 0, "후보 전역 예약 용량");
                ConversionRecoverySystem.Add(world, new ConversionCandidateState
                {
                    Id = item.Id, Element = item.Element, PreviousOwner = item.PreviousOwner, SecureOwner = item.SecureOwner,
                    Source = item.Source, SecureSquad = item.SecureSquad, Position = item.Position,
                    CreatedTick = item.CreatedTick, EndTick = item.EndTick, SecureProgress = item.SecureProgress,
                    TrainingAttackBonus = item.TrainingAttackBonus, FreeOrigin = item.FreeOrigin,
                    RescueProgress = item.RescueProgress, Converted = item.Converted, RescuedOnce = item.RescuedOnce,
                    WasNeutral = item.WasNeutral, SecureAuthorityLost = item.SecureAuthorityLost, MovementRevision = item.MovementRevision
                });
                previous = item.Id;
            }
            foreach (PlayerState player in world.Players)
                Check(player.Population + player.ReservedPopulation <= player.PopulationCap, "후보 예약 인구");
        }

        internal static void Check(bool valid, string field)
        {
            if (!valid) throw new ArgumentException("월드 체크포인트 값이 잘못됐습니다. " + field);
        }

        internal static bool Inside(GameRules rules, Vector2 point) =>
            point.X >= 0 && point.Y >= 0 && point.X <= rules.MapSize && point.Y <= rules.MapSize;
        private static bool Element(GameRules rules, int index) => index >= 0 && index < rules.Elements.Count;
        private static bool Debuff(float amount) => amount >= -1 && amount <= 0;
        internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static bool ValidTrainingAttackBonus(float value) => value >= 0 && value <= 1;

        private static bool ValidTrainingOrder(GameRules rules, PlayerState player, TrainingData item)
        {
            int baseCost = rules.TrainingCost(item.Element, player.MainElement);
            if (item.Cost == baseCost && item.AttackBonus == 0) return true;
            if (item.Cost < 0 || item.Cost > Math.Max(1, baseCost) || !ValidTrainingAttackBonus(item.AttackBonus)) return false;
            BuildingKind forge = rules.Elements[item.Element].Group == ElementGroup.Nature ? BuildingKind.NatureForge : BuildingKind.EnergyForge;
            // 할인(A)과 공격력(B) 갈래는 독립적으로 오르므로 지불액과 보너스를 각 갈래의 도달 가능한 단계에서 따로 확인한다.
            bool costValid = item.Cost == baseCost, bonusValid = item.AttackBonus == 0;
            for (int rank = 1; rank <= GameRules.MaxFacilityUpgradeRank && GameRules.FacilityUpgradeRequiredLevel(rank) <= player.BaseLevel; rank++)
            {
                costValid |= item.Cost == rules.TrainingCost(item.Element, player.MainElement, new FacilityUpgradeRanks((byte)rank, 0));
                bonusValid |= rules.TryGetFacilityUpgrade(forge, FacilityUpgradeBranch.B, rank, out FacilityUpgrade upgrade) &&
                    item.AttackBonus == (float)(upgrade.Effect / 100d);
            }
            return costValid && bonusValid;
        }

        private static long RecoverPaidCores(GameRules rules, PlayerState player, BuildingData saved, int baseId)
        {
            bool initialForge = saved.ConstructionEndTick == 0 && baseId != 0 &&
                IsLegacyOpeningForge(saved.Kind, saved.Id - baseId, saved.Position, player.BasePosition, rules.MapSize,
                    rules.BaseRadius + rules.BuildingRadius(saved.Kind) + rules.SlotSpacing);
            long paid = saved.Kind == BuildingKind.Base || saved.FreeOrigin || initialForge ? 0 : rules.BuildingCost(saved.Kind);
            for (int index = 0; index < FacilityUpgradeRanks.BranchCount; index++)
            {
                FacilityUpgradeBranch branch = FacilityUpgradeRanks.Branch(index);
                for (int rank = 1; rank <= saved.Ranks[branch]; rank++)
                    if (rules.TryGetFacilityUpgrade(saved.Kind, branch, rank, out FacilityUpgrade upgrade)) paid += upgrade.Cost;
            }
            return paid;
        }

        internal static bool IsLegacyOpeningForge(BuildingKind kind, int idOffset, Vector2 position,
            Vector2 origin, float mapSize, float distance)
        {
            // 이전 저장의 무료 양성소는 본진과 함께 발급된 ID와 시작 좌표를 확인한다.
            bool initialId = kind == BuildingKind.NatureForge && idOffset == 1 ||
                kind == BuildingKind.EnergyForge && (idOffset == 1 || idOffset == 2);
            if (!initialId) return false;
            var offset = new Vector2(kind == BuildingKind.EnergyForge ? -distance : distance, 0);
            Vector2 openingForge = Vector2.Clamp(origin + offset, Vector2.Zero, new Vector2(mapSize));
            return Vector2.DistanceSquared(position, openingForge) <= 0.000001f;
        }

        private void ValidateFacility(GameRules rules, PlayerState player, BuildingData saved)
        {
            Check((saved.Ranks.Total == 0 || saved.ConstructionEndTick == 0) &&
                rules.ValidFacilityUpgradeRanks(saved.Kind, saved.Ranks, player.BaseLevel), "시설 업그레이드 단계");
            if (saved.Kind != BuildingKind.Collector || saved.ConstructionEndTick != 0 || saved.Abandoned)
            {
                Check(saved.NextProductionTick == 0 && saved.ProductionPausedAtTick == -1, "비생산 시설 타이머");
                return;
            }
            bool paused = player.GhostEndTick != 0;
            long reference = paused ? saved.ProductionPausedAtTick : Tick;
            Check((paused ? reference >= 0 && reference <= Tick : saved.ProductionPausedAtTick == -1) &&
                saved.NextProductionTick > reference &&
                saved.NextProductionTick - reference <= rules.CollectorProductionTicks(saved.Ranks), "포집기 생산 타이머");
        }

        internal static void ValidateTrainingTimer(WorldState world, PlayerState player)
        {
            foreach (TrainingLane lane in player.TrainingLanes)
            {
                bool paused = lane.PausedAtTick >= 0;
                long at = paused ? lane.PausedAtTick : world.Tick;
                Check(lane.PausedAtTick >= -1 && at <= world.Tick &&
                    (paused ? player.GhostEndTick != 0 : player.GhostEndTick == 0 || lane.Queue.Count == 0), "양성 정지 상태");
                Check(lane.Queue.Count == 0
                    ? lane.StartTick == 0 && lane.EndTick == 0 && !paused
                    : lane.StartTick >= 0 && lane.StartTick <= at && lane.EndTick > at &&
                        lane.EndTick - lane.StartTick ==
                            TrainingForgeChoice.TrainingTicks(world.Rules, lane.Element, player.MainElement),
                    "양성 타이머");
            }
        }

        private static SquadData[] CaptureSquads(PlayerState player)
        {
            var result = new SquadData[4];
            for (int i = 0; i < result.Length; i++)
            {
                SquadState squad = player.Squads[i];
                result[i] = new SquadData { Id = squad.Id, Position = squad.Position, Direction = squad.Direction, Heading = squad.Heading,
                    Destination = squad.Destination, Order = squad.Order, AppliedSequence = squad.AppliedSequence,
                    ElementMask = squad.ElementMask, MovementRevision = squad.MovementRevision, FormationDirty = squad.FormationDirty,
                    FollowFormation = squad.FollowFormation, Waypoints = squad.Waypoints.Count == 0 ? null : squad.Waypoints.ToArray(),
                    CaptainId = squad.CaptainId, PeakMembers = squad.PeakMembers };
            }
            return result;
        }

        private static void RestoreSquads(WorldState world, PlayerState player, PlayerData saved)
        {
            Check(saved.FocusAnchor >= 1 && saved.FocusAnchor <= 4 && saved.Squads != null && saved.Squads.Length == 4, "분대 목록");
            player.FocusAnchor = saved.FocusAnchor;
            for (int i = 0; i < 4; i++)
            {
                SquadData data = saved.Squads[i];
                Check(data != null && data.Id == i + 1 && Inside(world.Rules, data.Position) && Inside(world.Rules, data.Destination) &&
                    Finite(data.Direction.X) && Finite(data.Direction.Y) && data.Direction.LengthSquared() <= 1.001f &&
                    Finite(data.Heading.X) && Finite(data.Heading.Y) && data.Heading.LengthSquared() <= 1.001f &&
                    data.Order <= SquadOrderKind.MoveTo && (data.ElementMask >> world.Rules.Elements.Count) == 0 &&
                    (i == 3 ? data.Order == SquadOrderKind.Hold || data.FollowFormation : !data.FollowFormation) &&
                    (data.Order != SquadOrderKind.Hold || data.Direction == Vector2.Zero) &&
                    (i != 3 || Vector2.DistanceSquared(data.Position, player.BasePosition) <= world.Rules.GarrisonRadius * world.Rules.GarrisonRadius + 0.001f &&
                        Vector2.DistanceSquared(data.Destination, player.BasePosition) <= world.Rules.GarrisonRadius * world.Rules.GarrisonRadius + 0.001f), "분대 상태");
                Vector2[] waypoints = data.Waypoints ?? Array.Empty<Vector2>();
                Check(waypoints.Length < SquadView.MaxRoutePoints && (waypoints.Length == 0 || data.Order == SquadOrderKind.MoveTo), "분대 경유점 수");
                foreach (Vector2 waypoint in waypoints)
                    Check(Inside(world.Rules, waypoint) && (i != 3 ||
                        Vector2.DistanceSquared(waypoint, player.BasePosition) <= world.Rules.GarrisonRadius * world.Rules.GarrisonRadius + 0.001f), "분대 경유점");
                SquadState squad = player.Squads[i];
                squad.Waypoints.Clear(); squad.Waypoints.AddRange(waypoints);
                squad.Position = data.Position; squad.Direction = data.Direction; squad.Heading = data.Heading; squad.Destination = data.Destination;
                squad.Order = data.Order; squad.AppliedSequence = data.AppliedSequence; squad.ElementMask = data.ElementMask;
                squad.MovementRevision = data.MovementRevision; squad.FormationDirty = data.FormationDirty;
                squad.FollowFormation = data.FollowFormation;
                Check(data.CaptainId >= 0 && data.CaptainId < world.NextId && data.PeakMembers >= 0 && data.PeakMembers <= world.Rules.MaxPopulation &&
                    (data.CaptainId == 0) == (data.PeakMembers == 0), "분대 대장");
                squad.CaptainId = data.CaptainId; squad.PeakMembers = data.PeakMembers;
            }
            Check(saved.LegionPosition == player.LegionPosition && saved.Heading == player.Heading, "1번 분대 별칭");
        }

        [JsonObject(ItemRequired = Required.Always)]
        private sealed class SquadData
        {
            public byte Id;
            public Vector2 Position, Direction, Heading, Destination;
            public SquadOrderKind Order;
            public ulong AppliedSequence, ElementMask;
            public uint MovementRevision;
            public bool FormationDirty, FollowFormation;
            // 스키마 6 안에서 추가한 필드다. 경유점이 없으면 기록하지 않고, 없는 저장은 빈 경로로 읽는다.
            [JsonProperty(Required = Required.DisallowNull, NullValueHandling = NullValueHandling.Ignore)]
            public Vector2[] Waypoints;
            // 대장 개편에서 추가한 필드다. 없는 저장은 복원 뒤 각 분대의 첫 원소를 대장으로 세운다.
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public int CaptainId, PeakMembers;
        }

        [JsonObject(ItemRequired = Required.Always)]
        private sealed class JourneyData
        {
            public long Converted, Rescued, Lost, CoresIn, CoresSpent, BuildingsDestroyed, SiegeWins;
            [JsonConstructor] private JourneyData() { }
            internal JourneyData(JourneyTotals totals)
            {
                Converted = totals.Converted; Rescued = totals.Rescued; Lost = totals.Lost; CoresIn = totals.CoresIn;
                CoresSpent = totals.CoresSpent; BuildingsDestroyed = totals.BuildingsDestroyed; SiegeWins = totals.SiegeWins;
            }
            internal JourneyTotals Restore()
            {
                Check(Converted >= 0 && Rescued >= 0 && Lost >= 0 && CoresIn >= 0 && CoresSpent >= 0 && BuildingsDestroyed >= 0 && SiegeWins >= 0,
                    "여정 결과 범위");
                return new JourneyTotals(Converted, Rescued, Lost, CoresIn, CoresSpent, BuildingsDestroyed, SiegeWins);
            }
        }

        [JsonObject(ItemRequired = Required.Always)]
        private sealed class PlayerData
        {
            [JsonProperty(Required = Required.Default)] public byte? RecallSquad;
            [JsonProperty(Required = Required.Default)] public long? RecallEndTick, RecallReadyTick;
            [JsonProperty(Required = Required.Default)] public ulong? RecallSequence;
            [JsonProperty(Required = Required.Default)] public Vector2[] RecallArrivalSlots;
            [JsonProperty(Required = Required.Default)] public int? ColorId;
            [JsonProperty(Required = Required.Default, DefaultValueHandling = DefaultValueHandling.Ignore)] public int SettlementRegionId;
            // 기존 스키마 5 저장에서 읽는 후방지 데이터다. 새 철수에는 목적지를 저장하지 않는다.
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public ulong ScoutedRetreatSites { get; private set; }
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public ulong EvacuationSequence;
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public long RaidWarningEndTick, SiegeEndTick, EvacuationEndTick;
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public int EvacuationSite { get; private set; }
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public bool EvacuationUsed;
            // 스키마 6에서 추가한 공용 이동속도 단계다. 0이면 기록하지 않아 스키마 5 이관 결과와 같은 모양을 유지한다.
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public byte MoveSpeedRank;
            // 대장 개편에서 추가한 양성 목록과 분열 상태다. 없는 저장은 주력 원소와 보유 원소로 채운다.
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public ulong Roster;
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public bool SplitUnlocked, SplitArmed;
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public long SplitReadyTick;
            // 원형 진형 방식이다. 기본값(앞뒤)은 기록하지 않아 이전 저장도 그대로 읽힌다.
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public FormationMode Formation;
            public string Nickname;
            public int Id, Slot, MainElement, BaseLevel, BattleWins;
            public Vector2 BasePosition, LegionPosition, Heading;
            public long Cores, GhostEndTick, Trained, Converted, GarrisonArrivals;
            public JourneyData JourneyTotal, JourneyAcknowledged;
            public long NextDefenseAlarmTick;
            public ulong NextTrainingOrderId;
            public byte[] Explored;
            // 스키마 7부터 완공 양성소마다(건물 ID 오름차순) 대기열과 타이머를 따로 저장한다.
            public TrainingLaneData[] TrainingLanes;
            public byte FocusAnchor;
            public SquadData[] Squads;
        }

        [JsonObject(ItemRequired = Required.Always)]
        private sealed class TrainingLaneData
        {
            public int BuildingId;
            public TrainingData[] Orders;
            public long StartTick, EndTick, PausedAtTick;
        }

        [JsonObject(ItemRequired = Required.Always)]
        private struct TrainingData
        {
            public ulong Id;
            public int Element, Cost;
            public byte TargetSquad;
            public float AttackBonus;
        }

        [JsonObject(ItemRequired = Required.Always)]
        private sealed class UnitData
        {
            [JsonProperty(Required = Required.Default)] public bool FreeOrigin;
            public int Id, Owner, Element, Target, BuildingTarget, Detour, DetourSide;
            public int KillerOwner, KillerSource, KillerElement;
            public Vector2 Position, Home;
            public float Health, Shield, RangeMultiplier, SpeedMultiplier, Haste, SmokeDebuff, SteamDebuff, SandDebuff;
            public float TrainingAttackBonus;
            public double AttackRemaining, ShieldRemaining;
            public bool Converted, RescuedOnce, Garrison, WasNeutral, EcologyNeutral, NeutralReturning, CatchingUp, KillerTower;
            public byte SquadId, DestinationSquadId, KillerSquad;
            public bool IsReinforcing;
            [JsonProperty(Required = Required.Default, DefaultValueHandling = DefaultValueHandling.Ignore)] public bool IsSquadTransfer;
            // 대장 개편에서 추가한 대장·전향 가능·분열 상태다. 기본값이면 기록하지 않는다.
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Captain, Dormant, FromForge;
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public long DormantEndTick, DashEndTick, EngageEndTick;
            [JsonProperty(Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)] public int? DormantFrom;
            // 접촉 전향으로 넘어온 원소의 전향 가능 묶음(남아 있을 때만 기록)이다.
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public long ContactBatchEndTick;
            [JsonProperty(Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)] public int? ContactBatchFrom;
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public Vector2 DashDirection, EngageAnchor;
            // 건물 우회 경유점(남아 있을 때만 기록)이다.
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public Vector2 Guide;
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public long GuideUntilTick;
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public long RouteRetryTick;
            public uint MovementRevision;
            public byte[] LastHitSquads;
            public StatusData[] Statuses;
            public double[] LastHitTimes;
            public int[] LastHitOwners;
        }

        [JsonObject(ItemRequired = Required.Always)]
        private sealed class CandidateData
        {
            public int Id, Element, PreviousOwner, SecureOwner, Source, SecureProgress, RescueProgress;
            public byte SecureSquad;
            public Vector2 Position;
            public long CreatedTick, EndTick;
            public bool Converted, RescuedOnce, WasNeutral, SecureAuthorityLost;
            public uint MovementRevision;
            public float TrainingAttackBonus;
            [JsonProperty(Required = Required.Default, DefaultValueHandling = DefaultValueHandling.Ignore)] public bool FreeOrigin;
        }

        [JsonObject(ItemRequired = Required.Always)]
        private struct StatusData
        {
            public double Expires;
            public float Amount, Dps;
            public int Owner, Source, Element, LegionOwner;
            public byte SourceSquad;
        }

        [JsonObject(ItemRequired = Required.Always)]
        private struct BuildingData
        {
            [JsonProperty(Required = Required.Default)] public bool FreeOrigin;
            [JsonProperty(Required = Required.DisallowNull, DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Abandoned;
            [JsonProperty(Required = Required.DisallowNull, NullValueHandling = NullValueHandling.Ignore)] public long? PaidCores;
            public int Id, Owner, TowerElement, KillerOwner, KillerSource, KillerElement;
            public byte KillerSquad;
            public BuildingKind Kind;
            public Vector2 Position;
            public float Health;
            public double AttackRemaining;
            public long ConstructionEndTick;
            // 스키마 6부터 갈래별 단계를 따로 저장한다. 스키마 5의 UpgradeBranch/UpgradeRank는 이관 때 변환한다.
            public byte UpgradeRankA, UpgradeRankB;
            public long NextProductionTick, ProductionPausedAtTick;
            internal FacilityUpgradeRanks Ranks => new FacilityUpgradeRanks(UpgradeRankA, UpgradeRankB);
        }

        [JsonObject(ItemRequired = Required.Always)]
        private struct CoreData
        {
            public int Id, Amount;
            public Vector2 Position;
            public double Expires;
            [JsonProperty(Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)] public bool? MapSpawn;
        }

        [JsonObject(ItemRequired = Required.Always)]
        private struct AreaData
        {
            public int Id, Reaction, Owner, Source, Element, Target;
            public byte SourceSquad;
            public Vector2 Position;
            public double Expires;
        }

        [JsonObject(ItemRequired = Required.Always)]
        internal sealed class EcologyData
        {
            public float MinBaseDistance;
            public Vector2[] Sites;
            public GroupData[] Groups;
            public ScheduleData[] Schedules;
        }

        [JsonObject(ItemRequired = Required.Always)]
        internal struct GroupData
        {
            public int Element, StarterSite;
            public bool Energy;
            public Vector2 Anchor;
            public SlotData[] Slots;
        }

        [JsonObject(ItemRequired = Required.Always)]
        internal struct SlotData
        {
            [JsonProperty(Required = Required.Default)] public bool? Reserved;
            public int Unit;
            public long ReadyTick;
        }

        [JsonObject(ItemRequired = Required.Always)]
        internal struct ScheduleData
        {
            public int Site, Phase;
            public Vector2 NearPosition, SharedPosition;
            public long Credit, LastTick, NextTick;
            public bool FirstGranted;
        }
    }
}

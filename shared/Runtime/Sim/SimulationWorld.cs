using System;
using System.Diagnostics;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>단일 스레드 월드의 수정 진입점이다. I/O 없이 고정 틱과 명령·관측 경계만 제공한다.</summary>
    public sealed partial class SimulationWorld
    {
        private readonly WorldState state;
        private readonly CombatSystem combat = new CombatSystem();
        private readonly EconomySystem economy = new EconomySystem();
        private readonly RecallSystem recall = new RecallSystem();
        private readonly ConversionContactSystem contact = new ConversionContactSystem();
        private WorldEcology ecology;
        public WorldMetrics Metrics => state.Metrics;
        public WorldMapLayout MapLayout => state.MapLayout;
        public bool HasGhosts => state.GhostCount > 0;
        public bool HasConversionCandidates => state.Candidates.Count > 0;
        public int PlayerCount => state.Players.Count;

        /// <summary>적용이 끝난 틱의 서버 상태를 독립된 복사본으로 보관한다.</summary>
        public WorldCheckpoint CaptureCheckpoint() => WorldCheckpoint.Capture(state, ecology);

        /// <summary>접수 명령과 진행 중인 동작을 포함한 독립된 승계 상태를 만든다.</summary>
        public MigrationWorldState CaptureMigrationState() => MigrationWorldState.Capture(state, ecology);

        /// <summary>로그아웃·환불을 적용하지 않고 저장한 틱의 다음 틱부터 이어 간다.</summary>
        public static SimulationWorld RestoreMigrationState(GameRules rules, MigrationWorldState snapshot,
            bool collectTimings = false, bool cameraVisibility = false)
            => new SimulationWorld(rules, snapshot, collectTimings, cameraVisibility);

        private SimulationWorld(GameRules rules, MigrationWorldState snapshot, bool collectTimings, bool cameraVisibility)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            state = snapshot.Restore(rules, collectTimings);
            state.CameraVisibility |= cameraVisibility;
            var saved = snapshot.World.Ecology;
            ecology = saved == null ? null : new WorldEcology(state, saved.MinBaseDistance, saved);
            ReserveBuffers();
            VisibilitySystem.Refresh(state);
        }

        public static SimulationWorld RestoreCheckpoint(GameRules rules, WorldCheckpoint checkpoint, bool collectTimings = false,
            bool cameraVisibility = false) => new SimulationWorld(rules, checkpoint, collectTimings, cameraVisibility);

        private SimulationWorld(GameRules rules, WorldCheckpoint checkpoint, bool collectTimings, bool cameraVisibility)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (checkpoint == null) throw new ArgumentNullException(nameof(checkpoint));
            state = checkpoint.Restore(rules, collectTimings);
            state.CameraVisibility = cameraVisibility;
            ecology = checkpoint.Ecology == null ? null : new WorldEcology(state, checkpoint.Ecology.MinBaseDistance, checkpoint.Ecology);
            ReserveBuffers();
            foreach (PlayerState player in state.Players) EnterGhost(player, preserveTraining: true);
            VisibilitySystem.Refresh(state);
        }

        public SimulationWorld(GameRules rules, WorldSetup setup, int seed)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (setup == null) throw new ArgumentNullException(nameof(setup));
            if (setup.Players.Count > rules.MaxPlayers) throw new ArgumentException("플레이어 수가 상한을 넘었습니다.", nameof(setup));
            if (setup.Units.Count > Net.Protocol.MaxUnits) throw new ArgumentException("월드 유닛 상한을 넘었습니다.", nameof(setup));
            state = new WorldState(rules, seed, setup.CollectTimings, layoutVersion: setup.MapLayoutVersion) { CameraVisibility = setup.CameraVisibility };
            foreach (PlayerSpawn spawn in setup.Players)
            {
                if (spawn == null || spawn.Id < 0 || state.PlayerById.ContainsKey(spawn.Id) || spawn.Cores < 0) throw new ArgumentException("플레이어 ID 또는 자원이 잘못됐습니다.", nameof(setup));
                ValidatePosition(rules, spawn.BasePosition); ValidatePosition(rules, spawn.LegionPosition);
                int element = rules.ElementIndex(spawn.MainElement);
                if (!rules.StartingElements.Contains(element)) throw new ArgumentException("시작 원소는 허용된 자연 원소여야 합니다.", nameof(setup));
                var player = new PlayerState
                {
                    Id = spawn.Id, Nickname = spawn.Nickname, ColorId = ChooseColor(spawn.ColorId), Slot = state.Players.Count, MainElement = element, BaseLevel = spawn.BaseLevel,
                Roster = 1UL << element,
                    Vision = new VisionGrid(rules.MapSize, rules.CellSize),
                    BasePosition = spawn.BasePosition, LegionPosition = spawn.LegionPosition, Cores = spawn.Cores,
                    SettlementRegionId = SettlementAt(spawn.BasePosition).RegionId,
                    JourneyTotal = new JourneyTotals(0, 0, 0, spawn.Cores, 0, 0, 0),
                    PopulationCap = rules.PopulationCap(spawn.BaseLevel)
                };
                if (player.ColorId < 0) throw new ArgumentException("소유 색이 중복되거나 부족합니다.", nameof(setup));
                state.Players.Add(player); state.PlayerById.Add(player.Id, player);
                state.AddBuilding(player, BuildingKind.Base, player.BasePosition);
                if (spawn.NatureForge) AddForge(state, player, rules.NatureForgeRadius, 1);
                if (spawn.EnergyForge) AddForge(state, player, rules.EnergyForgeRadius, -1);
            }
            state.Players.Sort((left, right) => left.Id.CompareTo(right.Id));
            foreach (PlayerState player in state.Players)
            {
                if (!RecallSystem.TryCreateLayout(state, player.BasePosition, out Vector2[] slots))
                    throw new ArgumentException("본진의 귀환 구역을 확보할 수 없습니다.", nameof(setup));
                player.RecallArrivalSlots = Array.AsReadOnly(slots);
            }
            foreach (UnitSpawn spawn in setup.Units)
            {
                if (spawn == null || spawn.OwnerId < -1 || spawn.OwnerId >= 0 && !state.PlayerById.ContainsKey(spawn.OwnerId) || spawn.OwnerId < 0 && spawn.Garrison) throw new ArgumentException("유닛 소유자가 잘못됐습니다.", nameof(setup));
                ValidatePosition(rules, spawn.Position);
                int element = rules.ElementIndex(spawn.Element);
                if (spawn.Health.HasValue && (!Finite(spawn.Health.Value) || spawn.Health.Value <= 0 || spawn.Health.Value > rules.Elements[element].Hp)) throw new ArgumentException("초기 체력이 잘못됐습니다.", nameof(setup));
                state.AddUnit(spawn.OwnerId, element, spawn.Position, spawn.Converted, spawn.Garrison, spawn.Health);
            }
            foreach (PlayerState player in state.Players)
                if (player.Population > player.PopulationCap) throw new ArgumentException("초기 인구가 상한을 넘었습니다.", nameof(setup));
            foreach (PlayerState player in state.Players) SquadSystem.InitializeCenters(state, player);
            foreach (PlayerState player in state.Players) CaptainSystem.InitializeCaptains(state, player);
            foreach (CoreSpawn core in setup.Cores)
            {
                ValidatePosition(rules, core.Position);
                if (core.Amount <= 0) throw new ArgumentException("핵 수량은 양수여야 합니다.", nameof(setup));
                state.Cores.Add(new CoreState { Id = state.NextId++, Position = core.Position, Amount = core.Amount, Expires = rules.CoreLifetime });
            }
            ReserveBuffers();
            VisibilitySystem.Refresh(state);
        }

        /// <summary>수량·위치 결과가 없는 명령을 접수한다. 자원 검증과 실행 결과는 다음 틱의 이벤트로 확인한다.</summary>
        public CommandAdmission TryEnqueue(int playerId, SimCommand command)
        {
            if (!state.PlayerById.TryGetValue(playerId, out PlayerState player) || player.GhostEndTick != 0) return CommandAdmission.UnknownPlayer;
            if (command.Sequence == 0 || command.Kind < CommandKind.MoveDir || command.Kind > CommandKind.Formation || !SquadSystem.ValidIntent(state, command) ||
                command.Kind == CommandKind.MoveDir && (!Finite(command.Direction.X) || !Finite(command.Direction.Y)) ||
                command.Kind == CommandKind.Build && !ConstructionSystem.ValidIntent(state.Rules, command) ||
                command.Kind == CommandKind.UpgradeFacility && !ConstructionSystem.ValidUpgradeIntent(command) ||
                (command.Kind is CommandKind.Evacuate or CommandKind.CancelEvacuation) && !EvacuationSystem.ValidIntent(state, command) ||
                command.Kind == CommandKind.Demolish && !ConstructionSystem.ValidDemolitionIntent(command) ||
                command.Kind == CommandKind.Train && (!state.Rules.TryElementIndex(command.Element, out _) || !TrainingForgeChoice.ValidTarget(command.BuildingId)) ||
                command.Kind == CommandKind.CancelTraining && command.TrainingOrderId == 0 ||
                command.Kind == CommandKind.Split && !SplitSystem.ValidIntent(state, command) ||
                command.Kind == CommandKind.Formation && !FormationPlanner.ValidIntent(command))
                return CommandAdmission.InvalidInput;
            if (command.Sequence <= player.LastSequence) return CommandAdmission.StaleSequence;
            long window = state.Tick / state.Rules.TickRate;
            if (player.RateWindow != window)
            {
                player.RateWindow = window;
                player.CommandsInWindow = player.MovementCommandsInWindow = 0;
            }
            // 매 틱 보내는 이동 입력이 전송·양성 같은 단발 명령의 한도를 소진하지 않게 한다.
            bool movement = command.Kind == CommandKind.MoveDir || command.Kind == CommandKind.MoveTo;
            ref int commandsInWindow = ref (movement ? ref player.MovementCommandsInWindow : ref player.CommandsInWindow);
            if (commandsInWindow >= state.Rules.CommandRateLimit) return CommandAdmission.RateLimited;
            if (state.Commands.Count >= (long)state.Rules.MaxPlayers * state.Rules.CommandRateLimit) return CommandAdmission.QueueFull;
            commandsInWindow++; player.LastSequence = command.Sequence;
            state.Commands.Add(new QueuedCommand(playerId, command));
            return CommandAdmission.Accepted;
        }

        /// <summary>JSON의 tickRate에 따른 한 틱이다. 호출자는 같은 월드를 여러 스레드에서 동시에 사용하지 않는다.</summary>
        public void Step()
        {
            state.Events.Clear(); state.Tick++;
            long start = Timestamp();
            ConstructionSystem.CompleteDueBuildings(state);
            ApplyCommands(); CaptainSystem.Maintain(state); MarkStage(0, ref start);
            MovementSystem.MoveLegions(state); CaptainSystem.PinCaptains(state); MarkStage(1, ref start);
            MovementSystem.MoveUnits(state); MarkStage(2, ref start);
            state.Grid.Rebuild(state.Units);
            long auraStart = Timestamp(); combat.Prepare(state);
            long searchStart = Timestamp(); state.Metrics.PrepareAuraTicks = searchStart - auraStart;
            combat.SelectTargets(state); state.Metrics.SelectTargetTicks = Timestamp() - searchStart;
            MarkStage(3, ref start);
            combat.Run(state); MarkStage(4, ref start);
            economy.ResolveDeaths(state); PlayerLifecycle.Resolve(state, economy); MarkStage(5, ref start);
            EvacuationSystem.CompleteDue(state);
            recall.CompleteDue(state);
            ConversionRecoverySystem.Tick(state);
            ecology?.ReserveVacancies();
            TrainingSystem.Tick(state); ecology?.Tick(state);
            // 사망·양성·전향 뒤 대장 붕괴(전향 가능화)와 새 대장 승격을 확정한다.
            CaptainSystem.Maintain(state);
            MovementSystem.ResolveGuardCenters(state); CaptainSystem.PinCaptains(state);
            state.Grid.Rebuild(state.Units);
            if (contact.Tick(state))
            {
                CaptainSystem.Maintain(state);
                state.Grid.Rebuild(state.Units);
            }
            economy.TickCores(state); EconomySystem.ProduceCores(state); MarkStage(6, ref start);
            // 핵 획득과 생산은 유닛의 위치나 목록을 바꾸지 않는다.
            VisibilitySystem.RefreshFromCurrentGrid(state); MarkStage(7, ref start);
        }

        public WorldView GetView(int playerId) => TryGetView(playerId, out WorldView view) ? view : throw new ArgumentException("없는 플레이어입니다.", nameof(playerId));

        public bool TryGetView(int playerId, out WorldView view)
        {
            bool found = state.PlayerById.TryGetValue(playerId, out PlayerState player);
            view = found ? player.View : null;
            return found;
        }

        /// <summary>네트워크 월드의 중립·자원 배치를 한 번만 초기화한다.</summary>
        public void EnableEcology(float minBaseDistance, bool legacyPlacement = false)
        {
            if (ecology != null) throw new InvalidOperationException("월드 생태가 이미 초기화됐습니다.");
            StatefulRandomState random = state.Random.CaptureState();
            try { ecology = new WorldEcology(state, minBaseDistance, legacyPlacement: legacyPlacement); }
            catch { state.Random.RestoreState(random); throw; }
            state.ProtectionEnabled = true;
            ReserveBuffers();
            VisibilitySystem.Refresh(state);
        }

        public bool TryChooseSpawn(out Vector2 basePosition, out Vector2 legionPosition)
        {
            basePosition = legionPosition = default;
            return ecology != null && ecology.TryChooseSpawn(out basePosition, out legionPosition);
        }

        public bool TryGetSettlementOptions(out SettlementSite inner, out SettlementSite outer, Predicate<int> allowRegion = null)
        {
            inner = outer = default;
            return ecology != null && ecology.TryGetSettlementOptions(out inner, out outer, allowRegion);
        }

        public bool TryGetSettlementSpawn(int siteId, out Vector2 basePosition, out Vector2 legionPosition)
        {
            basePosition = legionPosition = default;
            if (ecology == null || !ecology.TryGetSettlement(siteId, out SettlementSite site)) return false;
            basePosition = site.Position;
            legionPosition = site.LegionPosition;
            return true;
        }

        private SettlementSite SettlementAt(Vector2 position)
        {
            if (state.MapLayout != null)
                foreach (SettlementSite site in state.MapLayout.SettlementSites)
                    if (site.Position == position) return site;
            return default;
        }

        /// <summary>고정 시작 지점에서 기존 플레이어와 적 유닛이 충분히 떨어져 있는지 확인한다.</summary>
        public bool IsSafePlayerSpawn(Vector2 basePosition, Vector2 legionPosition, float minBaseDistance) =>
            WorldEcology.IsSafePlayerSpawn(state, basePosition, legionPosition, minBaseDistance);

        /// <summary>서버가 검증한 신규 세션을 현재 월드에 추가한다. 기존 틱·유닛·시야 슬롯은 유지한다.</summary>
        public bool TryAddPlayer(PlayerSpawn spawn)
        {
            if (spawn == null) throw new ArgumentNullException(nameof(spawn));
            if (state.Players.Count >= state.Rules.MaxPlayers || spawn.Id < 0 || state.PlayerById.ContainsKey(spawn.Id)) return false;
            foreach (ConversionCandidateState candidate in state.Candidates)
                if (candidate.SecureOwner == spawn.Id || candidate.PreviousOwner == spawn.Id) return false;
            ValidatePosition(state.Rules, spawn.BasePosition); ValidatePosition(state.Rules, spawn.LegionPosition);
            SettlementSite settlement = SettlementAt(spawn.BasePosition);
            int settlementRegion = settlement.RegionId;
            if (ecology != null && (state.MapLayout == null ? !ecology.TryGetLegacySettlement(spawn.BasePosition, out settlementRegion) :
                !ecology.TryGetSettlement(settlement.Id, out _) || settlement.LegionPosition != spawn.LegionPosition)) return false;
            int element = state.Rules.ElementIndex(spawn.MainElement);
            int cap = state.Rules.PopulationCap(spawn.BaseLevel);
            if (!state.Rules.StartingElements.Contains(element) || spawn.Cores < 0 || cap < state.Rules.StartUnitCount) return false;
            int newBuildings = 1 + (spawn.NatureForge ? 1 : 0) + (spawn.EnergyForge ? 1 : 0);
            if (state.Buildings.Count + newBuildings > Net.GameplayCodec.MaxBuildings) return false;
            int colorId = ChooseColor(spawn.ColorId);
            if (colorId < 0) return false;
            if (RecallSystem.Reserved(state, spawn.BasePosition, state.Rules.BaseRadius) ||
                spawn.NatureForge && RecallSystem.Reserved(state, RecallSystem.ForgePosition(state, spawn, state.Rules.NatureForgeRadius, 1), state.Rules.NatureForgeRadius) ||
                spawn.EnergyForge && RecallSystem.Reserved(state, RecallSystem.ForgePosition(state, spawn, state.Rules.EnergyForgeRadius, -1), state.Rules.EnergyForgeRadius) ||
                !RecallSystem.TryCreateLayout(state, spawn.BasePosition, out Vector2[] slots, spawn)) return false;
            if (!state.TryReserveUnitSlots(state.Rules.StartUnitCount)) return false;
            ulong occupied = 0;
            foreach (PlayerState existing in state.Players) occupied |= 1UL << existing.Slot;
            int slot = 0;
            while ((occupied & (1UL << slot)) != 0) slot++;
            var player = new PlayerState
            {
                Id = spawn.Id, Nickname = spawn.Nickname, ColorId = colorId, Slot = slot, MainElement = element, BaseLevel = spawn.BaseLevel,
                Roster = 1UL << element,
                Vision = new VisionGrid(state.Rules.MapSize, state.Rules.CellSize),
                BasePosition = spawn.BasePosition, LegionPosition = spawn.LegionPosition, Cores = spawn.Cores,
                SettlementRegionId = settlementRegion,
                JourneyTotal = new JourneyTotals(0, 0, 0, spawn.Cores, 0, 0, 0),
                PopulationCap = cap,
                RecallArrivalSlots = Array.AsReadOnly(slots),
                ProtectionEndTick = state.ProtectionEnabled ? state.Tick + (long)Math.Ceiling(state.Rules.SpawnProtectionSeconds * state.Rules.TickRate) : 0
            };
            // 새 참가자는 같은 슬롯에 있던 이전 참가자의 관측을 물려받지 않는다.
            state.PreviousObservationSlots &= ~(1UL << slot);
            state.Players.Add(player); state.Players.Sort((left, right) => left.Id.CompareTo(right.Id));
            state.PlayerById.Add(player.Id, player);
            state.AddBuilding(player, BuildingKind.Base, player.BasePosition, freeOrigin: true);
            if (spawn.NatureForge) AddForge(state, player, state.Rules.NatureForgeRadius, 1);
            if (spawn.EnergyForge) AddForge(state, player, state.Rules.EnergyForgeRadius, -1);
            for (int index = 0; index < state.Rules.StartFieldUnitCount; index++)
            {
                var offset = new Vector2((index - (state.Rules.StartFieldUnitCount - 1) * 0.5f) * state.Rules.SlotSpacing, 0);
                state.AddUnit(player.Id, element, Vector2.Clamp(player.LegionPosition + offset, Vector2.Zero, new Vector2(state.Rules.MapSize)),
                    consumeReservation: true, freeOrigin: true);
            }
            for (int index = 0; index < state.Rules.StartGarrisonUnitCount; index++)
                state.AddUnit(player.Id, element, slots[index], garrison: true, consumeReservation: true, freeOrigin: true);
            SquadSystem.InitializeCenters(state, player);
            CaptainSystem.InitializeCaptains(state, player);
            ReserveBuffers(); VisibilitySystem.Refresh(state);
            return true;
        }

        /// <summary>싱글플레이 개발자 치트. 멀티플레이 명령 경로(SimCommand·패킷)에는 연결하지 않고 인프로세스 세션만 호출한다.</summary>
        public bool TryCheatAddCores(int playerId, int amount)
        {
            if (amount <= 0 || !state.PlayerById.TryGetValue(playerId, out PlayerState player) || player.GhostEndTick != 0) return false;
            player.GainCores(amount);
            return true;
        }

        /// <summary>
        /// 싱글플레이 개발자 치트. 인구 상한·해금·양성소 조건은 무시하고 원소 종류별 1기씩 1분대 위치에 즉시 소환한다.
        /// 월드 전체 유닛 상한은 지켜서 가능한 만큼만 생성한다.
        /// </summary>
        public bool TryCheatSpawnAllElementsToSquad1(int playerId, out int spawnedCount)
        {
            spawnedCount = 0;
            if (!state.PlayerById.TryGetValue(playerId, out PlayerState player) || player.GhostEndTick != 0) return false;
            Vector2 center = player.Squads[0].Position;
            Vector2 mapMax = new Vector2(state.Rules.MapSize);
            float spacing = state.Rules.SlotSpacing;
            const int columns = 4;
            // 인구 상한은 무시하지만 복제 형식이 허용하는 플레이어당 최대 인구(MaxPopulation)와 월드 유닛 상한은 지킨다.
            for (int element = 0; element < state.Rules.Elements.Count && state.AvailableUnitSlots > 0 && player.Population < state.Rules.MaxPopulation; element++)
            {
                var offset = new Vector2(element % columns - (columns - 1) * 0.5f, element / columns - 1.5f) * spacing;
                UnitState unit = state.AddUnit(playerId, element, Vector2.Clamp(center + offset, Vector2.Zero, mapMax));
                unit.SquadId = 1; unit.Garrison = false; unit.IsReinforcing = false; unit.DestinationSquadId = 0;
                spawnedCount++;
            }
            player.FormationDirty = true;
            player.Squads[0].FormationDirty = true;
            VisibilitySystem.Refresh(state);
            return true;
        }

        /// <summary>유령이 쓰는 색도 유지하며 새 플레이어에게 배정할 수 있는지 확인한다.</summary>
        public bool IsColorAvailable(int colorId) => PlayerPalette.IsValid(colorId) && ChooseColor(colorId) == colorId;

        private int ChooseColor(int requested)
        {
            int used = 0;
            foreach (PlayerState player in state.Players) used |= 1 << player.ColorId;
            if (requested != -1) return PlayerPalette.IsValid(requested) && (used & (1 << requested)) == 0 ? requested : -1;
            for (int color = 0; color < PlayerPalette.Count; color++)
                if ((used & (1 << color)) == 0) return color;
            return -1;
        }

        /// <summary>접속 종료 시 대기·유지 중인 이동을 끊는다. 군단·본진·자원은 월드에 보존한다.</summary>
        public void StopPlayer(int playerId)
        {
            if (!state.PlayerById.TryGetValue(playerId, out PlayerState player)) return;
            RecallSystem.Cancel(state, player);
            EvacuationSystem.Cancel(state, player);
            state.Commands.RemoveAll(command => command.Player == playerId);
            foreach (SquadState squad in player.Squads) { squad.Direction = Vector2.Zero; squad.Order = SquadOrderKind.Hold; squad.FollowFormation = false; squad.Waypoints.Clear(); } player.RallyThroughUnitId = 0;
            VisibilitySystem.Refresh(state);
        }

        /// <summary>시연 시나리오처럼 모든 원소의 양성을 보여 줘야 하는 서버 경로에서 양성 목록을 전부 연다.</summary>
        internal void GrantFullRoster(int playerId)
        {
            if (!state.PlayerById.TryGetValue(playerId, out PlayerState player)) return;
            player.Roster = state.Rules.Elements.Count >= 64 ? ulong.MaxValue : (1UL << state.Rules.Elements.Count) - 1;
        }

        /// <summary>유령은 기존 자리에서 방어하고 설정된 월드 틱까지 자리를 점유한다.</summary>
        public bool BeginGhost(int playerId)
        {
            if (!state.PlayerById.TryGetValue(playerId, out PlayerState player) || player.GhostEndTick != 0) return false;
            EnterGhost(player);
            VisibilitySystem.Refresh(state);
            return true;
        }

        private void EnterGhost(PlayerState player, bool preserveTraining = false)
        {
            RecallSystem.Cancel(state, player);
            EvacuationSystem.Cancel(state, player);
            if (player.GhostEndTick != 0) return;
            player.GhostEndTick = Math.Max(1L, state.Tick + state.Rules.GhostDecayTicks);
            player.ProtectionEndTick = 0;
            state.GhostCount++;
            if (preserveTraining) TrainingSystem.Pause(state, player);
            else TrainingSystem.Cancel(state, player);
            ConstructionSystem.CancelPendingBuildings(state, player);
            EconomySystem.PauseProduction(state, player);
            foreach (UnitState unit in state.Units)
                if (unit.OwnerId == player.Id)
                {
                    unit.Ghost = true;
                    unit.Home = unit.Position;
                }
            state.Commands.RemoveAll(command => command.Player == player.Id);
            foreach (SquadState squad in player.Squads) { squad.Direction = Vector2.Zero; squad.Order = SquadOrderKind.Hold; squad.FollowFormation = false; squad.Waypoints.Clear(); }
            player.RallyThroughUnitId = 0;
        }

        /// <summary>계정 확인을 마친 서버가 만료 전 유령의 새 명령 세션을 시작한다.</summary>
        public bool TryResumeGhost(int playerId)
        {
            if (!state.PlayerById.TryGetValue(playerId, out PlayerState player) || player.BaseDestroyed ||
                player.GhostEndTick <= state.Tick) return false;
            player.GhostEndTick = 0;
            TrainingSystem.Resume(state, player);
            EconomySystem.ResumeProduction(state, player);
            player.LastSequence = 0;
            foreach (SquadState squad in player.Squads) squad.AppliedSequence = 0;
            player.RateWindow = -1;
            player.CommandsInWindow = player.MovementCommandsInWindow = 0;
            player.FormationDirty = true;
            state.GhostCount--;
            foreach (UnitState unit in state.Units)
                if (unit.OwnerId == playerId) unit.Ghost = false;
            VisibilitySystem.Refresh(state);
            return true;
        }

        private void ApplyCommands()
        {
            foreach (QueuedCommand queued in state.Commands)
            {
                PlayerState player = state.PlayerById[queued.Player];
                SimCommand command = queued.Command;
                if (command.Kind == CommandKind.AcknowledgeJourney)
                {
                    player.JourneyAcknowledged = player.JourneyTotal;
                    state.Events.Add(new SimEvent(SimEventKind.CommandApplied, player.Id, 0, 0, player.BasePosition,
                        detail: (int)command.Kind, sequence: command.Sequence));
                    continue;
                }
                if (command.Kind == CommandKind.MoveDir || command.Kind == CommandKind.MoveTo || command.Kind == CommandKind.Transfer ||
                    command.Kind == CommandKind.QuickTransfer || command.Kind == CommandKind.Rally || command.Kind == CommandKind.Focus)
                {
                    CommandFailure failure = SquadSystem.Apply(state, player, command, out int dispatched);
                    if (failure != CommandFailure.None) Reject(player, command, failure);
                    else if (command.Kind == CommandKind.QuickTransfer)
                        state.Events.Add(new SimEvent(SimEventKind.CommandApplied, player.Id, 0, 0, player.BasePosition,
                            amount: dispatched, detail: (int)command.Kind, sequence: command.Sequence));
                }
                else
                {
                    CommandFailure failure = command.Kind switch
                    {
                        CommandKind.Build => ConstructionSystem.Build(state, player, command),
                        CommandKind.UpgradeBase => ConstructionSystem.Upgrade(state, player),
                        CommandKind.UpgradeFacility => ConstructionSystem.UpgradeFacility(state, player, command),
                        CommandKind.Demolish => ConstructionSystem.Demolish(state, player, command),
                        CommandKind.CancelTraining => TrainingSystem.CancelWaiting(state, player, command.TrainingOrderId),
                        CommandKind.Recall => RecallSystem.Start(state, player, command),
                        CommandKind.Evacuate => EvacuationSystem.Start(state, player, command),
                        CommandKind.CancelEvacuation => EvacuationSystem.CancelRequestedCast(player),
                        CommandKind.Split => SplitSystem.Apply(state, player, command),
                        CommandKind.Formation => FormationPlanner.Apply(player, command),
                        _ => TrainingSystem.Start(state, player, state.Rules.ElementIndex(command.Element), command.Count, command.TargetSquad, command.BuildingId)
                    };
                    if (failure != CommandFailure.None) Reject(player, command, failure);
                    else if (command.Kind != CommandKind.Train)
                        state.Events.Add(new SimEvent(SimEventKind.CommandApplied, player.Id, 0, 0, player.BasePosition,
                            detail: (int)command.Kind, sequence: command.Sequence));
                }
            }
            state.Commands.Clear();
        }
        private void Reject(PlayerState player, SimCommand command, CommandFailure failure) => state.Events.Add(new SimEvent(SimEventKind.CommandRejected, player.Id, 0, 0, player.LegionPosition, detail: (int)failure, sequence: command.Sequence));
        private void ReserveBuffers()
        {
            int count = state.Units.Count;
            int commands = checked(state.Players.Count * state.Rules.CommandRateLimit);
            int events = checked(count * 4 + commands);
            // 동적 접속에서는 이전 관측·전투 임시 목록이 남아 있으므로 예약 용량을 축소하지 않는다.
            state.Query.Capacity = Math.Max(state.Query.Capacity, count);
            state.Events.Capacity = Math.Max(state.Events.Capacity, events);
            state.Commands.Capacity = Math.Max(state.Commands.Capacity, commands);
            state.Cores.Capacity = Math.Max(state.Cores.Capacity, count);
            state.PreviousObservedUnits.EnsureCapacity(count);
            state.PreviousObservedBuildings.EnsureCapacity(state.Buildings.Count);
            int candidateCapacity = Math.Max(count, state.Candidates.Count);
            state.Candidates.Capacity = Math.Max(state.Candidates.Capacity, candidateCapacity);
            combat.Reserve(count); economy.Reserve(count); contact.Reserve(count);
            recall.Reserve(state.Rules.MaxPopulation);
            foreach (PlayerState player in state.Players)
            {
                player.Legion.Capacity = Math.Max(player.Legion.Capacity, player.PopulationCap);
                player.OwnedUnits.Capacity = Math.Max(player.OwnedUnits.Capacity, player.PopulationCap);
                player.VisionSources.Capacity = Math.Max(player.VisionSources.Capacity, player.PopulationCap + state.Buildings.Count);
                player.View.OwnerColorBuffer.Capacity = Math.Max(player.View.OwnerColorBuffer.Capacity, state.Rules.MaxPlayers);
                player.View.UnitBuffer.Capacity = Math.Max(player.View.UnitBuffer.Capacity, count);
                player.View.CoreBuffer.Capacity = Math.Max(player.View.CoreBuffer.Capacity, count);
                player.View.EventBuffer.Capacity = Math.Max(player.View.EventBuffer.Capacity, events);
                player.View.BuildingBuffer.Capacity = Math.Max(player.View.BuildingBuffer.Capacity, state.Buildings.Count);
                player.View.AreaBuffer.Capacity = Math.Max(player.View.AreaBuffer.Capacity, count);
                player.View.CandidateBuffer.Capacity = Math.Max(player.View.CandidateBuffer.Capacity, candidateCapacity);
            }
        }
        private long Timestamp() => state.CollectTimings ? Stopwatch.GetTimestamp() : 0;
        private void MarkStage(int stage, ref long start)
        {
            if (!state.CollectTimings) return;
            long now = Stopwatch.GetTimestamp(); state.Metrics.StageBuffer[stage] = now - start; start = now;
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static void ValidatePosition(GameRules rules, Vector2 position)
        {
            if (!Finite(position.X) || !Finite(position.Y) || position.X < 0 || position.Y < 0 || position.X > rules.MapSize || position.Y > rules.MapSize) throw new ArgumentException("좌표는 월드 안의 유한한 값이어야 합니다.");
        }
        private static void AddForge(WorldState world, PlayerState player, float radius, int side)
        {
            Vector2 position = Vector2.Clamp(player.BasePosition + new Vector2(side * (world.Rules.BaseRadius + radius + world.Rules.SlotSpacing), 0), Vector2.Zero, new Vector2(world.Rules.MapSize));
            world.AddBuilding(player, side > 0 ? BuildingKind.NatureForge : BuildingKind.EnergyForge, position);
        }
    }
}

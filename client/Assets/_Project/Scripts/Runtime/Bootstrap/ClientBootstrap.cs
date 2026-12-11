using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using ElementalLegion.Client.Camera;
using ElementalLegion.Client.Input;
using ElementalLegion.Client.Legion;
using ElementalLegion.Client.UI;
using ElementalLegion.Client.FogOfWar;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using ElementalLegion.Shared.Sim;

namespace ElementalLegion.Client.Bootstrap
{
    /// <summary>클라이언트 세션·입력·표현의 수명을 한곳에서 연결한다. 서버 게임 판정은 실행하지 않는다.</summary>
    public sealed partial class ClientBootstrap : MonoBehaviour
    {
        private const int MaxPendingQuickTransfers = 64;

        [Header("필수 참조")]
        [SerializeField, Tooltip("shared 패키지의 gamedata.json 원본입니다.")] private TextAsset gameData;
        [SerializeField, Tooltip("기존 Input Actions를 사용하는 입력 컴포넌트입니다.")] private LegionInput input;
        [SerializeField, Tooltip("관측 유닛 표시 컴포넌트입니다.")] private LegionPresentation presentation;
        [SerializeField, Tooltip("내 군단을 따라갈 카메라입니다.")] private LegionCamera legionCamera;
        [SerializeField, Tooltip("전장 지형을 가리지 않도록 비활성화할 카메라 연무입니다.")] private FogPresentation fog;
        [SerializeField,Tooltip("전투·경제·양성·집결 HUD입니다.")] private CombatHud hud;
        [SerializeField,Tooltip("확정 전투 표현입니다.")] private ElementalVisuals visuals;
        [SerializeField,Tooltip("UI 효과음입니다.")] private CombatAudio audioPool;
        [SerializeField,Tooltip("단독 Play에서 관측소 메뉴에 사용할 글꼴입니다.")] private Font menuFont;
        [SerializeField,Tooltip("단독 Play의 음량 확인에 사용할 효과음입니다.")] private AudioClip menuPreview;
        [SerializeField, Tooltip("전장과 미니맵의 상황별 커서 그림입니다.")] private CombatCursorStyle combatCursor;
        [SerializeField, Min(1), Tooltip("메시지를 받은 뒤 채팅 기록을 표시할 시간(초)입니다.")] private float chatVisibleSeconds = 6;
        [SerializeField, Range(0, 1), Tooltip("전장 채팅 배경의 불투명도입니다.")] private float chatBackgroundAlpha = 0.5f;
        private GameRules rules;
        private WorldMapLayout mapLayout;
        private NetworkSettings settings;
        private ClientConnection connection;
        private MovementPrediction prediction;
        private SnapshotTimeline timeline;
        private readonly BuildingMemory buildingMemory = new BuildingMemory();
        private SquadControlState squadControl = new SquadControlState();
        private readonly List<RaycastResult> pointerHits = new List<RaycastResult>(16);
        private PointerEventData pointerEvent;
        private EventSystem pointerSystem;
        private CombatCursorIcon appliedCursor;
        private readonly LegionPose?[] squadPoses = new LegionPose?[4];
        private bool baseFocus;
        private FormationMode preferredFormation;
        // 진형 전환 키로 바꾼 방식을 저장할 이 PC의 설정이다. 설정 화면을 거치지 않는다.
        private ClientPreferences formationPreferences;
        private FormationMode? sentFormation;
        private ulong sequence;
        private double accumulator, serverReceipt, latestServerTick;
        private ConnectionState displayedState;
        private string displayedDetail = string.Empty;
        private int localPreviewPort;
        private bool ready;
        private bool previousBackground;
        private ClientFlow flow;
        private FieldChat chat;
        private DeveloperCheatPanel cheats;
        private TutorialGuide tutorialGuide;
        private bool managedSession, inputBlocked, chatBlocking, defeated, victorious, migrationRebase;
        private int rallyingCount, waitingGarrisonCount;
        private long garrisonArrivals;
        private ulong pendingRally;
        private ulong pendingConstruction;
        private bool pendingDemolition;
        private ulong recallCommand;
        private ulong evacuationCommand, evacuationCancelCommand;
        private readonly List<(ulong Sequence, byte From, byte To)> pendingQuickTransfers = new(MaxPendingQuickTransfers);
        private ulong latestQuickTransfer;
        private long pendingJourneyId;
        private double constructionTimeout;
        private double rallyTimeout, rallyNoticeUntil;
        private string rallyNotice;
        internal bool Ready => ready;
        internal bool BattlefieldAudioEnabled => audioPool != null && audioPool.LegacySoundsEnabled;
        internal ConnectionState State => displayedState;
        internal bool CanShowDashboard => State == ConnectionState.Connected && connection?.IsMigrating == false && !OpeningHidesBattlefieldUi;
        internal Vector4 DashboardHudInsets => hud.DashboardHudInsets;
        internal ObservatoryUi TacticalDashboardSkin => hud.TacticalDashboardSkin;
        internal string ConnectionDetail => displayedDetail;
        internal GameplayFrame CurrentGameplay => connection?.Gameplay.State;
        internal bool Defeated => defeated;
        internal bool Victorious => victorious;
        internal int LastObservedMainElement { get; private set; } = -1;
        internal byte SelectedSquads => squadControl.SelectedMask;
        internal SolarFlareWindowEffect FlarePrefab => hud.FlarePrefab;
        internal RectTransform FlareLayer => hud.FlareLayer;
        internal Vector2 DashboardScreenCenter => hud.DashboardScreenCenter;
        internal JourneyResultView FinalJourney { get; private set; }
        private bool GameplayInputBlocked => inputBlocked || chat?.Composing == true || connection?.IsMigrating == true || OpeningInProgress;
        private bool AcceptsGameplayInput(bool focused) => focused && !GameplayInputBlocked;

        private void OnEnable()
        {
            try
            {
                if (gameData == null || input == null || presentation == null || legionCamera == null || fog == null || hud==null || visuals==null || audioPool==null) throw new InvalidOperationException("ClientBootstrap 필수 참조가 없습니다.");
                if (battlefieldExplorationMusic == null || battlefieldCombatMusic == null)
                    Debug.LogError("ClientBootstrap의 전장 일반·전투 BGM 참조를 확인하세요.", this);
                var document = new GameDataDocument(gameData.text);
                previousBackground = Application.runInBackground; Application.runInBackground = true;
                rules = new GameRules(document); settings = new NetworkSettings(document);
                fog.enabled = false;
                input.Initialize(); presentation.ValidateReferences(); presentation.ConfigureGround(rules.MapSize);
                visuals.SetBuildingMemory(buildingMemory);
                hud.PlayUiCue = PlayBattleUiCue;
                hud.Configure(document,rules);hud.TrainRequested+=Train;
                hud.TrainingCancelRequested += CancelTraining;
                hud.SquadSelected += HandleSquadButton;
                hud.RecallRequested += Recall;
                hud.EvacuationRequested += Evacuate;
                hud.BuildRequested += Build;
                hud.UpgradeRequested += Upgrade;
                hud.FacilityUpgradeRequested += UpgradeFacility;
                hud.FacilityDemolishRequested += DemolishFacility;
                hud.MapFocusRequested += InspectMap;
                hud.MapMovePointerChanged += OnMapMovePointer;
                hud.CameraCenterRequested += CenterCamera;
                hud.BaseFocusRequested += FocusBase;
                ready = true;
            }
            catch (Exception exception) { Debug.LogException(exception, this); enabled = false; }
        }

        private void Start()
        {
            if (ready && flow == null && !SceneManager.GetSceneByName("Bootstrap").isLoaded && menuFont != null)
            {
                ClientFlow.AttachStandalone(this, gameData, menuFont, menuPreview, input.Controls, audioPool.Catalog);
                // Legion.unity를 단독 Play하면 서버 없이 바로 싱글플레이 전장에서 조작과 F1 치트를 확인한다.
                if (flow != null && gameObject.scene.name == "Legion") StartStandaloneSingleplayer();
            }
        }

        internal void AttachFlow(ClientFlow navigation, ObservatoryUi ui, bool managedSession)
        {
            flow = navigation;
            this.managedSession = managedSession;
            hud.BuildObservatory(ui, connection?.WorldRules ?? rules, visuals);
            hud.Map?.SetBuildingMemory(buildingMemory);
            hud.SetBattlefieldLayout(mapLayout);
            chat = new FieldChat(transform, ui, settings, chatVisibleSeconds, chatBackgroundAlpha,
                () => PlayBattleUiCue("chat_message_received"));
            if (connection != null) chat.Attach(connection);
            cheats = new DeveloperCheatPanel(transform, ui);
            cheats.Bind(connection);
            tutorialGuide = new TutorialGuide(transform, ui, hud);
            tutorialGuide.Bind(connection, input.Controls);
            ui.ApplyMotion(hud.transform);
            hud.DashboardRequested += flow.OpenDashboard;
        }

        internal void ApplyPreferences(ClientPreferences preferences, ControlBindings controls)
        {
            input.Apply(controls);
            formationPreferences = preferences;
            preferredFormation = preferences.Formation;
            preferences.ApplyAudio(audioPool);
            ApplyBattleMusicPreferences(preferences);
            hud.ApplyPreferences(controls, preferences.Display.UiPercent);
            chat?.Scale(preferences.Display.UiPercent);
            cheats?.Scale(preferences.Display.UiPercent);
            tutorialGuide?.ApplyPreferences(controls, preferences.Display.UiPercent);
        }

        /// <summary>서버가 볼 수 없는 표현 조작을 튜토리얼에 알린다. 튜토리얼이 아니면 아무 일도 하지 않는다.</summary>
        internal void ReportTutorial(TutorialObjective objective)
        {
            if (connection?.IsTutorial == true) connection.ReportTutorialAction(objective);
        }

        internal void SetInputBlocked(bool value)
        {
            inputBlocked = value;
            if (value) CancelInputGestures();
            hud.BlockInput(!Application.isFocused || GameplayInputBlocked);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!ready) return;
            if (!focused) CancelInputGestures();
            hud.BlockInput(!focused || GameplayInputBlocked);
        }

        private void CancelInputGestures()
        {
            squadControl.CancelPoint();
            input?.ResetSquadShortcut();
            hud?.SetQuickTransferSource(0);
            ApplyCombatCursor(CombatCursorIcon.System);
        }

        private void ApplyCombatCursor(CombatCursorIcon icon)
        {
            if (combatCursor == null) icon = CombatCursorIcon.System;
            if (appliedCursor == icon) return;
            Texture2D texture = combatCursor != null ? combatCursor.TextureFor(icon) : null;
            Cursor.SetCursor(texture, texture == null ? Vector2.zero : combatCursor.HotspotFor(texture), CursorMode.Auto);
            appliedCursor = icon;
        }

        internal void EndSession() => Disconnect();
        /// <summary>현재 본 여정의 확인 의도만 보관하고, 승계가 끝난 동일 여정에서 한 번 전송한다.</summary>
        internal void RequestJourneyAcknowledgment()
        {
            if (connection?.State != ConnectionState.Connected || connection.Gameplay.State.Journey.Id <= 0) return;
            pendingJourneyId = connection.Gameplay.State.Journey.Id;
            FlushJourneyAcknowledgment();
        }

        private void FlushJourneyAcknowledgment()
        {
            if (pendingJourneyId == 0 || connection?.State != ConnectionState.Connected || connection.IsMigrating || OpeningInProgress) return;
            long current = connection.Gameplay.State.Journey.Id;
            if (current <= 0) return;
            long requested = pendingJourneyId;
            pendingJourneyId = 0;
            if (current == requested) connection.SendAcknowledgeJourney(++sequence);
        }
        internal bool CancelConstruction()
        {
            if (!hud.CancelConstruction()) return false;
            squadControl.CancelPoint();
            return true;
        }
        internal bool CloseHudPanel()
        {
            if (!hud.ClosePanel()) return false;
            CancelInputGestures();
            return true;
        }

        internal bool HandleChatInput(bool allowed)
        {
            if (chat == null) return false;
            bool consumed = chat.HandleInput(allowed && connection?.IsMigrating != true && !OpeningHidesBattlefieldUi);
            if (chatBlocking != chat.Composing)
            {
                chatBlocking = chat.Composing;
                if (chatBlocking) CancelInputGestures();
                hud.BlockInput(!Application.isFocused || GameplayInputBlocked);
            }
            return consumed;
        }

        private void StartStandaloneSingleplayer()
        {
            var transport = new ClientConnection(rules, settings);
            transport.ConnectSingleplayer(rules.StartingElements[0], ClientPreferences.LoadNickname(),
                startImmediately: true, initialAiCount: 1, openingEnabled: false);
            if (transport.State != ConnectionState.Connected)
            {
                Debug.LogError("단독 싱글플레이를 시작하지 못했습니다: " + FailureText(transport.JoinFailure, transport.Error), this);
                transport.Dispose();
                return;
            }
            flow.MarkSingleplayerSession();
            AdoptConnection(transport);
        }

        internal void AdoptConnection(ClientConnection transport)
        {
            SetupTransport(transport);
            transport.DeferGameplay = false;
            Show(ConnectionState.Connected, string.Empty);
        }

        /// <summary>MapTest에서 실행 중인 로컬 데모 서버에 첫 시작 원소로 접속한다.</summary>
        internal void ConnectLocalPreview(int port)
        {
            if (!ready || connection != null) return;
            localPreviewPort = port;
            ConnectAddress(IPAddress.Loopback.ToString(), 0, PlayerNickname.Default);
        }

        private void ConnectAddress(string host, int selected, string nickname)
        {
            try
            {
                int port = localPreviewPort > 0 && IPAddress.TryParse(host, out IPAddress address) && IPAddress.IsLoopback(address)
                    ? localPreviewPort : settings.Port;
                SetupTransport(new ClientConnection(rules, settings));
                connection.Connect(host, port, rules.StartingElements[selected], nickname);
                Show(ConnectionState.Connecting, string.Empty);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException || exception is System.Net.Sockets.SocketException)
            { Disconnect(); Show(ConnectionState.Disconnected, "접속 실패: " + exception.Message); }
        }

        private void SetupTransport(ClientConnection transport)
        {
            ResetOpening();
            openingEntryAudioPending = false;
            FinalJourney = default;
            LastObservedMainElement = -1;
            pendingJourneyId = 0;
            buildingMemory.Clear();
            ResetObservedAudio();
            ResetBattleMusic();
            audioMigrating = false;
            timeline = CreateTimeline();
            connection = transport;
            connection.PingIntervalSeconds = hud.PingIntervalSeconds;
            ConfigureWorld(transport.WorldRules);
            connection.WorldConfigured += ConfigureWorld;
            connection.MigrationChanged += OnMigration;
            connection.PoseReceived += OnPose; connection.UnitsReceived += OnUnits;
            connection.FogChanged += OnFogChanged; connection.UnitsForgotten += OnForgotten;
            connection.GameplayReceived += OnGameplay; connection.EntitiesForgotten += OnEntitiesForgotten; connection.CommandResponse += OnCommandResponse;
            chat?.Attach(connection);
            cheats?.Bind(connection);
            tutorialGuide?.Bind(connection, input.Controls);
            sequence = 0; accumulator = 0; latestServerTick = -1; sentFormation = null;
            squadControl = new SquadControlState(); baseFocus = false; Array.Clear(squadPoses, 0, squadPoses.Length);
            ResetMovementDispatch();
            CancelInputGestures();
            ResetQuickTransferFeedback();
            hud.SelectSquad(squadControl.SelectedMask);
            visuals.SetSelectedSquads(squadControl.SelectedMask);
            input.Initialize(); legionCamera.ResetFollow();
            hud.BlockInput(!Application.isFocused || GameplayInputBlocked);
        }

        private void ConfigureWorld(GameRules worldRules)
        {
            mapLayout = connection?.MapLayoutVersion == WorldMapLayout.CurrentVersion ? WorldMapLayout.Create(worldRules) : null;
            prediction = new MovementPrediction(worldRules);
            prediction.SetMapLayout(mapLayout);
            presentation.ConfigureGround(worldRules.MapSize, mapLayout);
            legionCamera.ConfigureVision(worldRules);
            hud.ConfigureWorld(worldRules);
            hud.SetBattlefieldLayout(mapLayout);
        }

        private void Update()
        {
            if (!ready || connection == null) { squadControl.CancelPoint(); return; }
            connection.Poll();
            // F1 치트는 싱글플레이 전장에서 입력이 열려 있을 때만 쓸 수 있다.
            cheats?.Tick(!inputBlocked && !defeated && !victorious && !connection.IsMigrating && !OpeningInProgress, chat?.Composing == true);
            FlushJourneyAcknowledgment();
            tutorialGuide?.Tick(!defeated && !victorious && !OpeningHidesBattlefieldUi, inputBlocked || chat?.Composing == true);
            hud.ShowPing(connection.RoundTripMs);
            hud.ShowMigrationNotice(connection.AwaitingHostLeave || !connection.Opening.IsHolding && connection.IsOnline &&
                connection.LastPoseAgeSeconds >= settings.MigrationNoticeSeconds,
                connection.AwaitingHostLeave);
            if (connection.State != displayedState)
            {
                bool wasInBattle = displayedState == ConnectionState.Connected;
                defeated = connection.Defeated;
                victorious = connection.Victorious;
                string detail = connection.State == ConnectionState.Disconnected
                    ? defeated ? "본진이 파괴되었습니다." : victorious ? "전투에서 승리했습니다." : FailureText(connection.JoinFailure, connection.Error)
                    : string.Empty;
                Show(connection.State, detail);
                if (connection.State == ConnectionState.Disconnected)
                {
                    DisconnectTransport(); presentation.Clear();
                    if (defeated) audioPool.PlayUi("primordial_core_destroyed");
                    else if (!managedSession && !victorious && wasInBattle) audioPool.PlayUi("connection_lost");
                    else if (!managedSession && !victorious) audioPool.PlayUi("room_join_rejected");
                    return;
                }
            }
            if (connection == null || connection.State != ConnectionState.Connected)
            { CancelInputGestures(); return; }
            bool opening = TickOpening();
            if (!OpeningHidesBattlefieldUi && !connection.IsMigrating) TickBattleMusic();
            if (!prediction.Ready) { CancelInputGestures(); return; }
            if (connection.IsMigrating)
            {
                CancelInputGestures();
                var frozenCenter = prediction.SampleDisplay(System.Numerics.Vector2.Zero, 0, 0);
                // 새 기준 상태가 준비될 때까지 마지막으로 관측한 전장을 계속 그린다.
                if (!connection.AwaitingHostLeave &&
                    connection.MigrationStatus is MigrationPhase.Recovering or MigrationPhase.Resyncing)
                    presentation.Render(timeline, connection.PlayerId, frozenCenter, timeline.LatestTick, squadControl.Representative);
                FollowCamera(frozenCenter);
                return;
            }
            if (opening)
            {
                if (!openingCinematic || openingPresentationAborted)
                {
                    double frozenTick = RenderBattlefield(default);
                    if (connection.Resumed) chat?.DrawBubble(legionCamera.View, timeline, frozenTick);
                }
                return;
            }
            SyncFormation();
            bool acceptsInput = AcceptsGameplayInput(Application.isFocused);
            SquadShortcutResult shortcut = input.ReadSquadShortcut(acceptsInput);
            var direction = input.Read(acceptsInput);
            bool direct = direction.LengthSquared() > 0;
            if (acceptsInput) ApplyGameplayKeys(shortcut);
            HandleWorldRightClick(acceptsInput, direct);
            visuals.SetRoutePreview(acceptsInput && Keyboard.current?.shiftKey.isPressed == true);
            hud.SetQuickTransferSource(input.PendingFromSquad);
            if (pendingRally != 0 && Time.unscaledTimeAsDouble >= rallyTimeout)
            {
                pendingRally = 0;
                NotifyRally("집결 응답을 확인하지 못했습니다.");
            }
            if (pendingConstruction != 0 && Time.unscaledTimeAsDouble >= constructionTimeout)
            {
                pendingConstruction = 0;
                hud.ConstructionResult(pendingDemolition ? "철거 명령의 응답을 확인하지 못했습니다." : "시설 명령의 응답을 확인하지 못했습니다.",
                    announce: pendingDemolition);
            }
            if (rallyNoticeUntil > 0 && Time.unscaledTimeAsDouble >= rallyNoticeUntil)
            {
                rallyNoticeUntil = 0;
                PresentRally();
            }
            if (!TickMovement(direction, Time.unscaledDeltaTime)) return;
            double renderTick = RenderBattlefield(direction);
            if (acceptsInput) ApplyCameraPointer();
            chat?.DrawBubble(legionCamera.View, timeline, renderTick);
            ApplyCombatCursor(hud.TickBuildingPointer(acceptsInput, squadControl.PointHeld));
        }

        /// <summary>입력이 열린 프레임의 분대 단축키와 B·G·R·T·관리 단축키를 처리한다.</summary>
        private void ApplyGameplayKeys(SquadShortcutResult shortcut)
        {
            while (shortcut.SelectionMask != 0 || shortcut.TargetSquad != 0)
            {
                ApplySquadShortcut(shortcut);
                shortcut = input.ReadSquadShortcut(true);
            }
            if (input.Controls.Pressed(ControlBindings.BaseFocus)) FocusBase();
            if (input.Controls.Pressed(ControlBindings.Rally)) Rally();
            if (input.Controls.Pressed(ControlBindings.Recall)) Recall();
            if (input.Controls.Pressed(ControlBindings.Evacuation)) Evacuate();
            if (input.Controls.Pressed(ControlBindings.Split)) Split();
            if (input.Controls.Pressed(ControlBindings.Formation)) ToggleFormation();
            hud.HandleManagementShortcuts();
        }

        private double RenderBattlefield(System.Numerics.Vector2 direction)
        {
            double renderTick = timeline.SampleRenderTick(latestServerTick, serverReceipt, Time.realtimeSinceStartupAsDouble,
                settings.InterpolationSeconds, rules.DeltaTime);
            System.Numerics.Vector2? observedCenter = timeline.LatestTick >= 0
                ? timeline.SampleSquadAnchor(squadControl.Representative, renderTick) : null;
            var predicted = prediction.SampleDisplay(direction, accumulator, Time.unscaledDeltaTime, observedCenter);
            presentation.Render(timeline, connection.PlayerId, predicted, renderTick, squadControl.Representative);
            // 카메라 추종에는 유닛 스냅샷의 재생 지연을 추가하지 않는다.
            FollowCamera(prediction.FollowsObservation ? prediction.ConfirmedPosition : predicted);
            return renderTick;
        }

        private void HandleSquadButton(byte mask)
        {
            if (GameplayInputBlocked || connection?.State != ConnectionState.Connected) return;
            // 이동키와 출발 번호가 눌려 있으면 세 번째 키 대신 분대 칸을 눌러 보낼 수 있다.
            if (input.PendingFromSquad != 0 && input.Read(true) != System.Numerics.Vector2.Zero)
            {
                SquadShortcutResult transfer = input.TransferFromHeldSquad(mask);
                if (transfer.TargetSquad != 0)
                {
                    ApplySquadShortcut(transfer);
                    return;
                }
            }
            SelectSquad(mask);
        }

        private void SelectSquad(byte mask)
        {
            if (GameplayInputBlocked || connection?.State != ConnectionState.Connected) return;
            QueueMovementStop(squadControl.Select(mask));
            LegionPose? pose = squadPoses[squadControl.Representative - 1];
            if (pose.HasValue) prediction.Reset(pose.Value);
            else
            {
                prediction = new MovementPrediction(connection.WorldRules);
                prediction.SetMapLayout(mapLayout);
                prediction.SetBuildings(connection.Gameplay.State.Buildings);
            }
            accumulator = 0; baseFocus = false;
            connection.SendFocus(++sequence, squadControl.Representative);
            hud.SelectSquad(mask);
            visuals.SetSelectedSquads(mask);
            audioPool.PlayUi("squad_selected");
            if (mask == 2 || mask == 4) ReportTutorial(TutorialObjective.SelectFieldSquad);
            else if (mask == 8) ReportTutorial(TutorialObjective.SelectGarrison);
            else if (mask == 7) ReportTutorial(TutorialObjective.SelectAllField);
            if (CameraOnBase)
            {
                var position = connection.Gameplay.State.BasePosition;
                legionCamera.SnapFollow(position, position);
            }
            else if (pose.HasValue) legionCamera.SnapFollow(prediction.Position, prediction.ConfirmedPosition);
            else legionCamera.CenterOnLegion();
        }

        /// <summary>
        /// 설정에서 고른 진형 방식을 서버에 맞춘다. 전장 조작이 열린 뒤 처음 한 번, 그리고 설정을 바꿀 때마다 보낸다.
        /// 서버 저장·승계 값과 달라도 이 PC의 설정이 이긴다.
        /// </summary>
        private void SyncFormation()
        {
            if (connection?.State != ConnectionState.Connected || connection.IsMigrating || sentFormation == preferredFormation) return;
            connection.SendFormation(++sequence, preferredFormation);
            sentFormation = preferredFormation;
        }

        /// <summary>
        /// 진형 전환 키(기본 F): 앞뒤 ↔ 바깥안을 바꾸고 이 PC 설정에 저장한 뒤 서버에 보낸다. 바뀐 진형 이름을 화면 위에 잠깐 띄운다.
        /// 판정은 서버가 하며(<see cref="FormationPlanner"/>), 클라이언트는 방식 값만 보낸다.
        /// </summary>
        private void ToggleFormation()
        {
            if (GameplayInputBlocked) return;
            preferredFormation = ClientPreferences.NextFormation(preferredFormation);
            if (formationPreferences != null)
            {
                formationPreferences.Formation = preferredFormation;
                formationPreferences.Save();
            }
            SyncFormation();
            hud.ShowRuleAlert("분대 진형 · " + ClientPreferences.FormationName(preferredFormation));
            if (audioPool != null) audioPool.PlayUi("squad_selected");
        }

        private void FocusBase()
        {
            if (GameplayInputBlocked || connection?.State != ConnectionState.Connected) return;
            connection.SendFocus(++sequence, 4);
            baseFocus = true;
            ReportTutorial(TutorialObjective.BaseFocus);
            var position = connection.Gameplay.State.BasePosition;
            legionCamera.SnapFollow(position, position);
        }

        /// <summary>
        /// 화면이 기지에 고정되는지. B(기지 보기)일 때와, 수비 분대(4)를 골랐지만 아직 위치를 받지 못했을 때만 기지를 본다.
        /// 그 밖에는 고른 분대(대장 중심)를 따라간다. 수비대도 이제 기지 주변을 움직이는 분대라서 대장을 따라간다(2026-12-10 플레이테스트).
        /// 따라가기는 가장자리 스크롤·미니맵 이동으로 풀리고, 분대를 다시 고르거나 중심 키로 되돌린다.
        /// </summary>
        private bool CameraOnBase => baseFocus || squadControl.Representative == 4 && !squadPoses[3].HasValue;

        private void FollowCamera(System.Numerics.Vector2 predicted)
        {
            if (CameraOnBase)
            {
                var position = connection.Gameplay.State.BasePosition;
                legionCamera.Follow(position, position);
            }
            else legionCamera.Follow(predicted, prediction.ConfirmedPosition);
        }

        private void ApplySquadShortcut(SquadShortcutResult shortcut)
        {
            if (shortcut.SelectionMask != 0)
            {
                SelectSquad(shortcut.SelectionMask);
                return;
            }
            if (shortcut.TargetSquad == 0 || GameplayInputBlocked || connection?.State != ConnectionState.Connected) return;
            var request = (Sequence: ++sequence, From: shortcut.FromSquad, To: shortcut.TargetSquad);
            // shortcut: 미확정 요청이 한도를 넘으면 가장 오래된 연출을 생략한다. 장기 지연을 지원할 때 보관량을 재검토한다.
            if (pendingQuickTransfers.Count == MaxPendingQuickTransfers) pendingQuickTransfers.RemoveAt(0);
            pendingQuickTransfers.Add(request);
            latestQuickTransfer = request.Sequence;
            PresentQuickTransferResult(request, $"{connection.WorldRules.QuickTransferCount}기 출격 요청");
            connection.SendQuickTransfer(request.Sequence, request.From, request.To);
            audioPool.Click();
        }

        private void ResetQuickTransferFeedback()
        {
            pendingQuickTransfers.Clear();
            latestQuickTransfer = 0;
            hud?.SetQuickTransferFeedback(0, 0, null);
            hud?.ClearQuickTransferEffect();
        }

        private int FindQuickTransfer(ulong command)
        {
            for (int index = pendingQuickTransfers.Count - 1; index >= 0; index--)
                if (pendingQuickTransfers[index].Sequence == command) return index;
            return -1;
        }

        private void PresentQuickTransferResult((ulong Sequence, byte From, byte To) request, string message)
        {
            if (request.Sequence == latestQuickTransfer) hud.SetQuickTransferFeedback(request.From, request.To, message);
        }

        private void PresentConfirmedQuickTransfer(SimEvent data)
        {
            if (data.OwnerId != connection.PlayerId || connection.IsMigrating ||
                !(data.Amount >= 1 && data.Amount <= connection.WorldRules.QuickTransferCount) ||
                data.Amount != Mathf.Floor(data.Amount)) return;
            int index = FindQuickTransfer(data.Sequence);
            if (index < 0) return;

            var request = pendingQuickTransfers[index];
            pendingQuickTransfers.RemoveAt(index);
            PresentQuickTransferResult(request, $"{(int)data.Amount}기 출격");
            hud.PlayQuickTransfer(request.From, request.To);
            audioPool.PlayUi(request.To == 4 ? "garrison_return_dispatched" : "quick_transfer_dispatched");
        }

        private bool PresentRejectedQuickTransfer(SimEvent data)
        {
            if (data.OwnerId != connection.PlayerId) return false;
            int index = FindQuickTransfer(data.Sequence);
            if (index < 0) return false;

            var request = pendingQuickTransfers[index];
            pendingQuickTransfers.RemoveAt(index);
            var failure = (CommandFailure)data.Detail;
            PresentQuickTransferResult(request, failure switch
            {
                CommandFailure.Busy => "보낼 병력이 없습니다.",
                CommandFailure.PopulationCap => "인구 상한에 도달했습니다.",
                _ => CombatHud.FailureMessage(failure)
            });
            audioPool.PlayUi("command_rejected");
            return true;
        }

        private void HandleWorldRightClick(bool acceptsInput, bool direct)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) { squadControl.CancelPoint(); return; }
            bool held = mouse.rightButton.isPressed;
            bool pressed = mouse.rightButton.wasPressedThisFrame;
            if (!held && !pressed)
            {
                squadControl.ObservePoint(false, false, acceptsInput, direct, null);
                return;
            }
            Vector2 cursor = mouse.position.ReadValue();
            bool overMap = PointerTargetsMap(cursor, out bool overUi);
            if (overMap)
            {
                // 지도 목적지는 UI 이벤트에서만 받는다. 같은 클릭을 월드 입력에서 다시 예약하지 않는다.
                if (!acceptsInput || direct || !pressed && !hud.Map.RightHeld) squadControl.CancelPoint();
                return;
            }
            if (hud.Map?.RightHeld == true) { squadControl.CancelPoint(); return; }
            bool cancelled = pressed && acceptsInput && hud.CancelConstruction();
            bool allowed = SquadControlState.ShouldMoveTo(acceptsInput, overUi, cancelled);
            System.Numerics.Vector2? destination = null;
            if (allowed && !direct && (held || pressed))
            {
                if (legionCamera.View.pixelRect.Contains(cursor))
                {
                    Ray ray = legionCamera.View.ScreenPointToRay(cursor);
                    if (visuals.TryProjectGround(ray, out Vector3 point))
                    {
                        float mapSize = connection.WorldRules.MapSize;
                        if (point.x >= 0 && point.x <= mapSize && point.z >= 0 && point.z <= mapSize)
                            destination = new System.Numerics.Vector2(point.x, point.z);
                    }
                }
            }
            bool append = allowed && !direct && RouteAppendRequested(pressed && destination.HasValue);
            squadControl.ObservePoint(held, pressed, allowed, direct, destination, append);
        }

        /// <summary>
        /// Shift 우클릭이면 경유점 추가다. 누르는 순간 선택 분대의 서버 경로가 가득 찼으면 이번 누름을 막고 알린다.
        /// 서버도 같은 상한을 검사하므로 이 검사는 표시와 불필요한 전송을 줄이는 용도다.
        /// </summary>
        private bool RouteAppendRequested(bool pressed)
        {
            if (Keyboard.current?.shiftKey.isPressed != true) return false;
            if (!pressed) return true;
            int routePoints = 0;
            foreach (SquadView squad in connection.Gameplay.State.Squads)
                if ((squadControl.SelectedMask & (1 << (squad.Id - 1))) != 0 && squad.Order == SquadOrderKind.MoveTo)
                    routePoints = Math.Max(routePoints, 1 + squad.Waypoints.Length);
            if (squadControl.CanAppend(routePoints)) return true;
            squadControl.BlockPoint();
            hud.CommandFailed(CommandFailure.WaypointLimit);
            audioPool.PlayUi("command_rejected");
            return true;
        }

        private bool PointerTargetsMap(Vector2 cursor, out bool overUi)
        {
            overUi = false;
            EventSystem system = EventSystem.current;
            if (system == null) return false;
            if (pointerSystem != system)
            {
                pointerSystem = system;
                pointerEvent = new PointerEventData(system);
            }
            pointerEvent.Reset();
            pointerEvent.position = cursor;
            // EventSystem의 Update 순서와 무관하게 현재 최상위 UI만 입력 대상으로 삼는다.
            pointerHits.Clear();
            system.RaycastAll(pointerEvent, pointerHits);
            overUi = pointerHits.Count > 0;
            return overUi && hud.Map != null && pointerHits[0].gameObject == hud.Map.gameObject;
        }

        private void OnMapMovePointer(System.Numerics.Vector2? position, bool held, bool pressed)
        {
            if (!position.HasValue || !ready || connection?.State != ConnectionState.Connected || prediction?.Ready != true)
            {
                squadControl.CancelPoint();
                return;
            }
            bool allowed = AcceptsGameplayInput(Application.isFocused);
            bool cancelled = pressed && allowed && hud.CancelConstruction();
            bool direct = input.Read(allowed).LengthSquared() > 0;
            bool append = allowed && !cancelled && !direct && RouteAppendRequested(pressed);
            squadControl.ObservePoint(held, pressed, allowed && !cancelled, direct, position, append);
            if (pressed && allowed && !cancelled && squadControl.PointHeld) audioPool.PlayUi("minimap_move_point_set");
        }

        private void ApplyCameraPointer()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 pointer = mouse.position.ReadValue();
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(mouse.deviceId);
            legionCamera.ScrollAtEdge(pointer, overUi, Time.unscaledDeltaTime);
            if (!overUi && legionCamera.View.pixelRect.Contains(pointer))
            {
                float wheel = mouse.scroll.ReadValue().y;
                legionCamera.ZoomByWheel(wheel);
                if (wheel != 0) ReportTutorial(TutorialObjective.Zoom);
            }
        }

        private void InspectMap(System.Numerics.Vector2 position)
        {
            if (connection?.State == ConnectionState.Connected && !GameplayInputBlocked)
            {
                legionCamera.Inspect(position);
                ReportTutorial(TutorialObjective.MinimapCamera);
            }
        }

        private void CenterCamera()
        {
            if (!GameplayInputBlocked) SelectSquad(squadControl.SelectedMask);
        }

        private void OnMigration(HostMigrationNotice state)
        {
            if ((state.Phase is MigrationPhase.Recovering or MigrationPhase.Resyncing) && !connection.AwaitingHostLeave && !audioMigrating)
            {
                audioMigrating = true;
                audioPool.Clear();
                audioPool.PlayUi("host_migration_started");
                ResetObservedAudio();
                ResetBattleMusic();
                ResetMovementDispatch();
            }
            if (state.Phase != MigrationPhase.None)
            {
                CancelInputGestures();
                ResetQuickTransferFeedback();
            }
            hud.BlockInput(!Application.isFocused || GameplayInputBlocked);
            if (connection.AwaitingHostLeave) return;
            if (state.Phase == MigrationPhase.Recovering || state.Phase == MigrationPhase.Resyncing)
            {
                pendingRally = pendingConstruction = 0;
                hud.ConstructionResult(string.Empty);
                if (state.Phase == MigrationPhase.Resyncing) migrationRebase = true;
            }
            if (state.Phase != MigrationPhase.None) return;
            if (!migrationRebase)
            {
                if (audioMigrating)
                {
                    audioMigrating = false;
                    QueueRestoredDirectStops();
                    BeginBattleAudio(firstConnection: false);
                }
                return;
            }
            migrationRebase = false;
            QueueRestoredDirectStops();
            // 이전 방장의 요청 순번은 복구된 시전과 일치한다는 보장이 없다.
            recallCommand = 0;
            if (evacuationCommand != 0 || evacuationCancelCommand != 0)
            {
                evacuationCommand = evacuationCancelCommand = 0;
                GameplayFrame restored = connection.Gameplay.State;
                string notice = restored.Evacuation.IsCasting || restored.Evacuation.Used ? null : "승계한 서버에서 철수 상태를 다시 확인하세요.";
                hud.ShowEvacuationResult(notice, restored);
            }
            hud.ResetCorePickupFeedback();
            hud.ResetBattlefieldCombat(Time.unscaledTimeAsDouble);
            buildingMemory.Clear();
            timeline = CreateTimeline();
            prediction = new MovementPrediction(connection.WorldRules);
            prediction.SetMapLayout(mapLayout);
            Array.Clear(squadPoses, 0, squadPoses.Length);
            latestServerTick = -1; accumulator = 0;
            garrisonArrivals = connection.Gameplay.State.GarrisonArrivals;
            rallyingCount = connection.Gameplay.State.RallyingCount;
            waitingGarrisonCount = connection.Gameplay.State.WaitingGarrisonCount;
            presentation.Clear();
            hud.Map?.ResetMap();
            audioMigrating = false;
            BeginBattleAudio(firstConnection: false);
            audioPool.PlayUi("host_migration_completed");
        }

        private SnapshotTimeline CreateTimeline()
        {
            int history = Math.Max(3, (int)Math.Ceiling(settings.InterpolationSeconds /
                (settings.UnitsEveryTicks * rules.DeltaTime)) + 3);
            // 포즈 패킷과 Gameplay 양쪽의 표본이 같은 유닛 이력 시간 안에 남도록 한다.
            double poseHistory = history + Math.Ceiling(history * (double)settings.UnitsEveryTicks / settings.LegionEveryTicks);
            return new SnapshotTimeline(history, (int)Math.Min(SnapshotTimeline.MaxPoseCapacity, poseHistory));
        }

        private void OnPose(LegionPose pose)
        {
            if (pose.PlayerId != connection.PlayerId || pose.SquadId < 1 || pose.SquadId > 4) return;
            LegionPose? previous = squadPoses[pose.SquadId - 1];
            if (previous.HasValue && previous.Value.Tick >= pose.Tick) return;
            squadPoses[pose.SquadId - 1] = pose;
            timeline.ObservePose(pose);
            ObserveAudioMovement(pose);
            if (pose.SquadId == squadControl.Representative)
            {
                if (!prediction.Ready) prediction.Reset(pose);
                else prediction.Reconcile(pose);
                if (hud.Map != null) hud.Map.ObservePose(pose.Position);
            }
            ObserveClock(pose.Tick);
        }

        private void OnUnits(UnitSnapshotAssembler snapshot)
        {
            timeline.Push(snapshot);
            ObserveBattleMusicSight();
            ObserveAudioUnits(snapshot);
            ObserveClock(snapshot.Tick);
            RefreshMapUnits();
        }

        private void OnForgotten(long tick, int[] ids, int count)
        {
            for (int index = 0; index < count; index++)
            {
                timeline.Forget(ids[index], tick);
                previousAudioUnits.Remove(ids[index]);
            }
            if (battleMusicEnemyVisible && tick >= timeline.LatestTick) ObserveBattleMusicSight();
            RefreshMapUnits();
        }

        private void OnFogChanged(FogStateReplica state)
        {
            if (!state.Ready) return;
            buildingMemory.ConfirmAbsent(state.ClearedBuildingMemories, state.Tick, state.Revision);
            hud.Map?.ObserveFog(state);
        }

        private void RefreshMapUnits()
        {
            if (hud.Map != null) hud.Map.ObserveUnits(timeline, connection.PlayerId);
        }

        private void Train(int element, int count, byte targetSquad, int forge)
        {if(GameplayInputBlocked||connection==null||connection.State!=ConnectionState.Connected)return;connection.SendTrain(++sequence,element,count,targetSquad,forge);audioPool.Click();}

        private void CancelTraining(ulong orderId)
        {
            if (GameplayInputBlocked || connection == null || connection.State != ConnectionState.Connected) return;
            connection.SendCancelTraining(++sequence, orderId);
            audioPool.Click();
        }

        private void Build(BuildingKind kind, int x, int z, int element)
        {
            if (BeginConstructionCommand()) connection.SendBuild(pendingConstruction, kind, x, z, element);
        }

        private void Upgrade()
        {
            if (!BeginConstructionCommand()) return;
            hud.ConstructionResult("업그레이드 명령 확인 중…", pending: true);
            connection.SendUpgradeBase(pendingConstruction);
        }

        private void UpgradeFacility(int buildingId, FacilityUpgradeBranch branch, byte targetRank)
        {
            if (!BeginConstructionCommand()) return;
            hud.ConstructionResult("업그레이드 명령 확인 중…", pending: true);
            connection.SendUpgradeFacility(pendingConstruction, buildingId, branch, targetRank);
        }

        private void DemolishFacility(int buildingId)
        {
            if (!BeginConstructionCommand(demolition: true)) return;
            hud.ConstructionResult("철거 명령 확인 중…", pending: true);
            connection.SendDemolish(pendingConstruction, buildingId);
        }

        private bool BeginConstructionCommand(bool demolition = false)
        {
            if (GameplayInputBlocked || connection == null || connection.State != ConnectionState.Connected) return false;
            if (pendingConstruction != 0)
            {
                hud.ConstructionResult("이전 명령의 결과를 기다리는 중입니다.", pending: true);
                return false;
            }
            pendingConstruction = ++sequence;
            pendingDemolition = demolition;
            constructionTimeout = Time.unscaledTimeAsDouble + 3;
            audioPool.Click();
            return true;
        }

        private void Recall()
        {
            if (GameplayInputBlocked || connection?.State != ConnectionState.Connected ||
                evacuationCommand != 0 || squadControl.SelectedMask == 7 || squadControl.SelectedMask == 8 ||
                !hud.TryGetRecall(out byte squad)) return;
            // 이전 틱에 남은 목적지가 새 귀환 요청보다 늦게 전송되지 않도록 한다.
            squadControl.DiscardPendingPoint();
            recallCommand = ++sequence;
            connection.SendRecall(recallCommand, squad);
            audioPool.Click();
        }

        /// <summary>
        /// 분열: 선택한 대표 분대의 절반을 마우스 커서 방향으로 돌진시킨다. 해금·무장·재사용 대기는 서버가 판정하고,
        /// 여기서는 불가능한 경우의 불필요한 전송과 안내만 줄인다.
        /// </summary>
        private void Split()
        {
            if (GameplayInputBlocked || connection?.State != ConnectionState.Connected || Mouse.current == null) return;
            GameplayFrame frame = connection.Gameplay.State;
            if (!frame.SplitUnlocked) { hud.ShowRuleAlert("분열은 30기 이상 분대를 대장째 무너뜨리면 해금됩니다."); return; }
            if (!frame.SplitArmed) { hud.ShowRuleAlert("양성한 원소를 분대에 넣으면 분열을 쓸 수 있습니다."); return; }
            if (frame.SplitReadyTick > frame.Tick)
            {
                hud.ShowRuleAlert($"분열 재사용 대기 {(frame.SplitReadyTick - frame.Tick) / (float)rules.TickRate:0}초");
                return;
            }
            byte squad = squadControl.Representative;
            if (squad < 1 || squad > 4) return;
            Vector2 cursor = Mouse.current.position.ReadValue();
            if (!legionCamera.View.pixelRect.Contains(cursor)) return;
            Ray ray = legionCamera.View.ScreenPointToRay(cursor);
            if (!visuals.TryProjectGround(ray, out Vector3 point)) return;
            float mapSize = connection.WorldRules.MapSize;
            if (point.x < 0 || point.x > mapSize || point.z < 0 || point.z > mapSize) return;
            connection.SendSplit(++sequence, squad, new System.Numerics.Vector2(point.x, point.z));
            audioPool.Click();
        }

        private void Rally()
        {
            if (GameplayInputBlocked || connection == null || connection.State != ConnectionState.Connected || !CanRally) return;
            int count = Math.Min(rules.QuickTransferCount, waitingGarrisonCount);
            pendingRally = ++sequence;
            rallyTimeout = Time.unscaledTimeAsDouble + 3;
            rallyNoticeUntil = 0;
            connection.SendRally(pendingRally, 1, count);
            audioPool.Click();
            PresentRally(replay: true);
        }

        private void Evacuate()
        {
            if (GameplayInputBlocked || connection?.State != ConnectionState.Connected || evacuationCancelCommand != 0) return;
            GameplayFrame frame = connection.Gameplay.State;
            if (frame.Evacuation.IsCasting || evacuationCommand != 0)
            {
                if (frame.Evacuation.Used) return;
                evacuationCancelCommand = ++sequence;
                hud.MarkEvacuationPending("철수 취소 확인 중…", canceling: true);
                connection.SendCancelEvacuation(evacuationCancelCommand);
            }
            else
            {
                if (recallCommand != 0 || !hud.CanRequestEvacuation(frame)) return;
                evacuationCommand = ++sequence;
                hud.MarkEvacuationPending("철수 요청 확인 중…");
                connection.SendEvacuate(evacuationCommand);
            }
            audioPool.Click();
        }

        private void OnCommandResponse(ulong command, CommandAdmission admission)
        {
            if (HandleMovementAdmission(command, admission)) return;
            if (evacuationCancelCommand != 0 && command == evacuationCancelCommand)
            {
                if (admission != CommandAdmission.Accepted)
                {
                    evacuationCancelCommand = 0;
                    GameplayFrame frame = connection.Gameplay.State;
                    if (!frame.Evacuation.Used)
                    {
                        hud.ShowEvacuationResult("철수 취소 요청을 받지 못했습니다.", frame,
                            waitingForCast: evacuationCommand != 0 && !frame.Evacuation.IsCasting);
                        audioPool.PlayUi("quantum_evacuation_failed");
                    }
                }
                return;
            }
            if (evacuationCommand != 0 && command == evacuationCommand)
            {
                if (admission == CommandAdmission.Accepted)
                {
                    if (evacuationCancelCommand == 0 && !connection.Gameplay.State.Evacuation.IsCasting)
                        hud.MarkEvacuationPending("접수됨 · 시전 확인 중…");
                }
                else
                {
                    evacuationCommand = 0;
                    if (evacuationCancelCommand == 0)
                    {
                        hud.ShowEvacuationResult("철수 요청을 받지 못했습니다.", connection.Gameplay.State);
                        audioPool.PlayUi("quantum_evacuation_failed");
                    }
                }
                return;
            }
            int transferIndex = FindQuickTransfer(command);
            if (transferIndex >= 0)
            {
                var request = pendingQuickTransfers[transferIndex];
                if (admission == CommandAdmission.Accepted) PresentQuickTransferResult(request, "접수됨 · 출격 확인 중");
                else
                {
                    pendingQuickTransfers.RemoveAt(transferIndex);
                    PresentQuickTransferResult(request, admission == CommandAdmission.RateLimited
                        ? "입력이 너무 빠릅니다." : "출격 요청을 받지 못했습니다.");
                    audioPool.PlayUi("command_rejected");
                }
                return;
            }
            if (pendingConstruction != 0 && pendingConstruction == command && admission != CommandAdmission.Accepted)
            {
                pendingConstruction = 0;
                hud.ConstructionResult(pendingDemolition ? $"철거 요청 접수 실패  ·  {admission}" : $"명령 접수 실패  ·  {admission}",
                    announce: pendingDemolition);
                audioPool.PlayUi("facility_construction_rejected");
                return;
            }
            if (pendingRally != 0 && command == pendingRally)
            {
                pendingRally = 0;
                if (admission == CommandAdmission.Accepted) PresentRally();
                else NotifyRally("집결 명령을 받지 못했습니다.");
            }
            if (admission != CommandAdmission.Accepted)
            {
                hud.Admission(admission);
                if (pendingMoveAudio.Sequence == command) pendingMoveAudio = default;
                if (recallCommand == command)
                {
                    recallCommand = 0;
                    audioPool.PlayUi("quantum_recall_failed");
                }
                else audioPool.PlayUi("command_rejected");
            }
        }

        private void NotifyRally(string message)
        {
            rallyNotice = message;
            rallyNoticeUntil = Time.unscaledTimeAsDouble + 2.5;
            PresentRally(replay: true);
        }

        private bool CanRally => pendingRally == 0 && waitingGarrisonCount > 0;

        private void PresentRally(bool replay = false)
        {
            string notice = pendingRally != 0 ? "집결 명령 확인 중…" :
                Time.unscaledTimeAsDouble < rallyNoticeUntil ? rallyNotice : null;
            hud.ShowRallyNotice(notice, replay);
        }
        private void OnEntitiesForgotten(long tick,ObservedEntityId[] entities,int count)
        {
            for(int index=0;index<count;index++)
            {
                ObservedEntityId entity = entities[index];
                visuals.Forget(entity);
                if (entity.Kind == ObservedEntityKind.Candidate ||
                    entity.Kind == ObservedEntityKind.Building && buildingMemory.Forget(entity.Id, tick))
                    hud.Map?.SetVerticesDirty();
            }
            prediction.SetBuildings(connection.Gameplay.State.Buildings);
        }
        private void OnGameplay(GameplayFrame frame)
        {
            double now = Time.unscaledTimeAsDouble;
            if (frame.SpatialReady) LastObservedMainElement = frame.MainElement;
            ObserveAudioFrame(frame);
            ObserveBattleMusicSiege(frame, now);
            buildingMemory.Observe(frame);
            prediction.SetBasePosition(frame.BasePosition);
            prediction.SetMoveSpeedRank(frame.MoveSpeedRank);
            if (hud.ObserveEvacuation(frame))
            {
                CancelInputGestures();
                hud.CancelConstruction();
                evacuationCommand = 0;
                if (baseFocus || squadControl.Representative == 4)
                    legionCamera.SnapFollow(frame.BasePosition, frame.BasePosition);
            }
            hud.Apply(frame,now);ObserveClock(frame.Tick);
            foreach (SquadView squad in frame.Squads)
                OnPose(new LegionPose(frame.Tick, connection.PlayerId, squad.AppliedSequence, squad.Position,
                    squad.Direction, squad.Id, squad.MovementRevision));
            long joined = Math.Max(0, frame.GarrisonArrivals - garrisonArrivals);
            bool completed = !frame.IsRallying && (rallyingCount > 0 || joined > 0);
            rallyingCount = frame.RallyingCount;
            waitingGarrisonCount = frame.WaitingGarrisonCount;
            garrisonArrivals = frame.GarrisonArrivals;
            if (completed) NotifyRally(joined > 0 ? "증원 합류 완료" : "증원 이동 종료");
            if (hud.Map != null) hud.Map.ObserveGameplay(frame);
            visuals.Observe(frame);if(frame.SpatialReady)prediction.SetBuildings(frame.Buildings);
            bool unitObservationChanged = false;
            bool playElementalAudio = !OpeningHidesBattlefieldUi && !connection.IsMigrating;
            foreach(NetworkEvent entry in frame.Events)
            {
                SimEvent data=entry.Data;
                if (data.Kind == SimEventKind.BaseUnderAttack)
                {
                    if (data.OwnerId == connection.PlayerId)
                    {
                        hud.ShowBaseUnderAttack(now);
                        ObserveBattleMusicDefense(now);
                        audioPool.DefenseAlert();
                    }
                    continue;
                }
                if (data.OwnerId == connection.PlayerId && data.Kind == SimEventKind.CaptainFallen)
                    hud.ShowRuleAlert(data.Amount > 0 ? $"{data.Detail}분대 대장이 쓰러졌습니다 · {data.Amount:N0}기 전향 가능"
                        : $"{data.Detail}분대 대장이 쓰러졌습니다");
                else if (data.OwnerId == connection.PlayerId && data.Kind == SimEventKind.SplitUnlocked)
                    hud.ShowRuleAlert($"분열 해금 · 양성한 원소를 분대에 넣으면 {input.Controls.Label(ControlBindings.Split)}(으)로 사용");
                if(data.Kind==SimEventKind.CommandRejected)
                {
                    if (PresentRejectedQuickTransfer(data)) continue;
                    if (data.OwnerId == connection.PlayerId && evacuationCancelCommand != 0 && data.Sequence == evacuationCancelCommand)
                    {
                        evacuationCancelCommand = 0;
                        if (!frame.Evacuation.IsCasting) evacuationCommand = 0;
                        if (!frame.Evacuation.Used)
                        {
                            hud.ShowEvacuationResult("취소할 양자 철수가 없습니다.", frame);
                            audioPool.PlayUi("quantum_evacuation_failed");
                        }
                        continue;
                    }
                    if (data.Sequence != 0 && (data.Sequence == evacuationCommand || data.Sequence == audioEvacuationCast.Sequence))
                    {
                        if (data.Sequence == evacuationCommand) evacuationCommand = 0;
                        bool interrupted = data.Sequence == audioEvacuationCast.Sequence && entry.Tick < audioEvacuationCast.EndTick;
                        if (data.Sequence == audioEvacuationCast.Sequence) audioEvacuationCast = default;
                        if (evacuationCancelCommand != 0) continue;
                        hud.ShowEvacuationResult(interrupted ? "양자 철수 시전 취소" :
                            (CommandFailure)data.Detail == CommandFailure.InvalidPlacement ? "철수할 빈 공간을 확보하지 못했습니다." :
                            "지금은 양자 철수를 할 수 없습니다.", frame);
                        audioPool.PlayUi(interrupted ? "quantum_evacuation_interrupted" : "quantum_evacuation_failed");
                    }
                    else if (pendingConstruction != 0 && data.Sequence == pendingConstruction)
                    {
                        var failure = (CommandFailure)data.Detail;
                        pendingConstruction = 0;
                        hud.ConstructionResult(pendingDemolition ? "지금은 이 시설을 철거할 수 없습니다." :
                            CombatHud.FailureMessage(failure), announce: pendingDemolition);
                        if (failure == CommandFailure.InsufficientCores) hud.ShowInsufficientCores(now);
                        audioPool.PlayUi("facility_construction_rejected");
                    }
                    else if (data.Sequence == recallCommand || data.Sequence == audioRecallCastSequence)
                    {
                        if (data.Sequence == recallCommand) recallCommand = 0;
                        var failure = (CommandFailure)data.Detail;
                        bool observedCast = data.Sequence == audioRecallCastSequence;
                        if (observedCast) audioRecallCastSequence = 0;
                        hud.RecallFailed(failure);
                        audioPool.PlayUi(observedCast && failure == CommandFailure.RecallInterrupted
                            ? "quantum_recall_interrupted" : "quantum_recall_failed");
                    }
                    else
                    {
                        hud.CommandFailed((CommandFailure)data.Detail);
                        if (pendingMoveAudio.Sequence == data.Sequence) pendingMoveAudio = default;
                        audioPool.PlayUi("command_rejected");
                    }
                    continue;
                }
                if (data.Kind == SimEventKind.CommandApplied)
                {
                    if (data.Detail == (int)CommandKind.Evacuate) continue;
                    if (data.Detail == (int)CommandKind.CancelEvacuation)
                    {
                        if (data.OwnerId != connection.PlayerId) continue;
                        bool wasPending = data.Sequence == evacuationCancelCommand;
                        if (wasPending) evacuationCancelCommand = 0;
                        if (evacuationCancelCommand == 0 && evacuationCommand <= data.Sequence &&
                            !frame.Evacuation.IsCasting && !frame.Evacuation.Used)
                        {
                            evacuationCommand = 0;
                            audioEvacuationCast = default;
                            hud.ShowEvacuationResult("양자 철수 시전 취소", frame);
                            audioPool.PlayUi("quantum_evacuation_interrupted");
                        }
                        else if (wasPending && frame.Evacuation.IsCasting) hud.ShowEvacuationResult(null, frame);
                        continue;
                    }
                    if (data.Detail == (int)CommandKind.QuickTransfer)
                    {
                        PresentConfirmedQuickTransfer(data);
                        continue;
                    }
                    if (data.Detail == (int)CommandKind.AcknowledgeJourney) continue;
                    if (data.Detail == (int)CommandKind.Recall)
                    {
                        // 시전 여부는 서버 상태가 알려 주므로 접수 대기만 해제한다.
                        if (recallCommand == data.Sequence) recallCommand = 0;
                        audioRecallCastSequence = data.Sequence;
                        continue;
                    }
                    if (data.Detail == (int)CommandKind.CancelTraining)
                    {
                        hud.TrainingCanceled();
                        audioPool.PlayUi("training_order_cancelled_refunded");
                        continue;
                    }
                    if (data.Sequence != pendingConstruction || pendingConstruction == 0) continue;
                    pendingConstruction = 0;
                    if (data.Detail == (int)CommandKind.Demolish)
                    {
                        // 철거된 시설의 카드가 닫혀도 완료 메시지를 확인할 수 있게 한다.
                        hud.ConstructionResult("시설 철거 완료", announce: true);
                        continue;
                    }
                    audioPool.PlayUi((CommandKind)data.Detail switch
                    {
                        CommandKind.UpgradeBase => "primordial_core_level_up",
                        CommandKind.UpgradeFacility => "facility_upgrade_completed",
                        _ => "facility_construction_started"
                    });
                    hud.ConstructionResult((CommandKind)data.Detail switch
                    {
                        CommandKind.UpgradeBase => "원시핵 업그레이드 완료",
                        CommandKind.UpgradeFacility => "시설 업그레이드 완료",
                        _ => "시설 건설 시작"
                    });
                    continue;
                }
                if (data.Kind == SimEventKind.Death && data.EntityId > 0 && data.EntityKind == ObservedEntityKind.Unit)
                {
                    timeline.ResolveDeath(data.EntityId, entry.Tick);
                    unitObservationChanged = true;
                }
                if (data.Kind == SimEventKind.Converted && data.EntityId > 0 && data.OwnerId > 0)
                {
                    timeline.ResolveConversion(data.EntityId, entry.Tick, data.OwnerId, data.Amount);
                    unitObservationChanged = true;
                }
                // 구출의 전향 이력과 분대는 사건으로 추측하지 않고 최신 NetworkUnit 관측을 유지한다.
                if (frame.SpatialReady) visuals.Play(entry, playElementalAudio);
            }
            if (unitObservationChanged) ObserveBattleMusicSight();
            RefreshMapUnits();
            PresentRally();
        }

        private void ObserveClock(long tick)
        {
            if (tick < latestServerTick) return;
            latestServerTick = tick; serverReceipt = Time.realtimeSinceStartupAsDouble;
        }

        private void Disconnect()
        { defeated = victorious = false; DisconnectTransport(); if (presentation != null) presentation.Clear(); if (ready) Show(ConnectionState.Disconnected, string.Empty); }

        private void DisconnectTransport()
        {
            ResetOpening();
            openingEntryAudioPending = false;
            CancelInputGestures();
            ResetMovementDispatch();
            ResetQuickTransferFeedback();
            ResetObservedAudio();
            ResetBattleMusic();
            audioMigrating = false;
            buildingMemory.Clear();
            pendingJourneyId = 0;
            evacuationCommand = evacuationCancelCommand = 0;
            hud?.ResetEvacuation();
            pendingRally = 0;
            pendingConstruction = 0;
            recallCommand = 0;
            rallyingCount = waitingGarrisonCount = 0;
            garrisonArrivals = 0;
            rallyNoticeUntil = 0;
            if(hud!=null)hud.ResetHud();if(visuals!=null)visuals.Clear();
            chat?.Reset();
            cheats?.Bind(null);
            tutorialGuide?.Bind(null, input != null ? input.Controls : null);
            if (connection == null) return;
            if (connection.FinalJourney.Id > 0) FinalJourney = connection.FinalJourney;
            // 승리·패배·중도 이탈·연결 실패·씬 종료가 모두 이 정리를 거치므로 여기서 로컬 전장 경험치를 한 번 준다.
            flow?.FinishLocalSession(connection);
            connection.FogChanged -= OnFogChanged; connection.UnitsForgotten -= OnForgotten;
            connection.WorldConfigured -= ConfigureWorld;
            connection.MigrationChanged -= OnMigration;
            connection.GameplayReceived-=OnGameplay;connection.EntitiesForgotten-=OnEntitiesForgotten;connection.CommandResponse-=OnCommandResponse;
            connection.PoseReceived -= OnPose; connection.UnitsReceived -= OnUnits; connection.Dispose(); connection = null;
        }

        private void Show(ConnectionState state, string detail)
        {
            if (displayedState == state && displayedDetail == detail && detail.Length > 0) return;
            if (state == ConnectionState.Connected && displayedState != ConnectionState.Connected)
            {
                openingEntryAudioPending = OpeningHidesBattlefieldUi;
                if (OpeningInProgress) TickOpening();
                if (!openingEntryAudioPending) BeginBattleAudio(firstConnection: true);
                if (!managedSession && connection?.Resumed == true) audioPool.PlayUi("reconnection_succeeded");
            }
            displayedState = state;
            displayedDetail = detail;
        }

        private void OnDisable()
        {
            ready = false;
            if(hud!=null)
            {
                hud.PlayUiCue = null;
                hud.TrainRequested-=Train;
                hud.TrainingCancelRequested -= CancelTraining;
                hud.SquadSelected -= HandleSquadButton;
                hud.RecallRequested -= Recall;
                hud.EvacuationRequested -= Evacuate;
                hud.BuildRequested -= Build;
                hud.UpgradeRequested -= Upgrade;
                hud.FacilityUpgradeRequested -= UpgradeFacility;
                hud.FacilityDemolishRequested -= DemolishFacility;
                hud.MapFocusRequested -= InspectMap;
                hud.MapMovePointerChanged -= OnMapMovePointer;
                hud.CameraCenterRequested -= CenterCamera;
                hud.BaseFocusRequested -= FocusBase;
                if (flow != null)
                {
                    hud.DashboardRequested -= flow.OpenDashboard;
                }
            }
            DisconnectTransport(); if (input != null) input.Release(); if (presentation != null) presentation.Clear();
            Application.runInBackground = previousBackground;
        }

        internal static string FailureText(JoinFailure failure, string error)
        {
            switch (failure)
            {
                case JoinFailure.DataMismatch: return "서버와 게임 데이터가 다릅니다.";
                case JoinFailure.VersionMismatch: return "서버와 통신 버전이 다릅니다.";
                case JoinFailure.InvalidElement: return "허용되지 않은 시작 원소입니다.";
                case JoinFailure.WorldFull: return "서버가 가득 찼거나 안전한 시작 위치가 없습니다.";
                case JoinFailure.InvalidNickname: return "서버가 닉네임을 거절했습니다. 타이틀에서 닉네임을 확인하세요.";
                case JoinFailure.InvalidResumeKey: return "서버가 저장된 복귀 키를 확인하지 못했습니다.";
                case JoinFailure.AlreadyConnected: return "이미 이 계정으로 접속 중입니다.";
                case JoinFailure.RoomStarted: return "이 방의 게임이 시작됐습니다. 복귀 가능한 참가자만 입장할 수 있습니다.";
                case JoinFailure.StorageUnavailable: return "서버에 접속 정보를 저장하지 못했습니다.";
                default: return string.IsNullOrEmpty(error) ? "연결이 종료됐습니다." : "연결 종료: " + error;
            }
        }
    }
}

using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Client.Camera;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.Input;
using ElementalLegion.Client.Legion;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    /// <summary>
    /// 실제 키보드·마우스 입력이 전장 입력 처리(<see cref="ClientBootstrap"/>)와 메뉴 흐름을 거쳐 로컬 튜토리얼 세션의 목표 판정까지
    /// 닿는지 확인한다. 세션은 실제 인프로세스 튜토리얼 연결이며, 명령은 세션이 적용해야 목표가 채워진다.
    /// </summary>
    public sealed class TutorialInputTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private InputTestFixture fixture;
        private GameObject root;
        private ClientBootstrap bootstrap;
        private LegionInput input;
        private CombatHud hud;
        private Keyboard keyboard;
        private Mouse mouse;
        private GameRules rules;
        private NetworkSettings settings;
        private ControlBindings controls;
        private ObservatoryUi ui;
        private TutorialGuide guide;
        private ClientConnection connection;

        [SetUp]
        public void SetUp()
        {
            fixture = new InputTestFixture();
            fixture.Setup();
            keyboard = InputSystem.AddDevice<Keyboard>();
            keyboard.MakeCurrent();
            mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            bootstrap = root.GetComponent<ClientBootstrap>();
            input = root.GetComponent<LegionInput>();
            hud = root.GetComponentInChildren<CombatHud>(true);
            // 실제 전장 씬(Legion.unity)과 같은 전술 HUD 구성을 쓴다. Q·E 관리 단축키는 이 구성에서 동작한다.
            var hudSettings = new SerializedObject(hud);
            hudSettings.FindProperty("useElementalHudFrame").boolValue = true;
            hudSettings.ApplyModifiedPropertiesWithoutUndo();
            Invoke(bootstrap, "OnEnable");
            var document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            rules = new GameRules(document);
            settings = new NetworkSettings(document);
            ui = new ObservatoryUi(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Settings/UI/LegionUiSDF.asset"));
            hud.BuildObservatory(ui, rules, root.GetComponent<ElementalVisuals>());
            controls = new ControlBindings();
            input.Apply(controls);
            hud.ApplyPreferences(controls, 100);
            // 실제 흐름(AttachFlow)처럼 목표 카드를 만들어 두면 연결 교체 때 다시 묶인다.
            guide = new TutorialGuide(root.transform, ui, hud);
            typeof(ClientBootstrap).GetField("tutorialGuide", Hidden).SetValue(bootstrap, guide);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                var inputAsset = typeof(LegionInput).GetField("instance", Hidden);
                var asset = (InputActionAsset)inputAsset.GetValue(input);
                if (asset != null) Object.DestroyImmediate(asset);
                inputAsset.SetValue(input, null);
                Invoke(bootstrap, "OnDisable");
            }
            finally
            {
                connection?.Dispose();
                Object.DestroyImmediate(root);
                fixture.TearDown();
            }
        }

        [Test]
        public void KeyboardAndMouseInputReachesTutorialObjectives()
        {
            connection = StartTutorial();
            Assert.That(connection.Tutorial.Stage, Is.EqualTo(TutorialStages.Movement));

            // 키 재설정: B 대신 N으로 본진 보기를 바꾸면 B는 아무 목표도 채우지 않는다.
            Assert.That(controls.TrySet(ControlBindings.BaseFocus, Key.N, out _), Is.True);
            Tap(Key.B);
            Assert.That(Done(TutorialObjective.BaseFocus), Is.False, "재설정 전 키가 여전히 동작합니다.");
            Tap(Key.N);
            Assert.That(Done(TutorialObjective.BaseFocus), Is.True, "재설정한 본진 보기 키");

            Tap(Key.Digit2);
            Assert.That(Done(TutorialObjective.SelectFieldSquad), Is.True, "2: 야전 분대 선택");
            Tap(Key.Digit4);
            Assert.That(Done(TutorialObjective.SelectGarrison), Is.True, "4: 수비대 선택");
            Tap(Key.Digit5);
            Assert.That(Done(TutorialObjective.SelectAllField), Is.True, "5: 야전 전체 선택");
            Tap(Key.Digit1);

            // 1을 누른 채 2: 1번 분대에서 2번 분대로 병력을 보낸다.
            foreach (Key[] frame in new[] { new[] { Key.Digit1 }, new[] { Key.Digit1, Key.Digit2 }, new Key[0] })
            {
                Hold(frame);
                Invoke(bootstrap, "ApplyGameplayKeys", input.ReadSquadShortcut(true));
            }
            Assert.That(Pump(() => Done(TutorialObjective.QuickTransfer)), Is.True, "번호 홀드+목적 번호 전송");

            // G 집결: 서버가 대기 수비대를 알린 뒤에만 보낸다.
            Assert.That(Pump(() => (int)Field("waitingGarrisonCount") > 0), Is.True, "대기 수비대 관측");
            Tap(Key.G);
            Assert.That(Pump(() => Done(TutorialObjective.Rally)), Is.True, "G: 집결이 세션에 적용");

            // 화면 우클릭 이동과 Shift+우클릭 경유점.
            var camera = (LegionCamera)Field("legionCamera");
            System.Numerics.Vector2 squad = connection.Gameplay.State.Squads[0].Position;
            camera.SnapFollow(squad, squad);
            RightClick(shift: false);
            Assert.That(Pump(() => Done(TutorialObjective.MoveClick)), Is.True, "우클릭 이동");
            RightClick(shift: true);
            Assert.That(Pump(() => Done(TutorialObjective.Waypoint)), Is.True, "Shift+우클릭 경유점");

            // 마우스 휠 확대와 미니맵 좌클릭.
            InputSystem.QueueStateEvent(mouse, new MouseState { position = camera.View.pixelRect.center, scroll = new Vector2(0, 120) });
            InputSystem.Update();
            Invoke(bootstrap, "ApplyCameraPointer");
            Assert.That(Done(TutorialObjective.Zoom), Is.True, "휠 확대");
            var map = (RectTransform)hud.Map.transform;
            Canvas.ForceUpdateCanvases();
            var press = new PointerEventData(null)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, map.TransformPoint(map.rect.center))
            };
            ExecuteEvents.Execute(hud.Map.gameObject, press, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(hud.Map.gameObject, press, ExecuteEvents.pointerUpHandler);
            Assert.That(Done(TutorialObjective.MinimapCamera), Is.True, "미니맵 좌클릭");

            // 원소핵은 강화·양성 단계에서 채워 준다. 그 단계까지 넘긴 뒤 Q로 양성 창을 열어 주력 원소를 양성하고,
            // Shift를 누른 채 다시 고르면 모든 응집로에 주문한다. 두 목표는 따로 채워진다.
            while (connection.Tutorial.Stage < TutorialStages.Growth) Assert.That(connection.SkipTutorialStage(), Is.True);
            Assert.That(Pump(() => connection.Gameplay.State.CoreBalance > 0), Is.True, "양성 단계 원소핵 보충");
            Tap(Key.Q);
            Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.Training), "Q: 양성 창");
            int main = connection.Gameplay.State.MainElement;
            Button trainButton = root.GetComponentsInChildren<Button>().First(button => button.name == $"Train{main}");
            trainButton.onClick.Invoke();
            Assert.That(Pump(() => Done(TutorialObjective.Train)), Is.True, "Q 양성");
            Assert.That(Done(TutorialObjective.TrainEachForge), Is.False, "Shift 없이 전체 양성이 채워졌습니다.");
            Hold(Key.LeftShift);
            trainButton.onClick.Invoke();
            Hold();
            Assert.That(Pump(() => Done(TutorialObjective.TrainEachForge)), Is.True, "Shift 전체 양성");

            // 목표 카드는 실제 연결의 진행도를 따른다.
            guide.Tick(visible: true, blocked: false);
            Assert.That(guide.IsVisible, Is.True);
            StringAssert.StartsWith($"튜토리얼 {TutorialStages.Growth + 1}/10", guide.Heading);
        }

        [Test]
        public void CoreUpgradeIsGuidedFromTheBaseBuildingToItsCardButton()
        {
            connection = StartTutorial();
            while (connection.Tutorial.Stage < TutorialStages.Growth) Assert.That(connection.SkipTutorialStage(), Is.True);
            Assert.That(Pump(() => connection.Gameplay.State.CoreBalance >= rules.UpgradeCost(2)), Is.True, "업그레이드 비용 보충");
            GameplayFrame frame = connection.Gameplay.State;
            hud.Apply(frame);
            BuildingView core = default;
            foreach (BuildingView building in frame.Buildings)
                if (building.Kind == BuildingKind.Base && building.OwnerId == frame.PlayerId) core = building;
            Assert.That(core.Id, Is.Not.Zero, "내 원시핵 관측");
            guide.Tick(visible: true, blocked: false);
            StringAssert.Contains("원시핵 클릭", guide.Objective(0));
            StringAssert.DoesNotContain("건설 창", guide.Objective(0));

            var camera = (LegionCamera)Field("legionCamera");
            var visuals = root.GetComponent<ElementalVisuals>();
            // 원시핵이 화면에 없으면 먼저 본진 보기 버튼을 가리킨다.
            var far = new System.Numerics.Vector2(core.Position.X + 200, core.Position.Y);
            camera.SnapFollow(far, far);
            Assert.That(hud.TutorialTarget(TutorialObjective.UpgradeBase),
                Is.Not.Null.And.SameAs(hud.TutorialTarget(TutorialObjective.BaseFocus)), "화면 밖 원시핵");

            // 화면에 있으면 원시핵 건물 자체를 감싼다.
            camera.SnapFollow(core.Position, core.Position);
            Canvas.ForceUpdateCanvases();
            RectTransform marker = hud.TutorialTarget(TutorialObjective.UpgradeBase);
            Assert.That(marker, Is.Not.Null);
            Assert.That(marker.name, Is.EqualTo("Tutorial base marker"));
            Vector2 onScreen = camera.View.WorldToScreenPoint(visuals.VisualBuildingBounds(core).center);
            Assert.That(RectTransformUtility.RectangleContainsScreenPoint(marker, onScreen, null), Is.True, "표식이 원시핵 위에 있습니다.");
            guide.Tick(visible: true, blocked: false);
            Assert.That(guide.HighlightVisible, Is.True);

            // 원시핵을 클릭하면 카드의 업그레이드 버튼으로 옮겨 가고, 그 버튼이 실제로 업그레이드한다.
            InputSystem.QueueStateEvent(mouse, new MouseState { position = onScreen });
            InputSystem.Update();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = onScreen }.WithButton(MouseButton.Left));
            InputSystem.Update();
            hud.TickBuildingPointer(true, false);
            Assert.That(hud.CurrentPanel, Is.EqualTo(HudPanelKind.BuildingInfo), "원시핵 클릭으로 카드 열기");
            RectTransform button = hud.TutorialTarget(TutorialObjective.UpgradeBase);
            Assert.That(button, Is.Not.Null);
            StringAssert.Contains("원시핵 Lv2 업그레이드", button.GetComponentInChildren<TMP_Text>().text);
            button.GetComponent<Button>().onClick.Invoke();
            Assert.That(Pump(() => Done(TutorialObjective.UpgradeBase)), Is.True, "카드 버튼 업그레이드");
        }

        [Test]
        public void ClosingTheCoreCardReturnsTheHighlightToTheBase()
        {
            RectTransform button = OpenCoreCard(out Vector2 core);
            button.parent.GetComponentsInChildren<Button>().Single(item => item.name == "×").onClick.Invoke();
            Assert.That(button.gameObject.activeInHierarchy, Is.False);
            RectTransform target = hud.TutorialTarget(TutorialObjective.UpgradeBase);
            Assert.That(target, Is.Not.Null);
            Assert.That(target.name, Is.EqualTo("Tutorial base marker"), "닫힌 카드의 버튼을 계속 가리킵니다.");

            // 빈 곳을 거쳐 원시핵을 다시 클릭하면 같은 버튼을 다시 가리킨다.
            PointAt(new Vector2(2, 2), pressed: false);
            PointAt(core, pressed: true);
            Assert.That(hud.TutorialTarget(TutorialObjective.UpgradeBase), Is.SameAs(button));
        }

        [Test]
        public void CoreShortageKeepsTheUpgradeButtonClickableWithAReason()
        {
            // 튜토리얼 세션은 핵을 채워 주므로 부족한 관측은 직접 만든다.
            RectTransform button = OpenCoreCard(out Vector2 core);
            GameplayFrame frame = connection.Gameplay.State;
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.CoreBalance)).SetValue(frame, 0L);
            hud.Apply(frame);
            PointAt(core, pressed: false);
            Assert.That(hud.TutorialTarget(TutorialObjective.UpgradeBase), Is.SameAs(button));
            Assert.That(button.GetComponent<Button>().IsInteractable(), Is.True);
            StringAssert.Contains($"핵 {rules.UpgradeCost(2)}개 부족", button.GetComponentInChildren<TMP_Text>().text);
        }

        [Test]
        public void DisabledUpgradeButtonIsNotHighlightedWhileAwaitingTheServer()
        {
            RectTransform button = OpenCoreCard(out Vector2 core);
            hud.ConstructionResult("업그레이드 명령 확인 중…", pending: true);
            PointAt(core, pressed: false);
            Assert.That(button.gameObject.activeInHierarchy, Is.True);
            Assert.That(button.GetComponent<Button>().IsInteractable(), Is.False);
            Assert.That(hud.TutorialTarget(TutorialObjective.UpgradeBase) == null, Is.True, "누를 수 없는 버튼을 강조합니다.");
            guide.Tick(visible: true, blocked: false);
            Assert.That(guide.HighlightVisible, Is.False);

            // 응답이 오거나 시간이 지나 대기가 풀리면 다시 버튼을 가리킨다.
            hud.ConstructionResult(string.Empty);
            PointAt(core, pressed: false);
            Assert.That(hud.TutorialTarget(TutorialObjective.UpgradeBase), Is.SameAs(button));
        }

        /// <summary>강화 단계에서 전장의 원시핵을 실제 좌클릭해 카드를 열고 업그레이드 버튼을 돌려준다.</summary>
        private RectTransform OpenCoreCard(out Vector2 onScreen)
        {
            connection = StartTutorial();
            while (connection.Tutorial.Stage < TutorialStages.Growth) Assert.That(connection.SkipTutorialStage(), Is.True);
            Assert.That(Pump(() => connection.Gameplay.State.CoreBalance >= rules.UpgradeCost(2)), Is.True, "업그레이드 비용 보충");
            GameplayFrame frame = connection.Gameplay.State;
            hud.Apply(frame);
            BuildingView core = default;
            foreach (BuildingView building in frame.Buildings)
                if (building.Kind == BuildingKind.Base && building.OwnerId == frame.PlayerId) core = building;
            var camera = (LegionCamera)Field("legionCamera");
            camera.SnapFollow(core.Position, core.Position);
            Canvas.ForceUpdateCanvases();
            onScreen = camera.View.WorldToScreenPoint(root.GetComponent<ElementalVisuals>().VisualBuildingBounds(core).center);
            PointAt(onScreen, pressed: true);
            RectTransform button = hud.TutorialTarget(TutorialObjective.UpgradeBase);
            Assert.That(button, Is.Not.Null);
            StringAssert.Contains("원시핵 Lv2 업그레이드", button.GetComponentInChildren<TMP_Text>().text);
            return button;
        }

        private void PointAt(Vector2 screen, bool pressed)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
            InputSystem.Update();
            if (pressed)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen }.WithButton(MouseButton.Left));
                InputSystem.Update();
            }
            hud.TickBuildingPointer(true, false);
        }

        [Test]
        public void ShiftAndSiegeGuidanceExplainsTheActualRules()
        {
            connection = StartTutorial();
            while (connection.Tutorial.Stage < TutorialStages.Growth) Assert.That(connection.SkipTutorialStage(), Is.True);
            guide.Tick(visible: true, blocked: false);
            StringAssert.Contains("자연 원소=응집로, 에너지 원소=점화로", guide.IntroText);
            StringAssert.Contains("1기씩 동시에", guide.IntroText);
            StringAssert.Contains("양성소가 1개면 그냥 클릭한 것과 같습니다", guide.IntroText);
            Assert.That(guide.Describe(TutorialObjective.TrainEachForge), Is.EqualTo("Shift+원소 클릭: 응집로마다 1기씩 동시 주문"));

            while (connection.Tutorial.Stage < TutorialStages.Siege) Assert.That(connection.SkipTutorialStage(), Is.True);
            guide.Tick(visible: true, blocked: false);
            int seconds = Mathf.RoundToInt(connection.WorldRules.SiegeWarningTicks / (float)connection.WorldRules.TickRate);
            StringAssert.Contains($"처음 때리면 {seconds}초 동안 원시핵이 보호", guide.IntroText);
            StringAssert.Contains($"{seconds}초 뒤부터 저절로 피해", guide.IntroText);
            Assert.That(guide.Objective(0), Is.EqualTo($"○ 상대 원시핵 때리기 ({seconds}초 보호 시작)"));
            Assert.That(guide.Objective(1), Is.EqualTo($"○ {seconds}초 뒤에도 계속 공격해 파괴"));
        }

        [TestCase(true, true, "메인으로", "Title")]
        [TestCase(false, true, "방 목록으로", "Title")]
        [TestCase(false, false, "방 목록으로", "ServerBrowser")]
        public void ResultButtonCaptionAndDestinationFollowTheMode(bool tutorial, bool local, string caption, string destination)
        {
            ClientFlow flow = CreateFlow(out GameObject holder);
            try
            {
                Set(flow, "tutorialSession", tutorial);
                Set(flow, "singleplayerSession", local);
                Set(flow, "rules", rules);
                var open = (System.Collections.IEnumerator)Invoke(flow, "OpenDefeat");
                while (open.MoveNext()) { }
                var result = (ClientScreen)typeof(ClientFlow).GetField("defeat", Hidden).GetValue(flow);
                Assert.That(result.GetComponentsInChildren<Button>(true).Count(button => button.name == caption), Is.EqualTo(1));
                Assert.That(typeof(ClientFlow).GetProperty("ResultDestination", Hidden).GetValue(flow), Is.EqualTo(destination));
            }
            finally
            {
                foreach (GameObject leftover in SceneManager.GetActiveScene().GetRootGameObjects().Where(item => item.name == "Defeat"))
                    Object.DestroyImmediate(leftover);
                DestroyFlow(holder);
            }
        }

        [Test]
        public void EscapeMenuReportsThroughTheFlow()
        {
            connection = StartTutorial();
            ClientFlow flow = CreateFlow(out GameObject holder);
            try
            {
                Tap(Key.Escape, keep: true);
                Assert.That(controls.Pressed(ControlBindings.Menu), Is.True, "Esc가 메뉴 슬롯에 묶여 있습니다.");
                // 흐름의 Update는 창 초점이 없으면 키를 무시한다. 배치 실행에는 초점이 없어 Update가 부를 메뉴 열기를 직접 부른다.
                if (Application.isFocused) Invoke(flow, "Update");
                else Invoke(flow, "ShowMenu");
                Hold();
                Assert.That(Done(TutorialObjective.Menu), Is.True, "Esc 메뉴");
            }
            finally { DestroyFlow(holder); }
        }

        [Test]
        public void TabDashboardReportsWhenTheWindowIsFocused()
        {
            connection = StartTutorial();
            ClientFlow flow = CreateFlow(out GameObject holder);
            try
            {
                Tap(Key.Tab, keep: true);
                Assert.That(controls.Pressed(ControlBindings.Dashboard), Is.True, "Tab이 현황판 슬롯에 묶여 있습니다.");
                Hold();
                if (!Application.isFocused)
                    Assert.Ignore("배치 모드는 창 초점이 없어 현황판 열기(초점 필요)를 실행할 수 없다. 키 연결만 확인했다.");
                Invoke(flow, "OpenDashboard", Vector2.zero, true);
                Assert.That(Done(TutorialObjective.Dashboard), Is.True, "Tab 현황판");
                Invoke(flow, "CancelPendingDashboard");
            }
            finally { DestroyFlow(holder); }
        }

        private ClientFlow CreateFlow(out GameObject holder)
        {
            holder = new GameObject("Tutorial flow");
            var flow = holder.AddComponent<ClientFlow>();
            Set(flow, "game", bootstrap);
            Set(flow, "controls", controls);
            Set(flow, "ui", ui);
            Set(flow, "preferences", new ClientPreferences());
            Set(flow, "primary", SceneManager.GetActiveScene());
            return flow;
        }

        private static void DestroyFlow(GameObject holder)
        {
            foreach (GameObject leftover in SceneManager.GetActiveScene().GetRootGameObjects().Where(item => item.name == "Field menu"))
                Object.DestroyImmediate(leftover);
            Object.DestroyImmediate(holder);
        }

        [Test]
        public void LeavingAndRestartingStartsTheTutorialFromTheFirstStage()
        {
            connection = StartTutorial();
            Assert.That(connection.SkipTutorialStage(), Is.True);
            Assert.That(connection.SkipTutorialStage(), Is.True);
            Tap(Key.Digit5);
            guide.Tick(visible: true, blocked: false);
            StringAssert.StartsWith("튜토리얼 3/10", guide.Heading);
            ClientConnection first = connection;

            // 메뉴의 나가기와 같은 경로로 세션을 끝낸다.
            bootstrap.EndSession();
            Assert.That(first.State, Is.EqualTo(ConnectionState.Disconnected));
            guide.Tick(visible: true, blocked: false);
            Assert.That(guide.IsVisible, Is.False, "나간 뒤 목표 카드가 남아 있습니다.");
            Assert.That(Field("connection"), Is.Null);

            connection = StartTutorial();
            Assert.That(connection, Is.Not.SameAs(first));
            Assert.That(connection.Tutorial.Stage, Is.EqualTo(TutorialStages.Movement));
            Assert.That(connection.Tutorial.DoneMask, Is.Zero, "이전 판의 목표가 이어졌습니다.");
            guide.Tick(visible: true, blocked: false);
            StringAssert.StartsWith("튜토리얼 1/10", guide.Heading);
            Assert.That(guide.Objective(0), Does.StartWith("○"));

            // 튜토리얼을 나가 캠페인을 시작하면 보고·목표 카드가 동작하지 않는다.
            bootstrap.EndSession();
            var campaign = new ClientConnection(rules, settings) { DeferGameplay = true };
            campaign.ConnectSingleplayer(rules.StartingElements[0], "별의씨앗", startImmediately: true, initialAiCount: 1, openingEnabled: false);
            bootstrap.AdoptConnection(campaign);
            connection = campaign;
            Assert.That(campaign.IsTutorial, Is.False);
            Tap(Key.Digit5);
            Assert.That(campaign.ReportTutorialAction(TutorialObjective.Menu), Is.False);
            guide.Tick(visible: true, blocked: false);
            Assert.That(guide.IsVisible, Is.False);
        }

        // ---- 도우미 ----

        private ClientConnection StartTutorial()
        {
            var transport = new ClientConnection(rules, settings) { DeferGameplay = true };
            transport.ConnectTutorial(rules.StartingElements[0], "별의씨앗");
            Assert.That(transport.State, Is.EqualTo(ConnectionState.Connected));
            bootstrap.AdoptConnection(transport);
            // 배치 실행 창에는 초점이 없어 HUD 입력이 잠긴다. 실제 창이 초점을 얻을 때와 같은 알림으로 연다.
            Invoke(bootstrap, "OnApplicationFocus", true);
            connection = transport;
            Assert.That(Pump(() => transport.Gameplay.State.Tick >= 0 && ((MovementPrediction)Field("prediction")).Ready), Is.True,
                "첫 전장 상태를 받지 못했습니다.");
            return transport;
        }

        private bool Done(TutorialObjective objective) => connection.Tutorial.IsDone(objective);

        /// <summary>실제 시간으로 로컬 세션을 돌리며 이동 명령 전송과 응답 수신을 반복한다.</summary>
        private bool Pump(Func<bool> until, double seconds = 5)
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < seconds)
            {
                connection.Poll();
                Invoke(bootstrap, "TickMovement", System.Numerics.Vector2.Zero, (double)rules.DeltaTime);
                if (until()) return true;
                Thread.Sleep(5);
            }
            return until();
        }

        private void Hold(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            InputSystem.Update();
        }

        /// <summary>키를 눌렀다 떼며, 프레임마다 전장 키 처리(Update와 같은 메서드)를 부른다.</summary>
        private void Tap(Key key, bool keep = false)
        {
            Hold(key);
            if (keep) return;
            Invoke(bootstrap, "ApplyGameplayKeys", input.ReadSquadShortcut(true));
            Hold();
            Invoke(bootstrap, "ApplyGameplayKeys", input.ReadSquadShortcut(true));
        }

        /// <summary>화면 중앙을 우클릭한다. 지면 투영·Shift 판정은 전장 우클릭 처리가 직접 한다.</summary>
        private void RightClick(bool shift)
        {
            var camera = (LegionCamera)Field("legionCamera");
            Vector2 cursor = camera.View.pixelRect.center;
            if (shift) Hold(Key.LeftShift);
            // Update는 매 프레임 우클릭 상태를 관찰한다. 연결 교체 뒤 막힌 제스처는 버튼을 뗀 프레임을 본 뒤에 풀린다.
            InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor });
            InputSystem.Update();
            Invoke(bootstrap, "HandleWorldRightClick", true, false);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor }.WithButton(MouseButton.Right));
            InputSystem.Update();
            Invoke(bootstrap, "HandleWorldRightClick", true, false);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor });
            InputSystem.Update();
            Invoke(bootstrap, "HandleWorldRightClick", true, false);
            if (shift) Hold();
        }

        private object Field(string name) => typeof(ClientBootstrap).GetField(name, Hidden).GetValue(bootstrap);

        private static void Set(object target, string name, object value) =>
            target.GetType().GetField(name, Hidden).SetValue(target, value);

        private static object Invoke(object target, string name, params object[] arguments)
        {
            MethodInfo method = target.GetType().GetMethods(Hidden)
                .Single(item => item.Name == name && item.GetParameters().Length == arguments.Length);
            return method.Invoke(target, arguments);
        }
    }
}

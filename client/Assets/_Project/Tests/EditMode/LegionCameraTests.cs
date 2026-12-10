using System.Linq;
using System.Reflection;
using ElementalLegion.Client.Camera;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.Input;
using ElementalLegion.Client.Legion;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using WorldPoint = System.Numerics.Vector2;

namespace ElementalLegion.Client.Tests
{
    public sealed class LegionCameraTests
    {
        [TestCase(1, 1, false)]
        [TestCase(1, 1, true)]
        [TestCase(1, 2, false)]
        [TestCase(2, 1, false)]
        [TestCase(4, 1, false)]
        [TestCase(8, 1, false)]
        [TestCase(7, 1, false)]
        public void GuardChordPreservesSelectionAndFocus(byte selectionMask, byte target, bool selectFromHud)
        {
            var fixture = new InputTestFixture();
            fixture.Setup();
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            var bootstrap = root.GetComponent<ClientBootstrap>();
            var input = root.GetComponent<LegionInput>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            var rules = new GameRules(document);
            using var connection = new ClientConnection(rules, new NetworkSettings(document));
            var connectionField = typeof(ClientBootstrap).GetField("connection", flags);
            try
            {
                typeof(ClientBootstrap).GetMethod("OnEnable", flags).Invoke(bootstrap, null);
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.State)).SetValue(connection, ConnectionState.Connected);
                connectionField.SetValue(bootstrap, connection);
                var keyboard = InputSystem.AddDevice<Keyboard>();
                keyboard.MakeCurrent();
                input.Apply(new ControlBindings());
                input.ReadSquadShortcut(true);
                var selection = (SquadControlState)typeof(ClientBootstrap).GetField("squadControl", flags).GetValue(bootstrap);
                if (selectFromHud)
                {
                    var hud = root.GetComponentInChildren<CombatHud>(true);
                    var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Settings/UI/LegionUiSDF.asset");
                    hud.BuildObservatory(new ObservatoryUi(font), rules, root.GetComponent<ElementalVisuals>());
                    var buttons = (Button[])typeof(CombatHud).GetField("squadButtons", flags).GetValue(hud);
                    buttons[0].onClick.Invoke();
                    Assert.That((ulong)typeof(ClientBootstrap).GetField("sequence", flags).GetValue(bootstrap), Is.EqualTo(1UL));
                }
                else selection.Select(selectionMask);
                var predictionField = typeof(ClientBootstrap).GetField("prediction", flags);
                var prediction = new MovementPrediction(rules);
                predictionField.SetValue(bootstrap, prediction);
                var camera = root.GetComponentInChildren<LegionCamera>(true);
                var center = new WorldPoint(100, 100);
                camera.ConfigureVision(rules);
                camera.SnapFollow(center, center);
                var destination = target == 1 ? Key.Digit1 : Key.Digit2;
                var apply = typeof(ClientBootstrap).GetMethod("ApplySquadShortcut", flags);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit4));
                InputSystem.Update();
                apply.Invoke(bootstrap, new object[] { input.ReadSquadShortcut(true) });
                Assert.That(input.PendingFromSquad, Is.EqualTo(4));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit4, destination));
                InputSystem.Update();
                apply.Invoke(bootstrap, new object[] { input.ReadSquadShortcut(true) });
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                apply.Invoke(bootstrap, new object[] { input.ReadSquadShortcut(true) });

                var writer = (NetDataWriter)typeof(ClientConnection).GetField("writer", flags).GetValue(connection);
                Assert.That(Protocol.TryReadCommand(new NetDataReader(writer.CopyData()), rules, out var command), Is.True);
                Assert.That(command.Kind, Is.EqualTo(CommandKind.QuickTransfer));
                Assert.That(command.FromSquad, Is.EqualTo(4));
                Assert.That(command.TargetSquad, Is.EqualTo(target));
                Assert.That(command.Sequence, Is.EqualTo(selectFromHud ? 2UL : 1UL));
                Assert.That(selection.SelectedMask, Is.EqualTo(selectionMask));
                Assert.That(predictionField.GetValue(bootstrap), Is.SameAs(prediction));
                AssertCenter(camera, center);
            }
            finally
            {
                connectionField.SetValue(bootstrap, null);
                var inputAsset = typeof(LegionInput).GetField("instance", flags);
                Object.DestroyImmediate((InputActionAsset)inputAsset.GetValue(input));
                inputAsset.SetValue(input, null);
                typeof(ClientBootstrap).GetMethod("OnDisable", flags).Invoke(bootstrap, null);
                Object.DestroyImmediate(root);
                fixture.TearDown();
            }
        }

        [Test]
        public void BaseFocusPreservesSelectionAndGuardCameraFollowsItsCaptainOnceItsPoseArrives()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            var bootstrap = root.GetComponent<ClientBootstrap>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            var rules = new GameRules(document);
            using var connection = new ClientConnection(rules, new NetworkSettings(document));
            try
            {
                typeof(ClientConnection).GetProperty(nameof(ClientConnection.State)).SetValue(connection, ConnectionState.Connected);
                typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.BasePosition)).SetValue(connection.Gameplay.State, new WorldPoint(100, 100));
                typeof(ClientBootstrap).GetField("connection", flags).SetValue(bootstrap, connection);
                var selection = (SquadControlState)typeof(ClientBootstrap).GetField("squadControl", flags).GetValue(bootstrap);
                selection.Select(2);
                Assert.That(selection.NextDirect(true, out byte direct), Is.True);
                Assert.That(direct, Is.EqualTo(2));
                typeof(ClientBootstrap).GetMethod("FocusBase", flags).Invoke(bootstrap, null);
                Assert.That(selection.SelectedMask, Is.EqualTo(2));
                Assert.That(selection.NextDirect(false, out byte stopped), Is.True, "B는 진행 중인 직접 이동도 지우지 않습니다.");
                Assert.That(stopped, Is.EqualTo(2));
                var camera = root.GetComponentInChildren<LegionCamera>(true);
                camera.ConfigureVision(rules);
                AssertCenter(camera, new WorldPoint(100, 100));

                var shortcuts = new SquadShortcutState();
                var apply = typeof(ClientBootstrap).GetMethod("ApplySquadShortcut", flags);
                apply.Invoke(bootstrap, new object[] { shortcuts.Update(8, 8, 0, true) });
                Assert.That(selection.SelectedMask, Is.EqualTo(2));
                apply.Invoke(bootstrap, new object[] { shortcuts.Update(0, 0, 8, true) });
                Assert.That(selection.SelectedMask, Is.EqualTo(8));
                // 수비 분대 위치를 아직 받지 못했으면 기지를 본다.
                typeof(ClientBootstrap).GetMethod("FollowCamera", flags).Invoke(bootstrap, new object[] { new WorldPoint(120, 100) });
                typeof(LegionCamera).GetMethod("LateUpdate", flags).Invoke(camera, null);
                AssertCenter(camera, new WorldPoint(100, 100));
                Assert.That(selection.SelectedMask, Is.EqualTo(8));

                // 수비 분대도 움직이는 분대다. 위치를 받은 뒤에는 대장 중심을 따라간다.
                var poses = (LegionPose?[])typeof(ClientBootstrap).GetField("squadPoses", flags).GetValue(bootstrap);
                poses[3] = new LegionPose(1, 0, 0, new WorldPoint(120, 100), WorldPoint.Zero, 4, 0);
                var onBase = typeof(ClientBootstrap).GetProperty("CameraOnBase", flags);
                Assert.That(onBase.GetValue(bootstrap), Is.False);
                // B는 여전히 수비대 선택과 상관없이 기지를 본다.
                typeof(ClientBootstrap).GetMethod("FocusBase", flags).Invoke(bootstrap, null);
                Assert.That(onBase.GetValue(bootstrap), Is.True);
                AssertCenter(camera, new WorldPoint(100, 100));
            }
            finally
            {
                typeof(ClientBootstrap).GetField("connection", flags).SetValue(bootstrap, null);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void WheelZoomStopsAtBothLimitsAndRespectsAWideViewport()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath);
            var root = Object.Instantiate(prefab);
            try
            {
                var camera = root.GetComponentInChildren<LegionCamera>(true);
                var settings = new SerializedObject(camera);
                settings.FindProperty("viewSize").floatValue = 30;
                settings.FindProperty("minimumViewSize").floatValue = 10;
                settings.FindProperty("zoomStep").floatValue = .2f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
                var rules = new GameRules(new GameDataDocument(data.text));
                camera.ConfigureVision(rules);
                camera.View.aspect = 16f / 9;
                var position = new System.Numerics.Vector2(100, 100);
                camera.Follow(position, position);

                camera.ZoomByWheel(-1);
                Assert.That(camera.View.orthographicSize, Is.EqualTo(30).Within(.001f));
                camera.ZoomByWheel(1);
                Assert.That(camera.View.orthographicSize, Is.EqualTo(25).Within(.001f));
                for (int step = 0; step < 30; step++) camera.ZoomByWheel(1);
                Assert.That(camera.View.orthographicSize, Is.EqualTo(10).Within(.001f));

                camera.View.aspect = 4;
                for (int step = 0; step < 30; step++) camera.ZoomByWheel(-1);
                float visibleLimit = (rules.CameraVisionHalfSize.X - rules.CameraVisionPadding) / 4;
                Assert.That(camera.View.orthographicSize, Is.EqualTo(visibleLimit).Within(.001f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(1f)]
        [TestCase(4f)]
        public void PerspectiveCameraFitsGroundCornersAndDolliesAtFixedFieldOfView(float aspect)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath);
            var root = Object.Instantiate(prefab);
            try
            {
                var camera = root.GetComponentInChildren<LegionCamera>(true);
                var settings = new SerializedObject(camera);
                settings.FindProperty("usePerspective").boolValue = true;
                settings.FindProperty("height").floatValue = 48;
                settings.FindProperty("backward").floatValue = 25;
                settings.FindProperty("viewSize").floatValue = 100;
                settings.FindProperty("minimumViewSize").floatValue = 8;
                settings.ApplyModifiedPropertiesWithoutUndo();
                camera.View.aspect = aspect;
                camera.View.fieldOfView = 52;
                typeof(LegionCamera).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(camera, null);

                var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
                var rules = new GameRules(new GameDataDocument(data.text));
                camera.ConfigureVision(rules);
                var origin = new WorldPoint(100, 100);
                camera.SnapFollow(origin, origin);
                Assert.That(camera.View.orthographic, Is.False);
                AssertCenter(camera, origin);

                float maxX = 0, maxZ = 0;
                var plane = new Plane(Vector3.up, Vector3.zero);
                for (int v = 0; v < 2; v++)
                for (int u = 0; u < 2; u++)
                {
                    Ray ray = camera.View.ViewportPointToRay(new Vector3(u, v));
                    Assert.That(plane.Raycast(ray, out float distance), Is.True);
                    Vector3 corner = ray.GetPoint(distance);
                    maxX = Mathf.Max(maxX, Mathf.Abs(corner.x - origin.X));
                    maxZ = Mathf.Max(maxZ, Mathf.Abs(corner.z - origin.Y));
                }

                float widthUse = maxX / (rules.CameraVisionHalfSize.X - rules.CameraVisionPadding);
                float depthUse = maxZ / (rules.CameraVisionHalfSize.Y - rules.CameraVisionPadding);
                Assert.That(Mathf.Max(widthUse, depthUse), Is.EqualTo(1).Within(.001f));

                Vector3 cameraStart = camera.View.transform.position;
                camera.ZoomByWheel(1);
                Assert.That(camera.View.transform.position.y, Is.LessThan(cameraStart.y));
                Assert.That(camera.View.fieldOfView, Is.EqualTo(52).Within(.001f));
                AssertCenter(camera, origin);

                Vector3 near = camera.View.WorldToViewportPoint(new Vector3(100, 0, 100));
                Vector3 far = camera.View.WorldToViewportPoint(new Vector3(100, -100, 100));
                var moved = new WorldPoint(105, 100);
                camera.SnapFollow(moved, moved);
                float nearShift = near.x - camera.View.WorldToViewportPoint(new Vector3(100, 0, 100)).x;
                float farShift = far.x - camera.View.WorldToViewportPoint(new Vector3(100, -100, 100)).x;
                Assert.That(farShift, Is.GreaterThan(0).And.LessThan(nearShift));
                AssertCenter(camera, moved);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(1f)]
        [TestCase(16f / 9f)]
        [TestCase(4f)]
        public void PerspectiveWheelRoundTripKeepsItsGroundPivotAndVisionBounds(float aspect)
        {
            var scene = EditorSceneManager.OpenPreviewScene(ClientSceneBuilder.ScenePath);
            try
            {
                var camera = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<LegionCamera>(true)).Single();
                var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
                var rules = new GameRules(new GameDataDocument(data.text));
                camera.View.aspect = aspect;
                typeof(LegionCamera).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(camera, null);
                camera.ConfigureVision(rules);
                var origin = new WorldPoint(300, 300);
                camera.SnapFollow(origin, origin);
                Vector3 start = camera.View.transform.position;
                Quaternion rotation = camera.View.transform.rotation;
                float fov = camera.View.fieldOfView;
                var plane = new Plane(Vector3.up, Vector3.zero);

                void CheckGround(WorldPoint pivot)
                {
                    AssertCenter(camera, pivot);
                    for (int x = 0; x <= 1; x++)
                    for (int y = 0; y <= 1; y++)
                    {
                        Ray ray = camera.View.ViewportPointToRay(new Vector3(x, y));
                        Assert.That(plane.Raycast(ray, out float t), Is.True);
                        Vector3 ground = ray.GetPoint(t);
                        // 허용 오차 .03m: 최대 확대 한계를 10 → 6.7로 넓힌 뒤(오너 결정, 계획서 8.7절. 이후 5까지 확대) 34° 근처의 깊은 확대에서
                        // 위쪽 모서리 지면 교점의 수치 초과가 약 .02m → .023m로 늘었다(시야 반폭 약 34m의 0.07%).
                        Assert.That(Mathf.Abs(ground.x - pivot.X), Is.LessThanOrEqualTo(rules.CameraVisionHalfSize.X - rules.CameraVisionPadding + .03f));
                        Assert.That(Mathf.Abs(ground.z - pivot.Y), Is.LessThanOrEqualTo(rules.CameraVisionHalfSize.Y - rules.CameraVisionPadding + .03f));
                    }
                }

                for (int i = 0; i < 8; i++)
                {
                    camera.ZoomByWheel(1);
                    camera.UpdateCamera(1f / 60f);
                    CheckGround(origin);
                }
                for (int i = 0; i < 60; i++) camera.UpdateCamera(1f / 30f);
                CheckGround(origin);
                if (aspect == 4f)
                {
                    // 이 화면비에서는 시야 한도 때문에 허용되는 확대가 매우 작다. 최대 확대 한계 5(예전 10 → 6.7)에서는
                    // 그 작은 확대 폭만큼만 조금 기울고(약 5.8°), 34° 근접 시점까지 눕지는 않는다.
                    Assert.That(Quaternion.Angle(rotation, camera.View.transform.rotation), Is.LessThan(7f));
                    Assert.That(camera.View.fieldOfView, Is.EqualTo(fov).Within(1f));
                }
                else
                {
                    Assert.That(camera.View.transform.forward.y, Is.GreaterThan((rotation * Vector3.forward).y));
                    Assert.That(Quaternion.Angle(rotation, camera.View.transform.rotation), Is.GreaterThan(10f));
                }
                var inspected = new WorldPoint(380, 275);
                camera.Inspect(inspected);
                for (int i = 0; i < 60; i++) camera.UpdateCamera(1f / 30f);
                CheckGround(inspected);
                camera.CenterOnLegion();
                CheckGround(origin);

                for (int i = 0; i < 8; i++)
                {
                    camera.ZoomByWheel(-1);
                    CheckGround(origin);
                    camera.UpdateCamera(1f / 144f);
                    CheckGround(origin);
                }
                for (int i = 0; i < 60; i++) camera.UpdateCamera(1f / 30f);
                Assert.That(Vector3.Distance(camera.View.transform.position, start), Is.LessThan(.02f));
                Assert.That(Quaternion.Angle(camera.View.transform.rotation, rotation), Is.LessThan(.05f));
                Assert.That(camera.View.fieldOfView, Is.EqualTo(fov).Within(.01f));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void MinimapClickPinsTheViewAndCenterButtonReturnsToTheMovingLegion()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath);
            var root = Object.Instantiate(prefab);
            try
            {
                var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
                var document = new GameDataDocument(data.text);
                var rules = new GameRules(document).ForRoom(2);
                var camera = root.GetComponentInChildren<LegionCamera>(true);
                var hud = root.GetComponentInChildren<CombatHud>(true);
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Settings/UI/LegionUiSDF.asset");
                hud.Configure(document, rules);
                hud.BuildObservatory(new ObservatoryUi(font), rules, root.GetComponent<ElementalVisuals>());
                hud.MapFocusRequested += camera.Inspect;
                hud.CameraCenterRequested += camera.CenterOnLegion;
                ((GameObject)new SerializedObject(hud).FindProperty("content").objectReferenceValue).SetActive(true);
                var origin = new WorldPoint(60, 50);
                hud.Map.ObservePose(origin);
                camera.ConfigureVision(rules);
                camera.View.aspect = 16f / 9;
                camera.Follow(origin, origin);
                camera.ZoomByWheel(1);
                float zoom = camera.View.orthographicSize;
                Canvas.ForceUpdateCanvases();

                RectTransform mapRect = hud.Map.rectTransform;
                var uv = new Vector2(.72f, .31f);
                var pointer = new PointerEventData(null)
                {
                    position = RectTransformUtility.WorldToScreenPoint(null,
                        mapRect.TransformPoint(Rect.NormalizedToPoint(mapRect.rect, uv))),
                    button = PointerEventData.InputButton.Right
                };
                Assert.That(hud.Map.raycastTarget && hud.Map.Raycast(pointer.position, null), Is.True);
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                AssertCenter(camera, origin);

                pointer.button = PointerEventData.InputButton.Left;
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                var moved = new WorldPoint(64, 56);
                camera.Follow(moved, moved);
                camera.UpdateCamera(10f);
                AssertCenter(camera, new WorldPoint(uv.x * rules.MapSize, uv.y * rules.MapSize));

                var center = hud.GetComponentsInChildren<Button>(true).Single(button => button.name == "군단 중심");
                center.onClick.Invoke();
                AssertCenter(camera, moved);
                Assert.That(camera.View.orthographicSize, Is.EqualTo(zoom).Within(.001f));

                int moves = 0;
                WorldPoint? destination = null;
                bool held = false;
                hud.Map.MovePointerChanged += (point, down, pressed) =>
                {
                    destination = point;
                    held = down;
                    if (point.HasValue) moves++;
                };
                pointer.button = PointerEventData.InputButton.Right;
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                Assert.That(moves, Is.EqualTo(1));
                Assert.That(held, Is.True);
                Assert.That(destination.Value.X, Is.EqualTo(uv.x * rules.MapSize).Within(.01f));
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                Assert.That(held, Is.False);
                int releasedMoves = moves;
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.endDragHandler);
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.dragHandler);
                Assert.That(moves, Is.EqualTo(releasedMoves), "정상 해제 뒤 endDrag와 drag는 새 목적지를 만들지 않습니다.");

                pointer.button = PointerEventData.InputButton.Left;
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                var dragUv = new Vector2(.2f, .8f);
                pointer.position = RectTransformUtility.WorldToScreenPoint(null,
                    mapRect.TransformPoint(Rect.NormalizedToPoint(mapRect.rect, dragUv)));
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.dragHandler);
                // 한 번에 건너뛰지 않고 목표점까지 거리가 줄어들며 따라간다.
                var dragged = new WorldPoint(dragUv.x * rules.MapSize, dragUv.y * rules.MapSize);
                var path = new System.Text.StringBuilder("미니맵 드래그 보간(60fps) 프레임, 남은 거리(m)\n");
                float start = DistanceTo(camera, dragged), remaining = start;
                for (int frame = 1; frame <= 60; frame++)
                {
                    camera.UpdateCamera(1f / 60f);
                    float next = DistanceTo(camera, dragged);
                    Assert.That(next, Is.LessThanOrEqualTo(remaining + .01f));
                    if (frame == 1) Assert.That(next, Is.GreaterThan(start * .7f).And.LessThan(start));
                    remaining = next;
                    path.AppendLine($"{frame}, {next:0.00}");
                }
                TestContext.WriteLine(path.ToString());
                camera.UpdateCamera(10f);
                AssertCenter(camera, dragged);

                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.endDragHandler);
                pointer.position = RectTransformUtility.WorldToScreenPoint(null,
                    mapRect.TransformPoint(Rect.NormalizedToPoint(mapRect.rect, uv)));
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.dragHandler);
                camera.UpdateCamera(10f);
                AssertCenter(camera, new WorldPoint(dragUv.x * rules.MapSize, dragUv.y * rules.MapSize));

                pointer.button = PointerEventData.InputButton.Right;
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                Assert.That(destination, Is.Null);
                Assert.That(held, Is.False);
                int before = moves;
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.dragHandler);
                Assert.That(moves, Is.EqualTo(before));

                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                typeof(ObservatoryMap).GetMethod("OnApplicationFocus", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(hud.Map, new object[] { false });
                Assert.That(destination, Is.Null);
                Assert.That(held, Is.False);
                before = moves;
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.dragHandler);
                Assert.That(moves, Is.EqualTo(before), "포커스를 잃은 홀드는 새 누름 없이 재개하지 않습니다.");

                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                hud.Map.gameObject.SetActive(false);
                Assert.That(destination, Is.Null);
                Assert.That(held, Is.False);
                hud.Map.gameObject.SetActive(true);
                before = moves;
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.dragHandler);
                Assert.That(moves, Is.EqualTo(before), "다시 활성화해도 이전 홀드를 재개하지 않습니다.");

                pointer.button = PointerEventData.InputButton.Left;
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                typeof(ObservatoryMap).GetMethod("OnApplicationFocus", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(hud.Map, new object[] { false });
                pointer.position = RectTransformUtility.WorldToScreenPoint(null,
                    mapRect.TransformPoint(Rect.NormalizedToPoint(mapRect.rect, dragUv)));
                ExecuteEvents.Execute(hud.Map.gameObject, pointer, ExecuteEvents.dragHandler);
                camera.UpdateCamera(10f);
                AssertCenter(camera, new WorldPoint(uv.x * rules.MapSize, uv.y * rules.MapSize));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void EdgeScrollPinsTheViewAndRecenteringWaitsForThePointerToLeaveTheEdge()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            var renderTarget = new RenderTexture(960, 540, 0);
            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var camera = root.GetComponentInChildren<LegionCamera>(true);
                var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
                var rules = new GameRules(new GameDataDocument(data.text)).ForRoom(2);
                camera.ConfigureVision(rules);
                // 작은 배치 모드 화면에서도 지정한 뷰포트의 오른쪽 가장자리까지 검사한다.
                camera.View.targetTexture = renderTarget;
                camera.View.pixelRect = new Rect(60, 40, 800, 450);
                var origin = new WorldPoint(100, 100);
                camera.SnapFollow(origin, origin);
                var lateUpdate = typeof(LegionCamera).GetMethod("LateUpdate", flags);
                var right = new Vector2(858, 265);
                var inside = new Vector2(460, 265);

                void Move(Vector2 pointer, float seconds, bool overUi = false)
                {
                    camera.ScrollAtEdge(pointer, overUi, seconds);
                    lateUpdate.Invoke(camera, null);
                }

                Move(right, .25f, overUi: true);
                AssertCenter(camera, origin);
                Move(new Vector2(861, 265), .25f);
                AssertCenter(camera, origin);
                Move(right, .25f);
                var first = new WorldPoint(145, 100);
                AssertCenter(camera, first);
                camera.Follow(new WorldPoint(115, 110), new WorldPoint(115, 110));
                Move(inside, 1);
                AssertCenter(camera, first);

                Move(new Vector2(858, 488), 20);
                AssertViewStopsAtMapEdge(camera, rules.MapSize, high: true);
                Move(new Vector2(62, 42), 20);
                AssertViewStopsAtMapEdge(camera, rules.MapSize, high: false);
                var selected = new WorldPoint(220, 170);
                camera.SnapFollow(selected, selected);
                Move(right, .25f);
                AssertCenter(camera, selected);
                Move(inside, .25f);
                Move(right, .25f);
                AssertCenter(camera, selected + new WorldPoint(45, 0));

                // 설정 배율: 절반이면 이동량도 절반, 0은 끔.
                camera.EdgeScrollScale = .5f;
                Move(right, .25f);
                AssertCenter(camera, selected + new WorldPoint(67.5f, 0));
                camera.EdgeScrollScale = 0;
                Move(right, .25f);
                AssertCenter(camera, selected + new WorldPoint(67.5f, 0));

                // 미니맵 이동 중의 가장자리 스크롤은 목표점도 같은 만큼 옮긴다.
                camera.EdgeScrollScale = 1;
                var goal = new WorldPoint(300, 200);
                camera.Inspect(goal);
                camera.ScrollAtEdge(right, false, .25f);
                camera.UpdateCamera(10f);
                AssertCenter(camera, goal + new WorldPoint(45, 0));

                // 맵 밖을 가리킨 목표점은 화면과 함께 경계에 멈춰, 반대 방향 스크롤이 바로 반응한다.
                camera.Inspect(new WorldPoint(rules.MapSize, 200));
                camera.UpdateCamera(10f);
                float edgeX = GroundCenter(camera).x;
                camera.ScrollAtEdge(inside, false, .25f);
                camera.ScrollAtEdge(new Vector2(62, 265), false, .1f);
                camera.UpdateCamera(10f);
                Assert.That(GroundCenter(camera).x, Is.EqualTo(edgeX - 18).Within(.05f));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(renderTarget);
            }
        }

        // 맵 끝에서는 화면 가운데 줄의 가장자리 12% 지점이 맵 경계에 멈춘다.
        private static void AssertViewStopsAtMapEdge(LegionCamera camera, float mapSize, bool high)
        {
            var ground = new Plane(Vector3.up, Vector3.zero);
            Vector3 Hit(Vector2 viewport)
            {
                Ray ray = camera.View.ViewportPointToRay(viewport);
                Assert.That(ground.Raycast(ray, out float distance), Is.True);
                return ray.GetPoint(distance);
            }
            float edge = new SerializedObject(camera).FindProperty("mapEdgeOverscan").floatValue;
            Assert.That(Hit(new Vector2(high ? 1f - edge : edge, .5f)).x, Is.EqualTo(high ? mapSize : 0f).Within(.05f));
            Assert.That(Hit(new Vector2(.5f, high ? 1f - edge : edge)).z, Is.EqualTo(high ? mapSize : 0f).Within(.05f));
            Vector3 center = Hit(new Vector2(.5f, .5f));
            Assert.That(center.x, Is.InRange(0f, mapSize));
            Assert.That(center.z, Is.InRange(0f, mapSize));
        }

        private static Vector3 GroundCenter(LegionCamera camera)
        {
            Ray ray = camera.View.ViewportPointToRay(new Vector3(.5f, .5f));
            Assert.That(new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance), Is.True);
            return ray.GetPoint(distance);
        }

        private static float DistanceTo(LegionCamera camera, WorldPoint point) =>
            Vector3.Distance(GroundCenter(camera), new Vector3(point.X, 0, point.Y));

        private static void AssertCenter(LegionCamera camera, WorldPoint expected)
        {
            Ray ray = camera.View.ViewportPointToRay(new Vector3(.5f, .5f));
            Assert.That(new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance), Is.True);
            Vector3 ground = ray.GetPoint(distance);
            Assert.That(ground.x, Is.EqualTo(expected.X).Within(.02f));
            Assert.That(ground.z, Is.EqualTo(expected.Y).Within(.02f));
        }
    }
}

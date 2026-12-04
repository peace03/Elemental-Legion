using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using LegionCameraFollow = ElementalLegion.Client.Camera.LegionCamera;
using Point = System.Numerics.Vector2;

namespace ElementalLegion.Client.Editor
{
    /// <summary>원소핵 시안 비교 캡처. 배치 모드에서 -quit 없이 -executeMethod로 실행한다. 환경 변수 CORE_OUTPUT이 출력 폴더다.</summary>
    public static partial class UiPreviewRenderer
    {
        public static void CaptureCoreArt()
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            string output = Environment.GetEnvironmentVariable("CORE_OUTPUT");
            if (!Application.isBatchMode || string.IsNullOrEmpty(output)) throw new InvalidOperationException("배치 모드와 CORE_OUTPUT이 필요합니다.");
            Directory.CreateDirectory(output);
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ClientSceneBuilder.ScenePath);
            CapturePage("Hud", 1920, 1080, 100, true, new VolcanicSample(false, true, worldOnly: true, plain: true), (camera, target, cleanup) =>
            {
                var visuals = (ElementalVisuals)null;
                foreach (var item in Resources.FindObjectsOfTypeAll<ElementalVisuals>())
                    if (item.gameObject.scene.IsValid() && item.TargetCamera == camera) visuals = item;
                GameObject client = visuals.gameObject;
                foreach (Canvas canvas in client.transform.root.GetComponentsInChildren<Canvas>(true)) canvas.enabled = false;
                var document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text);
                GameRules rules = new GameRules(document).ForRoom(2);
                WorldMapLayout layout = WorldMapLayout.Create(rules);
                SettlementSite start = layout.SettlementSites[0];
                Point focus = start.LegionPosition + new Point(22, 14); // 본진 모델이 가리지 않는 자리

                var setup = new WorldSetup { CameraVisibility = true, MapLayoutVersion = WorldMapLayout.CurrentVersion };
                setup.Players.Add(new PlayerSpawn(1, "water", start.Position, focus, 4, 128, true, true));
                // 핵 주변을 둘러싼 14원소 유닛 두 줄
                for (int index = 0; index < 14; index++)
                {
                    float x = -3.9f + index % 7 * 1.3f;
                    setup.Units.Add(new UnitSpawn(1, rules.Elements[index].Id, focus + new Point(x, index < 7 ? 2.3f : -2.4f)));
                }
                // 수량 1·4·12·40, 마지막은 만료 3초 전(수량 4)
                setup.Cores.Add(new CoreSpawn(focus + new Point(-3.3f, .1f), 1));
                setup.Cores.Add(new CoreSpawn(focus + new Point(-1.7f, -.3f), 4));
                setup.Cores.Add(new CoreSpawn(focus + new Point(0, .2f), 12));
                setup.Cores.Add(new CoreSpawn(focus + new Point(1.8f, -.3f), 40));
                setup.Cores.Add(new CoreSpawn(focus + new Point(3.4f, .1f), 4));
                // 축소 화면 식별 확인용 흩어진 핵
                foreach (var offset in new[] { new Point(-17, 7), new Point(14, 10), new Point(-12, -9), new Point(19, -6), new Point(8, -13) })
                    setup.Cores.Add(new CoreSpawn(focus + offset, 1));
                var world = new SimulationWorld(rules, setup, 103);
                WorldView view = world.GetView(1);
                GameplayFrame frame = PublishView(rules, view, out GameplayReplica replica, out FogStateReplica fog);
                var timeline = new SnapshotTimeline(4);
                PushUnits(view, rules, new UnitSnapshotAssembler(rules), timeline, fog.Revision);
                var cores = (CoreView[])typeof(GameplayFrame).GetField("CoreBuffer", hidden).GetValue(frame);
                int found = 0;
                for (int index = 0; index < frame.Cores.Length; index++)
                {
                    CoreView core = cores[index];
                    if (Point.Distance(core.Position, focus + new Point(3.4f, .1f)) > .3f) continue;
                    cores[index] = new CoreView(core.Id, core.Amount, core.Position, frame.Tick + (long)(3 / rules.DeltaTime));
                    found++;
                }
                if (found != 1 || frame.Cores.Length < 10) throw new InvalidOperationException($"핵 배치 확인 실패 · {frame.Cores.Length}개, 만료 {found}개");
                visuals.Observe(frame);

                var follow = client.GetComponentInChildren<LegionCameraFollow>(true);
                var rig = new SerializedObject(follow);
                rig.FindProperty("minimumViewSize").floatValue = 5; // 시안 확인용. 프리팹은 바꾸지 않는다.
                rig.ApplyModifiedPropertiesWithoutUndo();
                follow.ConfigureVision(rules);
                follow.SnapFollow(focus, focus);

                var zooms = new (string Name, float Size)[] { ("far", 0), ("mid", 13), ("near67", 6.7f), ("near5", 5) };
                var shots = new List<(ElementalVisuals.CoreStyle Style, string Zoom, float Size, float Clock)>();
                foreach (ElementalVisuals.CoreStyle style in Enum.GetValues(typeof(ElementalVisuals.CoreStyle)))
                {
                    foreach (var zoom in zooms) shots.Add((style, zoom.Name, zoom.Size, 10f));
                    // 점멸 위상 비교(경고 꺼짐 순간)
                    shots.Add((style, "near67-blink", 6.7f, 10.18f));
                }
                int step = 0;
                EditorApplication.CallbackFunction tick = null;
                tick = () =>
                {
                    // 그리기 호출이 겹치지 않도록 에디터 프레임마다 한 장씩 처리한다.
                    if (++step % 3 != 0) return;
                    try
                    {
                        int index = step / 3 - 1;
                        if (index >= shots.Count) { EditorApplication.update -= tick; replica.Dispose(); cleanup(); EditorApplication.Exit(0); return; }
                        var shot = shots[index];
                        typeof(LegionCameraFollow).GetField("requestedViewSize", hidden).SetValue(follow, shot.Size);
                        for (int pass = 0; pass < 3; pass++) follow.UpdateCamera(10);
                        visuals.SetCoreStyle(shot.Style);
                        visuals.CoreClock = shot.Clock;
                        visuals.Render(timeline, 1, view.LegionPosition, frame.Tick);
                        visuals.SimulatePreview((float)rules.DeltaTime);
                        RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                        RenderTexture previous = RenderTexture.active;
                        RenderTexture.active = target;
                        var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                        RenderTexture.active = previous;
                        File.WriteAllBytes(Path.Combine(output, $"{shot.Style}-{shot.Zoom}.png"), pixels.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(pixels);
                        Debug.Log($"원소핵 캡처 {shot.Style} {shot.Zoom} · 반높이 {LegionPresentationViewSize(camera):F2}");
                    }
                    catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
                };
                EditorApplication.update += tick;
            });
        }

        private static float LegionPresentationViewSize(UnityEngine.Camera camera) => MapTestSpacePreview.ReadViewSize(camera);
    }
}

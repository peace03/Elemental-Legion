using System;
using System.Linq;
using ElementalLegion.Client.Legion;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using LegionCameraFollow = ElementalLegion.Client.Camera.LegionCamera;
using Point = System.Numerics.Vector2;

namespace ElementalLegion.Client.Editor
{
    public static partial class UiPreviewRenderer
    {
        private readonly struct VolcanicSample
        {
            internal readonly bool Central, Prototype, CloseUp, WorldOnly, SculptedBend, Plain, Offset, Whole;

            internal VolcanicSample(bool central, bool prototype, bool closeUp = false, bool worldOnly = false,
                bool sculptedBend = false, bool plain = false, bool offset = false, bool whole = false)
            {
                Central = central;
                Prototype = prototype;
                CloseUp = closeUp;
                WorldOnly = worldOnly;
                SculptedBend = sculptedBend;
                Plain = plain;
                Offset = offset;
                Whole = whole;
            }

            internal string Name => (Plain ? Central ? "volcanic-plain-central" : "volcanic-plain" : Central ? "central-lava" : "starting-base") +
                (SculptedBend ? "-sculpted" : Prototype ? string.Empty : "-before") + (CloseUp ? "-close" : string.Empty) +
                (WorldOnly ? "-world" : string.Empty) + (Offset ? "-offset" : string.Empty) + (Whole ? "-whole-map" : string.Empty);

            internal string CaptureDirectory => Plain ? "../../.artifacts/volcanic-battlefield/volcanic-plain/captures" : SculptedBend
                ? "../../.artifacts/volcanic-battlefield/sculpted-bend/captures"
                : "../../.artifacts/volcanic-battlefield/captures-v2";
        }

        /// <summary>PlayMode에서 실제 시뮬레이션 틱을 진행한 뒤 인게임 프리팹과 카메라로 캡처한다.</summary>
        public static void CaptureWalkableGameplay()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("이 검증은 PlayMode에서 실행하세요.");
            CapturePage("Hud", 1920, 1080, 100, true, new VolcanicSample(false, true, plain: true));
            CapturePage("Hud", 1920, 1080, 100, true, new VolcanicSample(true, true, plain: true));
            CapturePage("Hud", 1920, 1080, 100, true, new VolcanicSample(true, true, worldOnly: true, plain: true));
            CapturePage("Hud", 1920, 1080, 100, true, new VolcanicSample(false, true, worldOnly: true, plain: true));
        }

        [MenuItem("Elemental Legion/Art/Capture Volcanic Plain")]
        public static void CaptureVolcanicPlain()
        {
            if (Application.isBatchMode && string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                EditorSceneManager.OpenScene(ClientSceneBuilder.ScenePath, OpenSceneMode.Single);
            foreach (bool revised in new[] { false, true })
            {
                CapturePage("Hud", 1920, 1080, 100, true, new VolcanicSample(false, revised, worldOnly: true, plain: true));
                CapturePage("Hud", 1280, 720, 100, true, new VolcanicSample(false, revised, plain: true));
                CapturePage("Hud", 1920, 1080, 100, true, new VolcanicSample(false, revised, closeUp: true, worldOnly: true, plain: true));
                CapturePage("Hud", 1920, 1080, 100, true, new VolcanicSample(false, revised, worldOnly: true, plain: true, offset: true));
            }
        }

        [Obsolete("전체 통행 가능한 평지 캡처를 사용하세요.")]
        public static void CaptureSculptedVolcanicBend() => CaptureVolcanicPlain();

        [Obsolete("전체 통행 가능한 평지 캡처를 사용하세요.")]
        public static void CaptureVolcanicBattlefield() => CaptureVolcanicPlain();

        private static GameplayFrame BuildVolcanicFrame(VolcanicSample sample, GameRules rules, WorldMapLayout layout, ObservatoryMap map,
            out GameplayReplica replica, out FogStateReplica fog, out SnapshotTimeline timeline,
            out Point legionPosition, out Point cameraFocus)
        {
            if (sample.Plain && sample.Central)
                return BuildWalkableCentralFrame(rules, map, out replica, out fog, out timeline, out legionPosition, out cameraFocus);
            SettlementSite start = layout.SettlementSites[0];
            Point basePosition = start.Position;
            Point squadPosition = start.LegionPosition;
            cameraFocus = basePosition;
            if (sample.Whole) cameraFocus = new Point(rules.MapSize*.5f);
            if (sample.Offset) cameraFocus += new Point(37, 11);
            if (sample.Central)
            {
                MapObstacle obstacle = layout.Obstacles[0];
                Point westBank = obstacle.Position - new Point(obstacle.Radius, 0);
                Point overview = westBank + new Point(-10, 32);
                // 암반과 본진 모델을 한 화면에서 비교할 수 있도록 검증용 위치를 잡는다.
                basePosition = overview + new Point(-13, -9);
                squadPosition = overview + new Point(4, 5);
                cameraFocus = overview;
                if (sample.CloseUp)
                    cameraFocus = sample.SculptedBend ? new Point(315, 223.3f) : westBank + new Point(7, 0);
            }

            if (layout.OverlapsObstacle(basePosition, rules.BuildRadius))
                throw new InvalidOperationException("시제품 본진이 공개 지형의 통행 금지 구역과 겹칩니다.");
            var setup = new WorldSetup { CameraVisibility = true, MapLayoutVersion = WorldMapLayout.CurrentVersion };
            var spawn = new PlayerSpawn(1, "water", basePosition, squadPosition, sample.Central ? 4 : 1,
                sample.Central ? 128 : rules.StartingCores, natureForge: sample.Central, energyForge: sample.Central);
            if (sample.Central)
            {
                setup.Players.Add(spawn);
                const int columns = 5;
                for (int index = 0; index < 22; index++)
                {
                    Point position = squadPosition + new Point(index % columns - (columns - 1) * .5f, 1.5f - index / columns) * rules.SlotSpacing;
                    if (layout.OverlapsObstacle(position, rules.MinimumSeparation * .5f))
                        throw new InvalidOperationException("시제품 분대원이 통행 금지 구역과 겹칩니다.");
                    string element = rules.Elements[index % rules.Elements.Count].Id;
                    setup.Units.Add(new UnitSpawn(1, element, position));
                }
                for (int index = 0; index < rules.StartGarrisonUnitCount; index++)
                {
                    Point position = basePosition + new Point(index - (rules.StartGarrisonUnitCount - 1) * .5f, 0) * rules.SlotSpacing
                        + new Point(0, rules.BaseRadius + 2);
                    setup.Units.Add(new UnitSpawn(1, "water", position, garrison: true));
                }
                MapObstacle obstacle = layout.Obstacles[0];
                Point farBase = new Point(basePosition.X, obstacle.Position.Y + 100);
                Point farSquad = squadPosition + new Point(20, 15);
                setup.Players.Add(new PlayerSpawn(2, "fire", farBase, farSquad, colorId: 3));
                for (int index = 0; index < 7; index++)
                {
                    Point position = farSquad + new Point(index % 3 - 1, 1 - index / 3) * rules.SlotSpacing;
                    if (layout.OverlapsObstacle(position, rules.MinimumSeparation * .5f))
                        throw new InvalidOperationException("시제품의 먼 군단이 용암 구역과 겹칩니다.");
                    setup.Units.Add(new UnitSpawn(2, rules.Elements[index].Id, position));
                }
            }

            var world = new SimulationWorld(rules, setup, 103);
            if (!sample.Central && !world.TryAddPlayer(spawn))
                throw new InvalidOperationException("선택한 정착 후보에 실제 초기 군단을 배치할 수 없습니다.");
            WorldView view = world.GetView(1);
            GameplayFrame frame = PublishView(rules, view, out replica, out fog);
            timeline = new SnapshotTimeline(4);
            PushUnits(view, rules, new UnitSnapshotAssembler(rules), timeline, fog.Revision);
            map.ObserveFog(fog);
            map.ObserveUnits(timeline, 1);
            legionPosition = view.LegionPosition;
            return frame;
        }

        private static GameplayFrame BuildWalkableCentralFrame(GameRules rules, ObservatoryMap map,
            out GameplayReplica replica, out FogStateReplica fog, out SnapshotTimeline timeline,
            out Point legionPosition, out Point cameraFocus)
        {
            var formerObstacle = new Point(rules.MapSize*.5f, rules.MapSize*(.5f-rules.MainMapObstacleOffsetRatio));
            var setup = new WorldSetup { CameraVisibility = true, MapLayoutVersion = WorldMapLayout.CurrentVersion };
            Point start = formerObstacle-new Point(20,0);
            Point finish = formerObstacle+new Point(20,0);
            setup.Players.Add(new PlayerSpawn(1, "water", formerObstacle+new Point(-20,-23), start, 4, 128, true, true));
            for (int index=0;index<12;index++)
                setup.Units.Add(new UnitSpawn(1,rules.Elements[index%rules.Elements.Count].Id,
                    start+new Point(index%4-1.5f,index/4-1)*rules.SlotSpacing));
            var world = new SimulationWorld(rules,setup,103);
            if (world.TryEnqueue(1,SimCommand.MoveTo(1,1,finish)) != CommandAdmission.Accepted)
                throw new InvalidOperationException("중앙 통과 이동 명령이 거절됐습니다.");
            int limit = (int)Math.Ceiling(30/rules.DeltaTime);
            for (int tick=0;tick<limit && Point.Distance(world.GetView(1).LegionPosition,finish)>1;tick++)
                world.Step();
            WorldView view=world.GetView(1);
            if (Point.Distance(view.LegionPosition,finish)>1)
                throw new InvalidOperationException("군단이 이전 중앙 장애물 자리를 통과하지 못했습니다.");
            Debug.Log($"화산 평지 중앙 통과 확인 · {view.Tick}틱 · 출발 {start} · 도착 {view.LegionPosition}");
            GameplayFrame frame=PublishView(rules,view,out replica,out fog);
            timeline=new SnapshotTimeline(4);
            PushUnits(view,rules,new UnitSnapshotAssembler(rules),timeline,fog.Revision);
            map.ObserveFog(fog);
            map.ObserveUnits(timeline,1);
            legionPosition=view.LegionPosition;
            cameraFocus=formerObstacle;
            return frame;
        }

        private static VolcanicBattlefieldGeometry ApplyVolcanicArt(GameObject client, WorldMapLayout layout, bool sculptedBend)
        {
            const string groundPath = IngameVisualArtSetup.VolcanicGroundPath;
            Material ground = AssetDatabase.LoadAssetAtPath<Material>(groundPath);
            if (ground == null || ShaderUtil.ShaderHasError(ground.shader))
                throw new InvalidOperationException($"화산 지면 재질을 읽을 수 없습니다. {groundPath}");
            Transform battlefield = client.transform.Find("Battlefield presentation");
            if (battlefield == null) throw new InvalidOperationException("전장 지면이 먼저 생성되어야 합니다.");
            battlefield.Find("Basalt ground").GetComponent<MeshRenderer>().sharedMaterial = ground;
            Transform ridges=battlefield.Find("Basalt ridges");
            if (ridges != null) ridges.gameObject.SetActive(false);
            Light key = battlefield.Find("Battlefield key").GetComponent<Light>();
            key.color = new Color(1, .84f, .69f);
            key.intensity = 1.57f;
            key.transform.rotation = Quaternion.Euler(42, 135, 0);
            Light fill = battlefield.Find("Battlefield fill").GetComponent<Light>();
            fill.color = new Color(.72f, .66f, .60f);
            fill.intensity = .35f;
            return VolcanicBattlefieldGeometry.Create(battlefield, layout, sculptedBend);
        }

        private static void ConfigureVolcanicCaptureSurface(GameObject client, VolcanicSample sample)
        {
            // Play에서는 삭제 대기 중인 비활성 이전 지면이 같은 이름으로 남을 수 있다.
            var ground = client.GetComponentsInChildren<MeshRenderer>().Single(renderer => renderer.name == "Basalt ground");
            if (!sample.Plain && !sample.Prototype)
                ground.sharedMaterial = client.GetComponent<BattlefieldPresentation>().GroundMaterial;
            if (sample.Plain && (!ground.sharedMaterial.HasProperty("_VolcanicSurface") ||
                ground.sharedMaterial.GetFloat("_VolcanicSurface") <= 0 || ShaderUtil.ShaderHasError(ground.sharedMaterial.shader)))
                throw new InvalidOperationException($"화산 평지 재질 확인 · 재질 {ground.sharedMaterial.name}, 셰이더 {ground.sharedMaterial.shader.name}, " +
                    $"표면 속성 {ground.sharedMaterial.HasProperty("_VolcanicSurface")}, 값 {ground.sharedMaterial.GetFloat("_VolcanicSurface")}, " +
                    $"셰이더 오류 {ShaderUtil.ShaderHasError(ground.sharedMaterial.shader)}");
            if (!sample.Plain || !sample.Prototype)
            {
                // 같은 표면과 조명에서 새 화산재 표현만 꺼서 기준 화면을 얻는다.
                var properties = new MaterialPropertyBlock();
                properties.SetFloat("_VolcanicSurface", 0);
                ground.SetPropertyBlock(properties);
            }
        }

        private static VolumeProfile AddVolcanicBloom(GameObject root, UnityEngine.Camera camera)
        {
            // 프리뷰의 용암 주변에만 빛 번짐을 확인할 수 있도록 별도 볼륨을 사용한다.
            var lightVolume = new GameObject("Volcanic light volume") { layer = 31 };
            lightVolume.transform.SetParent(root.transform, false);
            Volume volume = lightVolume.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 20;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(false);
            bloom.threshold.Override(1.03f);
            bloom.intensity.Override(.30f);
            bloom.scatter.Override(.58f);
            bloom.clamp.Override(10f);
            volume.sharedProfile = profile;
            UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.volumeLayerMask = 1 << lightVolume.layer;
            return profile;
        }

        private static void ShowVolcanicWorldBadges(CombatHud hud)
        {
            Transform connected = hud.transform.Find("Connected");
            Transform badges = connected != null ? connected.Find("Battlefield squad badges") : null;
            if (badges == null) throw new InvalidOperationException("전장 분대 배지의 프리뷰 위치를 찾을 수 없습니다.");
            foreach (Transform panel in connected)
                if (panel != badges) panel.gameObject.SetActive(false);
        }

        private static void PositionVolcanicCamera(LegionCameraFollow follow, UnityEngine.Camera camera, GameRules rules,
            Point focus, bool closeUp)
        {
            if (follow == null || follow.View != camera)
                throw new InvalidOperationException("LegionClient의 실제 전장 카메라를 찾을 수 없습니다.");
            camera.orthographic = true;
            follow.ConfigureVision(rules);
            follow.SnapFollow(focus, focus);
            for (int step = 0; step < 32; step++) follow.ZoomByWheel(-1);
            if (closeUp)
                for (int step = 0; step < 8; step++) follow.ZoomByWheel(1);
            Vector3 center = camera.WorldToViewportPoint(new Vector3(focus.X, 0, focus.Y));
            if (center.z <= 0 || Mathf.Abs(center.x - .5f) > .001f || Mathf.Abs(center.y - .5f) > .001f)
                throw new InvalidOperationException("실제 전장 카메라가 시제품 기준점을 비추지 않습니다.");
        }

        private static string VolcanicCaptureDescription(VolcanicSample sample, UnityEngine.Camera camera, Point focus, Point position)
        {
            float angle = Mathf.Asin(-camera.transform.forward.y) * Mathf.Rad2Deg;
            string location=sample.Whole ? "전체 지면 검토" : sample.Central && sample.Plain ? "이전 중앙 통과 검증" :
                sample.Central ? "배치 비교용 본진" : "실제 정착 후보";
            string mode=Application.isPlaying ? "Unity PlayMode 렌더와 실제 시뮬레이션 관측" : "Unity Editor 렌더";
            return FormattableString.Invariant(
                $"2인 {WorldMapLayout.CurrentVersion}번 배치 · {location} ({position.X:F1}, {position.Y:F1}) · LegionCamera 직교 {angle:F2}도, 반높이 {camera.orthographicSize:F1}m, 기준점 ({focus.X:F1}, {focus.Y:F1}) · {mode}");
        }
    }
}

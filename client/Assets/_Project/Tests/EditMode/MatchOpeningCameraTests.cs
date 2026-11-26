using ElementalLegion.Client.Camera;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ElementalLegion.Client.Tests
{
    public sealed class MatchOpeningCameraTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void OpeningTravelsFromTheCommonCameraToThePlayersNucleus(bool perspective)
        {
            var holder = new GameObject("Opening approach test");
            holder.SetActive(false);
            try
            {
                var view = holder.AddComponent<UnityEngine.Camera>();
                view.fieldOfView = 52;
                view.aspect = 16f / 9f;
                var camera = holder.AddComponent<LegionCamera>();
                var settings = new SerializedObject(camera);
                settings.FindProperty("view").objectReferenceValue = view;
                settings.FindProperty("usePerspective").boolValue = perspective;
                settings.ApplyModifiedPropertiesWithoutUndo();
                var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
                var rules = new GameRules(new GameDataDocument(data.text));
                camera.ConfigureVision(rules);
                var space = holder.AddComponent<MapTestSpacePreview>();
                space.ConfigureWorldSize(rules.MapSize);

                var origin = new Vector3(840, -850, 840);
                var nucleus = new Vector3(1270, 2, 1140);
                var formation = new Bounds(nucleus, Vector3.one * 20);
                var playCenter = new System.Numerics.Vector2(nucleus.x, nucleus.z + 35);
                float arrivalTime = camera.OpeningApproachEnd;
                Assert.That(arrivalTime, Is.EqualTo(7.55f).Within(.001f));
                const float unitStart = 8.6f;
                Vector3 At(float seconds)
                {
                    space.SetOpeningSeconds(seconds, camera.OpeningApproachProgress(seconds));
                    camera.FrameOpening(origin, nucleus, formation, playCenter, seconds, unitStart);
                    return holder.transform.position;
                }

                Vector3 before = At(5.999f);
                Quaternion wideRotation = holder.transform.rotation;
                float wideFov = view.fieldOfView;
                Assert.That(space.CaptureFrame(view).BurstImageOffset, Is.EqualTo(Vector2.zero));
                Vector3 departure = At(6);
                Assert.That(Vector3.Distance(before, departure), Is.LessThan(.1f));
                Assert.That(Quaternion.Angle(wideRotation, holder.transform.rotation), Is.LessThan(.1f));
                Assert.That(view.fieldOfView, Is.EqualTo(wideFov).Within(.01f));

                Vector3 midway = At(Mathf.Lerp(6f, arrivalTime, .5f));
                Assert.That(view.orthographic, Is.False);
                Assert.That(space.CaptureFrame(view).WorldSize, Is.Zero);
                Vector3 approaching = At(Mathf.Lerp(6f, arrivalTime, .8f));
                Assert.That(Vector3.Angle(holder.transform.forward, nucleus - approaching), Is.LessThan(.1f));
                Vector3 justBeforeArrival = At(arrivalTime - .001f);
                Quaternion justBeforeRotation = holder.transform.rotation;
                Vector3 arrival = At(arrivalTime);
                Assert.That(Vector3.Distance(departure, arrival), Is.GreaterThan(100));
                Assert.That(Vector3.Distance(approaching, arrival), Is.GreaterThan(1));
                Assert.That(midway.y, Is.GreaterThan((departure.y + arrival.y) * .5f));
                Assert.That(new Vector2(midway.x - arrival.x, midway.z - arrival.z).magnitude,
                    Is.LessThan(new Vector2(departure.x - arrival.x, departure.z - arrival.z).magnitude * .5f));
                Assert.That(Vector3.Distance(justBeforeArrival, arrival), Is.LessThan(.1f));
                Assert.That(Quaternion.Angle(justBeforeRotation, holder.transform.rotation), Is.LessThan(.1f));
                Assert.That(view.orthographic, Is.EqualTo(!perspective));
                Assert.That(space.CaptureFrame(view).WorldSize, Is.EqualTo(rules.MapSize));
                Assert.That(Vector3.Angle(holder.transform.forward, nucleus - arrival), Is.LessThan(.1f));

                float closeSize = MapTestSpacePreview.ReadViewSize(view);
                Vector3 beforeUnits = At(unitStart - .001f);
                Assert.That(Vector3.Distance(beforeUnits, arrival), Is.LessThan(.001f));
                Assert.That(MapTestSpacePreview.ReadViewSize(view), Is.EqualTo(closeSize).Within(.001f));
                At(9.6f);
                Assert.That(MapTestSpacePreview.ReadViewSize(view), Is.GreaterThan(closeSize));
            }
            finally { Object.DestroyImmediate(holder); }
        }
    }
}

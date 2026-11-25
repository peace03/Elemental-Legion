using ElementalLegion.Client.Legion;
using NUnit.Framework;
using UnityEngine;

namespace ElementalLegion.Client.Tests
{
    public sealed class PreviewGroundTests
    {
        [Test]
        public void HeightAndPointerUseMeshTrianglesAndReturnToPlaneWhenPreviewIsDisabled()
        {
            var owner = new GameObject("Preview terrain");
            var root = new GameObject("Preview ground test");
            var height = new Texture2D(2, 2, TextureFormat.R16, false, true);
            try
            {
                var visuals = root.AddComponent<ElementalVisuals>();
                height.SetPixelData(new[] { Encode(0), Encode(1), Encode(-1), Encode(2) }, 0);
                height.Apply();
                visuals.SetPreviewGround(owner, height, new Rect(10, 20, 2, 2), -2, 2);

                Assert.That(visuals.GroundHeight(11.5f, 21.5f), Is.EqualTo(1).Within(.0001));
                Assert.That(visuals.GroundHeight(12, 22), Is.EqualTo(2).Within(.0001));
                Assert.That(visuals.GroundHeight(12.01f, 22), Is.Zero);

                var target = new Vector3(11.5f, 1, 21.5f);
                var direction = new Vector3(0, -48, 25).normalized;
                var ray = new Ray(target - direction * 50, direction);
                Assert.That(visuals.TryProjectGround(ray, out Vector3 point), Is.True);
                Assert.That(Vector3.Distance(point, target), Is.LessThan(.001f));

                owner.SetActive(false);
                Assert.That(visuals.GroundHeight(target.x, target.z), Is.Zero);
                Assert.That(visuals.TryProjectGround(ray, out point), Is.True);
                Assert.That(point.y, Is.EqualTo(0).Within(.0001));
                Assert.That(point.z, Is.EqualTo(21.5f + 25f / 48).Within(.0001));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(owner);
                Object.DestroyImmediate(height);
            }
        }

        private static ushort Encode(float height) => (ushort)Mathf.RoundToInt((height + 2) / 4 * ushort.MaxValue);

        [Test]
        public void FullWorldProjectsBelowZeroAtItsEdgeAndRejectsRaysOutsideIt()
        {
            var root = new GameObject("MapTest boundary");
            var height = new Texture2D(2, 2, TextureFormat.R16, false, true);
            try
            {
                var visuals = root.AddComponent<ElementalVisuals>();
                ushort sample = Encode(-1);
                height.SetPixelData(new[] { sample, sample, sample, sample }, 0);
                height.Apply();
                Vector3 direction = new Vector3(0, -48, 25).normalized;
                var edge = new Vector3(.5f, -1, 0);
                var ray = new Ray(edge - direction * 50, direction);
                var bounds = new Rect(0, 0, 2, 2);
                visuals.SetPreviewGround(root, height, bounds, -2, 2);
                Assert.That(visuals.TryProjectGround(ray, out var plane), Is.True);
                Assert.That(plane.z, Is.LessThan(0));
                visuals.SetPreviewGround(root, height, bounds, -2, 2, hasSurroundingPlane: false);
                Assert.That(visuals.TryProjectGround(ray, out var surface), Is.True);
                Assert.That(Vector3.Distance(surface, edge), Is.LessThan(.001f));
                Assert.That(surface.z, Is.GreaterThanOrEqualTo(0));
                Assert.That(visuals.TryProjectGround(new Ray(ray.origin - Vector3.forward * .02f, direction), out _), Is.False);
                Assert.That(Quaternion.Angle(visuals.GroundRotation(.5f, 0, .25f), Quaternion.identity), Is.LessThan(.01f));
                height.SetPixelData(new[] { Encode(-1), Encode(1), Encode(-1), Encode(1) }, 0);
                height.Apply();
                visuals.SetPreviewGround(root, height, bounds, -2, 2, hasSurroundingPlane: false);
                var normal = visuals.GroundRotation(2, 2, .25f) * Vector3.up;
                Assert.That(Vector3.Angle(normal, new Vector3(-1, 1, 0)), Is.LessThan(.03f));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(height);
            }
        }
    }
}

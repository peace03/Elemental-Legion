using System;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        internal MapTestSpacePreview OpeningSpace => spaceFacilityCamera;
        internal bool OpeningModelsReady => pool != null && UseSpaceFacilities && TryGetSpaceFacilityModel(BuildingKind.Base, out _);
        internal VarcoAudioCatalog OpeningSounds => audioPool != null ? audioPool.Catalog : null;

        internal Vector3 OpeningNucleusCenter(BuildingView nucleus) =>
            new(nucleus.Position.X, SpaceFacilityVisualY(nucleus.Position.X, nucleus.Position.Y, Now), nucleus.Position.Y);

        internal void DrawOpeningNucleus(BuildingView nucleus, Vector3 center, float shell, float crystalReveal)
        {
            Color team = FacilityOwnerTint(PlayerColors.Get(ownerColors.Slot(nucleus.OwnerId)));
            DrawSpaceFacility(BuildingKind.Base, center, nucleus.Radius * shell, Now, team, 1, true,
                nucleus.TowerElement, nucleusCrystalScale: crystalReveal);
        }

        internal void DrawOpeningUnits(NetworkUnit[] units, int count, Vector3 origin, float elapsed,
            float interval, float travel, float arc)
        {
            Array.Clear(counts, 0, counts.Length);
            Array.Clear(liveBodyCounts, 0, liveBodyCounts.Length);
            float now = Now;
            for (int index = 0; index < count; index++)
            {
                float age = elapsed - index * interval;
                if (age < 0) break;
                NetworkUnit unit = units[index];
                float t = Mathf.Clamp01(age / travel);
                float slide = Mathf.SmoothStep(0, 1, t);
                Vector3 end = new(unit.Position.X, GroundHeight(unit.Position.X, unit.Position.Y) + bodyHeight, unit.Position.Y);
                Matrix4x4 pose = BodyPose(unit.Element, unit.Id, end, Vector3.zero, now, unitFootprint);
                Vector3 point = Vector3.Lerp(origin, pose.GetColumn(3), slide);
                point.y += 4 * arc * t * (1 - t);
                pose.SetColumn(3, new Vector4(point.x, point.y, point.z, 1));
                float size = Mathf.SmoothStep(.08f, 1, Mathf.Clamp01(t * 4));
                AddBodyPose(unit.Element, unit.Id, pose * Matrix4x4.Scale(Vector3.one * size), unitFootprint * size);
            }
            DrawBodyParticles(now);
            DrawBodyMeshes(now);
        }

        internal void ClearOpeningBodies()
        {
            if (bodyLayers == null) return;
            foreach (var layer in bodyLayers) if (layer != null) layer.Clear(false);
            bodyParticleCount = 0;
        }
    }
}

using ElementalLegion.Shared.Sim;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        [Header("마지막 시설 관측")]
        [SerializeField, Range(.1f, 1), Tooltip("마지막으로 관측한 시설의 표시 밀도입니다. 현재 보이는 시설에는 적용되지 않습니다.")]
        private float rememberedBuildingOpacity = .65f;
        private readonly Plane[] rememberedFrustum = new Plane[6];
        private BuildingMemory buildingMemory;
        private MaterialPropertyBlock rememberedFacility, rememberedSilhouette, rememberedEffect;

        internal void SetBuildingMemory(BuildingMemory memory) => buildingMemory = memory;

        internal bool TryGetRememberedBuilding(int id, out RememberedBuilding record)
        {
            record = default;
            return buildingMemory != null && !buildingMemory.IsVisible(id) && buildingMemory.TryGet(id, out record);
        }

        internal bool TryHoverRememberedBuilding(Ray ray, out RememberedBuilding hovered)
        {
            hovered = default;
            if (buildingMemory == null || ray.direction.y >= 0) return false;
            float nearest = float.PositiveInfinity;
            foreach (RememberedBuilding record in buildingMemory.Records)
            {
                BuildingView building = record.Building;
                if (!buildingMemory.IsVisible(building.Id) &&
                    TryPickBuilding(building, ray, hovered.Building.Kind, ref nearest))
                    hovered = record;
            }
            return hovered.Building.Id != 0;
        }

        private void DrawRememberedBuildings()
        {
            if (buildingMemory == null || buildingMemory.Records.Count == 0) return;
            bool useSpace = UseSpaceFacilities;
            float seconds = Now;
            if (!useSpace) GeometryUtility.CalculateFrustumPlanes(targetCamera, rememberedFrustum);
            if (rememberedFacility == null)
            {
                rememberedFacility = new MaterialPropertyBlock();
                rememberedFacility.SetFloat("_EmissionStrength", 0);
                rememberedFacility.SetFloat("_ReflectionStrength", 0);
                rememberedEffect = Spectral(rememberedBuildingOpacity);
                rememberedEffect.SetFloat("_EmissionStrength", 0);
                rememberedEffect.SetFloat("_ReflectionStrength", 0);
                rememberedSilhouette = Spectral(rememberedBuildingOpacity);
                rememberedSilhouette.SetFloat("_EmissionStrength", 0);
                rememberedSilhouette.SetFloat("_ReflectionStrength", 0);
                rememberedSilhouette.SetFloat("_Flow", 0);
                rememberedSilhouette.SetFloat("_OwnershipTint", 1);
            }
            foreach (RememberedBuilding record in buildingMemory.Records)
            {
                BuildingView building = record.Building;
                if (buildingMemory.IsVisible(building.Id)) continue;
                Vector3 center = new Vector3(building.Position.X, GroundHeight(building.Position.X, building.Position.Y) + .08f, building.Position.Y);
                Color tint = Color.Lerp(new Color(.52f, .57f, .64f), record.Color, .32f);
                float opacity = Mathf.Clamp01(rememberedBuildingOpacity);
                if (building.GhostEndTick > record.LastSeenTick) opacity = Mathf.Min(opacity, ghostOpacity);
                else if (building.IsUnderConstruction) opacity = Mathf.Min(opacity, unfinishedOpacity);
                if (useSpace)
                {
                    DrawSpaceFacility(building.Kind, center, building.Radius, seconds, FacilityOwnerTint(tint), opacity, false, building.TowerElement);
                    continue;
                }

                float height = GroundFacilityTop(building) + building.Radius;
                Quaternion rotation = FacilityRotation(building.Kind);
                Vector3 extents = new Vector3(building.Radius, height * .5f, building.Radius);
                var bounds = new Bounds(center + rotation * (Vector3.up * extents.y), RotatedExtents(rotation, extents) * 2);
                if (!GeometryUtility.TestPlanesAABB(rememberedFrustum, bounds)) continue;
                rememberedFacility.SetColor(FacilityBodyColor, FacilityOwnerTint(tint));
                rememberedFacility.SetFloat(Opacity, opacity);
                rememberedSilhouette.SetColor(BaseColor, tint);
                rememberedSilhouette.SetColor(SecondColor, Color.black);
                rememberedSilhouette.SetFloat(Opacity, opacity);

                rememberedEffect.SetFloat(Opacity, opacity);
                bool dome = building.Kind == BuildingKind.Dome;
                if (dome)
                {
                    DrawOne(domeMesh, profiles[lightIndex].Body, BuildingModel(building.Kind, center, building.Radius), rememberedEffect);
                }
                else if (!DrawFacility(building.Kind, center, building.Radius, rememberedFacility, false))
                    DrawOne(crystal, profiles[lightIndex].Body,
                        BuildingModel(building.Kind, center, building.Radius), rememberedSilhouette);
                if (IsTower(building.Kind) && !building.IsUnderConstruction && ValidElement(building.TowerElement))
                {
                    var profile = profiles[building.TowerElement];
                    DrawOne(profile.Mesh, profile.Body, TowerElementPose(building, center, 0, out _), rememberedEffect);
                }
                rememberedEffect.SetFloat(Opacity, Mathf.Clamp01(rememberedBuildingOpacity));
                DrawOne(ring, profiles[lightIndex].Body, Matrix4x4.TRS(center, Quaternion.identity, Vector3.one * building.Radius),
                    rememberedEffect);
            }
        }
    }
}

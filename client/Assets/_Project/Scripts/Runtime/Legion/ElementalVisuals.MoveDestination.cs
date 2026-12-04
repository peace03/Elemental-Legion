using System;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using WorldPoint = System.Numerics.Vector2;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        [Header("이동 목적지 표시")]
        [SerializeField, Min(.1f), Tooltip("우클릭한 목적지 고리의 기본 반경(m)입니다.")]
        private float moveMarkerRadius = 2.2f;
        [SerializeField, Range(.1f, 2f), Tooltip("목적지 표시가 수축하며 사라지는 시간(초)입니다.")]
        private float moveMarkerDuration = .55f;
        [SerializeField, Tooltip("목적지 고리와 방향 표식의 색입니다.")]
        private Color moveMarkerColor = new Color(.22f, .95f, .72f, 1);

        [Header("분대 경로(경유점) 표시")]
        [SerializeField, Min(.5f), Tooltip("경로 점선의 점 간격(m)입니다.")]
        private float routeDotSpacing = 2.6f;
        [SerializeField, Min(.05f), Tooltip("경로 점선 한 점의 길이(m)입니다.")]
        private float routeDotLength = .6f;
        [SerializeField, Min(.1f), Tooltip("경유점 마름모 표식의 반경(m)입니다.")]
        private float routeMarkerRadius = 1.3f;
        [SerializeField, Range(0, 1), Tooltip("선택한 분대 경로의 불투명도입니다. 선택하지 않은 분대는 절반으로 그립니다.")]
        private float routeOpacity = .7f;

        // 경로 점선은 한 번에 그리고, 넘치는 점은 그리지 않는다(분대 4개 × 경로 8점 기준으로 충분한 크기).
        private const int RouteDotCapacity = 512;
        private readonly Matrix4x4[] routeDots = new Matrix4x4[RouteDotCapacity];
        private MaterialPropertyBlock routeProperties, routeMutedProperties;
        private bool routePreview;

        /// <summary>Shift를 누르는 동안은 경유점이 없는 지점 이동 경로도 보여 준다. 자기 분대만 그린다.</summary>
        internal void SetRoutePreview(bool visible) => routePreview = visible;

        private WorldPoint moveMarkerPosition;
        private float moveMarkerStart, moveMarkerUntil;
        private bool moveMarkerKnown;
        private MaterialPropertyBlock moveMarkerProperties;

        internal void ShowMoveDestination(WorldPoint destination, bool pressed)
        {
            if (!Protocol.Finite(destination) || !pressed && !moveMarkerKnown) return;
            float now = Now;
            bool changed = WorldPoint.DistanceSquared(destination, moveMarkerPosition) > .0001f;
            moveMarkerPosition = destination;
            if (pressed || changed && now >= moveMarkerUntil)
            {
                moveMarkerKnown = true;
                moveMarkerStart = now;
                moveMarkerUntil = now + Mathf.Max(.1f, moveMarkerDuration);
            }
        }

        private void DrawMoveDestination()
        {
            float now = Now;
            if (!moveMarkerKnown || now >= moveMarkerUntil) return;
            if (moveMarkerProperties == null)
            {
                moveMarkerProperties = Spectral(1);
                moveMarkerProperties.SetFloat("_OwnershipTint", 1);
                moveMarkerProperties.SetFloat("_Flow", 0);
                moveMarkerProperties.SetFloat("_DeformationStrength", 0);
            }
            float progress = Mathf.Clamp01((now - moveMarkerStart) / Mathf.Max(.1f, moveMarkerUntil - moveMarkerStart));
            float eased = 1 - (1 - progress) * (1 - progress);
            float radius = Mathf.Max(.1f, moveMarkerRadius) * Mathf.Lerp(1.25f, .8f, eased);
            float opacity = Mathf.Clamp01(moveMarkerColor.a) * (1 - progress);
            moveMarkerProperties.SetColor(BaseColor, moveMarkerColor);
            moveMarkerProperties.SetColor(SecondColor, moveMarkerColor);
            moveMarkerProperties.SetFloat(Opacity, opacity);

            const float lift = .12f;
            var center = new Vector3(moveMarkerPosition.X, GroundHeight(moveMarkerPosition.X, moveMarkerPosition.Y) + lift, moveMarkerPosition.Y);
            Mesh markerRing = ring;
            if (PreviewGroundActive) markerRing = ShapePreviewMoveRing(center, radius, lift);
            DrawOne(markerRing, profiles[lightIndex].Body, Matrix4x4.TRS(center, Quaternion.identity, Vector3.one * radius), moveMarkerProperties);
            for (int index = 0; index < 4; index++)
            {
                Quaternion rotation = Quaternion.Euler(0, index * 90, 0);
                Vector3 point = center + rotation * Vector3.forward * (radius * .7f);
                point.y = GroundHeight(point.x, point.z) + lift;
                rotation = GroundRotation(point.x, point.z, radius * .16f) * rotation;
                var scale = new Vector3(radius * .13f, .06f, radius * .24f);
                DrawOne(crystal, profiles[lightIndex].Body, Matrix4x4.TRS(point, rotation, scale), moveMarkerProperties);
            }
        }

        /// <summary>자기 분대의 현재 목적지와 경유점을 점선·마름모로 그린다. 관측은 본인 상태만 담으므로 상대 경로는 없다.</summary>
        private void DrawMoveRoutes()
        {
            if (observation == null) return;
            if (routeProperties == null)
            {
                routeProperties = RouteProperties(routeOpacity);
                routeMutedProperties = RouteProperties(routeOpacity * .5f);
            }
            Material material = profiles[lightIndex].Body;
            for (int pass = 0; pass < 2; pass++)
            {
                bool selected = pass == 1;
                int dots = 0;
                MaterialPropertyBlock properties = selected ? routeProperties : routeMutedProperties;
                foreach (SquadView squad in observation.Squads)
                {
                    if (squad.Order != SquadOrderKind.MoveTo || squad.Waypoints.IsEmpty && !routePreview) continue;
                    if (((selectedSquads & (1 << (squad.Id - 1))) != 0) != selected) continue;
                    WorldPoint from = squad.Position;
                    ReadOnlySpan<WorldPoint> waypoints = squad.Waypoints.Span;
                    for (int index = -1; index < waypoints.Length; index++)
                    {
                        WorldPoint to = index < 0 ? squad.Destination : waypoints[index];
                        dots = AddRouteDots(from, to, dots);
                        dots = AddRouteMarker(to, dots);
                        from = to;
                    }
                }
                if (dots == 0) continue;
                Graphics.DrawMeshInstanced(crystal, 0, material, routeDots, dots, properties, ShadowCastingMode.Off, false, gameObject.layer, targetCamera);
            }
        }

        private MaterialPropertyBlock RouteProperties(float opacity)
        {
            MaterialPropertyBlock block = Spectral(opacity);
            block.SetColor(BaseColor, moveMarkerColor);
            block.SetColor(SecondColor, moveMarkerColor);
            block.SetFloat("_OwnershipTint", 1);
            block.SetFloat("_Flow", 0);
            block.SetFloat("_DeformationStrength", 0);
            return block;
        }

        private int AddRouteDots(WorldPoint from, WorldPoint to, int dots)
        {
            float length = WorldPoint.Distance(from, to);
            float spacing = Mathf.Max(.5f, routeDotSpacing);
            if (length < spacing) return dots;
            WorldPoint direction = (to - from) / length;
            Quaternion facing = Quaternion.LookRotation(new Vector3(direction.X, 0, direction.Y));
            float dotLength = Mathf.Max(.05f, routeDotLength);
            var scale = new Vector3(dotLength * .2f, .03f, dotLength * .5f);
            // 출발점과 끝점 표식 주변은 비워 표식이 점선에 묻히지 않게 한다.
            for (float offset = spacing; offset < length - routeMarkerRadius && dots < RouteDotCapacity; offset += spacing)
            {
                WorldPoint point = from + direction * offset;
                var position = new Vector3(point.X, GroundHeight(point.X, point.Y) + .1f, point.Y);
                routeDots[dots++] = Matrix4x4.TRS(position, GroundRotation(point.X, point.Y, spacing * .5f) * facing, scale);
            }
            return dots;
        }

        private int AddRouteMarker(WorldPoint point, int dots)
        {
            if (dots >= RouteDotCapacity) return dots;
            float radius = Mathf.Max(.1f, routeMarkerRadius);
            var center = new Vector3(point.X, GroundHeight(point.X, point.Y) + .12f, point.Y);
            routeDots[dots++] = Matrix4x4.TRS(center, Quaternion.Euler(0, 45, 0), new Vector3(radius * .5f, .04f, radius * .5f));
            return dots;
        }

        private void ClearMoveDestination()
        {
            routePreview = false;
            moveMarkerKnown = false;
            moveMarkerStart = moveMarkerUntil = 0;
            moveMarkerPosition = default;
        }
    }
}

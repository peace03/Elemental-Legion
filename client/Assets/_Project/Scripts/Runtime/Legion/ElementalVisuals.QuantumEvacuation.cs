using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;
using WorldPoint = System.Numerics.Vector2;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        private const byte EvacuationGuardSquad = 4;
        private const float EvacuationPointRadius = .16f;
        private long evacuationCastTicks, evacuationEnd, evacuationArrivalTick;
        private float evacuationGuardRadius, evacuationCompletedAt, evacuationArrivalStartedAt;
        private bool evacuationArriving, evacuationHasGuards;
        private WorldPoint evacuationOrigin;
        private RecallFootprint evacuationSource, evacuationTarget;
        private QuantumTransform evacuationFacilityWarp;

        private void ObserveQuantumEvacuation(GameplayFrame frame, float now)
        {
            if (evacuationCastTicks <= 0 || frame.BaseLevel <= 0)
            {
                if (evacuationEnd > 0 || evacuationArriving)
                    QuantumRecallDistortionRendererFeature.Clear(targetCamera, this);
                ResetQuantumEvacuation();
                return;
            }

            EvacuationView state = frame.Evacuation;
            if (state.IsCasting)
            {
                evacuationOrigin = frame.BasePosition;
                evacuationSource = MeasureEvacuationFootprint(frame);
            }
            else if (evacuationEnd > 0)
            {
                // 서버가 철수권을 썼고 원시핵 위치가 새 프레임에서 바뀐 경우에만 도착 연출을 시작한다.
                if (state.Used && frame.Tick > recallTick && frame.Tick >= evacuationEnd && frame.BasePosition != evacuationOrigin)
                {
                    evacuationTarget = MeasureEvacuationFootprint(frame);
                    evacuationArrivalTick = evacuationEnd;
                    evacuationHasGuards = frame.Squads[EvacuationGuardSquad - 1].JoinedCount > 0;
                    evacuationCompletedAt = now;
                    evacuationArrivalStartedAt = -1f;
                    evacuationArriving = true;
                }
                else
                {
                    evacuationFacilityWarp = default;
                    QuantumRecallDistortionRendererFeature.Clear(targetCamera, this);
                }
            }
            evacuationEnd = state.EndTick;
        }

        private void ResetQuantumEvacuation()
        {
            evacuationEnd = evacuationArrivalTick = 0;
            evacuationArriving = false;
            evacuationFacilityWarp = default;
        }

        private QuantumPull PrepareQuantumEvacuation(int owner, long unitTick, float now)
        {
            if (evacuationEnd > 0)
            {
                var (elapsed, contraction) = QuantumCastProgress(evacuationEnd, evacuationCastTicks, unitTick, now);
                PublishEvacuationLens(evacuationSource, QuantumCastStrength(elapsed, contraction), elapsed, contraction);
                if (contraction <= 0) return default;

                // 수비대 스냅샷이 철수 결과보다 먼저 오면, 새 기지로 순간이동한 그림을 아직 꺼내지 않는다.
                Vector3 guardInput = evacuationSource.Center;
                if (unitTick >= evacuationEnd &&
                    TryMeasureRecallFootprint(EvacuationGuardSquad, owner, useLatestPositions: false, out RecallFootprint guards))
                    guardInput = guards.Center;
                return EvacuationPull(evacuationSource, guardInput, contraction);
            }

            float duration = Mathf.Max(.1f, recallArrivalDuration);
            bool guardsArrived = !evacuationHasGuards || unitTick >= evacuationArrivalTick;
            Vector3 input = guardsArrived ? evacuationTarget.Center : evacuationSource.Center;
            if (evacuationArrivalStartedAt < 0)
            {
                if (!guardsArrived && now - evacuationCompletedAt < duration)
                {
                    // 시설과 수비대가 다른 순서로 수신되어도 도착 위치의 한 점에서 함께 기다린다.
                    PublishEvacuationLens(evacuationTarget, .6f, now - evacuationCompletedAt, 1f);
                    return EvacuationPull(evacuationTarget, input, 1f);
                }
                evacuationArrivalStartedAt = now;
            }

            float arrivalElapsed = now - evacuationArrivalStartedAt;
            if (arrivalElapsed >= duration)
            {
                QuantumRecallDistortionRendererFeature.Clear(targetCamera, this);
                evacuationArriving = !guardsArrived;
                return guardsArrived ? default : EvacuationPull(evacuationTarget, input, 0f, holdGuards: true);
            }

            float progress = Mathf.Clamp01(arrivalElapsed / duration);
            float openingContraction = 1f - Mathf.SmoothStep(0f, 1f, progress);
            PublishEvacuationLens(evacuationTarget, .8f * (1f - progress), arrivalElapsed, openingContraction);
            // 유닛 갱신이 오래 지연되면 시설부터 펼치고, 이전 위치의 수비대는 도착점에 압축해 둔다.
            return EvacuationPull(evacuationTarget, input, openingContraction, holdGuards: !guardsArrived);
        }

        private static QuantumPull EvacuationPull(RecallFootprint baseFootprint, Vector3 guardInput, float contraction, bool holdGuards = false)
        {
            float pointScale = Mathf.Min(RecallPointScale, EvacuationPointRadius / baseFootprint.Radius);
            Vector3 center = baseFootprint.Center;
            var buildings = contraction > 0f ? new QuantumTransform(center, center, contraction, pointScale) : default;
            var guards = guardInput == center && !holdGuards ? buildings :
                new QuantumTransform(guardInput, center, holdGuards ? 1f : contraction, pointScale);
            return new QuantumPull(0, default, buildings, guards);
        }

        private void PublishEvacuationLens(RecallFootprint footprint, float strength, float elapsed, float contraction) =>
            PublishQuantumLens(footprint, strength, elapsed, contraction, Mathf.Min(.035f, EvacuationPointRadius / footprint.Radius));

        private RecallFootprint MeasureEvacuationFootprint(GameplayFrame frame)
        {
            WorldPoint point = frame.BasePosition;
            float height = UseSpaceFacilities ? spaceFacilityHeight : GroundHeight(point.X, point.Y) + .08f;
            float radius = Mathf.Clamp(recallMinimumRadius, .5f, 8f);
            if (frame.Squads[EvacuationGuardSquad - 1].JoinedCount > 0)
                radius = Mathf.Max(radius, evacuationGuardRadius + unitFootprint);
            foreach (BuildingView building in frame.Buildings)
            {
                if (!MovesInEvacuation(building, frame.PlayerId)) continue;
                float reach = UseSpaceFacilities ? SpaceFacilityVisualRadius(building.Kind, building.Radius) : building.Radius;
                radius = Mathf.Max(radius, WorldPoint.Distance(building.Position, point) + reach);
            }
            return new RecallFootprint(new Vector3(point.X, height, point.Y), radius + Mathf.Max(0, recallPadding));
        }

        private static bool MovesInEvacuation(BuildingView building, int owner) =>
            building.OwnerId == owner && building.Health > 0 && !building.Abandoned && building.GhostEndTick == 0;

        private QuantumTransform FacilityEvacuationWarp(BuildingView building) =>
            observedFacilityWarp.Active ? observedFacilityWarp :
            evacuationFacilityWarp.Active && MovesInEvacuation(building, recallPlayer) ? evacuationFacilityWarp : default;
    }
}

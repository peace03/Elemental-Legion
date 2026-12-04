using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;
using Lens = ElementalLegion.Client.Legion.QuantumRecallDistortionRendererFeature.Lens;
using WorldPoint = System.Numerics.Vector2;

namespace ElementalLegion.Client.Legion
{
    /// <summary>
    /// 시야 안 상대의 양자 이동·철수를 그린다. 서버가 시야로 거른 시전 표시(유닛·원시핵 비트)와
    /// 출발·도착 사건만 사용하며, 남은 시간과 목적지는 받지 않으므로 시전 중에는 일렁임만 보인다.
    /// 출발 사건이 오면 마지막으로 본 병력·시설을 자기 연출과 같은 변환으로 한 점에 빨아들이고,
    /// 도착 사건 뒤 새로 나타난 병력은 한 점에서 펼친다. 두 연출 모두 사건 이후에만 시작하므로 남은 시간을 드러내지 않는다.
    /// </summary>
    public sealed partial class ElementalVisuals
    {
        [SerializeField, Range(2f, 30f), Tooltip("상대 양자 이동의 출발·도착 굴절 반경(m)입니다. 시전 중 측정한 분대 크기가 있으면 출발에는 그 값을 씁니다.")]
        private float observedRecallRadius = 6f;
        [SerializeField, Range(4f, 60f), Tooltip("상대 양자 철수의 원시핵 주변 굴절 반경(m)입니다.")]
        private float observedEvacuationRadius = 16f;
        [SerializeField, Range(0, 1.5f), Tooltip("상대 시전 중 일렁임 강도입니다. 자기 연출의 화면 일렁임 강도에 곱합니다.")]
        private float observedCastStrength = .86f;
        [SerializeField, Range(0, 1.5f), Tooltip("상대 도착 굴절의 처음 강도입니다. 펼쳐지는 동안 서서히 줄어듭니다.")]
        private float observedArrivalStrength = 1f;

        private const int MaxObservedCasts = QuantumRecallDistortionRendererFeature.MaxLenses - 1;
        private const int MaxObservedAfterimages = 96;
        private const float ObservedFootprintMatch = 20f;
        private const float ObservedAfterimageMatch = 4f;
        // 귀환 병력은 본진 주변 대형 위치에 흩어져 나타나므로 도착점에서 이 거리 안의 새 상대 유닛을 펼친다.
        private const float ObservedArrivalReach = 30f;
        // 셰이더의 두 물결(sin(9r-w), sin(5r-0.73w))이 함께 반복되는 위상 주기 200π. 큰 실행 시간에서 정밀도를 잃지 않게 감는다.
        private const float ObservedWavePeriod = 200f * Mathf.PI;

        private struct ObservedCast
        {
            internal int Owner;
            internal WorldPoint Min, Max;
        }

        private struct ObservedPulse
        {
            internal RecallFootprint Footprint;
            internal float EventAt, StartedAt;
            internal bool Arrival, Measured;
        }

        /// <summary>출발 사건 직전에 본 상대 유닛·시설의 모습. 한 점으로 빨려 드는 동안만 그린다.</summary>
        private struct ObservedAfterimage
        {
            internal NetworkUnit Unit;
            internal BuildingView Building;
            internal WorldPoint Position;
            internal Vector3 Center;
            internal float StartedAt, PointScale;
            internal bool IsBuilding, Seen;
        }

        private readonly ObservedCast[] observedCasts = new ObservedCast[MaxObservedCasts];
        private readonly RecallFootprint[] observedFootprints = new RecallFootprint[MaxObservedCasts];
        private readonly int[] observedFootprintOwners = new int[MaxObservedCasts];
        private readonly ObservedPulse[] observedPulses = new ObservedPulse[MaxObservedCasts];
        private readonly ObservedAfterimage[] observedAfterimages = new ObservedAfterimage[MaxObservedAfterimages];
        // 철수 시전 중인 상대의 시설. 출발 사건이 올 때는 이미 다음 관측으로 바뀌었으므로 그리기마다 복사해 둔다.
        private readonly BuildingView[] evacuatingFacilities = new BuildingView[MaxObservedAfterimages];
        private int observedFootprintCount, observedPulseCount, observedAfterimageCount, evacuatingFacilityCount;
        private QuantumTransform observedFacilityWarp;

        /// <summary>상대의 출발·도착 사건이면 연출을 예약하고 true를 반환한다.</summary>
        private bool TryStartObservedQuantum(in SimEvent data, float now)
        {
            // 서버는 이 사건을 시전자 본인에게 보내지 않는다.
            if (data.Kind != SimEventKind.QuantumDeparted && data.Kind != SimEventKind.QuantumArrived) return false;
            bool evacuation = data.Detail == (int)QuantumMotionKind.Evacuation;
            bool arrival = data.Kind == SimEventKind.QuantumArrived;
            float radius = evacuation ? observedEvacuationRadius : observedRecallRadius;
            RecallFootprint footprint = evacuation ? EvacuationFootprintAt(data.Position, radius) : CreateRecallFootprint(data.Position, radius);
            if (!arrival)
            {
                if (evacuation) CaptureEvacuationAfterimages(footprint, now);
                else
                {
                    int cast = NearestObservedFootprint(footprint.Center);
                    if (cast >= 0)
                    {
                        footprint = observedFootprints[cast];
                        CaptureUnitAfterimages(observedFootprintOwners[cast], footprint, castingOnly: true, now);
                    }
                }
            }
            // 동시에 많은 사건이 오면 가장 오래된 연출부터 교체한다.
            int slot = observedPulseCount < observedPulses.Length ? observedPulseCount++ : OldestObservedPulse();
            observedPulses[slot] = new ObservedPulse { Footprint = footprint, EventAt = now, StartedAt = now, Arrival = arrival, Measured = !arrival };
            return true;
        }

        private void PublishObservedQuantum(int owner, float now)
        {
            if (targetCamera == null) return;
            QuantumRecallDistortionRendererFeature.BeginObserved(targetCamera, this);
            observedFootprintCount = 0;
            for (int index = 0; index < observedAfterimageCount; index++) observedAfterimages[index].Seen = false;
            CollectObservedCasts(owner);
            for (int index = 0; index < observedFootprintCount; index++)
                PublishObservedLens(observedFootprints[index], observedCastStrength, now, 0f);
            CollectEvacuatingFacilities(owner, now);

            for (int index = observedPulseCount - 1; index >= 0; index--)
            {
                ref ObservedPulse pulse = ref observedPulses[index];
                float duration = Mathf.Max(.1f, pulse.Arrival ? recallArrivalDuration : recallCollapseDuration);
                if (!pulse.Measured)
                {
                    // 자기 도착처럼 새 병력의 스냅샷이 올 때까지 도착점의 작은 굴절로 기다린다.
                    if (now - pulse.EventAt < duration)
                    {
                        PublishObservedLens(pulse.Footprint, .6f * observedArrivalStrength, now, 1f);
                        continue;
                    }
                    pulse.Measured = true;
                    pulse.StartedAt = now;
                }
                float progress = (now - pulse.StartedAt) / duration;
                if (progress >= 1f)
                {
                    observedPulses[index] = observedPulses[--observedPulseCount];
                    continue;
                }
                // 출발은 일렁임에서 한 점으로 수축하고, 도착은 한 점에서 펼쳐지며 사라진다.
                // 상대 도착에는 유닛이 펼쳐지는 변환이 없으므로 굴절이 다 펼쳐질 때까지 강도를 유지한다.
                float contraction = pulse.Arrival ? 1f - Mathf.SmoothStep(0f, 1f, progress) : Mathf.SmoothStep(0f, 1f, progress);
                float strength = pulse.Arrival ? observedArrivalStrength * (1f - progress * progress) :
                    Mathf.Lerp(observedCastStrength, 1f, contraction) * (1f - Mathf.SmoothStep(.75f, 1f, progress));
                PublishObservedLens(pulse.Footprint, strength, now, contraction);
            }
        }

        private void CollectObservedCasts(int owner)
        {
            int count = 0;
            for (int index = 0; index < renderedUnitCount; index++)
            {
                NetworkUnit unit = displayUnits[index].Unit;
                if (!unit.QuantumCasting || unit.OwnerId == owner || unit.Ghost) continue;
                WorldPoint position = displayUnits[index].Position;
                int slot = 0;
                while (slot < count && observedCasts[slot].Owner != unit.OwnerId) slot++;
                if (slot == count)
                {
                    if (count == observedCasts.Length) continue;
                    observedCasts[count++] = new ObservedCast { Owner = unit.OwnerId, Min = position, Max = position };
                    continue;
                }
                observedCasts[slot].Min = WorldPoint.Min(observedCasts[slot].Min, position);
                observedCasts[slot].Max = WorldPoint.Max(observedCasts[slot].Max, position);
            }
            for (int index = 0; index < count; index++)
            {
                ObservedCast cast = observedCasts[index];
                observedFootprintOwners[observedFootprintCount] = cast.Owner;
                observedFootprints[observedFootprintCount++] = CreateRecallFootprint((cast.Min + cast.Max) * .5f,
                    (cast.Max - cast.Min).Length() * .5f + unitFootprint + Mathf.Max(0, recallPadding));
            }
        }

        private void CollectEvacuatingFacilities(int owner, float now)
        {
            evacuatingFacilityCount = 0;
            if (observation == null) return;
            foreach (BuildingView core in observation.Buildings)
            {
                if (!core.Evacuating || core.OwnerId == owner) continue;
                PublishObservedLens(EvacuationFootprintAt(core.Position, observedEvacuationRadius), observedCastStrength, now, 0f);
                // 서버는 철수자의 살아 있는 시설을 모두 옮기므로 그 소유자의 보이는 시설을 잔상 후보로 남긴다.
                foreach (BuildingView building in observation.Buildings)
                    if (building.OwnerId == core.OwnerId && MovesInEvacuation(building, core.OwnerId) &&
                        evacuatingFacilityCount < evacuatingFacilities.Length)
                        evacuatingFacilities[evacuatingFacilityCount++] = building;
            }
        }

        private int NearestObservedFootprint(Vector3 center)
        {
            int best = -1;
            float bestDistance = ObservedFootprintMatch * ObservedFootprintMatch;
            for (int index = 0; index < observedFootprintCount; index++)
            {
                Vector3 offset = observedFootprints[index].Center - center;
                float distance = offset.x * offset.x + offset.z * offset.z;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = index;
            }
            return best;
        }

        private void CaptureEvacuationAfterimages(RecallFootprint footprint, float now)
        {
            int owner = -1;
            float bestDistance = ObservedFootprintMatch * ObservedFootprintMatch;
            for (int index = 0; index < evacuatingFacilityCount; index++)
            {
                BuildingView building = evacuatingFacilities[index];
                float distance = (building.Position - new WorldPoint(footprint.Center.x, footprint.Center.z)).LengthSquared();
                if (!building.Evacuating || distance >= bestDistance) continue;
                bestDistance = distance;
                owner = building.OwnerId;
            }
            if (owner < 0) return;
            float pointScale = Mathf.Min(RecallPointScale, EvacuationPointRadius / footprint.Radius);
            for (int index = 0; index < evacuatingFacilityCount && observedAfterimageCount < observedAfterimages.Length; index++)
                if (evacuatingFacilities[index].OwnerId == owner)
                    observedAfterimages[observedAfterimageCount++] = new ObservedAfterimage
                    {
                        Building = evacuatingFacilities[index], IsBuilding = true,
                        Center = footprint.Center, StartedAt = now, PointScale = pointScale,
                    };
            // 원시핵 수비대도 함께 옮겨지므로 같은 점으로 빨려 든다.
            CaptureUnitAfterimages(owner, footprint, castingOnly: false, now, pointScale);
        }

        private void CaptureUnitAfterimages(int owner, RecallFootprint footprint, bool castingOnly, float now, float pointScale = RecallPointScale)
        {
            float reach = footprint.Radius * Mathf.Clamp(recallDistortionRadius, 1f, 2.5f);
            for (int index = 0; index < renderedUnitCount && observedAfterimageCount < observedAfterimages.Length; index++)
            {
                ref DisplayUnit item = ref displayUnits[index];
                if (item.Unit.OwnerId != owner || item.Unit.Ghost || castingOnly && !item.Unit.QuantumCasting) continue;
                if ((item.Position - new WorldPoint(footprint.Center.x, footprint.Center.z)).LengthSquared() > reach * reach) continue;
                observedAfterimages[observedAfterimageCount++] = new ObservedAfterimage
                {
                    Unit = item.Unit, Position = item.Position, Center = footprint.Center, StartedAt = now, PointScale = pointScale,
                };
            }
        }

        private float ObservedDepartureProgress(in ObservedAfterimage image, float now) =>
            (now - image.StartedAt) / Mathf.Max(.1f, recallCollapseDuration);

        private static QuantumTransform DepartureWarp(in ObservedAfterimage image, Vector3 input, float progress) =>
            new QuantumTransform(input, image.Center, Mathf.SmoothStep(0f, 1f, progress), image.PointScale);

        /// <summary>
        /// 아직 화면에 남은 상대 시전 유닛은 출발 사건 이후 한 점으로 당기고,
        /// 도착 사건 이후 도착점 근처에 처음 나타난 상대 유닛은 한 점에서 펼친다.
        /// </summary>
        private QuantumTransform ObservedUnitWarp(in NetworkUnit unit, WorldPoint position, int owner, float now, float firstSeenAt)
        {
            if (unit.OwnerId == owner || unit.Ghost || observedAfterimageCount + observedPulseCount == 0) return default;
            for (int index = 0; index < observedAfterimageCount; index++)
            {
                ref ObservedAfterimage image = ref observedAfterimages[index];
                if (image.IsBuilding || image.Unit.Id != unit.Id || image.Unit.OwnerId != unit.OwnerId ||
                    (image.Position - position).LengthSquared() > ObservedAfterimageMatch * ObservedAfterimageMatch) continue;
                image.Seen = true;
                float progress = ObservedDepartureProgress(image, now);
                return unit.QuantumCasting && progress < 1f ? DepartureWarp(image, image.Center, progress) : default;
            }
            for (int index = 0; index < observedPulseCount; index++)
            {
                ref ObservedPulse pulse = ref observedPulses[index];
                if (!pulse.Arrival || firstSeenAt < pulse.EventAt) continue;
                float reach = Mathf.Max(ObservedArrivalReach, pulse.Footprint.Radius * Mathf.Clamp(recallDistortionRadius, 1f, 2.5f));
                Vector3 offset = new Vector3(position.X, 0, position.Y) - new Vector3(pulse.Footprint.Center.x, 0, pulse.Footprint.Center.z);
                if (offset.sqrMagnitude > reach * reach) continue;
                if (!pulse.Measured)
                {
                    pulse.Measured = true;
                    pulse.StartedAt = now;
                }
                float progress = Mathf.Clamp01((now - pulse.StartedAt) / Mathf.Max(.1f, recallArrivalDuration));
                float contraction = 1f - Mathf.SmoothStep(0f, 1f, progress);
                return contraction > 0 ? new QuantumTransform(pulse.Footprint.Center, pulse.Footprint.Center, contraction) : default;
            }
            return default;
        }

        private void RenderObservedUnitAfterimages(float now)
        {
            for (int index = observedAfterimageCount - 1; index >= 0; index--)
            {
                ObservedAfterimage image = observedAfterimages[index];
                float progress = ObservedDepartureProgress(image, now);
                if (progress >= 1f)
                {
                    observedAfterimages[index] = observedAfterimages[--observedAfterimageCount];
                    continue;
                }
                if (image.IsBuilding || image.Seen) continue;
                NetworkUnit unit = image.Unit;
                WorldPoint location = image.Position;
                float footprint = unitRingRadius, ground = GroundHeight(location.X, location.Y);
                QuantumTransform warp = DepartureWarp(image, image.Center, progress);
                Matrix4x4 pose = BodyPose(unit.Element, unit.Id, new Vector3(location.X, ground + bodyHeight, location.Y), Vector3.zero, now, footprint);
                AddBodyPose(unit.Element, unit.Id, warp.TransformPose(pose), warp.TransformSize(footprint));
                Matrix4x4 ring = Matrix4x4.TRS(new Vector3(location.X, ground + .12f, location.Y),
                    GroundRotation(location.X, location.Y, footprint * .5f), Vector3.one * footprint);
                AddUnitOwnership(unit.OwnerId, false, warp.TransformPose(ring), unit.Health / maxHealth[unit.Element]);
            }
        }

        private void RenderObservedFacilityAfterimages(float now)
        {
            for (int index = 0; index < observedAfterimageCount; index++)
            {
                ObservedAfterimage image = observedAfterimages[index];
                if (!image.IsBuilding || StillObserved(image.Building.Id)) continue;
                observedFacilityWarp = DepartureWarp(image, image.Center, ObservedDepartureProgress(image, now));
                RenderBuilding(image.Building, now);
            }
            observedFacilityWarp = default;
        }

        private bool StillObserved(int building)
        {
            foreach (BuildingView view in observation.Buildings)
                if (view.Id == building) return true;
            return false;
        }

        private int OldestObservedPulse()
        {
            int oldest = 0;
            for (int index = 1; index < observedPulseCount; index++)
                if (observedPulses[index].StartedAt < observedPulses[oldest].StartedAt) oldest = index;
            return oldest;
        }

        private RecallFootprint EvacuationFootprintAt(WorldPoint point, float radius)
        {
            float height = UseSpaceFacilities ? spaceFacilityHeight : GroundHeight(point.X, point.Y) + .08f;
            return new RecallFootprint(new Vector3(point.X, height, point.Y), radius);
        }

        private void PublishObservedLens(RecallFootprint footprint, float strength, float now, float contraction)
        {
            float radius = footprint.Radius * Mathf.Clamp(recallDistortionRadius, 1f, 2.5f) * Mathf.Lerp(1f, .035f, contraction);
            var lens = new Lens(footprint.Center, radius, strength * Mathf.Clamp(recallDistortionStrength, 0, 1.5f),
                Mathf.Repeat(now * Mathf.Clamp(recallDistortionSpeed, 1f, 16f), ObservedWavePeriod), contraction);
            QuantumRecallDistortionRendererFeature.PublishObserved(targetCamera, this, lens);
        }

        private void ResetObservedQuantum()
        {
            observedPulseCount = observedFootprintCount = observedAfterimageCount = evacuatingFacilityCount = 0;
            observedFacilityWarp = default;
        }
    }
}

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
        private const float ObservedFootprintMatch = 20f;

        private struct ObservedCast
        {
            internal int Owner;
            internal WorldPoint Min, Max;
        }

        private struct ObservedPulse
        {
            internal RecallFootprint Footprint;
            internal float StartedAt;
            internal bool Arrival;
        }

        private readonly ObservedCast[] observedCasts = new ObservedCast[MaxObservedCasts];
        private readonly RecallFootprint[] observedFootprints = new RecallFootprint[MaxObservedCasts];
        private readonly ObservedPulse[] observedPulses = new ObservedPulse[MaxObservedCasts];
        private int observedFootprintCount, observedPulseCount;

        /// <summary>상대의 출발·도착 사건이면 연출을 예약하고 true를 반환한다.</summary>
        private bool TryStartObservedQuantum(in SimEvent data, float now)
        {
            // 서버는 이 사건을 시전자 본인에게 보내지 않는다.
            if (data.Kind != SimEventKind.QuantumDeparted && data.Kind != SimEventKind.QuantumArrived) return false;
            bool evacuation = data.Detail == (int)QuantumMotionKind.Evacuation;
            float radius = evacuation ? observedEvacuationRadius : observedRecallRadius;
            RecallFootprint footprint = evacuation ? EvacuationFootprintAt(data.Position, radius) : CreateRecallFootprint(data.Position, radius);
            if (data.Kind == SimEventKind.QuantumDeparted) footprint = NearestObservedFootprint(footprint);
            // 동시에 많은 사건이 오면 가장 오래된 연출부터 교체한다.
            int slot = observedPulseCount < observedPulses.Length ? observedPulseCount++ : OldestObservedPulse();
            observedPulses[slot] = new ObservedPulse { Footprint = footprint, StartedAt = now, Arrival = data.Kind == SimEventKind.QuantumArrived };
            return true;
        }

        private void PublishObservedQuantum(int owner, float now)
        {
            if (targetCamera == null) return;
            QuantumRecallDistortionRendererFeature.BeginObserved(targetCamera, this);
            observedFootprintCount = 0;
            CollectObservedCasts(owner);
            for (int index = 0; index < observedFootprintCount; index++)
                PublishObservedLens(observedFootprints[index], observedCastStrength, now, 0f);
            if (observation != null)
                foreach (BuildingView building in observation.Buildings)
                    if (building.Evacuating && building.OwnerId != owner)
                        PublishObservedLens(EvacuationFootprintAt(building.Position, observedEvacuationRadius), observedCastStrength, now, 0f);

            for (int index = observedPulseCount - 1; index >= 0; index--)
            {
                ref ObservedPulse pulse = ref observedPulses[index];
                float duration = Mathf.Max(.1f, pulse.Arrival ? recallArrivalDuration : recallCollapseDuration);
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
                observedFootprints[observedFootprintCount++] = CreateRecallFootprint((cast.Min + cast.Max) * .5f,
                    (cast.Max - cast.Min).Length() * .5f + unitFootprint + Mathf.Max(0, recallPadding));
            }
        }

        private RecallFootprint NearestObservedFootprint(RecallFootprint fallback)
        {
            RecallFootprint best = fallback;
            float bestDistance = ObservedFootprintMatch * ObservedFootprintMatch;
            for (int index = 0; index < observedFootprintCount; index++)
            {
                Vector3 offset = observedFootprints[index].Center - fallback.Center;
                float distance = offset.x * offset.x + offset.z * offset.z;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = observedFootprints[index];
            }
            return best;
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
                now * Mathf.Clamp(recallDistortionSpeed, 1f, 16f), contraction);
            QuantumRecallDistortionRendererFeature.PublishObserved(targetCamera, this, lens);
        }

        private void ResetObservedQuantum() => observedPulseCount = observedFootprintCount = 0;
    }
}

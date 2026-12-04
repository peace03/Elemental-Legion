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
    /// 출발 사건이 오면 서버가 함께 옮기는 병력(시전 표시 유닛·원시핵 수비대)과 시설의 마지막 모습을
    /// 자기 연출과 같은 변환으로 한 점에 빨아들이고, 도착 사건 직후 도착점에 한꺼번에 나타난 한 분대를 한 점에서 펼친다.
    /// 사건은 익명이므로 유닛은 소유자·분대·처음 나타난 시각으로만 고르며, 두 연출 모두 사건 이후에만 시작해 남은 시간을 드러내지 않는다.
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
        // 귀환 사건의 도착 좌표에는 첫 유닛이 정확히 놓이므로, 이 거리 안에 새로 나타난 유닛으로 분대를 고른다.
        private const float ObservedArrivalLock = 4f;
        // 고른 분대 가운데 도착점에서 이 거리 안, 같은 그리기 묶음에 처음 나타난 유닛만 펼친다.
        private const float ObservedArrivalReach = 30f;
        private const float ObservedArrivalWindow = .15f;
        // 스냅샷 보간 지연으로 떠난 유닛이 사건 뒤에도 잠시 그려진다. 이 시간이 지나도 보이면 떠나지 않은 유닛이다.
        private const float ObservedAfterimageGrace = .3f;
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
            internal int Owner;
            internal byte Squad;
            internal bool Arrival, Evacuation, Measured;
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
            observedPulses[slot] = new ObservedPulse
            {
                Footprint = footprint, EventAt = now, StartedAt = now, Owner = -1,
                Arrival = arrival, Evacuation = evacuation, Measured = !arrival,
            };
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
                if (!pulse.Measured) LockArrivalSquad(ref pulse, owner, now);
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
            // 서버는 원시핵 수비대만 함께 옮기므로 다른 분대는 잔상으로 남기지 않는다.
            CaptureUnitAfterimages(owner, footprint, castingOnly: false, now, pointScale);
        }

        /// <summary>
        /// 출발 사건과 같은 틱에 서버가 옮기는 유닛만 잔상으로 남긴다. 귀환은 시전 표시 유닛, 철수는 수비대 분대다.
        /// </summary>
        private void CaptureUnitAfterimages(int owner, RecallFootprint footprint, bool castingOnly, float now, float pointScale = RecallPointScale)
        {
            float reach = footprint.Radius * Mathf.Clamp(recallDistortionRadius, 1f, 2.5f);
            for (int index = 0; index < renderedUnitCount && observedAfterimageCount < observedAfterimages.Length; index++)
            {
                ref DisplayUnit item = ref displayUnits[index];
                if (item.Unit.OwnerId != owner || item.Unit.Ghost || item.Unit.IsReinforcing ||
                    (castingOnly ? !item.Unit.QuantumCasting : item.Unit.SquadId != EvacuationGuardSquad)) continue;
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
        /// 도착 사건 직후 도착점에 새로 나타난 상대 유닛 하나로 펼칠 분대(소유자·분대 번호)를 정한다.
        /// 유닛 루프보다 먼저 정해야 같은 묶음의 앞쪽 유닛이 한 프레임 원래 크기로 보이지 않는다.
        /// </summary>
        private void LockArrivalSquad(ref ObservedPulse pulse, int owner, float now)
        {
            if (!pulse.Arrival) return;
            float lockReach = pulse.Evacuation ? pulse.Footprint.Radius * Mathf.Clamp(recallDistortionRadius, 1f, 2.5f) : ObservedArrivalLock;
            float best = lockReach * lockReach;
            for (int index = 0; index < renderedUnitCount; index++)
            {
                ref DisplayUnit item = ref displayUnits[index];
                NetworkUnit unit = item.Unit;
                // 이미 그리던 유닛(움직임 기록이 있는 유닛)은 제외한다.
                if (unit.OwnerId == owner || unit.Ghost || unit.IsReinforcing ||
                    motions.TryGetValue(unit.Id, out MotionState motion) && motion.HasPosition ||
                    (pulse.Evacuation ? unit.SquadId != EvacuationGuardSquad : unit.SquadId < 1 || unit.SquadId > 3)) continue;
                float distance = ArrivalDistanceSquared(pulse, item.Position);
                if (distance > best) continue;
                best = distance;
                pulse.Owner = unit.OwnerId;
                pulse.Squad = unit.SquadId;
            }
            if (pulse.Owner < 0) return;
            pulse.Measured = true;
            pulse.StartedAt = now;
        }

        private static float ArrivalDistanceSquared(in ObservedPulse pulse, WorldPoint position) =>
            (position - new WorldPoint(pulse.Footprint.Center.x, pulse.Footprint.Center.z)).LengthSquared();

        /// <summary>
        /// 도착 사건 직후 같은 묶음으로 처음 나타난, 고른 분대의 유닛만 한 점에서 펼친다.
        /// 출발한 유닛이 아직 그려지는 동안은 원래 모습 그대로 두고, 사라진 뒤 잔상으로 이어 수축한다.
        /// </summary>
        private QuantumTransform ObservedUnitWarp(in NetworkUnit unit, WorldPoint position, int owner, float now, float firstSeenAt)
        {
            if (unit.OwnerId == owner || unit.Ghost || observedAfterimageCount + observedPulseCount == 0) return default;
            for (int index = 0; index < observedAfterimageCount; index++)
            {
                ref ObservedAfterimage image = ref observedAfterimages[index];
                if (image.IsBuilding || image.Unit.Id != unit.Id || image.Unit.OwnerId != unit.OwnerId) continue;
                image.Seen = true;
                break;
            }
            for (int index = 0; index < observedPulseCount; index++)
            {
                ref ObservedPulse pulse = ref observedPulses[index];
                if (!pulse.Arrival || pulse.Owner != unit.OwnerId || pulse.Squad != unit.SquadId ||
                    Mathf.Abs(firstSeenAt - pulse.StartedAt) > ObservedArrivalWindow ||
                    ArrivalDistanceSquared(pulse, position) > ObservedArrivalReach * ObservedArrivalReach) continue;
                float progress = Mathf.Clamp01((now - pulse.StartedAt) / Mathf.Max(.1f, recallArrivalDuration));
                float contraction = 1f - Mathf.SmoothStep(0f, 1f, progress);
                return contraction > 0 ? new QuantumTransform(pulse.Footprint.Center, pulse.Footprint.Center, contraction) : default;
            }
            return default;
        }

        /// <summary>죽은 유닛의 잔상은 즉시 지운다. 출발과 같은 틱에 죽은 유닛이 빨려 드는 것처럼 보이지 않게 한다.</summary>
        private void DropObservedAfterimage(int unit)
        {
            for (int index = observedAfterimageCount - 1; index >= 0; index--)
                if (!observedAfterimages[index].IsBuilding && observedAfterimages[index].Unit.Id == unit)
                    observedAfterimages[index] = observedAfterimages[--observedAfterimageCount];
        }

        private void RenderObservedUnitAfterimages(float now)
        {
            for (int index = observedAfterimageCount - 1; index >= 0; index--)
            {
                ObservedAfterimage image = observedAfterimages[index];
                float progress = ObservedDepartureProgress(image, now);
                // 수축이 끝났거나, 보간 지연이 지나도 계속 보이는 유닛(실제로 떠나지 않음)은 즉시 정리한다.
                bool stayed = !image.IsBuilding && image.Seen && now - image.StartedAt > ObservedAfterimageGrace;
                if (progress >= 1f || stayed)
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
            for (int index = observedAfterimageCount - 1; index >= 0; index--)
            {
                ObservedAfterimage image = observedAfterimages[index];
                if (!image.IsBuilding) continue;
                if (StillObserved(image.Building.Id))
                {
                    // 시설은 지연 없이 관측되므로 출발 뒤에도 보이면 옮겨지지 않은 시설이다.
                    observedAfterimages[index] = observedAfterimages[--observedAfterimageCount];
                    continue;
                }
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

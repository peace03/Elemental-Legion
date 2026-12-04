using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;
using Lens = ElementalLegion.Client.Legion.QuantumRecallDistortionRendererFeature.Lens;
using WorldPoint = System.Numerics.Vector2;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        [Header("양자 이동·철수 연출")]
        [UnityEngine.Serialization.FormerlySerializedAs("squadRingRadius")]
        [SerializeField, Range(.5f, 8f), Tooltip("양자 이동과 철수에서 유지할 굴절의 최소 반경(m)입니다.")]
        private float recallMinimumRadius = 3f;
        [UnityEngine.Serialization.FormerlySerializedAs("recallOrbitPadding")]
        [SerializeField, Min(0), Tooltip("분대나 기지의 바깥으로 굴절에 포함할 여유(m)입니다.")]
        private float recallPadding = 1f;
        [SerializeField, Range(.15f, 2f), Tooltip("시전 끝에 굴절과 이동할 대상이 한 점으로 모이는 시간(초)입니다.")]
        private float recallCollapseDuration = .95f;
        [SerializeField, Range(.1f, 3f), Tooltip("도착 위치에서 한 점을 중심으로 대상이 펼쳐지는 시간(초)입니다.")]
        private float recallArrivalDuration = .8f;
        [SerializeField, Range(1f, 2.5f), Tooltip("분대나 기지 반경을 기준으로 주위 배경까지 굴절이 닿는 범위입니다.")]
        private float recallDistortionRadius = 1.8f;
        [SerializeField, Range(0, 1.5f), Tooltip("양자 이동과 철수의 화면 일렁임 강도입니다. 0이면 화면 일렁임을 끕니다.")]
        private float recallDistortionStrength = .92f;
        [SerializeField, Range(1f, 16f), Tooltip("굴절의 물결이 움직이는 속도입니다.")]
        private float recallDistortionSpeed = 8f;

        private const float RecallPointScale = .025f;
        private int recallPlayer = -1, recallTicksPerSecond;
        private long recallTick = -1, recallEnd, recallReady, recallCastTicks, recallArrivalTick;
        private byte recallSquad, recallArrivingSquad;
        private float recallObservationTime, recallCompletedAt, recallArrivalStartedAt;
        private bool recallArrivalMeasured;
        private RecallFootprint recallSource, recallTarget;
        private Vector3 recallArrivalAnchor;

        /// <summary>양자 연출로 그리는 위치·각도·크기만 변환한다. 기본값은 원래 그림에 그대로 적용할 수 있다.</summary>
        private readonly struct QuantumTransform
        {
            private readonly Matrix4x4 matrix;
            private readonly Quaternion rotation;
            internal readonly float Scale;
            internal bool Active => Scale > 0;

            internal QuantumTransform(Vector3 input, Vector3 center, float contraction, float pointScale = RecallPointScale)
            {
                Scale = Mathf.Lerp(1f, pointScale, contraction);
                rotation = Quaternion.AngleAxis(35f * contraction, Vector3.up);
                matrix = Matrix4x4.TRS(center, rotation, Vector3.one * Scale)
                    * Matrix4x4.Translate(-input);
            }

            internal Vector3 TransformPoint(Vector3 point) => Active ? matrix.MultiplyPoint3x4(point) : point;
            internal Matrix4x4 TransformPose(Matrix4x4 pose) => Active ? matrix * pose : pose;
            internal Quaternion TransformRotation(Quaternion facing) => Active ? rotation * facing : facing;
            internal float TransformSize(float size) => Active ? size * Scale : size;
        }

        private readonly struct QuantumPull
        {
            internal readonly byte Squad;
            internal readonly QuantumTransform Units, Facilities, Guards;

            internal QuantumPull(byte squad, QuantumTransform units, QuantumTransform facilities = default, QuantumTransform guards = default)
            {
                Squad = squad;
                Units = units;
                Facilities = facilities;
                Guards = guards;
            }

            internal bool Affects(in NetworkUnit unit, int owner) => unit.OwnerId == owner && !unit.Ghost && !unit.IsReinforcing &&
                (unit.SquadId == EvacuationGuardSquad ? Guards.Active : unit.SquadId == Squad && Units.Active);

            internal QuantumTransform UnitWarp(in NetworkUnit unit) => unit.SquadId == EvacuationGuardSquad ? Guards : Units;
        }

        private readonly struct RecallFootprint
        {
            internal readonly Vector3 Center;
            internal readonly float Radius;

            internal RecallFootprint(Vector3 center, float radius) { Center = center; Radius = radius; }
        }

        private void InitializeQuantumRecall(GameRules rules)
        {
            recallTicksPerSecond = rules.TickRate;
            recallCastTicks = rules.RecallCastTicks;
            evacuationCastTicks = rules.EvacuationCastTicks;
            evacuationGuardRadius = rules.GarrisonRadius;
        }

        internal static bool IsRecallSuccess(long previousTick, byte previousSquad, long end, long previousReady, long tick, byte squad, long ready) =>
            previousSquad > 0 && squad == 0 && tick > previousTick && tick >= end && ready > tick && ready > previousReady;

        private void ObserveQuantumMotion(GameplayFrame frame)
        {
            if (frame == null || !frame.SpatialReady || frame.PlayerId < 0)
            {
                ResetQuantumMotion();
                return;
            }

            if (frame.PlayerId != recallPlayer || frame.Tick < recallTick) ResetQuantumMotion();
            float now = Now;
            ObserveQuantumEvacuation(frame, now);
            if (IsRecallSuccess(recallTick, recallSquad, recallEnd, recallReady, frame.Tick, frame.RecallSquad, frame.RecallReadyTick))
            {
                recallArrivingSquad = recallSquad;
                recallArrivalTick = recallEnd;
                WorldPoint anchor = frame.Squads[recallArrivingSquad - 1].Position;
                recallArrivalAnchor = CreateRecallFootprint(anchor, recallMinimumRadius).Center;
                recallArrivalMeasured = false;
                recallCompletedAt = now;
            }
            else if (recallSquad > 0 && frame.RecallSquad == 0)
                QuantumRecallDistortionRendererFeature.Clear(targetCamera, this);

            if (frame.RecallSquad > 0 && frame.RecallSquad <= frame.Squads.Length &&
                (recallSquad != frame.RecallSquad || recallEnd != frame.RecallEndTick))
                recallSource = CreateRecallFootprint(frame.Squads[frame.RecallSquad - 1].Position, recallMinimumRadius);

            if (frame.Tick != recallTick) recallObservationTime = now;
            recallPlayer = frame.PlayerId;
            recallTick = frame.Tick;
            recallSquad = frame.RecallSquad <= frame.Squads.Length ? frame.RecallSquad : (byte)0;
            recallEnd = frame.RecallEndTick;
            recallReady = frame.RecallReadyTick;
        }

        private void ResetQuantumMotion()
        {
            recallTick = -1;
            recallPlayer = -1;
            recallSquad = recallArrivingSquad = 0;
            recallEnd = recallReady = 0;
            ResetQuantumEvacuation();
            ResetObservedQuantum();
            QuantumRecallDistortionRendererFeature.Clear(targetCamera, this);
        }

        private QuantumPull PrepareQuantumMotion(int owner, long unitTick, float now)
        {
            if (targetCamera == null || recallPlayer != owner) return default;
            // 출발을 시전 중인 쪽이 렌즈를 마지막에 등록하고, 두 연출의 모델 변환은 함께 유지한다.
            QuantumPull evacuation = evacuationEnd == 0 && evacuationArriving ? PrepareQuantumEvacuation(owner, unitTick, now) : default;
            QuantumPull recall = recallSquad > 0 && recallCastTicks > 0 ? PrepareRecallCast(owner, unitTick, now) :
                recallArrivingSquad > 0 ? PrepareRecallArrival(owner, unitTick, now) : default;
            if (evacuationEnd > 0) evacuation = PrepareQuantumEvacuation(owner, unitTick, now);
            return new QuantumPull(recall.Squad, recall.Units, evacuation.Facilities, evacuation.Guards);
        }

        private QuantumPull PrepareRecallCast(int owner, long unitTick, float now)
        {
            // 시전 중 먼저 도착한 유닛 스냅샷이 출발점 굴절을 본진으로 옮기는 것을 막는다.
            bool unitsMayHaveMoved = unitTick >= recallEnd;
            Vector3 input = recallSource.Center;
            if (TryMeasureRecallFootprint(recallSquad, owner, useLatestPositions: false, out RecallFootprint footprint))
            {
                input = footprint.Center;
                if (!unitsMayHaveMoved) recallSource = footprint;
            }

            var (elapsed, contraction) = QuantumCastProgress(recallEnd, recallCastTicks, unitTick, now);
            PublishQuantumLens(recallSource, QuantumCastStrength(elapsed, contraction), elapsed, contraction);
            return contraction > 0 ? new QuantumPull(recallSquad, new QuantumTransform(input, recallSource.Center, contraction)) : default;
        }

        private QuantumPull PrepareRecallArrival(int owner, long unitTick, float now)
        {
            float duration = Mathf.Max(.1f, recallArrivalDuration);
            if (!recallArrivalMeasured)
            {
                if (unitTick >= recallArrivalTick &&
                    TryMeasureRecallFootprint(recallArrivingSquad, owner, useLatestPositions: true, out RecallFootprint footprint))
                {
                    recallTarget = footprint;
                    recallArrivalStartedAt = now;
                    recallArrivalMeasured = true;
                }
                else if (now - recallCompletedAt < duration)
                {
                    // 이전 위치의 병력이 다시 커지지 않도록 새 스냅샷까지 출발점의 작은 형태를 유지한다.
                    PublishQuantumLens(recallSource, .6f, now - recallCompletedAt, 1f);
                    return new QuantumPull(recallArrivingSquad, new QuantumTransform(recallSource.Center, recallSource.Center, 1f));
                }
            }

            float elapsed = now - recallArrivalStartedAt;
            if (!recallArrivalMeasured || elapsed >= duration)
            {
                recallArrivingSquad = 0;
                QuantumRecallDistortionRendererFeature.Clear(targetCamera, this);
                return default;
            }

            float progress = Mathf.Clamp01(elapsed / duration);
            float contraction = 1f - Mathf.SmoothStep(0f, 1f, progress);
            // 실제 합류 지점에서 먼저 나타난 뒤 본진 주변의 분대 대형으로 펼쳐진다.
            Vector3 center = Vector3.Lerp(recallTarget.Center, recallArrivalAnchor, contraction);
            PublishQuantumLens(new RecallFootprint(center, recallTarget.Radius), .8f * (1f - progress), elapsed, contraction);
            return new QuantumPull(recallArrivingSquad, new QuantumTransform(recallTarget.Center, center, contraction));
        }

        private (float Elapsed, float Contraction) QuantumCastProgress(long end, long castTicks, long unitTick, float now)
        {
            float tickRate = Mathf.Max(1f, recallTicksPerSecond);
            float estimate = Mathf.Clamp01((now - recallObservationTime) * tickRate);
            float remaining = Mathf.Max(0, end - System.Math.Max(recallTick, unitTick) - estimate) / tickRate;
            float elapsed = Mathf.Max(0, castTicks / tickRate - remaining);
            float contraction = Mathf.SmoothStep(0f, 1f, 1f - remaining / Mathf.Max(.15f, recallCollapseDuration));
            return (elapsed, contraction);
        }

        private static float QuantumCastStrength(float elapsed, float contraction) =>
            Mathf.SmoothStep(0f, 1f, elapsed / .22f) * Mathf.Lerp(.86f, 1f, contraction);

        private void PublishQuantumLens(RecallFootprint footprint, float strength, float elapsed, float contraction, float pointScale = .035f)
        {
            float radius = footprint.Radius * Mathf.Clamp(recallDistortionRadius, 1f, 2.5f)
                * Mathf.Lerp(1f, pointScale, contraction);
            var lens = new Lens(footprint.Center, radius, strength * Mathf.Clamp(recallDistortionStrength, 0, 1.5f),
                elapsed * Mathf.Clamp(recallDistortionSpeed, 1f, 16f), contraction);
            QuantumRecallDistortionRendererFeature.Publish(targetCamera, this, lens);
        }

        private bool TryMeasureRecallFootprint(byte squad, int owner, bool useLatestPositions, out RecallFootprint footprint)
        {
            WorldPoint min = new WorldPoint(float.PositiveInfinity), max = new WorldPoint(float.NegativeInfinity);
            bool found = false;
            for (int i = 0; i < renderedUnitCount; i++)
            {
                ref DisplayUnit unit = ref displayUnits[i];
                if (unit.Unit.OwnerId != owner || unit.Unit.SquadId != squad || unit.Unit.Ghost || unit.Unit.IsReinforcing)
                    continue;
                WorldPoint position = useLatestPositions ? unit.Unit.Position : unit.Position;
                min = WorldPoint.Min(min, position);
                max = WorldPoint.Max(max, position);
                found = true;
            }

            footprint = found ? CreateRecallFootprint((min + max) * .5f,
                (max - min).Length() * .5f + unitFootprint + Mathf.Max(0, recallPadding)) : default;
            return found;
        }

        private RecallFootprint CreateRecallFootprint(WorldPoint point, float radius)
        {
            float ground = GroundHeight(point.X, point.Y);
            return new RecallFootprint(new Vector3(point.X, ground + bodyHeight, point.Y),
                Mathf.Max(Mathf.Clamp(recallMinimumRadius, .5f, 8f), radius));
        }
    }
}

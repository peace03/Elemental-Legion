using System.Collections.Generic;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        private struct MotionState
        {
            internal Vector3 Position, Velocity;
            internal Vector3 TrailLag; // 이동 반대 방향으로 늦게 따라오는 수평 관성 오프셋(m)
            internal Vector3 AttackDirection, HitDirection, ActionDirection;
            internal ObservedEntityId AttackTarget, HitSource;
            internal float LastTime, AttackAt, HitAt, ConversionAt, FacingYaw;
            internal float ActionTrailAt;
            // 체력 고스트: 방금 깎인 체력을 잠깐 남겼다가 천천히 줄인다(최대 체력 비율).
            internal float HealthShown, HealthTrail, HealthTrailHoldUntil;
            internal float FirstSeenAt; // 처음 그린 시각. 상대 양자 도착으로 새로 나타난 유닛을 고른다.
            internal long ShieldSnapshotTick;
            internal uint ActionMovementRevision;
            internal int Seen;
            internal byte ActionMovement;
            internal bool HasPosition, ShieldPresent, PreviousShield;
        }

        private const float FacingMovementSpeed = .05f / .18f;
        [SerializeField, Min(1), Tooltip("전장 원소 몸체가 이동 방향을 따라 도는 최대 속도(도/초)입니다.")]
        private float facingTurnDegreesPerSecond = 360;
        [SerializeField, Range(0, 1.5f), Tooltip("공격과 피격 때 원소 재질별 몸체 변형을 더하는 강도입니다.")]
        private float actionBodyDeformation = 1;
        [Header("바람 상단 관성")]
        [SerializeField, Range(0, 3), Tooltip("바람 원소가 움직인 거리에 대해 윗부분이 뒤로 밀리는 비율입니다. 0이면 끕니다.")]
        private float windLagResponse = 1;
        [SerializeField, Range(.5f, 20), Tooltip("뒤처진 바람 윗부분이 제자리로 돌아오는 속도(1/초)입니다.")]
        private float windLagRecovery = 5;
        [SerializeField, Range(0, 1.5f), Tooltip("바람 윗부분이 뒤처지는 최대 거리(m)입니다. 순수 표현이며 게임 판정에는 쓰지 않습니다.")]
        private float windMaxLag = .5f;
        [Header("체력 고스트")]
        [SerializeField, Range(0, 2), Tooltip("체력이 깎인 뒤 고스트 구간이 줄기 시작할 때까지 머무는 시간(초)입니다.")]
        private float healthTrailHoldSeconds = .35f;
        [SerializeField, Range(.05f, 5), Tooltip("고스트 구간이 줄어드는 속도(최대 체력 비율/초)입니다.")]
        private float healthTrailDrainPerSecond = .6f;
        private readonly Dictionary<int, MotionState> motions = new Dictionary<int, MotionState>(Protocol.MaxUnits * 2);
        private readonly List<int> unseenMotion = new List<int>(Protocol.MaxUnits);
        private int motionVersion;

        private void ConfigureParticleSheet(ParticleSystem system,ElementArtProfile profile,bool enabled)
        {
            var sheet=system.textureSheetAnimation;sheet.enabled=enabled;
            if(!enabled)return;
            sheet.numTilesX=Mathf.Clamp(profile.ParticleColumns,1,16);
            sheet.numTilesY=Mathf.Clamp(profile.ParticleRows,1,16);
            sheet.animation=ParticleSystemAnimationType.WholeSheet;
            sheet.cycleCount=1;
            sheet.frameOverTime=new ParticleSystem.MinMaxCurve(1,particleFrames);
        }

        /// <param name="health">최대 체력 대비 현재 체력(0~1)이다. 고스트 체력 구간 계산에 쓴다.</param>
        private MotionState TrackMotion(NetworkUnit unit, Vector3 position, float seconds, long snapshotTick, float health)
        {
            int id = unit.Id;
            motions.TryGetValue(id, out MotionState state);
            float elapsed = seconds - state.LastTime;
            float spin = profiles[unit.Element].SpinSpeed;
            if (!state.HasPosition || state.ShieldSnapshotTick != snapshotTick)
            {
                state.PreviousShield = state.HasPosition && state.ShieldPresent;
                state.ShieldPresent = unit.Shield > 0;
                state.ShieldSnapshotTick = snapshotTick;
            }
            if (!state.HasPosition)
            {
                state.FacingYaw = Mathf.Repeat(id * 137.508f + seconds * spin, 360);
                state.FirstSeenAt = seconds;
            }
            health = Mathf.Clamp01(health);
            if (!state.HasPosition) state.HealthShown = state.HealthTrail = health;
            else
            {
                // 고스트가 없던 상태에서 깎이면 고스트를 잠깐 붙잡는다. 이미 줄고 있는 고스트는 연속 피해(화상 등)에도
                // 다시 붙잡지 않아 계속 따라 내려간다. 회복하면 고스트를 바로 체력에 맞춘다.
                if (health < state.HealthShown && state.HealthTrail <= state.HealthShown)
                    state.HealthTrailHoldUntil = seconds + healthTrailHoldSeconds;
                if (health >= state.HealthTrail) state.HealthTrail = health;
                else if (seconds >= state.HealthTrailHoldUntil)
                    state.HealthTrail = Mathf.Max(health, state.HealthTrail - healthTrailDrainPerSecond * Mathf.Max(0, elapsed));
                state.HealthShown = health;
            }
            if (state.HasPosition && elapsed > .0001f)
            {
                Vector3 velocity = (position - state.Position) / elapsed;
                velocity.y = 0;
                state.Velocity = Vector3.Lerp(state.Velocity, Vector3.ClampMagnitude(velocity, 12), 1 - Mathf.Exp(-elapsed * 14));
                state.FacingYaw = AdvanceFacingYaw(state.FacingYaw, state.Velocity, spin, elapsed, facingTurnDegreesPerSecond);
                Vector3 delta = position - state.Position;
                delta.y = 0;
                state.TrailLag = Vector3.ClampMagnitude(state.TrailLag - delta * windLagResponse, windMaxLag) *
                    Mathf.Exp(-elapsed * windLagRecovery);
            }
            state.Position = position;
            state.LastTime = seconds;
            state.Seen = motionVersion;
            state.HasPosition = true;
            motions[id] = state;
            return state;
        }

        internal static float AdvanceFacingYaw(float current, Vector3 velocity, float idleSpin, float elapsed, float turnRate)
        {
            if (velocity.sqrMagnitude <= FacingMovementSpeed * FacingMovementSpeed)
                return Mathf.Repeat(current + idleSpin * elapsed, 360);
            float target = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;
            return Mathf.Repeat(Mathf.MoveTowardsAngle(current, target, Mathf.Max(1, turnRate) * elapsed), 360);
        }

        private void CullMotion()
        {
            unseenMotion.Clear();
            foreach (var pair in motions) if (pair.Value.Seen != motionVersion) unseenMotion.Add(pair.Key);
            foreach (int id in unseenMotion) motions.Remove(id);
        }

        private void ReactBody(SimEvent data, bool deferPrimaryHit)
        {
            if (data.Kind == SimEventKind.Death && data.EntityKind == ObservedEntityKind.Unit)
            {
                motions.Remove(data.EntityId);
                DropObservedAfterimage(data.EntityId);
                return;
            }

            bool attack = data.Kind == SimEventKind.Attack;
            bool healthHit = (attack && !deferPrimaryHit || data.Kind == SimEventKind.Impact) && data.Amount > 0;
            Vector3 direction = Vector3.zero;
            if ((attack || healthHit) && data.HasSourcePosition && data.SourceId > 0 &&
                (data.TargetId > 0 || data.EntityId > 0))
            {
                var offset = data.Position - data.SourcePosition;
                direction = new Vector3(offset.X, 0, offset.Y).normalized;
            }

            if (attack && data.SourceKind == ObservedEntityKind.Unit && data.SourceId > 0)
            {
                motions.TryGetValue(data.SourceId, out MotionState source);
                source.AttackAt = Now;
                source.AttackDirection = direction;
                source.AttackTarget = ActionTarget(data);
                motions[data.SourceId] = source;
            }

            bool converted = data.Kind == SimEventKind.Converted;
            if (data.EntityKind != ObservedEntityKind.Unit || data.EntityId <= 0 || (!healthHit && !converted)) return;
            if (converted)
            {
                motions.TryGetValue(data.EntityId, out MotionState target);
                target.ConversionAt = Now;
                motions[data.EntityId] = target;
            }
            else MarkBodyHit(data.EntityId, Now, direction, new ObservedEntityId(data.SourceKind, data.SourceId));
        }

        private void MarkBodyHit(int id, float at, Vector3 direction, ObservedEntityId source)
        {
            motions.TryGetValue(id, out MotionState target);
            target.HitAt = at;
            target.HitDirection = direction;
            target.HitSource = source;
            motions[id] = target;
        }

        private static float Pulse(float seconds, float at, float duration)
        {
            float phase = (seconds - at) / Mathf.Max(.05f, duration);
            return at > 0 && phase >= 0 && phase < 1 ? Mathf.Sin(phase * Mathf.PI) : 0;
        }

        private Matrix4x4 BodyPose(int element, int identity, Vector3 position, Vector3 velocity, float seconds,
            float footprint, float attack = 0, float hit = 0, float conversion = 0, Quaternion? terrainTilt = null)
        {
            float movement = Mathf.Clamp01(velocity.magnitude * .18f);
            float yaw = identity * 137.508f + seconds * profiles[element].SpinSpeed;
            if (movement > .05f)
                yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg, Mathf.SmoothStep(0,1,movement*2));
            return BodyPoseFacing(element, identity, position, movement, seconds, yaw, footprint, attack, hit, conversion, terrainTilt);
        }

        private Matrix4x4 RuntimeBodyPose(int element, int identity, Vector3 position, MotionState motion, float seconds,
            float footprint, float attack = 0, float hit = 0, float conversion = 0, Quaternion? terrainTilt = null)
        {
            float movement = Mathf.Clamp01(motion.Velocity.magnitude * .18f);
            float yaw = motion.HasPosition ? motion.FacingYaw : identity * 137.508f + seconds * profiles[element].SpinSpeed;
            if (attack > 0 && motion.AttackDirection != Vector3.zero && CanDrawActionEntity(motion.AttackTarget))
                yaw = ActionYaw(yaw, motion.AttackDirection, attack * .85f);
            if (hit > 0 && motion.HitDirection != Vector3.zero && CanDrawActionEntity(motion.HitSource))
                yaw = ActionYaw(yaw, motion.HitDirection, hit * .65f);
            return BodyPoseFacing(element, identity, position, movement, seconds, yaw, footprint, attack, hit, conversion, terrainTilt);
        }

        private static float ActionYaw(float yaw, Vector3 direction, float weight) =>
            Mathf.LerpAngle(yaw, Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, weight);

        private Matrix4x4 BodyPoseFacing(int element, int identity, Vector3 position, float movement, float seconds, float yaw,
            float footprint, float attack, float hit, float conversion, Quaternion? terrainTilt)
        {
            var profile = profiles[element];
            float phase = identity * 2.399963f + profile.Style * .37f;
            float breath = Mathf.Sin(seconds * profile.MotionFrequency + phase);
            float height = 1 + breath * profile.PulseAmplitude + attack * profile.AttackRecoil - hit * .22f + conversion * .24f;
            height += movement * (profile.Style == 1 || profile.Style == 2 ? .18f : .06f);
            // 정지 상태의 기본 배율은 가로·세로·깊이에 똑같이 쓴다. 가로만 유닛 자리에 맞춰 줄이고 세로를 그대로 두면
            // 메시 비율이 깨져 몸체가 가늘고 길게 눌린다. 이동·공격·피격의 늘고 줄어드는 변형만 축마다 따로 준다.
            float scale = Mathf.Min(bodySize * profile.Size, footprint / bodyRadii[element]);
            float stretch=1+movement*Mathf.Clamp(profile.MovementStretch,0,1.6f);
            float width = Mathf.Min(scale * (1 - attack * .18f - movement * .08f), footprint / (bodyRadii[element]*stretch));
            float recoil = attack * .08f - hit * .05f;
            float depth = width * stretch;
            if (attack > 0 || hit > 0)
            {
                Vector3 deformation = ActionDeformation(profile.Style, attack, hit) * actionBodyDeformation;
                height = Mathf.Max(.5f, height + deformation.y);
                width *= Mathf.Max(.55f, 1 + deformation.x);
                depth *= Mathf.Max(.55f, 1 + deformation.z);
                // 가로와 깊이 중 큰 값에 반경 제한을 적용해 피격 중에도 인접 병력의 자리를 덮지 않는다.
                float fit = Mathf.Min(1, footprint / (bodyRadii[element] * Mathf.Max(width, depth)));
                width *= fit;
                depth *= fit;
            }
            var rotation = Quaternion.Euler(0, yaw, 0);
            var size = new Vector3(width, scale * height, depth);
            if (terrainTilt.HasValue)
            {
                var pose = Matrix4x4.TRS(position, terrainTilt.Value * rotation, size);
                float lift = float.NegativeInfinity;
                foreach (Vector3 support in bodySupports[element])
                {
                    Vector3 p = pose.MultiplyPoint3x4(support);
                    float ground = SamplePreviewGround(Mathf.Clamp(p.x, previewGroundBounds.xMin, previewGroundBounds.xMax),
                        Mathf.Clamp(p.z, previewGroundBounds.yMin, previewGroundBounds.yMax));
                    lift = Mathf.Max(lift, ground - p.y);
                }
                pose.m13 += lift + recoil;
                return pose;
            }
            position.y += profile.HoverAmplitude * breath + recoil;
            return Matrix4x4.TRS(position, rotation, size);
        }

        private static Vector3 ActionDeformation(int style, float attack, float hit)
        {
            // 같은 타격에도 액체는 옆으로 밀리고, 고체는 형태를 거의 유지하는 식으로 차이를 준다.
            switch (style)
            {
                case 0: return new Vector3(.31f * hit, -.14f * hit, .34f * attack - .30f * hit); // 물
                case 1: return new Vector3(.29f * hit, .60f * attack - .10f * hit, .24f * attack); // 불
                case 2: return new Vector3(.20f * hit, -.10f * attack, .38f * attack - .18f * hit); // 바람
                case 3: return new Vector3(.34f * hit, -.18f * attack - .12f * hit, .23f * attack - .25f * hit); // 연기
                case 4: return new Vector3(.04f * hit, .11f * hit, .13f * attack); // 얼음
                case 5: return new Vector3(.07f * attack, -.32f * attack + .10f * hit, .18f * attack); // 흙
                case 6: return new Vector3(-.22f * hit, .16f * attack, .38f * attack - .24f * hit); // 번개
                case 7: return new Vector3(-.18f * attack, .17f * hit, .41f * attack); // 빛
                case 8: return new Vector3(.07f * hit, .15f * attack + .16f * hit, .09f * attack); // 결정
                case 9: return new Vector3(-.13f * hit, -.09f * hit, .18f * attack); // 붕괴
                case 10: return new Vector3(-.19f * hit, -.16f * hit, .29f * attack - .23f * hit); // 암흑 물질
                case 11: return new Vector3(.32f * hit - .17f * attack, -.18f * attack, .24f * hit); // 중력
                case 12: return new Vector3(.20f * attack, .16f * hit, .13f * attack - .10f * hit); // 자기장
                case 13: return new Vector3(-.21f * hit, .20f * attack - .08f * hit, .15f * attack); // 생명
                default: return Vector3.zero;
            }
        }

        private void BodyParticle(int style, int index, float seconds, float phase, float angle,
            out Vector3 offset, out float size)
        {
            float radius = .32f;
            size = .12f;
            float height = Mathf.Sin(angle * 1.7f) * .2f;
            switch (style)
            {
                case 0:
                    // 물구슬을 비스듬히 도는 물방울 고리. 방울마다 다른 위상으로 반짝이며 잠깐 부푼다.
                    radius = .44f + phase * .08f;
                    float twinkle = Mathf.Max(0, Mathf.Sin(seconds * 5.3f + index * 2.4f));
                    size = .055f + .035f * (1 - phase) + .05f * twinkle * twinkle * twinkle;
                    height = Mathf.Sin(angle) * .17f + Mathf.Sin(index * GoldenAngle) * .05f;
                    break;
                case 1: radius = .08f + phase * .14f; size = .62f * (1 - phase) + .24f; height = -.32f + phase * .95f; break;
                case 2:
                    // 3D 회오리 깔때기 바깥을 반시계로 감아 오르는 미세 공기 티끌.
                    radius = .28f + phase * .3f; angle += phase * Mathf.PI * 2;
                    size = .03f + .025f * Mathf.Sin(phase * Mathf.PI); height = -.38f + phase * .82f; break;
                case 3: radius = .1f+Mathf.Sin(phase*Mathf.PI)*.15f; size=.65f+Mathf.Sin(phase*Mathf.PI)*.1f; height=Mathf.Sin(angle*1.7f)*.22f+phase*.1f; break;
                case 4: radius = .42f; size = .1f + .06f * Mathf.Sin(phase * Mathf.PI); height = Mathf.Sin(angle * 2) * .3f; break;
                case 5: radius = .46f; size = .08f; height = -.4f + phase * .35f; break;
                case 6: radius = .24f + .18f * Mathf.Sin(Mathf.Floor(seconds * 13) + index); size = .08f + .08f * (1 - phase); height = Mathf.Sin(angle * 3 + seconds * 17) * .45f; break;
                case 7: radius = index<2?0:.08f+phase*.22f; size = index<2?.3f:.055f; height = index<2?0:Mathf.Sin(angle)*.2f; break;
                case 8: radius = .4f; size = .1f; height = Mathf.Sin(angle + seconds) * .45f; break;
                case 9:
                    // 파쇄암 틈에서 부드럽게 흩어지는 미세 방사능 먼지와 광점.
                    radius = .24f + phase * .32f; size = .025f + .05f * Mathf.Sin(phase * Mathf.PI);
                    height = Mathf.Sin(index * GoldenAngle) * .22f + phase * .2f; break;
                case 10: radius = .18f + phase * .32f; angle -= seconds * 3; size = .018f+.04f*(1-phase); height = Mathf.Sin(angle)*.08f; break;
                case 11: radius = index==0?0:.15f+(1-phase)*.3f; size=index==0?.14f:.012f+.025f*(1-phase); height=index==0?0:Mathf.Sin(angle*1.7f)*.24f; break;
                case 12:
                    offset = new Vector3(Mathf.Sin(angle) * .45f, Mathf.Sin(angle * 2) * .3f, Mathf.Cos(angle) * .2f);
                    return;
                case 13:
                    // 꽃 위에서 천천히 피어오르는 황금 꽃가루·포자.
                    angle -= seconds * 1.1f; radius = .07f + phase * .24f + .05f * Mathf.Sin(index * GoldenAngle);
                    size = .028f + .05f * Mathf.Sin(phase * Mathf.PI); height = .08f + phase * .68f; break;
            }
            offset = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
        }
    }
}

using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    /// <summary>
    /// 대장(분대 중심점)과 전향 가능 원소의 표시다. 서버가 보낸 대장·전향 가능 플래그만 그리며 판정은 하지 않는다.
    /// 대장은 몸체를 키우고 바닥 외곽 링과 머리 위 후광 링을 소유 색으로 그린다.
    /// 전향 가능 원소는 깜박이며 접촉 반경을 중립 색 링으로 보여 준다.
    /// </summary>
    public sealed partial class ElementalVisuals
    {
        [Header("대장·전향 가능")]
        [SerializeField, Range(1, 3), Tooltip("대장 몸체의 표시 배율입니다. 서버 대장 크기 규칙(2배)과 맞춥니다.")]
        private float captainScale = 2f;
        [SerializeField, Range(1, 3), Tooltip("대장 바닥 외곽 링의 반경 배율(대장 몸체 반경 대비)입니다.")]
        private float captainRingScale = 1.35f;
        [SerializeField, Range(.2f, 3), Tooltip("대장 머리 위 후광 링의 높이(몸체 반경 대비)입니다.")]
        private float captainHaloHeight = 1.5f;
        [SerializeField, Range(.1f, 2), Tooltip("대장 머리 위 후광 링의 반경(몸체 반경 대비)입니다.")]
        private float captainHaloSize = .6f;
        [SerializeField, Range(0, 10), Tooltip("대장 후광 링이 위아래로 흔들리는 속도(rad/s)입니다.")]
        private float captainHaloBob = 2.2f;
        [SerializeField, Range(0, .5f), Tooltip("전향 가능 원소 몸체가 깜박이며 커졌다 작아지는 폭(비율)입니다.")]
        private float dormantPulse = .18f;
        [SerializeField, Range(0, 20), Tooltip("전향 가능 원소의 깜박임 속도(rad/s)입니다.")]
        private float dormantPulseSpeed = 7f;
        [SerializeField, Range(0, 1), Tooltip("전향 가능 원소 접촉 반경 링이 숨쉬는 폭(비율)입니다.")]
        private float dormantRingBreath = .12f;

        private float captainHealthMultiplier = 2f, contactRadius = 2f;

        private void InitializeCaptainVisuals(GameRules rules)
        {
            captainHealthMultiplier = rules.CaptainHealthMultiplier;
            contactRadius = rules.ConversionContactRadius;
        }

        /// <summary>몸체와 소유 링 크기 배율이다. 대장은 크게, 전향 가능은 깜박인다.</summary>
        private float FootprintScale(NetworkUnit unit, float seconds)
        {
            if (unit.Captain) return Mathf.Max(1, captainScale);
            if (unit.Dormant) return 1 + dormantPulse * Mathf.Sin(seconds * dormantPulseSpeed + UnitPhase(unit.Id) * Mathf.PI * 2);
            return 1;
        }

        [SerializeField, Tooltip("소유자 없는 원소가 고정 중립으로 굳을 때의 색입니다.")]
        private Color neutralizedTint = new Color(.62f, .66f, .72f);
        [SerializeField, Range(16, 256), Tooltip("대장이 쓰러질 때 터지는 입자 수입니다.")]
        private int captainFallParticles = 120;

        /// <summary>대장 사망·중립화·분열 돌진을 다른 효과와 구분되게 재생한다. 처리했으면 true다.</summary>
        private bool PlayRuleEvent(ElementalLegion.Shared.Sim.SimEvent data, Vector3 point, ObservedEntityId entity)
        {
            switch (data.Kind)
            {
                case ElementalLegion.Shared.Sim.SimEventKind.CaptainFallen:
                    // 분대가 흩어지는 순간: 크게 터지고 위로 솟는 빛 기둥.
                    Emit(profiles[lightIndex], point, captainFallParticles, true, default, Vector3.up * 2.4f, 1.6f,
                        cue: ElementalLegion.Shared.Sim.SimEventKind.Death);
                    EmitOutcome(ElementalLegion.Shared.Sim.SimEventKind.Converted, point, default, default, ownerColors.Get(data.OwnerId));
                    return true;
                case ElementalLegion.Shared.Sim.SimEventKind.Neutralized:
                    // 30초가 지나 중립으로 굳는 순간: 회색 수렴 빛.
                    EmitOutcome(ElementalLegion.Shared.Sim.SimEventKind.Converted, point, entity, default, neutralizedTint);
                    return true;
                case ElementalLegion.Shared.Sim.SimEventKind.SplitDash:
                    if (data.HasSourcePosition && windIndex >= 0)
                    {
                        var target = new Vector3(data.SourcePosition.X, bodyHeight, data.SourcePosition.Y);
                        EmitAttackParticles(profiles[windIndex], point, target, default, default);
                    }
                    return true;
                case ElementalLegion.Shared.Sim.SimEventKind.SplitUnlocked:
                    return true;
            }
            return false;
        }

        private float MaxHealthOf(NetworkUnit unit) => maxHealth[unit.Element] * (unit.Captain ? captainHealthMultiplier : 1);

        /// <summary>대장 외곽·후광 링, 전향 가능 접촉 반경 링을 소유 색 링 배치에 더한다.</summary>
        private void AddRoleMarks(NetworkUnit unit, Vector3 ground, Quaternion groundRotation, float footprint, QuantumTransform warp, float seconds)
        {
            if (unit.Captain)
            {
                Matrix4x4 outer = Matrix4x4.TRS(ground + Vector3.up * .1f, groundRotation, Vector3.one * (footprint * captainRingScale));
                AddOwnership(unit.OwnerId, OwnerRing, warp.TransformPose(outer));
                float bob = Mathf.Sin(seconds * captainHaloBob + UnitPhase(unit.Id) * 6.28f) * footprint * .08f;
                Vector3 halo = ground + Vector3.up * (bodyHeight + footprint * captainHaloHeight + bob);
                Matrix4x4 crown = Matrix4x4.TRS(halo, Quaternion.identity, Vector3.one * (footprint * captainHaloSize));
                AddOwnership(unit.OwnerId, OwnerRing, warp.TransformPose(crown));
                AddOwnership(unit.OwnerId, OwnerRing, warp.TransformPose(Matrix4x4.TRS(halo + Vector3.up * .06f, Quaternion.identity,
                    Vector3.one * (footprint * captainHaloSize * .8f))));
            }
            else if (unit.Dormant && unit.OwnerId < 0)
            {
                float breath = 1 + dormantRingBreath * Mathf.Sin(seconds * dormantPulseSpeed * .5f);
                Matrix4x4 reach = Matrix4x4.TRS(ground + Vector3.up * .08f, groundRotation, Vector3.one * (contactRadius * breath));
                AddOwnership(-1, OwnerRing, warp.TransformPose(reach));
            }
        }
    }
}

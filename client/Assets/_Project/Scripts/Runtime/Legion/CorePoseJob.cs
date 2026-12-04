using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    /// <summary>
    /// 원소핵의 고리·빛 자세를 Burst로 계산한다. 핵 하나가 고리 번호별 칸(ring * Stride + 핵 순번)에 하나씩 쓴다.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    internal struct CorePoseJob : IJobParallelFor
    {
        internal struct Core
        {
            public float3 Center;
            public int Id;
        }

        [ReadOnly] public NativeArray<Core> Cores;
        // 고리 번호별로 모아 두므로 자기 순번 밖의 칸에 쓴다. 칸이 겹치지는 않는다.
        [NativeDisableParallelForRestriction, WriteOnly] public NativeArray<Matrix4x4> Rings;
        [NativeDisableParallelForRestriction, WriteOnly] public NativeArray<Matrix4x4> Electrons;
        public double Time;
        public int Stride, RingTurns;
        public float OuterSize, InnerSize, ElectronSize, ElectronSpeed, Tilt, AxisElevation, AlignSeconds, SpinDegrees;

        // 속도 비율과 시작 위치를 불규칙하게 둔다. 일정한 차이를 두면 빛이 주기적으로 한 줄에 모인다.
        internal static readonly double[] ElectronRates = { 1, 1.37, .81, 1.19, .67, 1.53 };
        private static readonly double[] ElectronStarts = { 0, .47, .81, .23, .62, .09 };

        public void Execute(int index)
        {
            Core core = Cores[index];
            Phase(Time, core.Id, AlignSeconds, SpinDegrees, out float local, out float yaw);
            // Quaternion.Euler(-AxisElevation, yaw, 0)와 같은 중심선 자세.
            quaternion axis = quaternion.Euler(math.radians(new float3(-AxisElevation, yaw, 0)));
            for (int ring = 0; ring < ElementalVisuals.CoreRingCount; ring++)
            {
                // 고리의 +X가 빛을 향하게 돌려, 셰이더가 추가 값 없이 빛 뒤의 꼬리만 그리게 한다.
                quaternion rotation = math.mul(math.mul(axis, RingRotation(local, AlignSeconds, RingTurns, ring, Tilt)),
                    quaternion.AxisAngle(math.forward(), math.radians(ElectronTurn(Time, core.Id, ring, ElectronSpeed) * 360)));
                float diameter = RingDiameter(OuterSize, InnerSize, ring);
                int slot = ring * Stride + index;
                Rings[slot] = float4x4.TRS(core.Center, rotation, diameter);
                Electrons[slot] = float4x4.TRS(core.Center + math.mul(rotation, new float3(diameter * .5f, 0, 0)),
                    quaternion.identity, ElectronSize);
            }
        }

        /// <summary>
        /// 고리의 중심선 둘레 회전각(도). 고리마다 주기당 한 바퀴씩 차이 나므로 주기 시작에서만 모두 같아진다.
        /// </summary>
        internal static float RingAngle(float seconds, float period, int firstTurns, int ring) =>
            math.saturate(math.frac(seconds / period)) * (firstTurns + ring) * 360;

        /// <summary>
        /// 중심선(+Z) 기준 고리의 자세. 기울인 고리를 중심선 둘레로 돌린다.
        /// 음의 방향으로 기울여, 정렬 순간의 면이 위(카메라 쪽)를 보게 한다.
        /// </summary>
        internal static quaternion RingRotation(float seconds, float period, int firstTurns, int ring, float tilt) =>
            math.mul(quaternion.AxisAngle(math.forward(), math.radians(RingAngle(seconds, period, firstTurns, ring))),
                quaternion.AxisAngle(math.right(), math.radians(-tilt)));

        /// <summary>0번이 가장 바깥이며 안쪽으로 같은 간격만큼 작아진다.</summary>
        internal static float RingDiameter(float outer, float inner, int ring) =>
            math.lerp(outer, inner, ring / (float)(ElementalVisuals.CoreRingCount - 1));

        /// <summary>
        /// 빛이 고리를 돈 위치(0~1바퀴). 고리마다 속도와 시작 위치가 달라 한데 뭉치지 않는다.
        /// </summary>
        internal static float ElectronTurn(double time, int id, int ring, float speed) =>
            (float)((time * speed * ElectronRates[ring] + ElectronStarts[ring] + id * .382) % 1);

        /// <summary>
        /// 핵별 고리 주기 안의 시각(초)과 전체 회전각(도). 접속 시간이나 개체 번호가 커져도
        /// 움직임이 끊기지 않도록 double로 계산해 한 주기 안으로 줄인 뒤 float로 바꾼다.
        /// </summary>
        internal static void Phase(double time, int id, float period, float spinDegrees, out float seconds, out float yaw)
        {
            // 핵마다 위상을 어긋나게 해 한 무더기가 똑같이 움직이지 않게 한다.
            seconds = (float)((time + id * 1.37) % period);
            yaw = (float)((time * spinDegrees + id * 47.0) % 360);
        }
    }
}

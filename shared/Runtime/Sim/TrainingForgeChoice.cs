using System;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>
    /// 양성 주문을 받을 양성소를 고르는 규칙이다. 서버 판정과 클라이언트의 "다음 1기" 가격·공격력 표시가 이 규칙 하나를 함께 쓴다.
    /// </summary>
    public static class TrainingForgeChoice
    {
        /// <summary>양성 명령의 양성소 지정값: 서버가 자동으로 고른다.</summary>
        public const int Auto = 0;
        /// <summary>양성 명령의 양성소 지정값: 같은 계열의 완공 양성소마다 같은 수량을 넣는다. 하나라도 모자라면 전부 거절한다.</summary>
        public const int EachForge = -1;

        /// <summary>양성소 지정값이 자동·전체·건물 ID(양수) 중 하나인지 확인한다.</summary>
        public static bool ValidTarget(int target) => target >= EachForge;

        /// <summary>원소 1기를 양성하는 틱 수다. 시작 틱에 더하면 완료 틱이다.</summary>
        public static long TrainingTicks(GameRules rules, int element, int mainElement)
            => (long)Math.Ceiling(rules.TrainingSeconds(element, mainElement) * rules.TickRate);

        /// <summary>
        /// 왼쪽 양성소가 오른쪽보다 먼저 주문을 받아야 하면 true다.
        /// 대기열이 끝나기까지 남은 틱이 짧은 곳 → 할인(A) 단계가 큰 곳 → 공격력(B) 단계가 큰 곳 → 먼저 지은(ID가 작은) 곳 순이다.
        /// </summary>
        public static bool Prefers(long leftRemaining, FacilityUpgradeRanks leftRanks, int leftId,
            long rightRemaining, FacilityUpgradeRanks rightRanks, int rightId)
        {
            if (leftRemaining != rightRemaining) return leftRemaining < rightRemaining;
            if (leftRanks.A != rightRanks.A) return leftRanks.A > rightRanks.A;
            if (leftRanks.B != rightRanks.B) return leftRanks.B > rightRanks.B;
            return leftId < rightId;
        }
    }
}

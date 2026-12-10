using System;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>
    /// 난수 추출과 상태 변경을 분리한 처치 전향 판정이다. 실제 추출은 월드 RNG 하나가 담당한다.
    /// 전향 중심 규칙에서는 이미 한 번 전향한 원소도 다시 추첨한다(2026-12-10 플레이 테스트: 캠페인 AI 병력 대부분이 전향 출신이라 처치 전향이 거의 일어나지 않았다).
    /// </summary>
    public static class ConversionRules
    {
        public static bool ShouldConvert(GameRules rules, bool towerKill, bool neutralVictim, int availablePopulation, double roll)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (double.IsNaN(roll) || roll < 0 || roll >= 1) throw new ArgumentOutOfRangeException(nameof(roll));
            return !towerKill && availablePopulation > 0 && roll < (neutralVictim ? rules.NeutralConversionChance : rules.ConversionChance);
        }
    }
}

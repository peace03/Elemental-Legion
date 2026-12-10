using System;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;

namespace ElementalLegion.Client.Bootstrap
{
    /// <summary>
    /// 끝난 로컬 전장(싱글플레이·튜토리얼)의 시간을 로컬 진행 경험치로 바꾼다. 시간은 연결이 한 번만 내주므로(ClaimLocalPlayed)
    /// 같은 판을 여러 정리 경로에서 불러도 중복 지급하지 않는다. 저장은 지급이 있을 때만 한다.
    /// </summary>
    internal sealed class LocalSessionRewards
    {
        private readonly Func<LocalProgression> progression;
        private readonly Func<LocalProgression, bool> save;

        internal LocalSessionRewards(Func<LocalProgression> progression, Func<LocalProgression, bool> save)
        {
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
            this.save = save ?? throw new ArgumentNullException(nameof(save));
        }

        /// <summary>지급한 경험치를 돌려준다. 로컬 전장이 아니거나 이미 지급했거나 최소 시간 미만이면 0이다.</summary>
        internal long Finish(ClientConnection connection)
        {
            if (connection == null) return 0;
            TimeSpan played = connection.ClaimLocalPlayed();
            if (played <= TimeSpan.Zero) return 0;
            LocalProgression current = progression();
            long granted = current.Award(played);
            if (granted > 0) save(current);
            return granted;
        }
    }
}

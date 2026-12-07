using System;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>
    /// 튜토리얼 전장의 초기 상태다. 2인 방 규칙과 전장 배치 1(공성 예고가 동작하는 배치)을 쓰고,
    /// 생태(중립·맵 핵 자동 보충)와 스폰 보호는 켜지 않는다. 상대는 병력 없이 본진만 둔다.
    /// </summary>
    internal sealed class TutorialScenario
    {
        /// <summary>시드를 고정해 튜토리얼과 자동 완주 테스트가 같은 결과를 내게 한다.</summary>
        internal const int Seed = 20261207;
        internal const int HumanId = 1, OpponentId = 2;
        internal const string OpponentNickname = "훈련 상대";
        /// <summary>본진 사이 거리(m). 공성 단계의 이동이 기본 이동속도로 약 20초가 되게 고른 튜토리얼 배치값이다.</summary>
        internal const float OpponentDistance = 140;

        internal GameRules Rules { get; }
        internal WorldSetup Setup { get; }
        internal Vector2 HumanBase { get; }
        internal Vector2 OpponentBase { get; }
        /// <summary>시작 수비대 줄의 중심이다. 수비대 보충도 같은 자리에 놓는다.</summary>
        internal Vector2 GarrisonPosition { get; }

        internal TutorialScenario(GameRules baseRules, int element, string nickname, int colorId)
        {
            if (baseRules == null) throw new ArgumentNullException(nameof(baseRules));
            if (!baseRules.StartingElements.Contains(element)) throw new ArgumentOutOfRangeException(nameof(element));
            Rules = baseRules.RoomPlayers == 2 ? baseRules : baseRules.ForRoom(2);
            if (!Rules.HasMainMap) throw new InvalidOperationException("튜토리얼에 필요한 전장 배치 설정이 없습니다.");
            SettlementSite site = WorldMapLayout.Create(Rules).SettlementSites[0];
            HumanBase = site.Position;
            float center = Rules.MapSize * 0.5f;
            float toward = HumanBase.X <= center ? 1 : -1;
            OpponentBase = HumanBase + new Vector2(toward * OpponentDistance, 0);
            Vector2 legionOffset = site.LegionPosition - site.Position;

            Setup = new WorldSetup { CameraVisibility = true, MapLayoutVersion = WorldMapLayout.CurrentVersion };
            Setup.Players.Add(new PlayerSpawn(HumanId, Rules.Elements[element].Id, HumanBase, site.LegionPosition,
                cores: Rules.StartingCores, natureForge: true, nickname: nickname, colorId: colorId));
            int opponentElement = Rules.StartingElements[(Rules.StartingElements.IndexOf(element) + 1) % Rules.StartingElements.Count];
            Setup.Players.Add(new PlayerSpawn(OpponentId, Rules.Elements[opponentElement].Id, OpponentBase, OpponentBase + legionOffset,
                nickname: OpponentNickname));

            // 일반 입장과 같은 시작 병력(야전 1번·수비대)을 같은 줄 배치로 둔다.
            float spacing = Rules.SlotSpacing * 2;
            GarrisonPosition = HumanBase + new Vector2(0, -(Rules.BaseRadius + spacing * 2));
            for (int index = 0; index < Rules.StartFieldUnitCount; index++)
            {
                var offset = new Vector2((index - (Rules.StartFieldUnitCount - 1) * 0.5f) * spacing, 0);
                Setup.Units.Add(new UnitSpawn(HumanId, Rules.Elements[element].Id, site.LegionPosition + offset));
            }
            for (int index = 0; index < Rules.StartGarrisonUnitCount; index++)
            {
                var offset = new Vector2((index - (Rules.StartGarrisonUnitCount - 1) * 0.5f) * spacing, 0);
                Setup.Units.Add(new UnitSpawn(HumanId, Rules.Elements[element].Id, GarrisonPosition + offset, garrison: true));
            }
        }
    }
}

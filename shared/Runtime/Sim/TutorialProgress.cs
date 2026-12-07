using System;
using System.Collections.ObjectModel;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>튜토리얼에서 한 번 이상 직접 해 볼 조작이다. 값은 진행 비트마스크의 위치이므로 순서를 바꾸지 않는다.</summary>
    public enum TutorialObjective : byte
    {
        MoveKeys, MoveClick, Waypoint,
        Zoom, MinimapCamera, BaseFocus,
        SelectFieldSquad, SelectGarrison, SelectAllField,
        QuickTransfer, Rally, Dashboard,
        PickupCores,
        DefeatNeutral, Convert,
        BuildCollector, BuildForge, Demolish,
        UpgradeBase, UpgradeFacility, Train, TrainEachForge,
        Recall, Evacuate, Menu,
        SiegeWarning, DestroyBase,
        Count
    }

    /// <summary>튜토리얼 단계와 단계별 목표 목록이다. 로컬 세션의 판정과 클라이언트 목표 카드가 같은 정의를 쓴다.</summary>
    public static class TutorialStages
    {
        public const int Movement = 0, Camera = 1, Squads = 2, Reinforce = 3, Cores = 4, Combat = 5,
            Construction = 6, Growth = 7, Retreat = 8, Siege = 9, Count = 10;

        private static readonly TutorialObjective[][] objectives =
        {
            new[] { TutorialObjective.MoveKeys, TutorialObjective.MoveClick, TutorialObjective.Waypoint },
            new[] { TutorialObjective.Zoom, TutorialObjective.MinimapCamera, TutorialObjective.BaseFocus },
            new[] { TutorialObjective.SelectFieldSquad, TutorialObjective.SelectGarrison, TutorialObjective.SelectAllField },
            new[] { TutorialObjective.QuickTransfer, TutorialObjective.Rally, TutorialObjective.Dashboard },
            new[] { TutorialObjective.PickupCores },
            new[] { TutorialObjective.DefeatNeutral, TutorialObjective.Convert },
            new[] { TutorialObjective.BuildCollector, TutorialObjective.BuildForge, TutorialObjective.Demolish },
            new[] { TutorialObjective.UpgradeBase, TutorialObjective.UpgradeFacility, TutorialObjective.Train, TutorialObjective.TrainEachForge },
            new[] { TutorialObjective.Recall, TutorialObjective.Evacuate, TutorialObjective.Menu },
            new[] { TutorialObjective.SiegeWarning, TutorialObjective.DestroyBase }
        };

        /// <summary>stage 단계의 목표를 표시 순서대로 돌려준다.</summary>
        public static ReadOnlyCollection<TutorialObjective> Objectives(int stage)
        {
            if (stage < 0 || stage >= Count) throw new ArgumentOutOfRangeException(nameof(stage));
            return Array.AsReadOnly(objectives[stage]);
        }

        internal static ulong Mask(int stage)
        {
            ulong mask = 0;
            foreach (TutorialObjective objective in objectives[stage]) mask |= Bit(objective);
            return mask;
        }

        internal static ulong Bit(TutorialObjective objective) => 1UL << (int)objective;

        /// <summary>
        /// 서버가 볼 수 없는 표현 조작(카메라·선택·창 열기)만 클라이언트가 보고할 수 있다.
        /// 월드 결과로 판정하는 목표는 보고로 채울 수 없다.
        /// </summary>
        public static bool IsClientReported(TutorialObjective objective) => objective switch
        {
            TutorialObjective.Zoom or TutorialObjective.MinimapCamera or TutorialObjective.BaseFocus or
            TutorialObjective.SelectFieldSquad or TutorialObjective.SelectGarrison or TutorialObjective.SelectAllField or
            TutorialObjective.Dashboard or TutorialObjective.Menu => true,
            _ => false
        };
    }

    /// <summary>클라이언트에 보여 줄 튜토리얼 진행 상태다. 월드 상태를 담지 않는다.</summary>
    public readonly struct TutorialStatus
    {
        /// <summary>현재 단계(0부터). <see cref="TutorialStages.Count"/>면 모든 단계를 마쳤다.</summary>
        public int Stage { get; }
        public ulong DoneMask { get; }
        public bool IsActive { get; }
        public bool Completed => IsActive && Stage >= TutorialStages.Count;
        internal TutorialStatus(int stage, ulong done) { Stage = stage; DoneMask = done; IsActive = true; }
        public bool IsDone(TutorialObjective objective) => (DoneMask & TutorialStages.Bit(objective)) != 0;
    }
}

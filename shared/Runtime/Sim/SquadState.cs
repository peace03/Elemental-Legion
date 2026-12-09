using System.Collections.Generic;
using System.Numerics;

namespace ElementalLegion.Shared.Sim
{
    public enum SquadOrderKind : byte { Hold, MoveDir, MoveTo }

    /// <summary>고정 분대 하나의 합류 병력과 독립적인 이동 명령을 보존한다.</summary>
    internal sealed class SquadState
    {
        internal readonly byte Id;
        internal Vector2 Position, Direction, Heading = Vector2.UnitY, Destination;
        internal SquadOrderKind Order;
        internal ulong AppliedSequence, ElementMask;
        internal uint MovementRevision;
        // 전장 알림에만 쓰는 실행 상태다.
        internal long LastCombatTick;
        internal bool FormationDirty = true;
        internal bool FollowFormation;
        // 살아 있는 대장의 ID다. 0이면 이 분대는 존재하지 않는다(중심점 없음).
        internal int CaptainId;
        // 분대가 생긴 뒤 합류 인원(대장 포함)의 최대치다. 분열 해금 판정에 쓴다.
        internal int PeakMembers;
        internal bool Exists => CaptainId != 0;
        internal readonly List<UnitState> Units = new List<UnitState>();
        /// <summary>Destination 다음에 차례로 갈 경유점이다. MoveTo 명령일 때만 비어 있지 않다.</summary>
        internal readonly List<Vector2> Waypoints = new List<Vector2>(SquadView.MaxRoutePoints - 1);
        internal SquadState(byte id) { Id = id; }
    }
}

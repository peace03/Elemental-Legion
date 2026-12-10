using System;
using System.Collections.Generic;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>원형 진형의 한 칸이다. Ring은 대장에서 센 고리 번호(1부터), Offset은 분대 기준 좌표(X 오른쪽, Y 진행 방향)다.</summary>
    internal readonly struct FormationSlot
    {
        internal readonly int Ring;
        internal readonly Vector2 Offset;
        internal FormationSlot(int ring, Vector2 offset) { Ring = ring; Offset = offset; }
    }

    /// <summary>
    /// 대장을 중심으로 한 원형 진형을 짠다(2026-12-10 플레이테스트 피드백).
    /// 고리 k의 반지름은 k×슬롯 간격이고 칸 수는 floor(2πk)(6, 12, 18, 25…)라 이웃 칸 사이가 슬롯 간격과 비슷하다.
    /// 안쪽 고리부터 채우고, 마지막 고리는 남은 수만큼 진행 방향 정면부터 같은 각도로 나눠 원 모양을 유지한다.
    /// 원소는 <see cref="GameRules.FormationScore"/>(내구·사거리·특수 능력)가 높은 순으로 줄 세운 뒤,
    /// 앞뒤 방식이면 앞쪽 칸부터, 바깥안 방식이면 바깥 고리부터 차례로 앉힌다.
    /// </summary>
    internal static class FormationPlanner
    {
        /// <summary>진형 방식 명령의 형식 검증이다. 방식 값(Count) 말고는 기본값이어야 한다.</summary>
        internal static bool ValidIntent(SimCommand command) =>
            command.Kind == CommandKind.Formation && (command.Count == (int)FormationMode.FrontBack || command.Count == (int)FormationMode.OuterInner) &&
            command.Direction == Vector2.Zero && command.Element == null && command.SquadMask == 0 && command.FromSquad == 0 &&
            command.TargetSquad == 0 && command.BuildingId == 0 && command.TrainingOrderId == 0;

        /// <summary>진형 방식을 바꾸고, 바뀌었으면 네 분대의 진형을 다시 짠다.</summary>
        internal static CommandFailure Apply(PlayerState player, SimCommand command)
        {
            var mode = (FormationMode)command.Count;
            if (player.Formation == mode) return CommandFailure.None;
            player.Formation = mode;
            player.FormationDirty = true;
            return CommandFailure.None;
        }

        internal static int RingCapacity(int ring) => (int)Math.Floor(2 * Math.PI * ring);

        internal static void Assign(WorldState world, SquadState squad, FormationMode mode)
        {
            GameRules rules = world.Rules;
            List<UnitState> units = squad.Units;
            units.Sort((left, right) => CompareUnits(rules, left, right));
            int count = 0;
            foreach (UnitState unit in units) if (!unit.Captain) count++;
            List<FormationSlot> slots = world.FormationSlots;
            OrderedSlots(slots, count, rules.SlotSpacing, mode);
            int index = 0;
            foreach (UnitState unit in units)
                unit.Slot = unit.Captain ? Vector2.Zero : slots[index++].Offset;
        }

        /// <summary>
        /// 대장을 뺀 count명이 설 원형 칸을 방식의 배치 순서대로 만든다. 전열 점수가 높은 원소부터 앞 칸을 받는다.
        /// 시나리오가 원소를 처음부터 제자리에 세울 때도 쓴다.
        /// </summary>
        internal static void OrderedSlots(List<FormationSlot> slots, int count, float spacing, FormationMode mode)
        {
            BuildSlots(slots, count, spacing);
            slots.Sort(mode == FormationMode.OuterInner ? OuterInner : FrontBack);
        }

        /// <summary>대장을 뺀 count명이 설 원형 칸을 만든다. 순서는 정하지 않는다.</summary>
        internal static void BuildSlots(List<FormationSlot> slots, int count, float spacing)
        {
            slots.Clear();
            for (int ring = 1, left = count; left > 0; ring++)
            {
                int placed = Math.Min(RingCapacity(ring), left);
                double radius = ring * (double)spacing;
                for (int index = 0; index < placed; index++)
                {
                    double angle = 2 * Math.PI * index / placed;
                    // 좌우 대칭 칸이 같은 앞뒤 값을 갖도록 반올림한다(정렬이 부동소수 오차에 흔들리지 않게).
                    slots.Add(new FormationSlot(ring, new Vector2(Snap(Math.Sin(angle) * radius), Snap(Math.Cos(angle) * radius))));
                }
                left -= placed;
            }
        }

        private static float Snap(double value) => (float)(Math.Round(value * 1024) / 1024);

        /// <summary>전열 점수 내림차순, 같으면 근접·중거리·원거리 순, 그다음 ID 오름차순.</summary>
        private static int CompareUnits(GameRules rules, UnitState left, UnitState right)
        {
            if (left.Captain != right.Captain) return left.Captain ? -1 : 1;
            int score = rules.FormationScore(right.Element).CompareTo(rules.FormationScore(left.Element));
            if (score != 0) return score;
            int role = ((int)left.Role).CompareTo((int)right.Role);
            return role != 0 ? role : left.Id.CompareTo(right.Id);
        }

        // 앞쪽(진행 방향) 칸부터, 같은 높이면 가운데 줄에 가까운 칸, 그다음 왼쪽부터.
        private static readonly Comparison<FormationSlot> FrontBack = (left, right) =>
        {
            int front = right.Offset.Y.CompareTo(left.Offset.Y);
            if (front != 0) return front;
            int center = Math.Abs(left.Offset.X).CompareTo(Math.Abs(right.Offset.X));
            return center != 0 ? center : left.Offset.X.CompareTo(right.Offset.X);
        };

        // 바깥 고리부터, 같은 고리 안에서는 앞뒤 방식과 같은 순서.
        private static readonly Comparison<FormationSlot> OuterInner = (left, right) =>
        {
            int ring = right.Ring.CompareTo(left.Ring);
            return ring != 0 ? ring : FrontBack(left, right);
        };
    }
}

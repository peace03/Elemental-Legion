using System;
using System.Collections.Generic;
using System.Numerics;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>
    /// 분열 스킬. 대장을 뺀 분대 원소의 절반(목표에 가까운 순)이 목표 방향으로 돌진한 뒤 잠시 그 자리에서 교전한다.
    /// 해금(30기 이상 분대를 대장째 전멸)과 무장(해금 뒤 양성소 원소의 첫 분대 배치)을 모두 만족해야 쓸 수 있다.
    /// </summary>
    internal static class SplitSystem
    {
        [ThreadStatic] private static List<UnitState> members;

        internal static bool ValidIntent(WorldState world, SimCommand command) =>
            command.TargetSquad >= 1 && command.TargetSquad <= 4 &&
            float.IsFinite(command.Direction.X) && float.IsFinite(command.Direction.Y) &&
            command.Direction.X >= 0 && command.Direction.Y >= 0 &&
            command.Direction.X <= world.Rules.MapSize && command.Direction.Y <= world.Rules.MapSize;

        internal static CommandFailure Apply(WorldState world, PlayerState player, SimCommand command)
        {
            if (!player.SplitUnlocked || !player.SplitArmed || world.Tick < player.SplitReadyTick) return CommandFailure.SplitUnavailable;
            if (player.RecallSquad == command.TargetSquad) return CommandFailure.SplitUnavailable;
            SquadState squad = player.Squads[command.TargetSquad - 1];
            UnitState captain = CaptainSystem.Captain(world, player, squad);
            if (captain == null) return CommandFailure.SplitUnavailable;
            Vector2 target = command.Direction;
            Vector2 offset = target - squad.Position;
            if (offset.LengthSquared() < 1e-6f) return CommandFailure.SplitUnavailable;
            members ??= new List<UnitState>();
            members.Clear();
            foreach (UnitState unit in world.Units)
                if (unit.OwnerId == player.Id && unit.Health > 0 && !unit.IsReinforcing && unit.SquadId == squad.Id && !unit.Captain &&
                    unit.DashEndTick <= world.Tick && unit.EngageEndTick <= world.Tick)
                    members.Add(unit);
            if (members.Count < 2) return CommandFailure.SplitUnavailable;
            // 목표에 가까운 원소부터 고른다. 동률은 ID 오름차순이라 결정적이다.
            members.Sort((left, right) =>
            {
                int distance = Vector2.DistanceSquared(left.Position, target).CompareTo(Vector2.DistanceSquared(right.Position, target));
                return distance != 0 ? distance : left.Id.CompareTo(right.Id);
            });
            int count = members.Count / 2;
            Vector2 direction = Vector2.Normalize(offset);
            long dashEnd = world.Tick + world.Rules.SplitDashTicks;
            for (int index = 0; index < count; index++)
            {
                UnitState unit = members[index];
                unit.DashDirection = direction;
                unit.DashEndTick = dashEnd;
                unit.EngageEndTick = dashEnd + world.Rules.SplitEngageTicks;
                unit.EngageAnchor = unit.Position;
                unit.Target = null; unit.BuildingTarget = null;
                unit.CatchingUp = false; unit.Detour = null; unit.DetourSide = 0;
                unit.MovementRevision = unchecked(unit.MovementRevision + 1);
            }
            player.SplitReadyTick = world.Tick + world.Rules.SplitCooldownTicks;
            // 출발점(돌진 목표)을 함께 보내는 이벤트는 원소가 있어야 코덱 검증을 통과하므로 대장 원소를 싣는다.
            world.Events.Add(new SimEvent(SimEventKind.SplitDash, player.Id, squad.CaptainId, 0, squad.Position, count,
                detail: squad.Id, element: captain.Element, sourcePosition: target, hasSourcePosition: true));
            return CommandFailure.None;
        }
    }
}

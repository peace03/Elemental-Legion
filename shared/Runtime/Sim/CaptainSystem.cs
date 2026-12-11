using System;
using System.Numerics;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>
    /// 분대 대장의 승격·고정·붕괴를 처리한다. 대장이 살아 있는 분대만 존재하며, 대장이 분대의 중심점이다.
    /// 대장이 죽으면 분대 원소는 소유자 없는 전향 가능 상태가 되고 중심점은 사라진다.
    /// </summary>
    internal static class CaptainSystem
    {
        /// <summary>살아 있는 자기 대장을 반환한다. 없으면 null이다.</summary>
        internal static UnitState Captain(WorldState world, PlayerState player, SquadState squad)
        {
            if (squad.CaptainId == 0 || !world.UnitById.TryGetValue(squad.CaptainId, out UnitState unit)) return null;
            return unit.Health > 0 && unit.Captain && unit.OwnerId == player.Id && !unit.IsReinforcing && unit.SquadId == squad.Id ? unit : null;
        }

        /// <summary>원소를 그 자리에서 분대 대장으로 올리고 분대 중심을 대장 위치로 옮긴다. 체력 비율은 유지한다.</summary>
        internal static void Promote(WorldState world, PlayerState player, UnitState unit, byte squadId)
        {
            SquadState squad = player.Squads[squadId - 1];
            unit.SquadId = squadId; unit.DestinationSquadId = 0; unit.IsReinforcing = false; unit.IsSquadTransfer = false;
            unit.Garrison = squadId == 4; unit.CatchingUp = false; unit.Detour = null; unit.DetourSide = 0;
            // 승격하면 분대 중심으로 고정되므로 원소로서 따르던 경유점을 버린다.
            unit.ClearRoute();
            unit.DashEndTick = unit.EngageEndTick = 0;
            SetCaptainHealth(world, unit, true);
            squad.CaptainId = unit.Id;
            squad.PeakMembers = 1;
            Vector2 center = squadId == 4 ? SquadSystem.ClampGuardPosition(world, player, unit.Position) : unit.Position;
            unit.Position = center;
            squad.Position = squad.Destination = center;
            squad.Order = SquadOrderKind.Hold; squad.Direction = Vector2.Zero; squad.Waypoints.Clear(); squad.FollowFormation = false;
            squad.MovementRevision = unchecked(squad.MovementRevision + 1);
            squad.FormationDirty = true;
            ArmSplit(player, unit);
        }

        /// <summary>대장 표시와 최대 체력을 바꾼다. 현재 체력은 최대 체력 비율을 유지한다.</summary>
        internal static void SetCaptainHealth(WorldState world, UnitState unit, bool captain)
        {
            float baseHealth = world.Rules.Elements[unit.Element].Hp;
            float max = captain ? baseHealth * world.Rules.CaptainHealthMultiplier : baseHealth;
            float ratio = unit.MaxHealth > 0 ? unit.Health / unit.MaxHealth : 1;
            unit.Captain = captain;
            unit.MaxHealth = max;
            unit.Health = Math.Min(max, ratio * max);
        }

        /// <summary>해금된 분열은 양성소 출신 원소가 처음 분대에 배치되면 무장된다.</summary>
        internal static void ArmSplit(PlayerState player, UnitState unit)
        {
            if (!unit.FromForge) return;
            unit.FromForge = false;
            if (player.SplitUnlocked) player.SplitArmed = true;
        }

        /// <summary>대장 고정: 대장의 좌표를 분대 중심에 맞춘다. 분대 중심 이동 직후 호출한다.</summary>
        internal static void PinCaptains(WorldState world)
        {
            foreach (PlayerState player in world.Players) PinCaptains(world, player);
        }

        internal static void PinCaptains(WorldState world, PlayerState player)
        {
            foreach (SquadState squad in player.Squads)
            {
                UnitState captain = Captain(world, player, squad);
                if (captain == null) continue;
                captain.Position = squad.Position;
                captain.Home = squad.Position;
            }
        }

        /// <summary>월드 시작·참가·구형 저장 복원 직후 각 분대의 첫 원소(ID 최소)를 그 자리에서 대장으로 세운다(분대 중심이 대장 자리로 온다).</summary>
        internal static void InitializeCaptains(WorldState world, PlayerState player)
        {
            for (byte squadId = 1; squadId <= player.Squads.Length; squadId++)
            {
                SquadState squad = player.Squads[squadId - 1];
                if (Captain(world, player, squad) != null) continue;
                foreach (UnitState unit in world.Units)
                {
                    if (unit.OwnerId != player.Id || unit.Health <= 0 || unit.IsReinforcing || unit.SquadId != squadId) continue;
                    // 대장을 옮기지 않고 분대 중심을 대장 자리로 맞춘다(4분대는 본진 반경 안으로만).
                    Promote(world, player, unit, squadId);
                    break;
                }
            }
            Maintain(world);
        }

        /// <summary>
        /// 대장이 죽은 분대를 무너뜨린다. 합류 원소는 소유자 없는 전향 가능 상태가 되고 중심점이 사라진다.
        /// 사망 처리 단계에서 사망 원소를 목록에서 뺀 뒤 호출한다.
        /// </summary>
        internal static void Collapse(WorldState world, PlayerState player, SquadState squad)
        {
            bool unlockSplit = squad.PeakMembers >= world.Rules.SplitUnlockSquadSize;
            Vector2 position = squad.Position;
            squad.CaptainId = 0;
            squad.PeakMembers = 0;
            squad.Order = SquadOrderKind.Hold; squad.Direction = Vector2.Zero; squad.Waypoints.Clear(); squad.FollowFormation = false;
            squad.MovementRevision = unchecked(squad.MovementRevision + 1);
            squad.FormationDirty = true;
            if (player.RecallSquad == squad.Id) RecallSystem.Cancel(world, player);
            int dormant = 0;
            foreach (UnitState unit in world.Units)
            {
                if (unit.OwnerId != player.Id || unit.Health <= 0 || unit.IsReinforcing || unit.SquadId != squad.Id) continue;
                MakeDormant(world, player, unit);
                dormant++;
            }
            // 4번 분대(본진)는 반경 제한이 있어 새 대장이 본진 앞에 서도록 중심을 출발점으로 되돌린다.
            Vector2 reset = squad.Id == 4 ? SquadSystem.Departure(world, player) : position;
            squad.Position = squad.Destination = reset;
            world.Events.Add(new SimEvent(SimEventKind.CaptainFallen, player.Id, 0, 0, position, dormant, detail: squad.Id));
            if (unlockSplit && !player.SplitUnlocked)
            {
                player.SplitUnlocked = true;
                world.Events.Add(new SimEvent(SimEventKind.SplitUnlocked, player.Id, 0, 0, player.BasePosition));
            }
        }

        /// <summary>
        /// 대장이 다른 분대로 떠난 뒤 호출한다. 대장 사망과 달리 전향 가능 상태를 만들지 않는다.
        /// 남은 합류 원소 중 분대 중심에 가장 가까운 원소(동률은 ID 최소)가 그 자리에서 대장을 잇고 분대 명령은 유지한다.
        /// 남은 원소가 없으면 분대가 사라진다(중심점·명령 초기화, 사건 없음).
        /// </summary>
        internal static void HandOver(WorldState world, PlayerState player, SquadState squad)
        {
            UnitState successor = null;
            float nearest = float.PositiveInfinity;
            foreach (UnitState unit in world.Units)
            {
                if (unit.OwnerId != player.Id || unit.Health <= 0 || unit.IsReinforcing || unit.SquadId != squad.Id) continue;
                float distance = Vector2.DistanceSquared(unit.Position, squad.Position);
                if (distance < nearest) { nearest = distance; successor = unit; }
            }
            if (successor == null)
            {
                Dissolve(world, player, squad);
                return;
            }
            successor.CatchingUp = false; successor.Detour = null; successor.DetourSide = 0;
            SetCaptainHealth(world, successor, true);
            squad.CaptainId = successor.Id;
            Vector2 center = squad.Id == 4 ? SquadSystem.ClampGuardPosition(world, player, successor.Position) : successor.Position;
            successor.Position = successor.Home = center;
            squad.Position = center;
            if (squad.Order == SquadOrderKind.Hold) squad.Destination = center;
            squad.MovementRevision = unchecked(squad.MovementRevision + 1);
            squad.FormationDirty = true;
            player.FormationDirty = true;
        }

        /// <summary>마지막 원소(대장)가 떠난 분대를 없앤다. 대장 사망이 아니므로 전향 가능·분열 해금·사건이 없다.</summary>
        private static void Dissolve(WorldState world, PlayerState player, SquadState squad)
        {
            squad.CaptainId = 0;
            squad.PeakMembers = 0;
            squad.Order = SquadOrderKind.Hold; squad.Direction = Vector2.Zero; squad.Waypoints.Clear(); squad.FollowFormation = false;
            squad.MovementRevision = unchecked(squad.MovementRevision + 1);
            squad.FormationDirty = true;
            if (player.RecallSquad == squad.Id) RecallSystem.Cancel(world, player);
            if (squad.Id == 4) squad.Position = SquadSystem.Departure(world, player);
            squad.Destination = squad.Position;
        }

        private static void MakeDormant(WorldState world, PlayerState player, UnitState unit)
        {
            player.Population--;
            player.JourneyTotal = player.JourneyTotal.Add(lost: 1);
            unit.DormantFrom = player.Id;
            unit.OwnerId = -1;
            unit.Dormant = true;
            unit.DormantEndTick = world.Tick + world.Rules.DormantTicks;
            unit.SquadId = 0; unit.DestinationSquadId = 0; unit.IsReinforcing = false; unit.IsSquadTransfer = false; unit.Garrison = false;
            if (unit.Captain) SetCaptainHealth(world, unit, false);
            Reset(unit);
            unit.Ghost = false; unit.Protected = false;
            unit.Home = unit.Position;
            unit.MovementRevision = unchecked(unit.MovementRevision + 1);
        }

        /// <summary>소유가 바뀌는 원소의 전투 임시 상태를 지운다. 원소·ID·체력은 유지한다.</summary>
        internal static void Reset(UnitState unit)
        {
            unit.Shield = 0; unit.AttackRemaining = 0; unit.ShieldRemaining = 0; unit.Target = null; unit.BuildingTarget = null;
            unit.SpeedMultiplier = 1; unit.RangeMultiplier = 1; unit.Haste = 0; unit.SmokeDebuff = 0; unit.SteamDebuff = 0; unit.SandDebuff = 0;
            unit.AreaDamage = 0; unit.SmokeOwners = unit.SmokeOwners2 = unit.SmokeOwners3 = unit.SmokeOwners4 = 0;
            unit.AreaOwner = unit.AreaSource = unit.AreaElement = unit.AreaSquad = 0;
            unit.KillerOwner = -1; unit.KillerSource = unit.KillerElement = unit.KillerSquad = 0;
            unit.ImpactTick = unit.ImpactIndex = -1;
            unit.CatchingUp = unit.NeutralReturning = false;
            unit.Detour = null; unit.DetourSide = 0;
            unit.ClearRoute();
            unit.ClearContactBatch();
            unit.DashEndTick = unit.EngageEndTick = 0;
            unit.FromForge = false;
            unit.TrainingAttackBonus = 0;
            Array.Clear(unit.LastHitSquads, 0, unit.LastHitSquads.Length);
            Array.Clear(unit.Statuses, 0, unit.Statuses.Length);
            for (int i = 0; i < unit.LastHitTimes.Length; i++) { unit.LastHitTimes[i] = double.NegativeInfinity; unit.LastHitOwners[i] = -1; }
        }

        /// <summary>
        /// 대장 상태를 정리한다. 사라진 대장은 분대를 무너뜨리고, 대장 없는 분대에 들어온 원소는 승격한다.
        /// 1~3번 분대를 향하는 증원은 첫 원소(ID 최소)가 현재 위치에서 대장이 된다. 4번은 본진 앞에 도착한 원소가 대장이 된다.
        /// 분대별 최대 합류 인원도 갱신한다.
        /// </summary>
        internal static void Maintain(WorldState world)
        {
            Span<int> members = stackalloc int[4];
            foreach (PlayerState player in world.Players)
            {
                foreach (SquadState squad in player.Squads)
                    if (squad.CaptainId != 0 && Captain(world, player, squad) == null) Collapse(world, player, squad);
                members.Clear();
                UnitState joinedFirst1 = null, joinedFirst2 = null, joinedFirst3 = null, joinedFirst4 = null;
                UnitState arrivingFirst1 = null, arrivingFirst2 = null, arrivingFirst3 = null;
                foreach (UnitState unit in world.Units)
                {
                    if (unit.OwnerId != player.Id || unit.Health <= 0) continue;
                    // 분대 대장 참조와 맞지 않는 대장 표시는 지운다(이전 저장·직접 조작 방어).
                    if (unit.Captain && (unit.IsReinforcing || unit.SquadId < 1 || unit.SquadId > 4 ||
                        player.Squads[unit.SquadId - 1].CaptainId != unit.Id)) SetCaptainHealth(world, unit, false);
                    if (!unit.IsReinforcing && unit.SquadId >= 1 && unit.SquadId <= 4)
                    {
                        members[unit.SquadId - 1]++;
                        if (player.Squads[unit.SquadId - 1].CaptainId != 0) continue;
                        switch (unit.SquadId)
                        {
                            case 1: joinedFirst1 ??= unit; break;
                            case 2: joinedFirst2 ??= unit; break;
                            case 3: joinedFirst3 ??= unit; break;
                            default: joinedFirst4 ??= unit; break;
                        }
                    }
                    else if (unit.IsReinforcing && unit.DestinationSquadId >= 1 && unit.DestinationSquadId <= 3 &&
                        player.Squads[unit.DestinationSquadId - 1].CaptainId == 0)
                    {
                        switch (unit.DestinationSquadId)
                        {
                            case 1: arrivingFirst1 ??= unit; break;
                            case 2: arrivingFirst2 ??= unit; break;
                            default: arrivingFirst3 ??= unit; break;
                        }
                    }
                }
                // Units는 ID 오름차순이므로 처음 만난 원소가 ID 최소다.
                PromoteFirst(world, player, 1, joinedFirst1 ?? arrivingFirst1);
                PromoteFirst(world, player, 2, joinedFirst2 ?? arrivingFirst2);
                PromoteFirst(world, player, 3, joinedFirst3 ?? arrivingFirst3);
                PromoteFirst(world, player, 4, joinedFirst4);
                for (int index = 0; index < 4; index++)
                {
                    SquadState squad = player.Squads[index];
                    if (squad.CaptainId != 0) squad.PeakMembers = Math.Max(squad.PeakMembers, Math.Max(1, members[index]));
                }
            }
        }

        private static void PromoteFirst(WorldState world, PlayerState player, byte squadId, UnitState unit)
        {
            if (unit == null || player.Squads[squadId - 1].CaptainId != 0) return;
            Promote(world, player, unit, squadId);
            player.FormationDirty = true;
        }
    }
}

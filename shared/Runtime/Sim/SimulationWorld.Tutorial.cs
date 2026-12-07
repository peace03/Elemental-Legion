using System;
using System.Numerics;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>
    /// 튜토리얼 디렉터만 쓰는 월드 변경 진입점이다. 치트와 같이 인프로세스 로컬 세션에서만 호출하며
    /// 패킷·<see cref="SimCommand"/> 경로가 없다. 틱 사이(Step 밖)에서만 호출한다.
    /// </summary>
    public sealed partial class SimulationWorld
    {
        /// <summary>디렉터가 판정에 쓰는 읽기 경계다. 다른 경로에서 수정하지 않는다.</summary>
        internal WorldState TutorialState => state;

        /// <summary>
        /// 플레이어의 본진·시설·병력을 기존 출현 보호와 같은 판정으로 감싸거나 푼다. 튜토리얼 월드는 출현 보호가 꺼진 채
        /// 만들어지므로 이 호출이 보호 판정을 켜지만, 보호 시각을 받은 플레이어만 보호된다.
        /// </summary>
        internal void TutorialShield(int playerId, bool shielded)
        {
            if (!state.PlayerById.TryGetValue(playerId, out PlayerState player)) return;
            state.ProtectionEnabled = true;
            player.ProtectionEndTick = shielded ? long.MaxValue : 0;
        }

        /// <summary>지정 위치에 핵 묶음을 놓는다. 수명은 전투 드롭과 같다.</summary>
        internal int TutorialSpawnCore(Vector2 position, int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
            position = ClampToMap(position);
            int id = state.NextId++;
            state.Cores.Add(new CoreState { Id = id, Amount = amount, Position = position, Expires = state.Time + state.Rules.CoreLifetime });
            ReserveBuffers();
            return id;
        }

        /// <summary>제자리를 지키는 중립 원소를 놓는다. 월드 유닛 상한에 닿으면 0을 돌려준다.</summary>
        internal int TutorialSpawnNeutral(int element, Vector2 position)
        {
            if (state.AvailableUnitSlots <= 0) return 0;
            UnitState unit = state.AddUnit(-1, element, ClampToMap(position));
            unit.Home = unit.Position;
            ReserveBuffers();
            VisibilitySystem.Refresh(state);
            return unit.Id;
        }

        /// <summary>원소핵이 target보다 적으면 모자란 만큼만 지급한다.</summary>
        internal void TutorialTopUpCores(int playerId, long target)
        {
            if (state.PlayerById.TryGetValue(playerId, out PlayerState player) && player.Cores < target)
                player.GainCores(target - player.Cores);
        }

        /// <summary>야전 1번 분대로 주력 원소를 보충한다. 인구 상한과 월드 유닛 상한 안에서만 만든다.</summary>
        internal int TutorialReinforceField(int playerId, int count, Vector2 position)
        {
            if (!state.PlayerById.TryGetValue(playerId, out PlayerState player) || player.GhostEndTick != 0 || player.BaseDestroyed) return 0;
            count = Math.Min(count, Math.Min(player.PopulationCap - player.Population, state.AvailableUnitSlots));
            if (count <= 0 || !state.TryReserveUnitSlots(count)) return 0;
            // 병력이 모두 쓰러진 1번 분대의 중심을 보충 위치로 옮긴다. 순간 이동이므로 이동 revision을 올려 예측 이력을 버리게 한다.
            SquadState squad = player.Squads[0];
            squad.Position = squad.Destination = ClampToMap(position);
            squad.Direction = Vector2.Zero;
            squad.Order = SquadOrderKind.Hold;
            squad.FollowFormation = false;
            squad.Waypoints.Clear();
            squad.MovementRevision++;
            float spacing = state.Rules.SlotSpacing * 2;
            for (int index = 0; index < count; index++)
            {
                var offset = new Vector2((index - (count - 1) * 0.5f) * spacing, 0);
                UnitState unit = state.AddUnit(playerId, player.MainElement, ClampToMap(position + offset), consumeReservation: true);
                unit.SquadId = 1; unit.Garrison = false; unit.IsReinforcing = false; unit.DestinationSquadId = 0;
                unit.Home = unit.Position;
            }
            player.FormationDirty = true;
            ReserveBuffers();
            VisibilitySystem.Refresh(state);
            return count;
        }

        /// <summary>본진 앞 수비대(4번)로 주력 원소를 보충한다. 인구 상한과 월드 유닛 상한 안에서만 만든다.</summary>
        internal int TutorialReinforceGarrison(int playerId, int count, Vector2 position)
        {
            if (!state.PlayerById.TryGetValue(playerId, out PlayerState player) || player.GhostEndTick != 0 || player.BaseDestroyed) return 0;
            count = Math.Min(count, Math.Min(player.PopulationCap - player.Population, state.AvailableUnitSlots));
            if (count <= 0 || !state.TryReserveUnitSlots(count)) return 0;
            float spacing = state.Rules.SlotSpacing * 2;
            for (int index = 0; index < count; index++)
            {
                var offset = new Vector2((index - (count - 1) * 0.5f) * spacing, 0);
                UnitState unit = state.AddUnit(playerId, player.MainElement, ClampToMap(position + offset), garrison: true, consumeReservation: true);
                unit.Home = unit.Position;
            }
            ReserveBuffers();
            VisibilitySystem.Refresh(state);
            return count;
        }

        private Vector2 ClampToMap(Vector2 position) => Vector2.Clamp(position, Vector2.Zero, new Vector2(state.Rules.MapSize));
    }
}

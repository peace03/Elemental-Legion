using System;
using System.Collections.Generic;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>서버와 Unity가 함께 사용하는 공개 고정 지형이다.</summary>
    public sealed class WorldMapLayout
    {
        public const byte CurrentVersion = 1;
        public IReadOnlyList<MapObstacle> Obstacles { get; }
        public IReadOnlyList<SettlementSite> SettlementSites { get; }
        public IReadOnlyList<RetreatSite> RetreatSites { get; }

        private WorldMapLayout(MapObstacle[] obstacles, SettlementSite[] settlements, RetreatSite[] retreats)
        {
            Obstacles = Array.AsReadOnly(obstacles);
            SettlementSites = Array.AsReadOnly(settlements);
            RetreatSites = Array.AsReadOnly(retreats);
        }

        public static WorldMapLayout Create(GameRules rules)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (!rules.HasMainMap) throw new ArgumentException("메인 전장 배치 설정이 없습니다.", nameof(rules));
            int count = rules.RoomPlayers == 0 ? rules.MaxPlayers : rules.RoomPlayers;
            int columns = (int)Math.Ceiling(Math.Sqrt(count));
            int rows = (count + columns - 1) / columns;
            float spacing = rules.MapSize / (columns + 1);
            float middle = rules.MapSize * 0.5f;
            float baseSpacing = rules.RoomPlayers == 0 ? rules.MainMapSettlementOffset : Math.Min(rules.MainMapSettlementOffset, spacing * 0.1f);
            float rearSpacing = Math.Min(rules.MainMapRetreatOffset, spacing * 0.4f);
            var legionOffset = new Vector2(0, rules.BaseRadius + rules.SlotSpacing * (rules.StartFieldUnitCount + 1));
            var settlements = new SettlementSite[count * 2];
            var retreats = new RetreatSite[count];
            for (int index = 0; index < count; index++)
            {
                int row = index / columns;
                int rowCount = Math.Min(columns, count - row * columns);
                var anchor = rules.RoomPlayers == 0
                    ? new Vector2((index % columns + 1) * spacing, (row + 1) * spacing)
                    : new Vector2((index % columns + 1) * rules.MapSize / (rowCount + 1), (row + 1) * rules.MapSize / (rows + 1));
                float outward = anchor.X < middle || anchor.X == middle && (row & 1) == 0 ? -1 : 1;
                var inwardBase = anchor + new Vector2(outward * baseSpacing, 0);
                var outwardBase = anchor - new Vector2(outward * baseSpacing, 0);
                var rear = anchor + new Vector2(outward * rearSpacing, 0);
                settlements[index * 2] = new SettlementSite(index * 2 + 1, index + 1, inwardBase, inwardBase + legionOffset, true);
                settlements[index * 2 + 1] = new SettlementSite(index * 2 + 2, index + 1, outwardBase, outwardBase + legionOffset, false);
                retreats[index] = new RetreatSite(index + 1, index + 1, rear, rear + legionOffset);
            }

            // 지형 무늬는 표현 전용이며 정착·철수 좌표와 무관하게 전역을 통행한다.
            return new WorldMapLayout(Array.Empty<MapObstacle>(), settlements, retreats);
        }

        public bool TryGetSettlementSite(int id, out SettlementSite site)
        {
            site = id > 0 && id <= SettlementSites.Count ? SettlementSites[id - 1] : default;
            return site.Id != 0;
        }

        public bool TryGetRetreatSite(int id, out RetreatSite site)
        {
            site = id > 0 && id <= RetreatSites.Count ? RetreatSites[id - 1] : default;
            return site.Id != 0;
        }

        public bool OverlapsObstacle(Vector2 position, float radius)
        {
            for (int index = 0; index < Obstacles.Count; index++)
            {
                MapObstacle obstacle = Obstacles[index];
                float distance = obstacle.Radius + radius;
                if (Vector2.DistanceSquared(obstacle.Position, position) < distance * distance) return true;
            }
            return false;
        }
    }

    public readonly struct MapObstacle
    {
        public readonly Vector2 Position;
        public readonly float Radius;
        internal MapObstacle(Vector2 position, float radius) { Position = position; Radius = radius; }
    }

    public readonly struct SettlementSite
    {
        public readonly int Id, RegionId;
        public readonly Vector2 Position, LegionPosition;
        public readonly bool IsInner;
        internal SettlementSite(int id, int regionId, Vector2 position, Vector2 legionPosition, bool isInner)
        { Id = id; RegionId = regionId; Position = position; LegionPosition = legionPosition; IsInner = isInner; }
    }

    public readonly struct RetreatSite
    {
        public readonly int Id, RegionId;
        public readonly Vector2 Position, LegionPosition;
        internal RetreatSite(int id, int regionId, Vector2 position, Vector2 legionPosition)
        { Id = id; RegionId = regionId; Position = position; LegionPosition = legionPosition; }
    }
}

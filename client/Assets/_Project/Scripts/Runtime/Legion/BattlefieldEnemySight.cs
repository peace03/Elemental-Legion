using System.Collections.Generic;
using UnityEngine;
using Vector2 = System.Numerics.Vector2;

namespace ElementalLegion.Client.Legion
{
    /// <summary>현재 관측에 포함된 상대 원소가 내 원소의 시야 안에 있는지 확인한다.</summary>
    internal sealed class BattlefieldEnemySight
    {
        private readonly Dictionary<Vector2Int, int> cells = new();
        private readonly List<(Vector2 Position, int Next)> ownUnits = new();

        internal bool HasEnemy(SnapshotTimeline timeline, int playerId, float radius)
        {
            cells.Clear();
            ownUnits.Clear();
            for (int index = 0; index < timeline.Count; index++)
            {
                if (!timeline.TryGetVisibleLatest(index, out var unit) || unit.OwnerId != playerId || unit.Ghost) continue;
                Vector2Int cell = Cell(unit.Position, radius);
                cells.TryGetValue(cell, out int next);
                ownUnits.Add((unit.Position, next));
                cells[cell] = ownUnits.Count;
            }
            if (ownUnits.Count == 0) return false;

            float radiusSquared = radius * radius;
            for (int index = 0; index < timeline.Count; index++)
            {
                if (!timeline.TryGetVisibleLatest(index, out var unit) || unit.OwnerId <= 0 || unit.OwnerId == playerId || unit.Ghost) continue;
                Vector2Int cell = Cell(unit.Position, radius);
                // 칸의 폭이 시야 반경과 같으므로 인접한 8칸까지 확인하면 된다.
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        cells.TryGetValue(cell + new Vector2Int(x, y), out int head);
                        for (int next = head; next != 0; next = ownUnits[next - 1].Next)
                            if (Vector2.DistanceSquared(unit.Position, ownUnits[next - 1].Position) <= radiusSquared)
                                return true;
                    }
            }
            return false;
        }

        private static Vector2Int Cell(Vector2 point, float radius) =>
            new(Mathf.FloorToInt(point.X / radius), Mathf.FloorToInt(point.Y / radius));
    }
}

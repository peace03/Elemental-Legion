using System;
using System.Collections.Generic;
using System.Numerics;
using ElementalLegion.Shared.Data;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>고정 크기 월드의 공간 해시 격자다. 머리·연결 배열을 재사용하고 실제 원 거리로 후보를 거른다.</summary>
    internal sealed class SpatialGrid
    {
        private const int TargetSubdivisions = 8;
        private const int TargetSubcells = TargetSubdivisions * TargetSubdivisions;
        private const int CrowdedCellSize = 64;
        private const int MixedOwners = int.MinValue;
        private readonly int width;
        private readonly float cellSize;
        private readonly float targetCellSize;
        private readonly int[] heads;
        private readonly List<int> occupied = new List<int>();
        private int[] next = Array.Empty<int>();
        private TargetCell[] targetCells = Array.Empty<TargetCell>();
        private TargetSubcell[] targetSubcells = Array.Empty<TargetSubcell>();
        private TargetCandidate[] targetCandidates = Array.Empty<TargetCandidate>();
        private List<UnitState> units;

        private struct TargetCell
        {
            internal int Owner;
            internal int Split;
            internal bool HasWounded, HasCaptain;
            internal Vector2 Min, Max;
        }

        private struct TargetSubcell
        {
            internal int FirstPlusOne;
            internal int Owner;
            internal bool HasWounded, HasCaptain;
            internal Vector2 Min, Max;
        }

        private struct TargetCandidate
        {
            internal Vector2 Position;
            internal int Owner, Id, Next;
            internal bool Alive, Wounded, Protected, Captain;
        }

        internal readonly struct OwnerDistance
        {
            internal readonly int Owner;
            internal readonly float Squared;
            internal OwnerDistance(int owner, float squared) { Owner = owner; Squared = squared; }
        }

        internal SpatialGrid(float mapSize, float cellSize)
        {
            this.cellSize = cellSize;
            targetCellSize = cellSize / TargetSubdivisions;
            width = (int)Math.Ceiling(mapSize / cellSize) + 1;
            heads = new int[checked(width * width)];
        }
        internal void Rebuild(List<UnitState> source)
        {
            units = source;
            if (next.Length < source.Count) next = new int[Math.Max(source.Count, Math.Max(16, next.Length * 2))];
            foreach (int cell in occupied) heads[cell] = 0;
            occupied.Clear();
            for (int i = 0; i < source.Count; i++)
            {
                UnitState unit = source[i];
                if (unit.Health <= 0) continue;
                int cell = Cell(unit.Position.X) + width * Cell(unit.Position.Y);
                if (heads[cell] == 0) occupied.Add(cell);
                next[i] = heads[cell] - 1;
                heads[cell] = i + 1;
            }
        }
        // 소유권을 거른 뒤에도 기존 칸과 역삽입 순서로 결과를 유지한다.
        internal void Query(Vector2 center, float radius, List<UnitState> result, int? ownerId = null, bool sameOwner = true)
        {
            result.Clear();
            float squared = radius * radius;
            int minX = Cell(center.X - radius), maxX = Cell(center.X + radius), minY = Cell(center.Y - radius), maxY = Cell(center.Y + radius);
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                    for (int index = heads[x + width * y] - 1; index >= 0; index = next[index])
                    {
                        UnitState unit = units[index];
                        if (unit.Dormant || ownerId.HasValue && (unit.OwnerId == ownerId.GetValueOrDefault()) != sameOwner) continue;
                        if (unit.Health > 0 && Vector2.DistanceSquared(center, unit.Position) <= squared) result.Add(unit);
                    }
        }
        internal void MarkVisible(Vector2 center, float radius, ulong mask)
        {
            float squared = radius * radius;
            int minX = Cell(center.X - radius), maxX = Cell(center.X + radius), minY = Cell(center.Y - radius), maxY = Cell(center.Y + radius);
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                    for (int index = heads[x + width * y] - 1; index >= 0; index = next[index])
                    {
                        UnitState unit = units[index];
                        if ((unit.VisibleTo & mask) == 0 && unit.Health > 0 && Vector2.DistanceSquared(center, unit.Position) <= squared) unit.VisibleTo |= mask;
                    }
        }

        /// <summary>처리 순서에 무관한 핵 후보의 소유자와 거리를 함께 구한다.</summary>
        internal void QueryPlayerDistances(Vector2 center, float radius, float squaredLimit, bool refined, List<OwnerDistance> result)
        {
            result.Clear();
            int minX = Cell(center.X - radius), maxX = Cell(center.X + radius);
            int minY = Cell(center.Y - radius), maxY = Cell(center.Y + radius);
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    int head = heads[x + width * y] - 1;
                    if (head < 0) continue;
                    if (refined)
                    {
                        TargetCell cell = targetCells[head];
                        if (cell.Owner == -1) continue;
                        if (cell.Split >= 0)
                        {
                            QueryPlayerSubcells(cell.Split, center, squaredLimit, result);
                            continue;
                        }
                    }
                    for (int index = head; index >= 0; index = next[index])
                    {
                        UnitState unit = units[index];
                        if (unit.OwnerId < 0 || unit.Health <= 0) continue;
                        float squared = Vector2.DistanceSquared(center, unit.Position);
                        if (squared <= squaredLimit) result.Add(new OwnerDistance(unit.OwnerId, squared));
                    }
                }
        }

        private void QueryPlayerSubcells(int split, Vector2 center, float squaredLimit, List<OwnerDistance> result)
        {
            int start = split * TargetSubcells;
            for (int i = start; i < start + TargetSubcells; i++)
            {
                ref TargetSubcell cell = ref targetSubcells[i];
                if (cell.FirstPlusOne == 0 || cell.Owner == -1 || DistanceToBounds(center, cell.Min, cell.Max) > squaredLimit) continue;
                for (int index = cell.FirstPlusOne - 1; index >= 0; index = targetCandidates[index].Next)
                {
                    ref TargetCandidate candidate = ref targetCandidates[index];
                    if (candidate.Owner < 0 || !candidate.Alive) continue;
                    float squared = Vector2.DistanceSquared(center, candidate.Position);
                    if (squared <= squaredLimit) result.Add(new OwnerDistance(candidate.Owner, squared));
                }
            }
        }
        internal void MarkVisible(CameraSight sight, ulong mask)
        {
            int minX = Cell(sight.Min.X), maxX = Cell(sight.Max.X), minY = Cell(sight.Min.Y), maxY = Cell(sight.Max.Y);
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                    for (int index = heads[x + width * y] - 1; index >= 0; index = next[index])
                    {
                        UnitState unit = units[index];
                        if ((unit.VisibleTo & mask) == 0 && sight.Contains(unit.Position)) unit.VisibleTo |= mask;
                    }
        }

        // 오라 처리 후 표적을 고르는 동안에만 쓴다. 체력과 소유자가 바뀌면 다음 탐색 전에 다시 만든다.
        internal void PrepareTargetSearch(GameRules rules)
        {
            if (targetCells.Length < next.Length)
            {
                targetCells = new TargetCell[next.Length];
                targetCandidates = new TargetCandidate[next.Length];
            }

            int splitCount = 0;
            foreach (int cell in occupied)
            {
                int head = heads[cell] - 1;
                int count = 0;
                int owner = units[head].OwnerId;
                bool hasWounded = false, hasCaptain = false;
                Vector2 min = units[head].Position, max = min;
                for (int index = head; index >= 0; index = next[index])
                {
                    UnitState unit = units[index];
                    bool wounded = unit.Health < unit.MaxHealth;
                    // 전향 가능 원소는 표적이 될 수 없으므로 살아 있지 않은 후보로 둔다.
                    targetCandidates[index] = new TargetCandidate { Position = unit.Position, Owner = unit.OwnerId,
                        Id = unit.Id, Alive = unit.Health > 0 && !unit.Dormant, Wounded = wounded, Protected = unit.Protected, Captain = unit.Captain };
                    if (unit.OwnerId != owner) owner = MixedOwners;
                    hasWounded |= wounded;
                    hasCaptain |= unit.Captain;
                    min = Vector2.Min(min, unit.Position);
                    max = Vector2.Max(max, unit.Position);
                    count++;
                }
                targetCells[head] = new TargetCell { Owner = owner, Split = count >= CrowdedCellSize ? splitCount++ : -1,
                    HasWounded = hasWounded, HasCaptain = hasCaptain, Min = min, Max = max };
            }

            int cells = splitCount * TargetSubcells;
            if (cells > targetSubcells.Length) targetSubcells = new TargetSubcell[Math.Max(cells, targetSubcells.Length * 2)];
            else Array.Clear(targetSubcells, 0, cells);

            foreach (int cell in occupied)
            {
                int head = heads[cell] - 1;
                int split = targetCells[head].Split;
                if (split >= 0) SplitTargetCell(head, cell % width, cell / width, split);
            }
        }

        private void SplitTargetCell(int head, int x, int y, int split)
        {
            Vector2 origin = new Vector2(x * cellSize, y * cellSize);
            int start = split * TargetSubcells;
            for (int index = head; index >= 0; index = next[index])
            {
                ref TargetCandidate candidate = ref targetCandidates[index];
                int column = TargetBandIndex(candidate.Position.X - origin.X);
                int row = TargetBandIndex(candidate.Position.Y - origin.Y);
                ref TargetSubcell subcell = ref targetSubcells[start + column + TargetSubdivisions * row];
                if (subcell.FirstPlusOne == 0)
                {
                    subcell.Owner = candidate.Owner;
                    subcell.Min = subcell.Max = candidate.Position;
                }
                else
                {
                    if (subcell.Owner != candidate.Owner) subcell.Owner = MixedOwners;
                    subcell.Min = Vector2.Min(subcell.Min, candidate.Position);
                    subcell.Max = Vector2.Max(subcell.Max, candidate.Position);
                }
                subcell.HasWounded |= candidate.Wounded;
                subcell.HasCaptain |= candidate.Captain;
                candidate.Next = subcell.FirstPlusOne - 1;
                subcell.FirstPlusOne = index + 1;
            }
        }

        /// <summary>PrepareTargetSearch가 만든 후보에서 정확한 거리와 ID로 표적을 고른다.</summary>
        /// <param name="captainOnly">참이면 적 대장만 후보로 본다. 사거리 안 대장 우선 공격에 쓴다.</param>
        internal UnitState FindNearest(UnitState source, float range, float leash, bool heal, float homeRadius = 0, bool captainOnly = false)
        {
            float radius = range + leash;
            float bestDistance = radius * radius;
            float homeDistanceSquared = homeRadius > 0 ? homeRadius * homeRadius : leash > 0 ? bestDistance : 0;
            UnitState best = null;
            int minX = Cell(source.Position.X - radius), maxX = Cell(source.Position.X + radius);
            int minY = Cell(source.Position.Y - radius), maxY = Cell(source.Position.Y + radius);
            Vector2 focus = source.Position;
            if (homeDistanceSquared > 0)
            {
                Vector2 fromHome = focus - source.Home;
                float fromHomeSquared = fromHome.LengthSquared();
                // 홈 반경 밖에서는 유효 후보가 있을 수 있는 가장 가까운 경계부터 확인한다.
                if (fromHomeSquared > homeDistanceSquared)
                    focus = source.Home + fromHome * MathF.Sqrt(homeDistanceSquared / fromHomeSquared);
            }
            int firstX = Math.Max(minX, Math.Min(maxX, Cell(focus.X)));
            int firstY = Math.Max(minY, Math.Min(maxY, Cell(focus.Y)));
            FindInCell(firstX, firstY, focus, source, homeDistanceSquared, heal, captainOnly, ref best, ref bestDistance);
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    if (x == firstX && y == firstY || heads[x + width * y] == 0) continue;
                    FindInCell(x, y, focus, source, homeDistanceSquared, heal, captainOnly, ref best, ref bestDistance);
                }
            return best;
        }

        private void FindInCell(int x, int y, Vector2 focus, UnitState source, float homeDistanceSquared, bool heal, bool captainOnly,
            ref UnitState best, ref float bestDistance)
        {
            int head = heads[x + width * y] - 1;
            if (head < 0) return;
            ref TargetCell cell = ref targetCells[head];
            if (captainOnly && !cell.HasCaptain || !CanContainTarget(cell.Owner, cell.HasWounded, source.OwnerId, heal) ||
                DistanceToBounds(source.Position, cell.Min, cell.Max) > bestDistance ||
                homeDistanceSquared > 0 && DistanceToBounds(source.Home, cell.Min, cell.Max) > homeDistanceSquared) return;
            if (cell.Split < 0)
            {
                FindCandidates(head, false, source, homeDistanceSquared, heal, captainOnly, ref best, ref bestDistance);
                return;
            }

            int start = cell.Split * TargetSubcells;
            int first = start + TargetBandIndex(focus.X - x * cellSize) + TargetSubdivisions * TargetBandIndex(focus.Y - y * cellSize);
            FindInSubcell(first, source, homeDistanceSquared, heal, captainOnly, ref best, ref bestDistance);
            for (int index = start; index < start + TargetSubcells; index++)
                if (index != first) FindInSubcell(index, source, homeDistanceSquared, heal, captainOnly, ref best, ref bestDistance);
        }

        private void FindInSubcell(int index, UnitState source, float homeDistanceSquared, bool heal, bool captainOnly, ref UnitState best, ref float bestDistance)
        {
            ref TargetSubcell subcell = ref targetSubcells[index];
            if (subcell.FirstPlusOne == 0 || captainOnly && !subcell.HasCaptain || !CanContainTarget(subcell.Owner, subcell.HasWounded, source.OwnerId, heal) ||
                DistanceToBounds(source.Position, subcell.Min, subcell.Max) > bestDistance ||
                homeDistanceSquared > 0 && DistanceToBounds(source.Home, subcell.Min, subcell.Max) > homeDistanceSquared) return;
            FindCandidates(subcell.FirstPlusOne - 1, true, source, homeDistanceSquared, heal, captainOnly, ref best, ref bestDistance);
        }

        private void FindCandidates(int head, bool split, UnitState source, float homeDistanceSquared, bool heal, bool captainOnly,
            ref UnitState best, ref float bestDistance)
        {
            for (int index = head; index >= 0; index = split ? targetCandidates[index].Next : next[index])
            {
                ref TargetCandidate target = ref targetCandidates[index];
                if (!target.Alive || captainOnly && !target.Captain) continue;
                if (heal)
                {
                    if (target.Owner != source.OwnerId || !target.Wounded) continue;
                }
                else if (target.Owner == source.OwnerId || source.OwnerId >= 0 && target.Protected) continue;
                float distance = Vector2.DistanceSquared(source.Position, target.Position);
                if (distance > bestDistance || distance == bestDistance && best != null && target.Id >= best.Id) continue;
                if (homeDistanceSquared > 0 && Vector2.DistanceSquared(target.Position, source.Home) > homeDistanceSquared) continue;
                best = units[index]; bestDistance = distance;
            }
        }

        private static bool CanContainTarget(int owner, bool hasWounded, int sourceOwner, bool heal)
            => heal ? hasWounded && (owner == MixedOwners || owner == sourceOwner) : owner != sourceOwner;

        // 실제 후보 좌표로 만든 경계까지의 거리 하한으로 동률 후보를 보존한다.
        private static float DistanceToBounds(Vector2 point, Vector2 min, Vector2 max)
            => Vector2.DistanceSquared(point, Vector2.Clamp(point, min, max));

        private int TargetBandIndex(float offset) => Math.Max(0, Math.Min(TargetSubdivisions - 1, (int)(offset / targetCellSize)));

        private int Cell(float value) => Math.Max(0, Math.Min(width - 1, (int)Math.Floor(value / cellSize)));
    }
}

using System;
using System.Collections.Generic;
using System.Numerics;

namespace ElementalLegion.Shared.Sim
{
    /// <summary>고정 원형 건물의 바깥 후보점을 탐색해 지점 이동의 다음 경유점을 구한다.</summary>
    internal static class BuildingNavigation
    {
        private const int Sides = 16, MaxObstacles = 16, MaxNodes = Sides * MaxObstacles + 2, EdgeBudget = 8192;
        private const float Clearance = 0.001f;
        private const float TerrainRouteClearance = 0.01f;

        /// <summary>경로 탐색이 검사할 건물 묶음이다. 목록이 없으면 월드의 모든 건물·지형이다.</summary>
        private readonly struct Obstacles
        {
            private readonly WorldState world;
            private readonly List<BuildingState> nearby;
            internal Obstacles(WorldState world, List<BuildingState> nearby) { this.world = world; this.nearby = nearby; }
            internal int Count => nearby?.Count ?? world.ObstacleCount;
            internal BuildingState At(int index) => nearby != null ? nearby[index] : world.ObstacleAt(index);
        }

        internal static Vector2 Next(WorldState world, Vector2 start, Vector2 goal, Vector2 guardOrigin, float guardRadius,
            out Vector2 following, PlayerState observer = null)
            => Next(world, new Obstacles(world, null), start, goal, guardOrigin, guardRadius, out following, observer);

        /// <summary>원소 우회 경로가 필요한지 미리 본 결과다.</summary>
        internal enum NearbyRoute : byte
        {
            /// <summary>목표까지 직선이 열려 있다. 탐색하지 않는다.</summary>
            Clear,
            /// <summary>목표가 건물 안·맵 밖·수비 반경 밖이라 찾을 경로가 없다.</summary>
            Unreachable,
            /// <summary>직선이 막혀 탐색해야 한다.</summary>
            Search,
        }

        /// <summary>
        /// 원소 하나의 짧은 우회 경로용이다. 시작·목표를 잇는 선분 주변(<paramref name="margin"/>m)의 건물만
        /// <paramref name="buffer"/>에 모으고, 그 건물들로 탐색이 필요한지 판정한다. 범위 밖 건물에 걸리면 이동 충돌이 막고
        /// 다음 탐색에서 다시 고른다. 탐색 예산은 <see cref="NearbyRoute.Search"/>일 때만 쓴다.
        /// </summary>
        internal static NearbyRoute PrepareNearby(WorldState world, List<BuildingState> buffer, Vector2 start, Vector2 goal, float margin,
            Vector2 guardOrigin, float guardRadius)
        {
            buffer.Clear();
            Vector2 middle = (start + goal) * 0.5f;
            float reach = Vector2.Distance(start, goal) * 0.5f + margin;
            for (int index = 0; index < world.ObstacleCount; index++)
            {
                BuildingState building = world.ObstacleAt(index);
                if (!building.BlocksMovement) continue;
                float limit = reach + building.Radius;
                if (Vector2.DistanceSquared(middle, building.Position) < limit * limit) buffer.Add(building);
            }
            var set = new Obstacles(world, buffer);
            if (!Legal(world, set, goal, guardOrigin, guardRadius, null)) return NearbyRoute.Unreachable;
            return Blocking(set, start, goal, null) == null ? NearbyRoute.Clear : NearbyRoute.Search;
        }

        /// <summary><see cref="PrepareNearby"/>가 모은 건물로 다음 경유점을 찾는다. 길이 없으면 목표를 그대로 돌려준다.</summary>
        internal static Vector2 NextNearby(WorldState world, List<BuildingState> buffer, Vector2 start, Vector2 goal,
            Vector2 guardOrigin, float guardRadius)
            => Next(world, new Obstacles(world, buffer), start, goal, guardOrigin, guardRadius, out _, null);

        private static Vector2 Next(WorldState world, Obstacles set, Vector2 start, Vector2 goal, Vector2 guardOrigin, float guardRadius,
            out Vector2 following, PlayerState observer)
        {
            following = goal;
            // 건물 내부를 지정한 명령은 기존 충돌 처리로 표면까지 접근한 뒤 멈춘다.
            if (!Legal(world, set, goal, guardOrigin, guardRadius, observer)) return goal;
            if (Blocking(set, start, goal, observer) == null) return goal;
            Span<Vector2> nodes = stackalloc Vector2[MaxNodes];
            Span<float> costs = stackalloc float[MaxNodes];
            Span<int> previous = stackalloc int[MaxNodes];
            Span<byte> closed = stackalloc byte[MaxNodes];
            Span<int> obstacles = stackalloc int[MaxObstacles];
            costs.Fill(float.PositiveInfinity); previous.Fill(-1); closed.Clear();
            nodes[0] = start; nodes[1] = goal; costs[0] = 0;
            int count = 2, obstacleCount = 0, budget = EdgeBudget;
            // shortcut: 한 경로의 건물 16개와 간선 검사 수를 제한한다. 복잡한 미로가 필요해지면 전용 경로 그래프로 바꾼다.
            while (budget > 0)
            {
                int current = -1; float best = float.PositiveInfinity;
                for (int i = 0; i < count; i++)
                {
                    float score = costs[i] + Vector2.Distance(nodes[i], goal);
                    if (closed[i] == 0 && score < best) { best = score; current = i; }
                }
                if (current < 0) break;
                if (current == 1)
                {
                    int next = 1, after = 1;
                    while (previous[next] > 0)
                    {
                        after = next;
                        next = previous[next];
                    }
                    following = nodes[after];
                    return nodes[next];
                }
                closed[current] = 1;
                for (int next = 1; next < count && budget > 0; next++)
                {
                    if (closed[next] != 0) continue;
                    budget--;
                    BuildingState blocking = Blocking(set, nodes[current], nodes[next], observer);
                    if (blocking != null)
                    {
                        bool known = false;
                        for (int i = 0; i < obstacleCount; i++) if (obstacles[i] == blocking.Id) { known = true; break; }
                        if (known || obstacleCount == MaxObstacles) continue;
                        obstacles[obstacleCount++] = blocking.Id;
                        // 외접 다각형의 변도 원 밖에 두어 좌표 반올림으로 건물 안에 들어가지 않게 한다.
                        float radius = RoutingRadius(blocking) / MathF.Cos(MathF.PI / Sides) + Clearance;
                        for (int i = 0; i < Sides; i++)
                        {
                            float angle = i * (2 * MathF.PI / Sides);
                            Vector2 point = blocking.Position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
                            if (Legal(world, set, point, guardOrigin, guardRadius, observer)) nodes[count++] = point;
                        }
                        continue;
                    }
                    float cost = costs[current] + Vector2.Distance(nodes[current], nodes[next]);
                    if (cost < costs[next]) { costs[next] = cost; previous[next] = current; }
                }
            }
            following = start;
            return start;
        }

        /// <summary>빈 중심은 직전 완성된 관측과 자기 건물만 사용하며 원격 충돌로 정보를 얻지 않는다.</summary>
        internal static bool BlocksFor(BuildingState building, PlayerState observer)
            => building.BlocksMovement && (building.Id < 0 || observer == null || building.OwnerId == observer.Id || observer.View.CanSeePoint(building.Position));

        internal static Vector2 ResolveCenter(WorldState world, Vector2 center, PlayerState owner, float guardRadius, bool observedOnly = true)
        {
            PlayerState observer = observedOnly ? owner : null;
            var all = new Obstacles(world, null);
            if (Legal(world, all, center, owner.BasePosition, guardRadius, observer)) return center;
            Vector2 closest = center; float best = float.PositiveInfinity;
            // 건물 안의 중심을 가까운 합법 경계로 옮긴다. 목적지와 분대 소속은 바꾸지 않는다.
            for (int index = 0; index < world.ObstacleCount; index++)
            {
                BuildingState building = world.ObstacleAt(index);
                if (!BlocksFor(building, observer)) continue;
                Vector2 radial = center - building.Position;
                if (radial == Vector2.Zero) radial = owner.BasePosition - building.Position;
                if (radial == Vector2.Zero) radial = Vector2.UnitY;
                radial = Vector2.Normalize(radial);
                for (int i = -1; i < Sides; i++)
                {
                    float angle = i * (2 * MathF.PI / Sides);
                    Vector2 direction = i < 0 ? radial : new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                    Vector2 point = Vector2.Clamp(building.Position + direction * (building.Radius + Clearance), Vector2.Zero, new Vector2(world.Rules.MapSize));
                    if (guardRadius > 0) point = SquadSystem.ClampGuardPosition(world, owner, point);
                    float distance = Vector2.DistanceSquared(center, point);
                    if (distance < best && Legal(world, all, point, owner.BasePosition, guardRadius, observer))
                    { closest = point; best = distance; }
                }
            }
            return closest;
        }

        private static bool Legal(WorldState world, Obstacles set, Vector2 point, Vector2 guardOrigin, float guardRadius, PlayerState observer)
        {
            if (point.X < 0 || point.Y < 0 || point.X > world.Rules.MapSize || point.Y > world.Rules.MapSize ||
                guardRadius > 0 && Vector2.DistanceSquared(point, guardOrigin) > guardRadius * guardRadius + Clearance) return false;
            for (int index = 0; index < set.Count; index++)
            {
                BuildingState building = set.At(index);
                if (BlocksFor(building, observer) && Vector2.DistanceSquared(point, building.Position) < building.Radius * building.Radius) return false;
            }
            return true;
        }

        private static BuildingState Blocking(Obstacles set, Vector2 start, Vector2 end, PlayerState observer)
        {
            float fraction = 1; BuildingState obstacle = null;
            for (int index = 0; index < set.Count; index++)
            {
                BuildingState building = set.At(index);
                if (!BlocksFor(building, observer)) continue;
                float radius = building.Radius;
                // 큰 지형에서는 접선 부근에서 틱마다 좌표를 반올림하므로 경로가 직선과 우회를 반복하지 않게 여유를 둔다.
                if (building.Id < 0)
                {
                    float routeRadius = RoutingRadius(building);
                    if (Vector2.DistanceSquared(start, building.Position) >= routeRadius * routeRadius &&
                        Vector2.DistanceSquared(end, building.Position) >= routeRadius * routeRadius) radius = routeRadius;
                }
                float limit = CircleCollision.Limit(start, end - start, building.Position, radius, fraction);
                if (limit < fraction) { fraction = limit; obstacle = building; }
            }
            return obstacle;
        }

        private static float RoutingRadius(BuildingState building) => building.Radius + (building.Id < 0 ? TerrainRouteClearance : 0);
    }
}

using System.Numerics;
using ElementalLegion.Shared.Sim;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>밀집 전투에서 공간 후보를 좁힐 때 기존 거리와 후보 순서를 유지하는지 확인한다.</summary>
public sealed class SpatialGridCombatTests
{
    [Theory]
    [InlineData(10f)]
    [InlineData(3.7f)]
    public void TargetSearchMatchesBruteForceForCrowdedCellsAndWorldEdges(float cellSize)
    {
        const float mapSize = 40;
        var rules = GameRulesTests.Rules();
        var grid = new SpatialGrid(mapSize, cellSize);
        var random = new Random(29);
        var units = new List<UnitState>();
        Vector2[] clusters = [new(0.5f), new(9.75f, 10.25f), new(20), new(39.5f)];
        foreach (Vector2 center in clusters)
        {
            for (int index = 0; index < 180; index++)
            {
                Vector2 position = Vector2.Clamp(center + new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 3,
                    Vector2.Zero, new Vector2(mapSize));
                int element = index % rules.Elements.Count;
                float health = index % 11 == 0 ? 0 : rules.Elements[element].Hp - (index % 5 == 0 ? 1 : 0);
                var unit = new UnitState(units.Count + 1, index % 4 - 1, element, position, health, false, false, false, rules.Elements.Count)
                {
                    Protected = index % 7 == 0,
                    // 생성자는 받은 체력을 최대 체력으로 쓰므로 부상 판정 기준인 원소 기본 체력을 따로 둔다.
                    MaxHealth = rules.Elements[element].Hp,
                    Home = Vector2.Clamp(center + new Vector2(1, -1), Vector2.Zero, new Vector2(mapSize))
                };
                units.Add(unit);
            }
        }
        grid.Rebuild(units);
        grid.PrepareTargetSearch(rules);
        var distances = new List<SpatialGrid.OwnerDistance>();

        foreach (UnitState source in units.Where(unit => unit.Health > 0).Where((_, index) => index % 9 == 0))
        foreach ((float range, float leash, bool heal, float homeRadius) in new[]
        {
            (0f, 0f, false, 0f), (1f, 0f, false, 0f), (1.5f, 0f, true, 0f),
            (3f, 2f, false, 0f), (9f, 0f, false, 1.5f)
        })
        {
            float radius = range + leash;
            float homeLimit = homeRadius > 0 ? homeRadius : leash > 0 ? radius : float.PositiveInfinity;
            UnitState? expected = units.Where(target => target.Health > 0 && (heal
                    ? target.OwnerId == source.OwnerId && target.Health < rules.Elements[target.Element].Hp
                    : target.OwnerId != source.OwnerId && (source.OwnerId < 0 || !target.Protected)))
                .Select(target => (Target: target, Distance: Vector2.DistanceSquared(source.Position, target.Position)))
                .Where(pair => pair.Distance <= radius * radius && Vector2.DistanceSquared(source.Home, pair.Target.Position) <= homeLimit * homeLimit)
                .OrderBy(pair => pair.Distance).ThenBy(pair => pair.Target.Id).Select(pair => pair.Target).FirstOrDefault();
            Assert.Same(expected, grid.FindNearest(source, range, leash, heal, homeRadius));
        }

        foreach (Vector2 center in clusters)
        {
            const float radius = 1.5f;
            const float squaredLimit = 1f;
            var expected = units.Where(unit => unit.OwnerId >= 0 && unit.Health > 0)
                .Select(unit => (unit.OwnerId, Squared: Vector2.DistanceSquared(center, unit.Position)))
                .Where(candidate => candidate.Squared <= squaredLimit)
                .OrderBy(candidate => candidate.OwnerId).ThenBy(candidate => candidate.Squared).ToArray();
            foreach (bool refined in new[] { false, true })
            {
                grid.QueryPlayerDistances(center, radius, squaredLimit, refined, distances);
                Assert.Equal(expected, distances.OrderBy(candidate => candidate.Owner).ThenBy(candidate => candidate.Squared)
                    .Select(candidate => (candidate.Owner, candidate.Squared)));
            }
        }
    }

    [Fact]
    public void OutsideHomeRadiusFindsBoundaryTargetWithLowestIdInCrowdedCell()
    {
        var rules = GameRulesTests.Rules();
        var source = new UnitState(10, 1, 0, new Vector2(20.5f, 10), 50, false, false, false, rules.Elements.Count)
        {
            Home = new Vector2(11, 10)
        };
        var nearestOutsideHome = new UnitState(1, 2, 0, new Vector2(18, 10), 50, false, false, false, rules.Elements.Count);
        var lowerId = new UnitState(2, 2, 0, new Vector2(15, 10), 50, false, false, false, rules.Elements.Count);
        var higherId = new UnitState(3, 2, 0, lowerId.Position, 50, false, false, false, rules.Elements.Count);
        var units = new List<UnitState> { source, nearestOutsideHome, lowerId, higherId };
        for (int index = 0; index < 80; index++)
            units.Add(new UnitState(11 + index, 1, 0, new Vector2(10.1f + index / 10f, 10.5f), 50,
                false, false, false, rules.Elements.Count));
        var grid = new SpatialGrid(40, 10);
        grid.Rebuild(units);
        grid.PrepareTargetSearch(rules);

        Assert.Same(lowerId, grid.FindNearest(source, range: 8, leash: 0, heal: false, homeRadius: 4));
    }

    [Fact]
    public void OwnerFilterKeepsLegacyCellAndInsertionOrderIncludingRadiusBoundary()
    {
        float[] coordinates = [11, 10, 8, 9, 10, 12, 9, 10];
        int[] owners = [1, 2, 2, 1, 1, 2, 2, -1];
        var units = new List<UnitState>();
        for (int index = 0; index < 64; index++)
        {
            int slot = index % coordinates.Length;
            units.Add(new UnitState(index + 1, owners[slot], 0, new Vector2(coordinates[slot], 10), 50,
                false, false, false, 1));
        }
        var grid = new SpatialGrid(40, 10);
        grid.Rebuild(units);
        units[0].Health = 0;
        var allies = new List<UnitState>();
        var enemies = new List<UnitState>();
        grid.Query(new Vector2(10), 2, allies, ownerId: 1, sameOwner: true);
        grid.Query(new Vector2(10), 2, enemies, ownerId: 1, sameOwner: false);

        var originalOrder = units.Where(unit => unit.Health > 0 && Vector2.DistanceSquared(unit.Position, new Vector2(10)) <= 4)
            .OrderBy(unit => MathF.Floor(unit.Position.X / 10)).ThenByDescending(unit => unit.Id).ToArray();
        Assert.Equal(originalOrder.Where(unit => unit.OwnerId == 1), allies);
        Assert.Equal(originalOrder.Where(unit => unit.OwnerId != 1), enemies);
    }
}

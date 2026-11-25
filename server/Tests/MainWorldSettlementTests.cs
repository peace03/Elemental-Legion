using System.Numerics;
using ElementalLegion.Server;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using Xunit;

namespace ElementalLegion.Tests;

public sealed class MainWorldSettlementTests
{
    [Theory]
    [InlineData(2, 0)]
    [InlineData(8, 2)]
    [InlineData(15, 0)]
    [InlineData(15, 6)]
    public void AutomaticAdmissionAssignsSeparateSafeRegionsToHumansAndAi(int total, int ai)
    {
        var rules = GameRulesTests.Rules().ForRoom(total);
        var world = new NetworkWorld(rules, new NetworkSettings(GameRulesTests.Data()), "normal", false, mainMap: true);
        int humans = total - ai;
        int element = rules.StartingElements[0];
        var homes = new Vector2[total];
        for (int index = 0; index < humans; index++)
        {
            Assert.Equal(JoinFailure.None, world.TryJoin(element, out int owner, $"군단 {index + 1}"));
            homes[index] = world.World.GetView(owner).BasePosition;
        }
        Assert.Equal(JoinFailure.None, world.AddAiOpponents(ai, element));
        Assert.Equal(total, world.World.PlayerCount);
        Assert.Equal(humans, world.ConnectedCount);
        Assert.Equal(ai, world.LivingAiCount);
        for (int index = humans; index < total; index++)
            homes[index] = world.World.GetView(index + 1).BasePosition;
        var layout = Assert.IsType<WorldMapLayout>(world.World.MapLayout);
        Assert.Equal(total, homes.Select(home => Assert.Single(layout.SettlementSites, site => site.Position == home).RegionId).Distinct().Count());
        for (int first = 0; first < homes.Length; first++)
            for (int second = first + 1; second < homes.Length; second++)
                Assert.True(Vector2.Distance(homes[first], homes[second]) >= rules.RoomMinBaseDistance);
        Assert.Equal(JoinFailure.WorldFull, world.TryJoin(element, out _));
    }
}

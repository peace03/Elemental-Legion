using System.Reflection;
using ElementalLegion.Shared.Sim;

namespace ElementalLegion.Tests;

/// <summary>
/// 전향 중심 규칙(대장·양성 목록) 이전을 전제로 한 테스트가 규칙과 무관한 검증을 이어 가도록 돕는다.
/// </summary>
internal static class RuleTestSupport
{
    internal static WorldState State(SimulationWorld world) =>
        (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;

    /// <summary>시작 양성 목록은 주력 원소뿐이다. 다른 원소 양성을 검증하는 테스트는 모든 원소를 목록에 넣는다.</summary>
    internal static void GrantRoster(SimulationWorld world, params int[] players)
    {
        WorldState state = State(world);
        foreach (PlayerState player in state.Players)
            if (players.Length == 0 || System.Array.IndexOf(players, player.Id) >= 0)
                player.Roster = (1UL << state.Rules.Elements.Count) - 1;
    }
}

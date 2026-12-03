using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using ElementalLegion.Server;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using Xunit;

namespace ElementalLegion.Tests;

public sealed class AiMatchTests
{


    [Fact]
    public void AiBuildsTrainsAndRalliesFromTheNormalStart()
    {
        var json = GameRulesTests.Data().Root;
        // 새 시작 병력의 조기 승리가 건설·양성 흐름의 검증을 끝내지 않도록 본진을 유지한다.
        json["buildings"]!["base"]!["hp"] = 100000;
        var data = new GameDataDocument(json.ToString());
        var rules = new GameRules(data).ForRoom(2);
        var match = new NetworkWorld(rules, new NetworkSettings(data));
        int element = rules.StartingElements[0];
        Assert.Equal(JoinFailure.None, match.TryJoin(element, out int human));
        Assert.Equal(JoinFailure.None, match.AddAiOpponents(1, element));
        int ai = Assert.Single(match.World.GetView(human).Standings, standing => standing.Nickname == "AI 군단 1").PlayerId;
        var view = match.World.GetView(ai);
        Assert.Equal(0, view.CoreBalance);
        for (int tick = 0; tick < 240 * rules.TickRate && (view.TrainedCount == 0 || view.GarrisonArrivals <= rules.StartGarrisonUnitCount); tick++) match.Step();
        Assert.True(view.NatureForge, $"양성소 미완성. 핵 {view.CoreBalance}, 시설 {view.OwnBuildingCount}, 위치 {view.LegionPosition}, 인구 {view.Population}, 전향 {view.ConvertedCount}, 틱 {view.Tick}.");
        Assert.True(view.TrainedCount > 0, $"양성 미완료. 핵 {view.CoreBalance}, 인구 {view.Population}/{view.PopulationCap}, 예약 {view.ReservedPopulation}, 양성 {view.IsTraining}, 합류 {view.GarrisonArrivals}, 시설 {view.OwnBuildingCount}, 틱 {view.Tick}.");
        Assert.True(view.GarrisonArrivals > 0);

        var directory = Directory.CreateTempSubdirectory("elemental-ai-save-");
        try
        {
            var store = new FileWorldStore(directory.FullName, rules);
            string id = Guid.NewGuid().ToString("N");
            store.Save(new WorldSave(id, match.World.CaptureCheckpoint(), new() { [Guid.NewGuid().ToString("N")] = human },
                match.NextPlayerId, "AI 검증", 2, 2, AiOwners: [ai]));
            var saved = Assert.IsType<WorldSave>(store.Load(id));
            var restored = new NetworkWorld(rules, new NetworkSettings(data), saved.World, saved.NextPlayerId, aiOwners: saved.AiOwners);
            Assert.Equal(new[] { ai }, saved.AiOwners);
            Assert.Equal(1, restored.LivingAiCount);
            Assert.True(restored.TryResume(human));
            Assert.Contains(restored.World.GetView(human).Standings, standing => standing.PlayerId == ai);
        }
        finally { directory.Delete(recursive: true); }
    }
}

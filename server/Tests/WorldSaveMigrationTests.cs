using System.Numerics;
using System.Diagnostics;
using System.Reflection;
using ElementalLegion.Server;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>명시적인 구형 이관이 상태와 원본 파일을 보존하는지 검사한다.</summary>
public sealed class WorldSaveMigrationTests
{
    private static string Root => FindRoot();
    private static string SourceData => Path.Combine(Root, "server/Tests/Fixtures/main-world-v1-gamedata.json");
    private static string TargetData => Path.Combine(Root, "shared/Data/gamedata.json");
    // 696adb6(v37, 스키마 5) 시점의 gamedata. 공용 이동속도 강화(forgeMoveSpeed)가 없다.
    private static string V37Data => Path.Combine(Root, "server/Tests/Fixtures/v37-gamedata.json");
    // aeea1bf(v38, 스키마 6) 시점의 gamedata와 그 코드가 실제로 저장한 월드. 양성소 여러 채 키가 없다.
    private static string V38Data => Path.Combine(Root, "server/Tests/Fixtures/v38-gamedata.json");
    private static string V38World => Path.Combine(Root, "server/Tests/Fixtures/v38-schema6-world.json");

    [Fact]
    public void LegacyDemolitionUsesSourceConstructionCostWhenTargetPriceChanges()
    {
        var rules = GameRulesTests.Rules();
        var simulation = new SimulationWorld(rules, WorldCoreTests.Setup(), 7);
        Assert.Equal(CommandAdmission.Accepted, simulation.TryEnqueue(1, SimCommand.Build(1, BuildingKind.Collector, 216, 200)));
        simulation.Step();
        for (long remaining = rules.BuildingConstructionTicks(BuildingKind.Collector); remaining > 0; remaining--) simulation.Step();
        JObject source = ToLegacy(JObject.FromObject(simulation.CaptureCheckpoint()));
        JObject data = JObject.Parse(File.ReadAllText(TargetData));
        data["buildings"]!["collector"]!["cost"] = 30;
        var updatedRules = new GameRules(new GameDataDocument(data.ToString()));

        WorldCheckpoint migrated = WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), updatedRules);
        var restored = SimulationWorld.RestoreCheckpoint(updatedRules, migrated);
        Assert.True(restored.TryResumeGhost(1));
        var view = restored.GetView(1);
        long balance = view.CoreBalance;
        int collector = view.Buildings.Single(building => building.Kind == BuildingKind.Collector).Id;
        Assert.Equal(CommandAdmission.Accepted, restored.TryEnqueue(1, SimCommand.Demolish(1, collector)));
        restored.Step();
        Assert.Equal(balance + 10, view.CoreBalance);
    }

    [Fact]
    public void SharedTrainingQueueSplitsIntoForgeLanesAndStartsTheIdleForgeAtMigration()
    {
        var rules = GameRulesTests.Rules();
        JObject source = LegacyWorld(rules);
        // 공용 대기열 [물(양성 중), 빛]은 응집로 [물]과 점화로 [빛]으로 나뉜다. 점화로가 없으면 빛은 환불하고 비운다.
        var light = (JObject)source["Players"]![0]!["Training"]![1]!;
        light["Element"] = rules.ElementIndex("light");
        light["Cost"] = (int)SourceRules().Root.SelectToken("economy.energyUnitCost")!;
        var result = JObject.FromObject(WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), rules));
        var lanes = result["Players"]![0]!["TrainingLanes"]!;
        long tick = (long)source["Tick"]!;
        int water = rules.ElementIndex("water");
        JToken nature = Assert.Single(lanes);
        int forgeId = (int)((JArray)result["Buildings"]!).Single(building => (int)building["Kind"]! == (int)BuildingKind.NatureForge)["Id"]!;
        Assert.Equal(forgeId, (int)nature["BuildingId"]!);
        Assert.Equal(7UL, (ulong)Assert.Single((JArray)nature["Orders"]!)["Id"]!);
        Assert.Equal(tick, (long)nature["StartTick"]!);
        Assert.Equal(tick + (long)Math.Ceiling(rules.TrainingSeconds(water, water) * rules.TickRate), (long)nature["EndTick"]!);
        Assert.Equal((long)source["Players"]![0]!["Cores"]! + (long)light["Cost"]!, (long)result["Players"]![0]!["Cores"]!);
    }

    [Fact]
    public void UpgradePreservesExistingAssetsWithoutRegrantingRewards()
    {
        var rules = GameRulesTests.Rules();
        JObject source = LegacyWorld(rules);
        source["Units"]![0]!["Health"] = rules.Elements[rules.ElementIndex("water")].Hp - 5;
        source["Units"]![0]!["Statuses"]![0] = new JObject { ["Expires"] = 6.25, ["Amount"] = 0.25, ["Dps"] = 0.5,
            ["Owner"] = 1, ["Source"] = 1, ["Element"] = rules.ElementIndex("water"), ["LegionOwner"] = 1 };
        source["Units"]![0]!["LastHitTimes"]![0] = 4.5;
        source["Units"]![0]!["LastHitOwners"]![0] = 1;
        var before = (JObject)source.DeepClone();
        var result = JObject.FromObject(WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), rules));
        Assert.Equal(WorldCheckpoint.CurrentSchema, (int)result["SchemaVersion"]!);
        Assert.Equal(before["Tick"], result["Tick"]);
        Assert.Equal(before["NextId"], result["NextId"]);
        Assert.Equal(before["NextBuildingId"], result["NextBuildingId"]);
        Assert.Equal(before["NextAreaId"], result["NextAreaId"]);
        Assert.True(JToken.DeepEquals(before["Cores"], result["Cores"]));
        Assert.Equal(before["Buildings"]![0]!["Position"], result["Buildings"]![0]!["Position"]);
        foreach (JProperty field in ((JObject)before["Units"]![0]!["Statuses"]![0]!).Properties())
            Assert.Equal(field.Value, result["Units"]![0]!["Statuses"]![0]![field.Name]);
        Assert.Equal(before["Units"]![0]!["LastHitTimes"], result["Units"]![0]!["LastHitTimes"]);
        Assert.Equal(before["Units"]![0]!["LastHitOwners"], result["Units"]![0]!["LastHitOwners"]);
        var player = result["Players"]![0]!;
        Assert.Equal(before["Players"]![0]!["Cores"], player["Cores"]);
        Assert.Equal(before["Players"]![0]!["Explored"], player["Explored"]);
        Assert.Equal(10UL, (ulong)player["NextTrainingOrderId"]!);
        // 물·불은 모두 응집로 대기열로 옮겨지고 점화로 대기열은 비어 있다.
        var lane = player["TrainingLanes"]![0]!;
        Assert.Single((JArray)player["TrainingLanes"]!);
        Assert.Equal(7UL, (ulong)lane["Orders"]![0]!["Id"]!);
        Assert.Equal(9UL, (ulong)lane["Orders"]![1]!["Id"]!);
        Assert.Equal((long)before["Tick"]!, (long)lane["StartTick"]!);
        Assert.Equal((long)Math.Ceiling(rules.TrainingSeconds(rules.ElementIndex("water"), rules.ElementIndex("water")) * rules.TickRate),
            (long)lane["EndTick"]! - (long)lane["StartTick"]!);
        var oldUnits = (JArray)before["Units"]!;
        var units = (JArray)result["Units"]!;
        Assert.Equal(oldUnits.Count, units.Count);
        for (int i = 0; i < units.Count; i++)
        {
            Assert.Equal(oldUnits[i]["Position"], units[i]["Position"]);
            Assert.Equal(oldUnits[i]["Health"], units[i]["Health"]);
            Assert.False((bool)units[i]["FreeOrigin"]!);
            Assert.False((bool)units[i]["RescuedOnce"]!);
        }
        var guards = units.Where(unit => (bool)unit["Garrison"]!).ToArray();
        Assert.Equal(rules.GarrisonCap(1), guards.Length);
        Assert.Equal(oldUnits.Take(guards.Length).Select(unit => (int)unit["Id"]!), guards.Select(unit => (int)unit["Id"]!));
        Assert.All(units.Skip(guards.Length), unit =>
        {
            Assert.Equal(0, (int)unit["SquadId"]!);
            Assert.Equal(1, (int)unit["DestinationSquadId"]!);
            Assert.True((bool)unit["IsReinforcing"]!);
        });
        var checkpoint = result.ToObject<WorldCheckpoint>()!;
        var restored = SimulationWorld.RestoreCheckpoint(rules, checkpoint);
        Assert.Equal(2, restored.GetView(1).ReservedPopulation);
        JObject paused = JObject.FromObject(restored.CaptureCheckpoint());
        Assert.Equal((long)before["Tick"]!, (long)paused["Players"]![0]!["TrainingLanes"]![0]!["PausedAtTick"]!);
        restored.Step();
        Assert.Equal(paused["Players"]![0]!["TrainingLanes"]![0]!["EndTick"], JObject.FromObject(restored.CaptureCheckpoint())["Players"]![0]!["TrainingLanes"]![0]!["EndTick"]);
        Assert.True(restored.TryResumeGhost(1));
        Assert.Equal(2, restored.GetView(1).ReservedPopulation);
        JObject resumed = JObject.FromObject(restored.CaptureCheckpoint());
        Assert.Equal((long)lane["EndTick"]! - (long)lane["StartTick"]!,
            (long)resumed["Players"]![0]!["TrainingLanes"]![0]!["EndTick"]! - (long)resumed["Tick"]!);
        Assert.Equal((long)before["Players"]![0]!["Cores"]!, restored.GetView(1).CoreBalance);
        Assert.Equal(CommandAdmission.Accepted, restored.TryEnqueue(1, SimCommand.Move(1, Vector2.Zero)));
    }

    [Theory]
    [InlineData("0fede127a2cb748364987ba4f524dd291cf443c76a4040bcae2c08f2b503a934")]
    [InlineData("86f70df9af522e56337634f3fb9599f73903a1f86f4f51b7a53ca4babca26a6c")]
    public void KnownUnsupportedSaveHashesAreRejectedWithoutChangingSource(string hash)
    {
        JObject json = LegacyWorld(GameRulesTests.Rules());
        json["DataHash"] = hash;
        string before = json.ToString();
        Assert.Throws<ArgumentException>(() => WorldCheckpointUpgrade.Upgrade(before, SourceRules(), GameRulesTests.Rules()));
        Assert.Equal(before, json.ToString());
    }

    [Fact]
    public void SourceRulesAndDuplicateOrMissingFieldsAreRejected()
    {
        string data = File.ReadAllText(SourceData).Replace("\r\n", "\n").Replace("\r", "\n");
        Assert.Equal(WorldCheckpointUpgrade.SupportedSourceHash, new WorldCheckpointUpgrade.LegacyRules(data.Replace("\n", "\r\n")).DataHash);
        Assert.Throws<ArgumentException>(() => new WorldCheckpointUpgrade.LegacyRules(File.ReadAllText(SourceData) + " "));
        JObject source = LegacyWorld(GameRulesTests.Rules());
        Assert.ThrowsAny<JsonException>(() => WorldCheckpointUpgrade.Upgrade(source.ToString().Replace("\"Tick\": 100", "\"Tick\": 100, \"Tick\": 100"), SourceRules(), GameRulesTests.Rules()));
        source["Units"]![0]!["Statuses"]![0]!["Expires"]!.Parent!.Remove();
        Assert.ThrowsAny<JsonException>(() => WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), GameRulesTests.Rules()));
        source = LegacyWorld(GameRulesTests.Rules());
        source["Units"]![0]!["Position"]!["X"]!.Parent!.Remove();
        Assert.ThrowsAny<JsonException>(() => WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), GameRulesTests.Rules()));
    }

    [Theory]
    [InlineData("Players")]
    [InlineData("Players[0].Training")]
    [InlineData("Players[0].Nickname")]
    [InlineData("Units[0].Position")]
    public void NoncanonicalFieldCasingIsRejectedBeforeMapping(string path)
    {
        JObject source = LegacyWorld(GameRulesTests.Rules());
        LowerFieldName(source, path);
        string before = source.ToString();
        Assert.ThrowsAny<JsonException>(() => WorldCheckpointUpgrade.Upgrade(before, SourceRules(), GameRulesTests.Rules()));
        Assert.Equal(before, source.ToString());
    }

    [Fact]
    public void CanonicalKeyValidationPreservesOptionalLegacyDefaultsAndExactCoordinates()
    {
        var rules = GameRulesTests.Rules();
        JObject source = LegacyWorld(rules);
        source.Remove("RoomPlayers");
        ((JObject)source["Players"]![0]!).Remove("ColorId");
        var position = new JObject { ["X"] = 202.125, ["Y"] = 220.375 };
        source["Units"]![0]!["Position"] = position.DeepClone();
        JObject result = JObject.FromObject(WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), rules));
        Assert.True(JToken.DeepEquals(position, result["Units"]![0]!["Position"]));
        Assert.Equal(source["Players"]![0]!["Explored"], result["Players"]![0]!["Explored"]);
        Assert.Equal(source["Players"]![0]!["Cores"], result["Players"]![0]!["Cores"]);
        Assert.Equal(0, (int)result["RoomPlayers"]!);
    }

    [Theory]
    [InlineData("Players")]
    [InlineData("Players[0].Training")]
    public void ActualCliRejectsNoncanonicalFieldCasingAndPreservesPrimaryAndBackup(string path)
    {
        using var directory = new TestDirectory();
        string source = directory.Child("source"), destination = directory.PathFor("result");
        JObject save = LegacySave();
        string backupText = save.ToString();
        LowerFieldName((JObject)save["Save"]!["World"]!, path);
        string primary = Path.Combine(source, "world-test.json"), backup = primary + ".bak";
        File.WriteAllText(primary, save.ToString()); File.WriteAllText(backup, backupText);
        byte[] primaryBytes = File.ReadAllBytes(primary), backupBytes = File.ReadAllBytes(backup);
        string tests = typeof(WorldSaveMigrationTests).Assembly.Location;
        var start = new ProcessStartInfo("dotnet") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "exec", "--runtimeconfig", Path.ChangeExtension(tests, ".runtimeconfig.json"), "--depsfile", Path.ChangeExtension(tests, ".deps.json"),
            typeof(ServerOptions).Assembly.Location, "--migrate-world", source, "--migration-output", destination, "--source-data", SourceData, "--target-data", TargetData })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        if (!process.WaitForExit(10000)) { process.Kill(entireProcessTree: true); throw new TimeoutException("이관 CLI가 종료하지 않았습니다."); }
        string error = process.StandardError.ReadToEnd();
        Assert.Equal(2, process.ExitCode);
        Assert.DoesNotContain("Unhandled exception", error);
        Assert.DoesNotContain("NullReferenceException", error);
        Assert.False(Directory.Exists(destination));
        Assert.Equal(primaryBytes, File.ReadAllBytes(primary));
        Assert.Equal(backupBytes, File.ReadAllBytes(backup));
        Assert.Empty(Directory.GetDirectories(directory.FullName, ".world-migration-*"));
    }

    [Fact]
    public void SourceValidationUsesOldHealthPopulationAndPaidCostBeforeMapping()
    {
        var rules = GameRulesTests.Rules();
        foreach (string field in new[] { "health", "cost", "order", "next", "population" })
        {
            JObject source = LegacyWorld(rules);
            if (field == "health") source["Units"]![0]!["Health"] = 999999;
            else if (field == "cost") source["Players"]![0]!["Training"]![0]!["Cost"] = 0;
            else if (field == "order") source["Players"]![0]!["Training"]![1]!["Id"] = 7;
            else if (field == "population")
            {
                var units = (JArray)source["Units"]!;
                while (units.Count < 19) { JToken added = units[0].DeepClone(); added["Id"] = units.Count + 1; units.Add(added); }
                source["NextId"] = 20;
            }
            else source["NextId"] = 1;
            Assert.Throws<ArgumentException>(() => WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), rules));
        }
    }

    [Fact]
    public void ExistingGhostExpiryIsKeptOnDiskRestart()
    {
        var rules = GameRulesTests.Rules();
        JObject source = LegacyWorld(rules);
        source["Players"]![0]!["Training"] = new JArray();
        source["Players"]![0]!["GhostEndTick"] = 500;
        var result = WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), rules);
        JObject checkpoint = JObject.FromObject(result);
        Assert.Equal(500, (long)checkpoint["Players"]![0]!["GhostEndTick"]!);
        var restored = SimulationWorld.RestoreCheckpoint(rules, result);
        Assert.Equal(500, (long)JObject.FromObject(restored.CaptureCheckpoint())["Players"]![0]!["GhostEndTick"]!);
    }

    [Theory]
    [InlineData(0L, 0)]
    [InlineData(11L, 3)]
    [InlineData(long.MaxValue, int.MaxValue)]
    public void UpgradePreservesKnownJourneyHistoryWithoutInventingCoreTransactions(long converted, int wins)
    {
        var rules = GameRulesTests.Rules();
        JObject source = LegacyWorld(rules);
        JToken player = source["Players"]![0]!;
        long trained = converted == long.MaxValue ? 0 : 17;
        player["Converted"] = converted; player["BattleWins"] = wins; player["Trained"] = trained;
        var checkpoint = WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), rules);
        JObject result = JObject.FromObject(checkpoint);
        JToken upgraded = result["Players"]![0]!;
        var total = (JObject)upgraded["JourneyTotal"]!;
        Assert.Equal(7, total.Count);
        Assert.Equal(converted, (long)total["Converted"]!);
        Assert.Equal(wins, (long)total["SiegeWins"]!);
        foreach (string field in new[] { "Rescued", "Lost", "CoresIn", "CoresSpent", "BuildingsDestroyed" })
            Assert.Equal(0, (long)total[field]!);
        Assert.True(JToken.DeepEquals(total, upgraded["JourneyAcknowledged"]));
        Assert.Equal(trained, (long)upgraded["Trained"]!);
        Assert.Equal(player["Cores"], upgraded["Cores"]);
        var restored = SimulationWorld.RestoreCheckpoint(rules, checkpoint);
        JToken savedAgain = JObject.FromObject(restored.CaptureCheckpoint())["Players"]![0]!;
        Assert.True(JToken.DeepEquals(total, savedAgain["JourneyTotal"]));
        Assert.True(JToken.DeepEquals(total, savedAgain["JourneyAcknowledged"]));
        Assert.Equal((long)player["Cores"]!, restored.GetView(1).CoreBalance);
    }

    [Theory]
    [InlineData(long.MaxValue, 1L)]
    [InlineData(1L, long.MaxValue)]
    public void SourceAcquisitionCounterOverflowIsRejectedWithoutChangingValues(long converted, long trained)
    {
        JObject source = LegacyWorld(GameRulesTests.Rules());
        source["Players"]![0]!["Converted"] = converted;
        source["Players"]![0]!["Trained"] = trained;
        string before = source.ToString();
        var failure = Assert.Throws<ArgumentException>(() => WorldCheckpointUpgrade.Upgrade(before, SourceRules(), GameRulesTests.Rules()));
        Assert.Contains("원본 획득 합계", failure.Message);
        Assert.Equal(before, source.ToString());
    }

    [Fact]
    public void PaidOrdersReserveRemainingGuardCapacityThenUseSquadOneWithoutRefund()
    {
        var rules = GameRulesTests.Rules();
        JObject source = LegacyWorld(rules);
        int remainingGuard = rules.GarrisonCap(1) - 1;
        var units = (JArray)source["Units"]!;
        for (int i = 0; i < units.Count; i++) units[i]["Garrison"] = i < remainingGuard;
        var result = JObject.FromObject(WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), rules));
        Assert.Equal(4, (int)result["Players"]![0]!["TrainingLanes"]![0]!["Orders"]![0]!["TargetSquad"]!);
        Assert.Equal(1, (int)result["Players"]![0]!["TrainingLanes"]![0]!["Orders"]![1]!["TargetSquad"]!);
        Assert.Equal(source["Players"]![0]!["Cores"], result["Players"]![0]!["Cores"]);
        Assert.Equal(source["Players"]![0]!["Training"]![0]!["Id"], result["Players"]![0]!["TrainingLanes"]![0]!["Orders"]![0]!["Id"]);
        Assert.Equal(source["Players"]![0]!["Training"]![1]!["Id"], result["Players"]![0]!["TrainingLanes"]![0]!["Orders"]![1]!["Id"]);
        Assert.Equal(1, (int)result["Units"]![remainingGuard]!["SquadId"]!);
    }

    [Fact]
    public void TargetReactionIdentityChangesAreRejectedBeforeReassigningSavedIndices()
    {
        var rules = GameRulesTests.Rules();
        JObject source = LegacyWorld(rules);
        JObject data = GameRulesTests.Data().Root;
        var reactions = (JArray)data["reactions"]!;
        JToken first = reactions[0].DeepClone();
        reactions[0] = reactions[1].DeepClone(); reactions[1] = first;
        var reordered = new GameRules(new GameDataDocument(data.ToString()));
        Assert.Throws<ArgumentException>(() => WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), reordered));
    }

    [Fact]
    public void ExistingBuildingCoordinatesAreNeverMovedToMakeRecallFit()
    {
        var rules = GameRulesTests.Rules();
        JObject source = LegacyWorld(rules);
        source["Players"]![0]!["BasePosition"] = new JObject { ["X"] = 0, ["Y"] = 0 };
        source["Buildings"]![0]!["Position"] = source["Players"]![0]!["BasePosition"]!.DeepClone();
        // 원본에서는 합법인 모서리 배치가 목표 귀환 슬롯을 수용하지 못하면 이관을 중단한다.
        var targetData = GameRulesTests.Data().Root;
        targetData["construction"]!["buildRadius"] = 7;
        var narrow = new GameRules(new GameDataDocument(targetData.ToString()));
        string before = source.ToString();
        Assert.Throws<ArgumentException>(() => WorldCheckpointUpgrade.Upgrade(before, SourceRules(), narrow));
        Assert.Equal(before, source.ToString());
    }

    [Fact]
    public void ReparsePathsAreRejectedAndLinkTargetsRemainUnchanged()
    {
        using var directory = new TestDirectory();
        string source = directory.Child("source"), linked = directory.PathFor("linked"), destination = directory.PathFor("result");
        File.WriteAllText(Path.Combine(source, "world-test.json"), LegacySave().ToString());
        if (OperatingSystem.IsWindows())
        {
            // Windows의 일반 사용자도 만들 수 있는 junction으로 실제 재분석 지점을 검사한다.
            var start = new ProcessStartInfo("cmd.exe") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "/d", "/c", "mklink", "/J", linked, source }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }
        else Directory.CreateSymbolicLink(linked, source);
        try
        {
            Assert.Throws<IOException>(() => WorldSaveMigration.Run(linked, destination, SourceData, TargetData));
            Assert.False(Directory.Exists(destination));
            Assert.True(File.Exists(Path.Combine(source, "world-test.json")));
        }
        finally { Directory.Delete(linked); }
    }

    [Fact]
    public void EcologyMapsCreditByActualSiteAndNeverRegrantsOpeningBundle()
    {
        var rules = GameRulesTests.Rules();
        var simulation = new SimulationWorld(rules, new WorldSetup(), 41);
        simulation.EnableEcology(300, legacyPlacement: true);
        Assert.True(simulation.TryChooseSpawn(out Vector2 origin, out Vector2 legion));
        Assert.True(simulation.TryAddPlayer(new PlayerSpawn(1, "water", origin, legion)));
        JObject source = ToLegacy(JObject.FromObject(simulation.CaptureCheckpoint()));
        var ecology = (JObject)source["Ecology"]!;
        var schedules = new JArray();
        for (int i = 0; i < rules.MaxPlayers; i++) schedules.Add(new JObject { ["Owner"] = 0, ["Credit"] = 0, ["GlobalNext"] = false });
        source["Players"]![0]!["Slot"] = 7;
        schedules[7]!["Owner"] = 1; schedules[7]!["Credit"] = 1160; schedules[7]!["GlobalNext"] = true;
        ecology["Schedules"] = schedules;
        foreach (JObject group in ecology["Groups"]!)
            foreach (JObject slot in group["Slots"]!) slot.Remove("Reserved");
        JObject before = (JObject)source.DeepClone();
        JObject result = JObject.FromObject(WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), rules));
        Assert.Equal(before["Ecology"]!["Sites"], result["Ecology"]!["Sites"]);
        Assert.Equal(before["Units"], RemoveNewUnitFields((JArray)result["Units"]!));
        Assert.All(result["Ecology"]!["Schedules"]!, schedule => Assert.True((bool)schedule["FirstGranted"]!));
        int site = ((JArray)ecology["Sites"]!).Select((value, index) => (value, index)).Single(pair => JToken.DeepEquals(pair.value, source["Players"]![0]!["BasePosition"])).index;
        Assert.Equal(1160, (long)result["Ecology"]!["Schedules"]![site]!["Credit"]!);
        Assert.Equal(2, (int)result["Ecology"]!["Schedules"]![site]!["Phase"]!);
        Assert.NotEqual(7, site);
        ((JObject)schedules[0]!)["Owner"] = 999;
        ((JObject)schedules[0]!)["Credit"] = 20;
        Assert.Throws<ArgumentException>(() => WorldCheckpointUpgrade.Upgrade(source.ToString(), SourceRules(), rules));
    }

    [Theory]
    [InlineData("--migrate-world", "source")]
    [InlineData("--migration-output", "destination")]
    [InlineData("--source-data", "old.json")]
    [InlineData("--target-data", "new.json")]
    public void CliRequiresAllFourMigrationOptions(string option, string value)
        => Assert.Throws<ArgumentException>(() => ServerOptions.Parse([option, value], 15));

    [Fact]
    public void CliMigrationModeRejectsServerModesAndDuplicates()
    {
        string[] arguments = ["--migrate-world", "source", "--migration-output", "destination", "--source-data", "old.json", "--target-data", "new.json"];
        Assert.Equal("source", ServerOptions.Parse(arguments, 15).MigrationSource);
        Assert.Throws<ArgumentException>(() => ServerOptions.Parse([.. arguments, "--listen"], 15));
        Assert.Throws<ArgumentException>(() => ServerOptions.Parse([.. arguments, "--source-data", "other.json"], 15));
    }

    [Fact]
    public void CliReturnsFailureCodeForUnsupportedSaveWithoutUnhandledException()
    {
        using var directory = new TestDirectory();
        string source = directory.Child("source"), destination = directory.PathFor("result");
        JObject save = LegacySave(); save["DataHash"] = new string('0', 64);
        File.WriteAllText(Path.Combine(source, "world-test.json"), save.ToString());
        var main = typeof(ServerOptions).Assembly.GetType("ElementalLegion.Server.Program")!.GetMethod("Main", BindingFlags.NonPublic | BindingFlags.Static)!;
        string[] arguments = ["--migrate-world", source, "--migration-output", destination, "--source-data", SourceData, "--target-data", TargetData];
        Assert.Equal(2, (int)main.Invoke(null, [arguments])!);
        Assert.False(Directory.Exists(destination));
    }

    [Fact]
    public void MigrationPublishesValidatedCopyAndPreservesNormalBackup()
    {
        using var directory = new TestDirectory();
        string source = directory.Child("source"), destination = directory.PathFor("result");
        JObject wrapper = LegacySave();
        string primary = Path.Combine(source, "world-test.json"), backup = primary + ".bak";
        File.WriteAllText(primary, wrapper.ToString());
        File.WriteAllText(backup, wrapper.ToString());
        byte[] oldPrimary = File.ReadAllBytes(primary), oldBackup = File.ReadAllBytes(backup);
        Assert.Equal(0, WorldSaveMigration.Run(source, destination, SourceData, TargetData));
        Assert.NotNull(new FileWorldStore(destination, GameRulesTests.Rules()).Load("test"));
        var migrated = new FileWorldStore(destination, GameRulesTests.Rules()).Load("test")!;
        Assert.Equal(1, migrated.Players["00112233445566778899aabbccddeeff"]);
        Assert.Equal(2, migrated.NextPlayerId);
        Assert.Equal(oldPrimary, File.ReadAllBytes(primary));
        Assert.Equal(oldBackup, File.ReadAllBytes(backup));
        string report = File.ReadAllText(Path.Combine(destination, "migration-report.json"));
        Assert.DoesNotContain("00112233445566778899aabbccddeeff", report);
        Assert.True(File.Exists(Path.Combine(destination, "world-test.json.bak")));
    }

    [Fact]
    public void AddingDemolitionRefundMigratesAWorldWithoutPaymentRecords()
    {
        using var directory = new TestDirectory();
        JObject previous = JObject.Parse(File.ReadAllText(TargetData));
        previous.SelectToken("construction.demolitionRefundRatio")!.Parent!.Remove();
        string oldJson = previous.ToString(Formatting.None);
        string oldData = directory.PathFor("before-demolition.json");
        File.WriteAllText(oldData, oldJson);
        var oldRules = new GameRules(new GameDataDocument(oldJson));
        string source = directory.Child("source"), output = directory.PathFor("result");
        var world = new SimulationWorld(oldRules, WorldCoreTests.Setup(), 8);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Build(1, BuildingKind.Collector, 216, 200)));
        world.Step();
        for (long remaining = oldRules.BuildingConstructionTicks(BuildingKind.Collector); remaining > 0; remaining--) world.Step();
        new FileWorldStore(source, oldRules).Save(new WorldSave("test", world.CaptureCheckpoint(),
            new Dictionary<string, int> { ["00112233445566778899aabbccddeeff"] = 1 }, 2));
        string path = Path.Combine(source, "world-test.json");
        JObject wrapper = JObject.Parse(File.ReadAllText(path));
        foreach (JObject building in wrapper["Save"]!["World"]!["Buildings"]!) building.Remove("PaidCores");
        File.WriteAllText(path, wrapper.ToString(Formatting.None));

        Assert.Equal(0, WorldSaveMigration.Run(source, output, oldData, TargetData));
        var rules = GameRulesTests.Rules();
        var saved = Assert.IsType<WorldSave>(new FileWorldStore(output, rules).Load("test"));
        var restored = SimulationWorld.RestoreCheckpoint(rules, saved.World);
        Assert.True(restored.TryResumeGhost(1));
        var view = restored.GetView(1);
        long balance = view.CoreBalance;
        int collector = view.Buildings.Single(building => building.Kind == BuildingKind.Collector).Id;
        Assert.Equal(CommandAdmission.Accepted, restored.TryEnqueue(1, SimCommand.Demolish(1, collector)));
        restored.Step();
        Assert.Equal(balance + 7, view.CoreBalance);
    }

    [Fact]
    public void FasterFieldSpawnMigrationShortensOnlyWaitsAboveTheNewRespawnLimit()
    {
        using var directory = new TestDirectory();
        var current = GameRulesTests.Rules();
        long targetWaitTicks = (long)Math.Ceiling(current.NeutralRespawnSeconds * current.TickRate);
        JObject previous = JObject.Parse(File.ReadAllText(TargetData));
        previous["neutral"]!["respawnSeconds"] = 300;
        previous["neutral"]!["energyNeutralsOnlyInCenter"] = true;
        previous["economy"]!["opening"]!["explorationBundlesPerMinute"] = 5;
        string oldJson = previous.ToString(Formatting.None);
        string oldData = directory.PathFor("before-field-spawn.json");
        File.WriteAllText(oldData, oldJson);
        var oldRules = new GameRules(new GameDataDocument(oldJson));
        var world = new SimulationWorld(oldRules.ForRoom(2), new WorldSetup { MapLayoutVersion = WorldMapLayout.CurrentVersion }, 8);
        world.EnableEcology(oldRules.RoomMinBaseDistance);
        for (int owner = 1; owner <= 2; owner++)
        {
            Assert.True(world.TryChooseSpawn(out Vector2 home, out Vector2 legion));
            Assert.True(world.TryAddPlayer(new PlayerSpawn(owner, "water", home, legion)));
        }
        var state = (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
        JToken[] groups = OpeningRouteTests.Snapshot(world)["Ecology"]!["Groups"]!.ToArray();
        Defeat(groups[0]);
        long elapsedTicks = 300L * oldRules.TickRate - Math.Max(1, targetWaitTicks / 2);
        for (long index = 0; index < elapsedTicks; index++) world.Step();
        Defeat(groups[1]);
        JObject before = OpeningRouteTests.Snapshot(world);
        long tick = (long)before["Tick"]!;
        JToken savedGroups = before["Ecology"]!["Groups"]!;
        Assert.InRange((long)savedGroups[0]!["Slots"]![0]!["ReadyTick"]! - tick, 1, targetWaitTicks);
        Assert.Equal(300 * oldRules.TickRate, (long)savedGroups[1]!["Slots"]![0]!["ReadyTick"]! - tick);

        string source = directory.Child("source"), output = directory.PathFor("result");
        new FileWorldStore(source, oldRules).Save(new WorldSave("test", world.CaptureCheckpoint(),
            new Dictionary<string, int> { ["00112233445566778899aabbccddeeff"] = 1, ["10112233445566778899aabbccddeeff"] = 2 },
            3, "재생성 대기 방", 2, 2));
        string input = Path.Combine(source, "world-test.json");
        byte[] original = File.ReadAllBytes(input);

        Assert.Equal(0, WorldSaveMigration.Run(source, output, oldData, TargetData));
        var saved = Assert.IsType<WorldSave>(new FileWorldStore(output, current).Load("test"));
        JObject migrated = JObject.FromObject(saved.World);
        JToken migratedGroups = migrated["Ecology"]!["Groups"]!;
        Assert.True(JToken.DeepEquals(savedGroups[0], migratedGroups[0]));
        Assert.Equal(savedGroups[1]!["Anchor"], migratedGroups[1]!["Anchor"]);
        Assert.All(migratedGroups[1]!["Slots"]!, slot =>
        {
            Assert.True((bool)slot["Reserved"]!);
            Assert.Equal(tick + targetWaitTicks, (long)slot["ReadyTick"]!);
        });
        Assert.Equal(original, File.ReadAllBytes(input));

        // 새 상한을 적용하기 전에 원본 설정으로도 불가능한 대기 시각을 거절한다.
        JObject invalid = JObject.Parse(File.ReadAllText(input));
        invalid["Save"]!["World"]!["Ecology"]!["Groups"]![1]!["Slots"]![0]!["ReadyTick"] = tick + 300 * oldRules.TickRate + 1;
        string corrupt = directory.Child("invalid-source"), rejected = directory.PathFor("rejected");
        File.WriteAllText(Path.Combine(corrupt, "world-test.json"), invalid.ToString(Formatting.None));
        Assert.Throws<ArgumentException>(() => WorldSaveMigration.Run(corrupt, rejected, oldData, TargetData));
        Assert.False(Directory.Exists(rejected));

        void Defeat(JToken group)
        {
            foreach (JToken slot in group["Slots"]!)
            {
                UnitState unit = state.UnitById[(int)slot["Unit"]!];
                unit.Health = 0;
                unit.Dead = true;
            }
            world.Step();
        }
    }

    [Fact]
    public void RespawnDelayMigrationRespectsSubsecondInspectorValues()
    {
        JObject source = JObject.Parse(File.ReadAllText(TargetData));
        source["neutral"]!["respawnSeconds"] = 2;
        JObject target = (JObject)source.DeepClone();
        target["neutral"]!["respawnSeconds"] = 0.2;
        var targetRules = new GameRules(new GameDataDocument(target.ToString(Formatting.None)));
        const long tick = 100;
        var slot = new JObject { ["ReadyTick"] = tick + 2 * targetRules.TickRate };
        var world = new JObject
        {
            ["Tick"] = tick,
            ["Ecology"] = new JObject { ["Groups"] = new JArray(new JObject { ["Slots"] = new JArray(slot) }) }
        };

        WorldCheckpointUpgrade.ClampNeutralRespawnWait(world, source, targetRules);

        Assert.Equal(tick + (long)Math.Ceiling(0.2 * targetRules.TickRate), (long)slot["ReadyTick"]!);
    }

    [Fact]
    public void SmallerNewRoomDefaultPreservesTheLargerSavedRoomAndItsPositions()
    {
        using var directory = new TestDirectory();
        JObject previous = JObject.Parse(File.ReadAllText(TargetData));
        previous["world"]!["roomMapSizeAtTwoPlayers"] = 720;
        string oldJson = previous.ToString(Formatting.None);
        string oldData = directory.PathFor("before-room-resize.json");
        File.WriteAllText(oldData, oldJson);
        var oldRules = new GameRules(new GameDataDocument(oldJson));
        var setup = new WorldSetup();
        var nearOldEdge = new Vector2(650, 500);
        setup.Players.Add(new PlayerSpawn(1, "water", nearOldEdge, nearOldEdge + new Vector2(0, 30)));
        setup.Players.Add(new PlayerSpawn(2, "fire", new Vector2(160, 200), new Vector2(160, 230)));
        var oldRoom = new SimulationWorld(oldRules.ForRoom(2), setup, 8);
        string source = directory.Child("source"), output = directory.PathFor("result");
        new FileWorldStore(source, oldRules).Save(new WorldSave("test", oldRoom.CaptureCheckpoint(),
            new Dictionary<string, int> { ["00112233445566778899aabbccddeeff"] = 1, ["10112233445566778899aabbccddeeff"] = 2 },
            3, "저장한 2인 방", 2, 2));

        Assert.Equal(0, WorldSaveMigration.Run(source, output, oldData, TargetData));
        var current = GameRulesTests.Rules();
        Assert.Equal(600, current.ForRoom(2).MapSize);
        var saved = Assert.IsType<WorldSave>(new FileWorldStore(output, current).Load("test"));
        Assert.Equal(720, saved.World.MapSize);
        Assert.Equal(current.DataHash, saved.World.DataHash);
        var restored = SimulationWorld.RestoreCheckpoint(current, saved.World);
        Assert.Equal(nearOldEdge, restored.GetView(1).BasePosition);
        Assert.Equal(oldRoom.GetView(2).BasePosition, restored.GetView(2).BasePosition);
    }

    [Fact]
    public void AddingEvacuationDistanceMigratesExistingWorldWithoutMutatingTheSource()
    {
        using var directory = new TestDirectory();
        var target = GameRulesTests.Rules();
        var previous = JObject.Parse(File.ReadAllText(TargetData));
        previous.SelectToken("legion.evacuation.minimumDistance")!.Parent!.Remove();
        string oldJson = previous.ToString(Formatting.None);
        var oldRules = new GameRules(new GameDataDocument(oldJson));
        string oldData = directory.PathFor("before-evacuation.json");
        File.WriteAllText(oldData, oldJson);
        string source = directory.PathFor("source"), output = directory.PathFor("result");
        Directory.CreateDirectory(source);
        var world = new SimulationWorld(oldRules, WorldCoreTests.Setup(cores: 75), 8);
        var savedView = world.GetView(1);
        new FileWorldStore(source, oldRules).Save(new WorldSave("test", world.CaptureCheckpoint(),
            new Dictionary<string, int> { ["00112233445566778899aabbccddeeff"] = 1 }, 2));
        string originalPath = Path.Combine(source, "world-test.json");
        var original = File.ReadAllBytes(originalPath);

        Assert.Equal(0, WorldSaveMigration.Run(source, output, oldData, TargetData));
        Assert.Equal(original, File.ReadAllBytes(originalPath));
        var saved = Assert.IsType<WorldSave>(new FileWorldStore(output, target).Load("test"));
        var restored = SimulationWorld.RestoreCheckpoint(target, saved.World);
        var view = restored.GetView(1);
        Assert.Equal(savedView.BasePosition, view.BasePosition);
        Assert.Equal(savedView.CoreBalance, view.CoreBalance);
        Assert.Equal(savedView.RecallArrivalSlots.ToArray(), view.RecallArrivalSlots);
        Assert.True(restored.TryResumeGhost(1));
        Assert.Equal(CommandAdmission.Accepted, restored.TryEnqueue(1, SimCommand.Evacuate(1)));
        restored.Step();
        Assert.True(view.Evacuation.IsCasting);
    }

    [Fact]
    public void LegacyMapKeepsItsCoreSupplyRegionAfterEvacuationAndRestore()
    {
        var rules = GameRulesTests.Rules();
        var world = new SimulationWorld(rules, new WorldSetup(), 8);
        world.EnableEcology(rules.RoomMinBaseDistance, legacyPlacement: true);
        Assert.True(world.TryChooseSpawn(out Vector2 origin, out Vector2 legion));
        Assert.True(world.TryAddPlayer(new PlayerSpawn(1, "water", origin, legion)));
        var view = world.GetView(1);

        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Evacuate(1)));
        world.Step();
        long due = view.Evacuation.EndTick;
        while (view.Tick < due) world.Step();
        Assert.True(view.Evacuation.Used);
        Assert.NotEqual(origin, view.BasePosition);

        var checkpoint = world.CaptureCheckpoint();
        var saved = JObject.FromObject(checkpoint);
        int index = (int)saved["Players"]![0]!["SettlementRegionId"]! - 1;
        Assert.True(index >= 0);
        var schedule = saved["Ecology"]!["Schedules"]![index]!;
        Assert.True((bool)schedule["FirstGranted"]!);
        long credit = (long)schedule["Credit"]!;

        var restored = SimulationWorld.RestoreCheckpoint(rules, checkpoint);
        Assert.True(restored.TryResumeGhost(1));
        restored.Step();
        var resumed = JObject.FromObject(restored.CaptureCheckpoint());
        Assert.Equal(view.BasePosition, restored.GetView(1).BasePosition);
        Assert.Equal(credit + rules.MapCoreSpawnPerPlayerPerMinute,
            (long)resumed["Ecology"]!["Schedules"]![index]!["Credit"]!);
    }

    [Fact]
    public void CurrentSchemaMigrationChangesOnlyHashesAndKeepsPausedOrdersAndBackup()
    {
        using var directory = new TestDirectory();
        var input = BeforeQuickTransfer(directory);
        string destination = directory.PathFor("result"), backup = input.Primary + ".bak";
        JObject expected = JObject.Parse(File.ReadAllText(input.Primary)), expectedBackup = (JObject)expected.DeepClone();
        expectedBackup["Save"]!["World"]!["Players"]![0]!["Cores"] = 104;
        File.WriteAllText(backup, expectedBackup.ToString());
        byte[] source = File.ReadAllBytes(input.Primary), sourceBackup = File.ReadAllBytes(backup);
        Assert.Throws<InvalidDataException>(() => new FileWorldStore(input.Folder, input.Rules).Load("test"));

        Assert.Equal(0, WorldSaveMigration.Run(input.Folder, destination, input.SourceData, input.TargetData));

        string output = Path.Combine(destination, "world-test.json");
        foreach (var (path, contents) in new[] { (output, expected), (output + ".bak", expectedBackup) })
        {
            contents["DataHash"] = input.Rules.DataHash;
            contents["Save"]!["World"]!["DataHash"] = input.Rules.DataHash;
            Assert.Equal(contents.ToString(Formatting.None), JObject.Parse(File.ReadAllText(path)).ToString(Formatting.None));
        }
        WorldSave saved = Assert.IsType<WorldSave>(new FileWorldStore(destination, input.Rules).Load("test"));
        var restored = SimulationWorld.RestoreCheckpoint(input.Rules, saved.World);
        Assert.True(restored.TryResumeGhost(1));
        Assert.Equal(3, restored.GetView(1).ReservedPopulation);
        Assert.Equal(105, restored.GetView(1).CoreBalance);
        Assert.Equal(source, File.ReadAllBytes(input.Primary));
        Assert.Equal(sourceBackup, File.ReadAllBytes(backup));
    }

    [Fact]
    public void LayoutUpgradeKeepsTheOriginalWorldPositionsAndDoesNotGenerateNewTerrain()
    {
        using var directory = new TestDirectory();
        var input = BeforeQuickTransfer(directory);
        JObject olderRules = JObject.Parse(File.ReadAllText(input.SourceData));
        olderRules.Remove("mainWorldLayout");
        olderRules.SelectToken("legion.defenseAlarm.firstWarningSeconds")!.Parent!.Remove();
        olderRules.SelectToken("legion.evacuation")!.Parent!.Remove();
        var paths = (JArray)olderRules.SelectToken("_meta.placeholderPaths")!;
        foreach (JToken path in paths.Where(path => (string?)path is "mainWorldLayout" or "legion.defenseAlarm.firstWarningSeconds" or "legion.evacuation.castSeconds").ToArray())
            path.Remove();
        string originalJson = olderRules.ToString(Formatting.None);
        File.WriteAllText(input.SourceData, originalJson);
        JObject original = JObject.Parse(File.ReadAllText(input.Primary));
        var checkpoint = (JObject)original["Save"]!["World"]!;
        string hash = new GameDataDocument(originalJson).Sha256;
        original["DataHash"] = checkpoint["DataHash"] = hash;
        JToken currentBuildings = checkpoint["Buildings"]!.DeepClone(), currentPlayers = checkpoint["Players"]!.DeepClone();
        ToSchemaFive(checkpoint);
        checkpoint["SchemaVersion"] = 4;
        checkpoint.Remove("LayoutVersion");
        File.WriteAllText(input.Primary, original.ToString(Formatting.None));
        byte[] originalBytes = File.ReadAllBytes(input.Primary);

        string destination = directory.PathFor("result");
        Assert.Equal(0, WorldSaveMigration.Run(input.Folder, destination, input.SourceData, input.TargetData));
        var saved = Assert.IsType<WorldSave>(new FileWorldStore(destination, input.Rules).Load("test"));
        Assert.Equal(0, saved.World.LayoutVersion);
        var restored = SimulationWorld.RestoreCheckpoint(input.Rules, saved.World);
        Assert.Null(restored.MapLayout);
        JObject migrated = (JObject)JObject.Parse(File.ReadAllText(Path.Combine(destination, "world-test.json")))["Save"]!["World"]!;
        foreach (string key in new[] { "Units", "Cores", "Ecology" })
            Assert.True(JToken.DeepEquals(checkpoint[key], migrated[key]), key);
        Assert.True(JToken.DeepEquals(currentPlayers, migrated["Players"]));
        Assert.True(JToken.DeepEquals(currentBuildings, migrated["Buildings"]));
        Assert.Equal(originalBytes, File.ReadAllBytes(input.Primary));
    }

    [Fact]
    public void RealSchemaSixSaveMovesEachGroupQueueToItsSingleForge()
    {
        using var directory = new TestDirectory();
        GameRules rules = GameRulesTests.Rules();
        string source = directory.Child("before"), output = directory.PathFor("after");
        string primary = Path.Combine(source, "world-v38.json");
        File.Copy(V38World, primary);
        byte[] sourceBytes = File.ReadAllBytes(primary);
        JObject before = (JObject)JObject.Parse(File.ReadAllText(primary))["Save"]!["World"]!;
        Assert.Equal(6, (int)before["SchemaVersion"]!);
        Assert.NotEqual(rules.DataHash, (string)before["DataHash"]!);
        // 스키마 7 로더는 스키마 6 저장을 직접 열지 않는다.
        Assert.Throws<InvalidDataException>(() => new FileWorldStore(source, rules).Load("v38"));

        Assert.Equal(0, WorldSaveMigration.Run(source, output, V38Data, TargetData));
        Assert.Equal(sourceBytes, File.ReadAllBytes(primary));

        JObject migrated = (JObject)JObject.Parse(File.ReadAllText(Path.Combine(output, "world-v38.json")))["Save"]!["World"]!;
        Assert.Equal(WorldCheckpoint.CurrentSchema, (int)migrated["SchemaVersion"]!);
        var oldLanes = (JArray)before["Players"]![0]!["TrainingLanes"]!;
        var newLanes = (JArray)migrated["Players"]![0]!["TrainingLanes"]!;
        int Forge(BuildingKind kind) => (int)((JArray)before["Buildings"]!).Single(building => (int)building["Kind"]! == (int)kind)["Id"]!;
        // 응집로 대기열 → 응집로 한 채, 점화로 대기열 → 점화로 한 채. 주문·타이머는 그대로다.
        Assert.Equal(new[] { Forge(BuildingKind.NatureForge), Forge(BuildingKind.EnergyForge) }, newLanes.Select(lane => (int)lane["BuildingId"]!));
        for (int group = 0; group < 2; group++)
            foreach (string field in new[] { "Orders", "StartTick", "EndTick", "PausedAtTick" })
                Assert.True(JToken.DeepEquals(oldLanes[group]![field], newLanes[group]![field]), field);
        Assert.Equal(before["Players"]![0]!["Cores"], migrated["Players"]![0]!["Cores"]);

        WorldSave saved = Assert.IsType<WorldSave>(new FileWorldStore(output, rules).Load("v38"));
        var restored = SimulationWorld.RestoreCheckpoint(rules, saved.World);
        Assert.True(restored.TryResumeGhost(1));
        WorldView view = restored.GetView(1);
        // 인구 상한은 옛 저장 값이 아니라 R1 데이터의 레벨별 상한으로 다시 계산된다.
        Assert.Equal(rules.PopulationCap(view.BaseLevel), view.PopulationCap);
        Assert.Equal(4, view.ReservedPopulation);
        Assert.Equal(new[] { 2, 0 }, view.TrainingLanes.Select(lane => lane.WaitingCount));
        // 이관 뒤에는 응집로를 더 지어 같은 계열에서 병렬로 양성할 수 있다.
        long end = view.TrainingLanes[0].EndTick;
        while (view.Tick < end) restored.Step();
        Assert.Equal(1, view.TrainedCount);
    }

    [Fact]
    public void RealSchemaSixSaveKeepsCollectorsAboveTheNewLimitAndOnlyBlocksNewOnes()
    {
        using var directory = new TestDirectory();
        GameRules rules = GameRulesTests.Rules();
        string source = directory.Child("before"), output = directory.PathFor("after");
        string primary = Path.Combine(source, "world-v38c.json");
        // aeea1bf 코드가 저장한 월드다. 옛 상한(24대)까지 지었고 1대는 주기 1단계, 1대는 공사 중이다.
        File.Copy(Path.Combine(Root, "server/Tests/Fixtures/v38-schema6-collectors-world.json"), primary);
        byte[] sourceBytes = File.ReadAllBytes(primary);
        JObject before = (JObject)JObject.Parse(File.ReadAllText(primary))["Save"]!["World"]!;
        JToken[] Collectors(JObject world) => world["Buildings"]!.Where(building => (int)building["Kind"]! == (int)BuildingKind.Collector).ToArray();
        Assert.Equal(24, Collectors(before).Length);
        Assert.True(Collectors(before).Length > rules.CollectorSlots);

        Assert.Equal(0, WorldSaveMigration.Run(source, output, V38Data, TargetData));
        Assert.Equal(sourceBytes, File.ReadAllBytes(primary));

        JObject migrated = (JObject)JObject.Parse(File.ReadAllText(Path.Combine(output, "world-v38c.json")))["Save"]!["World"]!;
        Assert.Equal(before["Players"]![0]!["Cores"], migrated["Players"]![0]!["Cores"]);
        long tick = (long)before["Tick"]!;
        JToken[] oldBuildings = before["Buildings"]!.ToArray(), newBuildings = migrated["Buildings"]!.ToArray();
        Assert.Equal(oldBuildings.Length, newBuildings.Length);
        int shortened = 0;
        for (int index = 0; index < oldBuildings.Length; index++)
        {
            var expected = (JObject)oldBuildings[index].DeepClone();
            long next = (long)expected["NextProductionTick"]!;
            long limit = tick + rules.CollectorProductionTicks(new FacilityUpgradeRanks((byte)(int)expected["UpgradeRankA"]!, 0));
            // 새 주기보다 긴 생산 대기만 새 주기로 줄고 나머지 필드는 그대로다.
            if (next > limit) { expected["NextProductionTick"] = limit; shortened++; }
            Assert.True(JToken.DeepEquals(expected, newBuildings[index]), expected.ToString());
        }
        Assert.True(shortened >= 2);

        WorldSave saved = Assert.IsType<WorldSave>(new FileWorldStore(output, rules).Load("v38c"));
        var restored = SimulationWorld.RestoreCheckpoint(rules, saved.World);
        Assert.True(restored.TryResumeGhost(1));
        WorldView view = restored.GetView(1);
        // 완공 포집기 23대는 상한(20)을 넘어도 남는다. 공사 중이던 1대는 상한과 무관한 기존 로그아웃 규칙으로 실지불액을 돌려받는다.
        JToken pending = Assert.Single(Collectors(before), building => (long)building["ConstructionEndTick"]! != 0);
        Assert.Equal(23, view.Buildings.Count(building => building.Kind == BuildingKind.Collector));
        long balance = view.CoreBalance;
        Assert.Equal((long)before["Players"]![0]!["Cores"]! + (long)pending["PaidCores"]!, balance);
        Assert.Equal(CommandAdmission.Accepted, restored.TryEnqueue(1, SimCommand.Build(100, BuildingKind.Collector, 216, 200)));
        restored.Step();
        SimEvent rejection = Assert.Single(restored.GetView(1).Events, item => item.Sequence == 100);
        Assert.Equal(SimEventKind.CommandRejected, rejection.Kind);
        Assert.Equal((int)CommandFailure.BuildingLimit, rejection.Detail);
        view = restored.GetView(1);
        Assert.Equal(23, view.Buildings.Count(building => building.Kind == BuildingKind.Collector));
        Assert.True(view.CoreBalance >= balance);
        // 초과분을 가진 채 다시 저장해도 그대로 열린다.
        var reopened = SimulationWorld.RestoreCheckpoint(rules, restored.CaptureCheckpoint());
        Assert.Equal(23, reopened.GetView(1).Buildings.Count(building => building.Kind == BuildingKind.Collector));

        // 원본 주기로도 불가능한 생산 시각은 줄이지 않고 거절한다.
        JObject invalid = JObject.Parse(File.ReadAllText(primary));
        Collectors((JObject)invalid["Save"]!["World"]!)[1]["NextProductionTick"] = tick + 10_000;
        string corrupt = directory.Child("corrupt"), rejected = directory.PathFor("rejected");
        File.WriteAllText(Path.Combine(corrupt, "world-v38c.json"), invalid.ToString(Formatting.None));
        Assert.ThrowsAny<Exception>(() => WorldSaveMigration.Run(corrupt, rejected, V38Data, TargetData));
        Assert.False(Directory.Exists(rejected));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SchemaFiveMigrationMovesTheChosenBranchRankWithoutChangingOtherState(bool v37Data)
    {
        // 실제 v37 저장은 v37 gamedata 해시로 기록되어 있고, 현재 gamedata와 원본이 다르다.
        string sourceData = v37Data ? V37Data : TargetData;
        using var directory = new TestDirectory();
        GameRules rules = GameRulesTests.Rules();
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200), new Vector2(200, 220), baseLevel: 3, cores: 500,
            natureForge: true, energyForge: true));
        var world = new SimulationWorld(rules, setup, 7);
        BuildingView[] forges = world.GetView(1).Buildings.Where(building => building.Kind is BuildingKind.NatureForge or BuildingKind.EnergyForge)
            .OrderBy(building => building.Kind).ToArray();
        Assert.Equal(2, forges.Length);
        foreach (var command in new[] {
                     SimCommand.UpgradeFacility(1, forges[0].Id, FacilityUpgradeBranch.B, 1),
                     SimCommand.UpgradeFacility(2, forges[0].Id, FacilityUpgradeBranch.B, 2),
                     SimCommand.UpgradeFacility(3, forges[1].Id, FacilityUpgradeBranch.A, 1),
                     // 스키마 5의 공용 대기열이 시설별 대기열로 나뉘는지도 함께 본다.
                     SimCommand.Train(4, "water"), SimCommand.Train(5, "light"), SimCommand.Train(6, "water") })
            Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, command));
        world.Step();
        string source = directory.Child("before"), output = directory.PathFor("after");
        new FileWorldStore(source, rules).Save(new WorldSave("test", world.CaptureCheckpoint(),
            new() { ["00112233445566778899aabbccddeeff"] = 1 }, 2));
        string primary = Path.Combine(source, "world-test.json");
        JObject wrapper = JObject.Parse(File.ReadAllText(primary));
        var checkpoint = (JObject)wrapper["Save"]!["World"]!;
        JObject expected = (JObject)checkpoint.DeepClone();
        ToSchemaFive(checkpoint);
        checkpoint["SchemaVersion"] = 5;
        if (v37Data)
        {
            string v37Hash = new GameDataDocument(File.ReadAllText(V37Data)).Sha256;
            Assert.NotEqual(rules.DataHash, v37Hash);
            wrapper["DataHash"] = checkpoint["DataHash"] = v37Hash;
        }
        File.WriteAllText(primary, wrapper.ToString(Formatting.None));
        byte[] sourceBytes = File.ReadAllBytes(primary);
        // 스키마 6 로더는 스키마 5 저장을 직접 열지 않는다.
        Assert.Throws<InvalidDataException>(() => new FileWorldStore(source, rules).Load("test"));

        Assert.Equal(0, WorldSaveMigration.Run(source, output, sourceData, TargetData));

        JObject migrated = (JObject)JObject.Parse(File.ReadAllText(Path.Combine(output, "world-test.json")))["Save"]!["World"]!;
        Assert.True(JToken.DeepEquals(expected, migrated));
        WorldSave saved = Assert.IsType<WorldSave>(new FileWorldStore(output, rules).Load("test"));
        var restored = SimulationWorld.RestoreCheckpoint(rules, saved.World);
        Assert.True(restored.TryResumeGhost(1));
        BuildingView[] after = restored.GetView(1).Buildings.Where(building => building.Id == forges[0].Id || building.Id == forges[1].Id)
            .OrderBy(building => building.Kind).ToArray();
        Assert.Equal(new FacilityUpgradeRanks(0, 2), after[0].UpgradeRanks);
        Assert.Equal(new FacilityUpgradeRanks(1, 0), after[1].UpgradeRanks);
        Assert.True(restored.GetView(1).TrainingLanes.All(lane => lane.Active));
        Assert.Single(restored.GetView(1).TrainingQueue);
        Assert.Equal(sourceBytes, File.ReadAllBytes(primary));

        // 스키마 5 형식이 아닌 값은 출력 없이 거절한다.
        foreach (JObject building in checkpoint["Buildings"]!)
            if ((int)building["Id"]! == forges[0].Id) building["UpgradeBranch"] = 0;
        File.WriteAllText(primary, wrapper.ToString(Formatting.None));
        Assert.Throws<ArgumentException>(() => WorldSaveMigration.Run(source, directory.PathFor("rejected"), sourceData, TargetData));
        Assert.False(Directory.Exists(directory.PathFor("rejected")));
    }

    // 스키마 6의 갈래별 단계를 스키마 5의 선택 갈래·단계 필드로 되돌린다. 테스트 fixture는 한 갈래만 올린 시설만 쓴다.
    private static void ToSchemaFive(JObject checkpoint)
    {
        foreach (JObject player in checkpoint["Players"]!) MergeTrainingLanes(player);
        foreach (JObject building in checkpoint["Buildings"]!)
        {
            int a = (int)building["UpgradeRankA"]!, b = (int)building["UpgradeRankB"]!;
            Assert.True(a == 0 || b == 0);
            building.Remove("UpgradeRankA");
            building.Remove("UpgradeRankB");
            building.Add("UpgradeBranch", a != 0 ? (int)FacilityUpgradeBranch.A : b != 0 ? (int)FacilityUpgradeBranch.B : 0);
            building.Add("UpgradeRank", Math.Max(a, b));
        }
    }

    [Fact]
    public void InstantConversionMigrationPreservesAnExistingCandidatesProgress()
    {
        using var directory = new TestDirectory();
        GameRules target = GameRulesTests.Rules();
        JObject previousData = GameRulesTests.Data().Root;
        previousData.SelectToken("economy.pvpRecovery.instant")!.Parent!.Remove();
        var previous = new GameRules(new GameDataDocument(previousData.ToString()));
        Assert.False(previous.PvpConversionInstant);
        Assert.True(target.PvpConversionInstant);
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(300), new Vector2(100), 4));
        setup.Players.Add(new PlayerSpawn(2, "water", new Vector2(700), new Vector2(720), 4));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(100)));
        setup.Units.Add(new UnitSpawn(2, "earth", new Vector2(101, 100), health: 1));
        var world = new SimulationWorld(previous, setup, 1);
        world.Step();
        for (int tick = 0; tick < 19; tick++) world.Step();
        var candidate = Assert.Single(world.GetView(1).Candidates);
        Assert.Equal(19, candidate.ProgressTicks);
        string source = directory.Child("before"), output = directory.PathFor("after");
        string oldData = directory.PathFor("before.json");
        File.WriteAllText(oldData, previousData.ToString());
        new FileWorldStore(source, previous).Save(new WorldSave("test", world.CaptureCheckpoint(),
            new() { ["00112233445566778899aabbccddeeff"] = 1, ["11223344556677889900aabbccddeeff"] = 2 }, 3));

        Assert.Equal(0, WorldSaveMigration.Run(source, output, oldData, TargetData));

        var restored = SimulationWorld.RestoreCheckpoint(target, new FileWorldStore(output, target).Load("test")!.World);
        Assert.True(restored.TryResumeGhost(1));
        Assert.Equal(19, Assert.Single(restored.GetView(1).Candidates).ProgressTicks);
        Assert.Equal(1, restored.GetView(1).ReservedPopulation);
        for (int tick = 19; tick < target.PvpRecoverySecureTicks - 1; tick++) restored.Step();
        Assert.True(restored.HasConversionCandidates);
        restored.Step();
        Assert.False(restored.HasConversionCandidates);
        Assert.Equal(1, CombatTests.Find(restored, candidate.Id).OwnerId);
        Assert.Equal(0, restored.GetView(1).ReservedPopulation);
    }

    [Fact]
    public void EcologySettingsMigrationPreservesNeutralSitesAndExistingCoreTimers()
    {
        using var directory = new TestDirectory();
        GameRules target = GameRulesTests.Rules();
        JObject previousData = GameRulesTests.Data().Root;
        previousData["neutral"]!["walkSpacingSeconds"] = 60;
        previousData.SelectToken("economy.opening.explorationBundlesPerMinute")!.Parent!.Remove();
        previousData.SelectToken("economy.opening.explorationCoreLifetimeSeconds")!.Parent!.Remove();
        var previous = new GameRules(new GameDataDocument(previousData.ToString()));
        GameRules room = previous.ForRoom(2);
        var world = OpeningRouteTests.Fresh(room, 41);
        Assert.True(world.TryChooseSpawn(out Vector2 home, out Vector2 start));
        Assert.True(world.TryAddPlayer(new PlayerSpawn(1, "water", home, start)));
        world.Step();
        string source = directory.Child("before"), output = directory.PathFor("after");
        string oldData = directory.PathFor("before.json");
        previousData.SelectToken("economy.mapCoreWalkSpacingSeconds")!.Parent!.Remove();
        previousData["mainWorldLayout"]!["openingRouteSeconds"] = 51;
        string previousJson = previousData.ToString();
        File.WriteAllText(oldData, previousJson);
        new FileWorldStore(source, previous).Save(new WorldSave("test", world.CaptureCheckpoint(),
            new() { ["00112233445566778899aabbccddeeff"] = 1 }, 2, "탐색 전 월드", 1, 2));
        string original = Path.Combine(source, "world-test.json");
        JObject wrapper = JObject.Parse(File.ReadAllText(original));
        JToken previousWorld = wrapper["Save"]!["World"]!;
        wrapper["DataHash"] = previousWorld["DataHash"] = new GameDataDocument(previousJson).Sha256;
        foreach (JObject core in previousWorld["Cores"]!) core.Remove("MapSpawn");
        File.WriteAllText(original, wrapper.ToString());
        byte[] unchanged = File.ReadAllBytes(original);

        Assert.Equal(0, WorldSaveMigration.Run(source, output, oldData, TargetData));
        var restored = SimulationWorld.RestoreCheckpoint(target, new FileWorldStore(output, target).Load("test")!.World);
        JObject before = OpeningRouteTests.Snapshot(world);
        JObject after = OpeningRouteTests.Snapshot(restored);
        Assert.True(JToken.DeepEquals(before["Ecology"], after["Ecology"]));
        Assert.True(JToken.DeepEquals(before["Cores"], after["Cores"]));
        Assert.Equal(unchanged, File.ReadAllBytes(original));
    }

    [Theory]
    [InlineData(2, 240)]
    [InlineData(15, 657)]
    public void FacilityMigrationPreservesLegacyRoomGeometryAndStartsCollectorSchedule(int players, float mapSize)
    {
        using var directory = new TestDirectory();
        GameDataDocument data = GameRulesTests.Data();
        var rules = new GameRules(data);
        var oldData = (JObject)data.Root.DeepClone();
        foreach (string path in new[] { "neutral.walkSpacingSeconds", "buildings.collector.production", "facilityUpgrades" })
            oldData.SelectToken(path)!.Parent!.Remove();
        oldData["population"]!["max"] = 100;
        oldData["world"]!["roomMapSizeAtTwoPlayers"] = 240;
        var levels = (JArray)oldData["baseLevels"]!;
        while (levels.Count > 4) levels.RemoveAt(levels.Count - 1);
        var originalRules = new GameDataDocument(oldData.ToString());
        string originalData = directory.PathFor("old-data.json");
        File.WriteAllText(originalData, oldData.ToString());
        string folder = directory.Child("source"), output = directory.PathFor("result");
        var roomRules = rules.ForRoom(players, mapSize);
        var world = new SimulationWorld(roomRules, new WorldSetup(), seed: 41);
        world.EnableEcology(roomRules.RoomMinBaseDistance, legacyPlacement: true);
        Assert.True(world.TryChooseSpawn(out Vector2 home, out Vector2 legion));
        Assert.True(world.TryAddPlayer(new PlayerSpawn(1, "water", home, legion, 4, 100, natureForge: true)));
        BuildingState collector = AddTestCollector(world, home + new Vector2(0, -18));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(1, "water", 1, 1)));
        world.Step();
        var store = new FileWorldStore(folder, rules);
        store.Save(new WorldSave("test", world.CaptureCheckpoint(), new() { ["00112233445566778899aabbccddeeff"] = 1 }, 2,
            "이전 방", 1, players));
        string pathToSave = Path.Combine(folder, "world-test.json");
        JObject wrapper = JObject.Parse(File.ReadAllText(pathToSave));
        var original = (JObject)wrapper["Save"]!["World"]!;
        RemoveFacilityFields(original);
        original["SchemaVersion"] = 3;
        original["DataHash"] = wrapper["DataHash"] = originalRules.Sha256;
        File.WriteAllText(pathToSave, wrapper.ToString());
        byte[] input = File.ReadAllBytes(pathToSave);

        Assert.Equal(0, WorldSaveMigration.Run(folder, output, originalData, TargetData));

        var save = new FileWorldStore(output, rules).Load("test")!;
        Assert.Equal(mapSize, save.World.MapSize);
        JObject migrated = JObject.Parse(JsonConvert.SerializeObject(save.World));
        Assert.True(JToken.DeepEquals(original["Ecology"], migrated["Ecology"]));
        Assert.True(JToken.DeepEquals(original["Players"]![0]!["Explored"], migrated["Players"]![0]!["Explored"]));
        var network = new NetworkWorld(rules, new NetworkSettings(data), save.World, save.NextPlayerId);
        Assert.Equal(mapSize, network.Rules.MapSize);
        Assert.True(network.TryResume(1));
        WorldView view = network.World.GetView(1);
        Assert.Equal(4, view.BaseLevel);
        Assert.Equal(rules.PopulationCap(4), view.PopulationCap);
        Assert.Equal(world.GetView(1).CoreBalance, view.CoreBalance);
        Assert.Equal(1, view.ReservedPopulation);
        BuildingView producer = Assert.Single(view.Buildings, building => building.Id == collector.Id);
        Assert.Equal(default, producer.UpgradeRanks);
        Assert.Equal(view.Tick + rules.CollectorIntervalTicks, producer.NextProductionTick);
        Assert.Equal(input, File.ReadAllBytes(pathToSave));

        oldData.SelectToken("legion.squads.quickTransferCount")!.Replace(4);
        var differentRules = new GameDataDocument(oldData.ToString());
        File.WriteAllText(originalData, oldData.ToString());
        original["DataHash"] = wrapper["DataHash"] = differentRules.Sha256;
        File.WriteAllText(pathToSave, wrapper.ToString());
        Assert.Throws<InvalidDataException>(() => WorldSaveMigration.Run(folder, directory.PathFor("different"), originalData, TargetData));
        Assert.False(Directory.Exists(directory.PathFor("different")));
    }

    private static BuildingState AddTestCollector(SimulationWorld world, Vector2 position)
    {
        var state = (WorldState)typeof(SimulationWorld).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(world)!;
        state.AddBuilding(state.PlayerById[1], BuildingKind.Collector, position);
        return state.Buildings[^1];
    }

    [Theory]
    [InlineData("envelope")]
    [InlineData("checkpoint")]
    [InlineData("schema")]
    [InlineData("invalidState")]
    [InlineData("balance")]
    [InlineData("tinyBalance")]
    public void CurrentSchemaMigrationRejectsIncompatibleInputWithoutPublishing(string changed)
    {
        using var directory = new TestDirectory();
        var input = BeforeQuickTransfer(directory);
        string destination = directory.PathFor("result");
        if (changed is "balance" or "tinyBalance")
        {
            JObject target = JObject.Parse(File.ReadAllText(input.TargetData));
            var economy = (JObject)target["economy"]!;
            double chance = economy["conversionChance"]!.Value<double>();
            // Newtonsoft는 값 교체 시 근소한 실수 차이를 무시할 수 있다.
            economy.Remove("conversionChance");
            economy.Add("conversionChance", chance + (changed == "balance" ? 0.1 : 1e-15));
            File.WriteAllText(input.TargetData, target.ToString());
        }
        else
        {
            JObject wrapper = JObject.Parse(File.ReadAllText(input.Primary));
            JToken world = wrapper["Save"]!["World"]!;
            switch (changed)
            {
                case "envelope": wrapper["DataHash"] = new string('0', 64); break;
                case "checkpoint": world["DataHash"] = new string('0', 64); break;
                case "schema": world["SchemaVersion"] = 2; break;
                case "invalidState": world["Units"]![0]!["Health"] = -1; break;
            }
            File.WriteAllText(input.Primary, wrapper.ToString());
        }
        byte[] source = File.ReadAllBytes(input.Primary);

        Assert.Throws<InvalidDataException>(() => WorldSaveMigration.Run(input.Folder, destination, input.SourceData, input.TargetData));

        Assert.False(Directory.Exists(destination));
        Assert.Equal(source, File.ReadAllBytes(input.Primary));
        Assert.Empty(Directory.GetDirectories(directory.FullName, ".world-migration-*"));
    }

    [Fact]
    public void BackupOnlySourceRemainsLoadableWithoutCreatingOrChangingSourcePrimary()
    {
        using var directory = new TestDirectory();
        string source = directory.Child("source"), destination = directory.PathFor("result");
        string backup = Path.Combine(source, "world-test.json.bak");
        File.WriteAllText(backup, LegacySave().ToString());
        byte[] bytes = File.ReadAllBytes(backup);
        Assert.Equal(0, WorldSaveMigration.Run(source, destination, SourceData, TargetData));
        Assert.NotNull(new FileWorldStore(destination, GameRulesTests.Rules()).Load("test"));
        Assert.False(File.Exists(Path.Combine(source, "world-test.json")));
        Assert.Equal(bytes, File.ReadAllBytes(backup));
    }

    [Theory]
    [InlineData("same")]
    [InlineData("nested")]
    [InlineData("parent")]
    [InlineData("exists")]
    public void ConflictingPathsNeverModifySourceOrExistingOutput(string mode)
    {
        using var directory = new TestDirectory();
        string source = directory.Child("source");
        string primary = Path.Combine(source, "world-test.json");
        File.WriteAllText(primary, LegacySave().ToString());
        string destination = mode switch { "same" => source, "nested" => Path.Combine(source, "new"), "parent" => directory.FullName, _ => directory.Child("exists") };
        string? sentinel = mode == "exists" ? Path.Combine(destination, "sentinel.txt") : null;
        if (sentinel != null) File.WriteAllText(sentinel, "keep");
        byte[] bytes = File.ReadAllBytes(primary);
        Assert.ThrowsAny<Exception>(() => WorldSaveMigration.Run(source, destination, SourceData, TargetData));
        Assert.Equal(bytes, File.ReadAllBytes(primary));
        if (sentinel != null) Assert.Equal("keep", File.ReadAllText(sentinel));
    }

    [Fact]
    public void FileSystemRootsAreRejectedBeforeReadingWorlds()
    {
        using var directory = new TestDirectory();
        string root = Path.GetPathRoot(directory.FullName)!;
        Assert.Throws<ArgumentException>(() => WorldSaveMigration.Run(root, directory.PathFor("result"), SourceData, TargetData));
        Assert.Throws<ArgumentException>(() => WorldSaveMigration.Run(directory.Child("source"), root, SourceData, TargetData));
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("oversize")]
    [InlineData("hash")]
    [InlineData("format")]
    [InlineData("counterOverflow")]
    public void InvalidInputsLeaveSourceAndBackupAndNoDestination(string mode)
    {
        using var directory = new TestDirectory();
        string source = directory.Child("source"), destination = directory.PathFor("result");
        string primary = Path.Combine(source, "world-test.json"), backup = primary + ".bak";
        string json = LegacySave().ToString();
        File.WriteAllText(backup, json);
        if (mode == "duplicate") File.WriteAllText(primary, json.Replace("\"Format\": 1", "\"Format\": 1, \"Format\": 1"));
        else if (mode == "hash") File.WriteAllText(primary, json.Replace(WorldCheckpointUpgrade.SupportedSourceHash, new string('0', 64)));
        else if (mode == "format") File.WriteAllText(primary, json.Replace("\"Format\": 1", "\"Format\": \"1\""));
        else if (mode == "counterOverflow")
        {
            JObject invalid = JObject.Parse(json);
            invalid["Save"]!["World"]!["Players"]![0]!["Converted"] = long.MaxValue;
            invalid["Save"]!["World"]!["Players"]![0]!["Trained"] = 1L;
            File.WriteAllText(primary, invalid.ToString());
        }
        else { using var stream = File.Create(primary); stream.SetLength(32L * 1024 * 1024 + 1); }
        byte[] bytes = File.ReadAllBytes(primary), backupBytes = File.ReadAllBytes(backup);
        Assert.ThrowsAny<Exception>(() => WorldSaveMigration.Run(source, destination, SourceData, TargetData));
        Assert.False(Directory.Exists(destination));
        Assert.Equal(bytes, File.ReadAllBytes(primary));
        Assert.Equal(backupBytes, File.ReadAllBytes(backup));
        Assert.Empty(Directory.GetDirectories(directory.FullName, ".world-migration-*"));
    }

    private static WorldCheckpointUpgrade.LegacyRules SourceRules() => new(File.ReadAllText(SourceData));

    private static (string Folder, string Primary, string SourceData, string TargetData, GameRules Rules) BeforeQuickTransfer(TestDirectory directory)
    {
        string targetJson = File.ReadAllText(TargetData);
        var targetData = new GameDataDocument(targetJson);
        var rules = new GameRules(targetData);
        var source = (JObject)targetData.Root.DeepClone();
        Assert.True(((JObject)source["legion"]!["squads"]!).Remove("quickTransferCount"));
        source.SelectToken("economy.pvpRecovery.instant")!.Parent!.Remove();
        string sourceData = directory.PathFor("source.json"), targetPath = directory.PathFor("target.json");
        File.WriteAllText(sourceData, source.ToString());
        File.WriteAllText(targetPath, targetJson);
        string sourceHash = new GameDataDocument(source.ToString()).Sha256;

        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200), new Vector2(200, 220), cores: 129, natureForge: true));
        setup.Units.Add(new UnitSpawn(1, "water", new Vector2(202, 220), health: 10));
        var world = new SimulationWorld(rules, setup, 7);
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(1, "water", 2, 2)));
        Assert.Equal(CommandAdmission.Accepted, world.TryEnqueue(1, SimCommand.Train(2, "water", 1, 4)));
        world.Step();
        world = SimulationWorld.RestoreCheckpoint(rules, world.CaptureCheckpoint());
        string folder = directory.Child("source");
        var store = new FileWorldStore(folder, rules);
        store.Save(new WorldSave("test", world.CaptureCheckpoint(), new() { ["00112233445566778899aabbccddeeff"] = 1 }, 2));
        string primary = Path.Combine(folder, "world-test.json");
        JObject wrapper = JObject.Parse(File.ReadAllText(primary));
        wrapper["DataHash"] = sourceHash;
        wrapper["Save"]!["World"]!["DataHash"] = sourceHash;
        File.WriteAllText(primary, wrapper.ToString());
        return (folder, primary, sourceData, targetPath, rules);
    }

    private static void LowerFieldName(JObject source, string path)
    {
        var property = (JProperty)source.SelectToken(path)!.Parent!;
        property.Replace(new JProperty(property.Name.ToLowerInvariant(), property.Value.DeepClone()));
    }

    // 동결 샘플의 해시는 원본 데이터와 다르므로 성공 사례는 명시적으로 만든 v1 스키마 fixture를 쓴다.
    private static JObject LegacyWorld(GameRules rules)
    {
        var setup = new WorldSetup();
        setup.Players.Add(new PlayerSpawn(1, "water", new Vector2(200), new Vector2(200, 220), cores: 123, natureForge: true));
        setup.Cores.Add(new CoreSpawn(new Vector2(250), 7));
        for (int i = 0; i < rules.GarrisonCap(1) + 2; i++) setup.Units.Add(new UnitSpawn(1, "water", new Vector2(202 + i, 220), garrison: i < rules.GarrisonCap(1)));
        var world = ToLegacy(JObject.FromObject(new SimulationWorld(rules, setup, 7).CaptureCheckpoint()));
        foreach (JObject player in world["Players"]!)
            player["Training"] = new JArray(new JObject { ["Id"] = 7UL, ["Element"] = rules.ElementIndex("water"), ["Cost"] = 8 }, new JObject { ["Id"] = 9UL, ["Element"] = rules.ElementIndex("fire"), ["Cost"] = 10 });
        foreach (JObject unit in world["Units"]!) unit["Garrison"] = true;
        return world;
    }

    private static JObject ToLegacy(JObject world)
    {
        RemoveFacilityFields(world);
        world.Remove("SchemaVersion"); world.Remove("Candidates"); world["DataHash"] = WorldCheckpointUpgrade.SupportedSourceHash; world["Tick"] = 100;
        foreach (JObject player in world["Players"]!)
        {
            foreach (string field in new[] { "FocusAnchor", "Squads", "TrainingStartTick", "TrainingEndTick", "TrainingPausedAtTick", "NextTrainingOrderId", "RecallSquad", "RecallEndTick", "RecallReadyTick", "RecallSequence", "RecallArrivalSlots", "NextDefenseAlarmTick", "JourneyTotal", "JourneyAcknowledged" }) player.Remove(field);
            foreach (JObject order in player["Training"]!) order.Remove("TargetSquad");
        }
        foreach (JObject unit in world["Units"]!)
        {
            foreach (string field in new[] { "SquadId", "DestinationSquadId", "IsReinforcing", "MovementRevision", "KillerSquad", "FreeOrigin", "RescuedOnce", "LastHitSquads" }) unit.Remove(field);
            foreach (JObject status in unit["Statuses"]!) status.Remove("SourceSquad");
        }
        foreach (JObject building in world["Buildings"]!) { building.Remove("FreeOrigin"); building.Remove("KillerSquad"); }
        foreach (JObject area in world["Areas"]!) area.Remove("SourceSquad");
        return world;
    }

    private static void RemoveFacilityFields(JObject world)
    {
        world.Remove("MapSize");
        foreach (JObject player in world["Players"]!)
        {
            MergeTrainingLanes(player);
            foreach (JObject order in player["Training"]!) order.Remove("AttackBonus");
        }
        foreach (JObject unit in world["Units"]!) unit.Remove("TrainingAttackBonus");
        if (world["Candidates"] is JArray candidates)
            foreach (JObject candidate in candidates) candidate.Remove("TrainingAttackBonus");
        foreach (JObject building in world["Buildings"]!)
            foreach (string field in new[] { "UpgradeRankA", "UpgradeRankB", "NextProductionTick", "ProductionPausedAtTick", "PaidCores" })
                building.Remove(field);
    }

    // 스키마 6 이전의 공용 대기열 하나로 되돌린다. 가장 먼저 접수한 주문이 속한 시설의 타이머를 남긴다.
    private static void MergeTrainingLanes(JObject player)
    {
        if (player["TrainingLanes"] is not JArray lanes) return;
        player.Remove("TrainingLanes");
        var orders = lanes.SelectMany(lane => (JArray)lane["Orders"]!).OrderBy(order => (ulong)order["Id"]!).ToArray();
        JToken? active = orders.Length == 0 ? null : lanes.First(lane => ((JArray)lane["Orders"]!).Any(order => (ulong)order["Id"]! == (ulong)orders[0]["Id"]!));
        player["Training"] = new JArray(orders.Select(order => order.DeepClone()));
        player["TrainingStartTick"] = active?["StartTick"]?.DeepClone() ?? 0L;
        player["TrainingEndTick"] = active?["EndTick"]?.DeepClone() ?? 0L;
        player["TrainingPausedAtTick"] = active?["PausedAtTick"]?.DeepClone() ?? -1L;
    }

    private static JArray RemoveNewUnitFields(JArray units)
    {
        var wrapper = new JObject { ["Players"] = new JArray(), ["Units"] = units.DeepClone(), ["Buildings"] = new JArray(), ["Areas"] = new JArray() };
        return (JArray)ToLegacy(wrapper)["Units"]!;
    }

    private static JObject LegacySave() => new() { ["Format"] = 1, ["DataHash"] = WorldCheckpointUpgrade.SupportedSourceHash,
        ["Save"] = new JObject { ["WorldId"] = "test", ["World"] = LegacyWorld(GameRulesTests.Rules()), ["Players"] = new JObject { ["00112233445566778899aabbccddeeff"] = 1 }, ["NextPlayerId"] = 2, ["Title"] = null, ["MinimumPlayers"] = 0, ["Capacity"] = 0 } };

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md"))) return directory.FullName;
        throw new DirectoryNotFoundException("테스트 저장소 루트를 찾지 못했습니다.");
    }

    private sealed class TestDirectory : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("world-upgrade-");
        public string FullName => directory.FullName;
        public string PathFor(string child) => Path.Combine(FullName, child);
        public string Child(string child) => Directory.CreateDirectory(PathFor(child)).FullName;
        public void Dispose() => directory.Delete(true);
    }
}

using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using Xunit;
using Xunit.Abstractions;

namespace ElementalLegion.Tests;

/// <summary>튜토리얼 로컬 세션이 단계 판정·안전장치·승리 억제를 지키고, 명령과 조작 보고만으로 승리까지 완주되는지 검증한다.</summary>
public sealed class TutorialSessionTests
{
    private readonly ITestOutputHelper output;
    public TutorialSessionTests(ITestOutputHelper output) => this.output = output;

    private sealed class Driver : IDisposable
    {
        internal readonly ClientConnection Client;
        internal readonly GameRules Rules;
        private ulong sequence;
        internal long Ticks;

        internal Driver(int startingIndex = 0)
        {
            var data = GameRulesTests.Data();
            Rules = new GameRules(data);
            Client = new ClientConnection(Rules, new NetworkSettings(data));
            Client.ConnectTutorial(Rules.StartingElements[startingIndex], "테스터");
        }

        internal ulong Next => ++sequence;
        internal WorldState World => Client.LocalSession.Network.World.TutorialState;
        internal PlayerState Human => World.PlayerById[TutorialScenario.HumanId];
        internal TutorialStatus Status => Client.Tutorial;
        internal int Stage => Status.Stage;

        internal void Step(int ticks = 1)
        {
            for (int index = 0; index < ticks && Client.State == ConnectionState.Connected; index++)
            {
                Client.LocalSession.StepTicks(1);
                Client.Poll();
                Ticks++;
            }
        }

        /// <summary>조건이 참이 될 때까지 진행하고 걸린 틱 수를 돌려준다. 한도를 넘기면 실패한다.</summary>
        internal void StepUntil(Func<bool> done, int limitTicks, string what, Action? eachSecond = null)
        {
            for (int index = 0; index < limitTicks; index++)
            {
                if (done()) return;
                if (eachSecond != null && index % Rules.TickRate == 0) eachSecond();
                Step();
            }
            Assert.True(done(), what + " 단계가 제한 시간 안에 끝나지 않았습니다. 현재 단계 " + Stage);
        }

        public void Dispose() => Client.Dispose();
    }

    [Fact]
    public void TutorialStartsInIsolatedPassiveWorld()
    {
        using var driver = new Driver();
        Assert.Equal(ConnectionState.Connected, driver.Client.State);
        Assert.True(driver.Client.IsSingleplayer);
        Assert.True(driver.Client.IsTutorial);
        Assert.True(driver.Status.IsActive);
        Assert.Equal(TutorialStages.Movement, driver.Stage);
        Assert.Equal(WorldMapLayout.CurrentVersion, driver.Client.MapLayoutVersion);
        Assert.Equal(2, driver.World.Players.Count);
        // 생태가 없으므로 중립·맵 핵이 없고 사람의 출현 보호도 없다. 상대만 공성 단계 전까지 보호된다.
        Assert.DoesNotContain(driver.World.Units, unit => unit.OwnerId < 0);
        Assert.Empty(driver.World.Cores);
        Assert.Equal(0, driver.Human.ProtectionEndTick);
        Assert.Equal(long.MaxValue, driver.World.PlayerById[TutorialScenario.OpponentId].ProtectionEndTick);
        Assert.DoesNotContain(driver.World.Units, unit => unit.OwnerId == TutorialScenario.OpponentId);

        driver.Step(driver.Rules.TickRate * 30);
        // 상대는 명령을 내지 않으므로 병력·건물이 그대로다.
        Assert.Single(driver.World.Buildings, building => building.OwnerId == TutorialScenario.OpponentId);
        Assert.DoesNotContain(driver.World.Units, unit => unit.OwnerId < 0);
        Assert.Equal(TutorialStages.Movement, driver.Stage);
    }

    [Fact]
    public void CheatsAndServerJudgedReportsAreRejected()
    {
        using var driver = new Driver();
        Assert.False(driver.Client.TryApplySingleplayerCheatAddCores(100));
        Assert.False(driver.Client.TryApplySingleplayerCheatSpawnAllElementsSquad1(out _));
        Assert.False(driver.Client.ReportTutorialAction(TutorialObjective.MoveKeys));
        Assert.False(driver.Client.ReportTutorialAction(TutorialObjective.DestroyBase));
        Assert.False(driver.Status.IsDone(TutorialObjective.MoveKeys));
        Assert.True(driver.Client.ReportTutorialAction(TutorialObjective.Zoom));
        Assert.True(driver.Status.IsDone(TutorialObjective.Zoom));
    }

    [Fact]
    public void RegularSingleplayerHasNoTutorial()
    {
        var data = GameRulesTests.Data();
        var rules = new GameRules(data);
        using var client = new ClientConnection(rules, new NetworkSettings(data));
        client.ConnectSingleplayer(rules.StartingElements[0], "테스터", true, 1, false);
        Assert.False(client.IsTutorial);
        Assert.False(client.Tutorial.IsActive);
        Assert.False(client.ReportTutorialAction(TutorialObjective.Zoom));
        Assert.False(client.SkipTutorialStage());
        Assert.True(client.TryApplySingleplayerCheatAddCores(100));
    }

    [Fact]
    public void VictoryWaitsForSiegeStageAndSkipStopsBeforeSiege()
    {
        // 보호로는 일어날 수 없는 상태를 직접 만들어, 앞 단계에서 상대가 사라져도 승리·공성 목표를 앞당기지 않는지 본다.
        using var driver = new Driver();
        BuildingState opponentBase = driver.World.Buildings.Single(building => building.OwnerId == TutorialScenario.OpponentId);
        opponentBase.Health = 0;
        driver.World.PlayerById[TutorialScenario.OpponentId].BaseDestroyed = true;
        driver.Step(5);
        Assert.Equal(ConnectionState.Connected, driver.Client.State);
        Assert.False(driver.Client.Victorious);
        Assert.Single(driver.World.Players);

        for (int stage = TutorialStages.Movement; stage < TutorialStages.Siege; stage++)
        {
            Assert.Equal(stage, driver.Stage);
            Assert.True(driver.Client.SkipTutorialStage());
        }
        Assert.Equal(TutorialStages.Siege, driver.Stage);
        Assert.False(driver.Status.IsDone(TutorialObjective.DestroyBase), "공성 목표가 앞 단계에서 채워졌습니다.");
        Assert.False(driver.Client.SkipTutorialStage());
        Assert.False(driver.Client.Victorious);
        driver.Step(2);
        Assert.True(driver.Client.Victorious);
    }

    [Fact]
    public void OpponentBaseCannotBeDestroyedBeforeSiegeStage()
    {
        using var driver = new Driver();
        int second = driver.Rules.TickRate;
        BuildingState target = driver.World.Buildings.Single(building => building.OwnerId == TutorialScenario.OpponentId &&
            building.Kind == BuildingKind.Base);
        float maxHealth = target.Health;
        Vector2 front = target.Position + Vector2.Normalize(driver.Human.Squads[0].Position - target.Position) * (target.Radius + 3);
        // 1단계에서 곧장 상대 원시핵으로 몰려가 공성 예고와 파괴 시간을 넉넉히 넘긴다.
        for (int index = 0; index < 120; index++)
        {
            for (byte squad = 1; squad <= 3; squad++) driver.Client.SendMoveTo(driver.Next, squad, front);
            driver.Step(second);
        }
        Assert.Contains(driver.World.Units, unit => unit.OwnerId == TutorialScenario.HumanId && !unit.Garrison &&
            Vector2.Distance(unit.Position, target.Position) <= target.Radius + 10);
        Assert.True(driver.World.PlayerById.ContainsKey(TutorialScenario.OpponentId), "공성 단계 전에 상대가 사라졌습니다.");
        Assert.Equal(maxHealth, target.Health);
        Assert.Equal(0, driver.World.PlayerById[TutorialScenario.OpponentId].RaidWarningEndTick);
        Assert.False(driver.Status.IsDone(TutorialObjective.SiegeWarning));
        Assert.False(driver.Status.IsDone(TutorialObjective.DestroyBase));
        Assert.False(driver.Client.Victorious);

        // 공성 단계에 들어서면 같은 자리의 병력이 원시핵을 치기 시작하고 예고를 거쳐 파괴한다.
        while (driver.Stage < TutorialStages.Siege) Assert.True(driver.Client.SkipTutorialStage());
        bool warned = false;
        driver.StepUntil(() => driver.Client.Victorious, 180 * second, "공성", () =>
        {
            warned |= driver.Status.IsDone(TutorialObjective.SiegeWarning);
            if (driver.Client.State != ConnectionState.Connected) return;
            for (byte squad = 1; squad <= 3; squad++) driver.Client.SendMoveTo(driver.Next, squad, front);
        });
        Assert.True(warned, "공성 예고를 거치지 않았습니다.");
    }

    [Fact]
    public void EmptiedGarrisonIsRefilledSoRallyStaysPossible()
    {
        using var driver = new Driver();
        int second = driver.Rules.TickRate;
        while (driver.Stage < TutorialStages.Reinforce) Assert.True(driver.Client.SkipTutorialStage());
        int Garrison() => driver.World.Units.Count(unit => unit.OwnerId == TutorialScenario.HumanId && unit.Health > 0 &&
            unit.Garrison && unit.SquadId == 4 && !unit.IsReinforcing && !unit.Captain);
        Assert.True(Garrison() > 0);
        // 대장을 뺀 수비대를 야전으로 모두 내보내 G 집결로 보낼 병력이 없게 만든다(대장은 분대를 떠나지 않는다).
        driver.StepUntil(() => Garrison() == 0, 10 * second, "수비대 비우기", () =>
        {
            if (Garrison() > 0) driver.Client.SendQuickTransfer(driver.Next, 4, 1);
        });
        Assert.False(driver.Status.IsDone(TutorialObjective.Rally));
        driver.StepUntil(() => Garrison() > 0, 5 * second, "수비대 보충");
        driver.Client.SendRally(driver.Next);
        driver.Step(2);
        Assert.True(driver.Status.IsDone(TutorialObjective.Rally));
    }

    [Fact]
    public void ShiftTrainingDoesNotAlsoCompleteSingleTraining()
    {
        using var driver = new Driver();
        while (driver.Stage < TutorialStages.Growth) Assert.True(driver.Client.SkipTutorialStage());
        driver.Step(2);
        driver.Client.SendTrain(driver.Next, driver.Human.MainElement, 1, 1, TrainingForgeChoice.EachForge);
        driver.Step(2);
        Assert.True(driver.Status.IsDone(TutorialObjective.TrainEachForge));
        Assert.False(driver.Status.IsDone(TutorialObjective.Train), "Shift 전체 양성 한 번으로 일반 양성까지 채워졌습니다.");
        driver.Client.SendTrain(driver.Next, driver.Human.MainElement, 1, 1);
        driver.Step(2);
        Assert.True(driver.Status.IsDone(TutorialObjective.Train));
    }

    [Fact]
    public void WipedFieldSquadIsReinforcedAndNeutralsRespawnWithoutGameOver()
    {
        using var driver = new Driver();
        while (driver.Stage < TutorialStages.Combat) driver.Client.SkipTutorialStage();
        driver.Step();
        Assert.Contains(driver.World.Units, unit => unit.OwnerId < 0 && unit.Health > 0);

        foreach (UnitState unit in driver.World.Units)
            if (unit.Health > 0 && (unit.OwnerId < 0 || unit.OwnerId == TutorialScenario.HumanId && !unit.Garrison))
            { unit.Health = 0; unit.Dead = true; }
        driver.Step(driver.Rules.TickRate * 5);
        Assert.True(driver.Client.State == ConnectionState.Connected, driver.Client.Error);
        Assert.Equal(TutorialStages.Combat, driver.Stage);
        Assert.Equal(driver.Rules.StartFieldUnitCount,
            driver.World.Units.Count(unit => unit.OwnerId == TutorialScenario.HumanId && !unit.Garrison && unit.Health > 0));
        Assert.Contains(driver.World.Units, unit => unit.OwnerId < 0 && unit.Health > 0);
    }

    [Fact]
    public void GrowthStageNeverLeavesTooFewCoresForTheBaseUpgrade()
    {
        using var driver = new Driver();
        while (driver.Stage < TutorialStages.Growth) Assert.True(driver.Client.SkipTutorialStage());
        long cost = driver.Rules.UpgradeCost(2);
        // 원시핵 업그레이드 전에 양성으로 핵을 계속 써도, 매 틱 뒤에는 업그레이드 비용이 남는다.
        for (int index = 0; index < driver.Rules.TickRate * 10; index++)
        {
            driver.Client.SendTrain(driver.Next, driver.Human.MainElement, 1, 1, TrainingForgeChoice.EachForge);
            driver.Step();
            Assert.True(driver.Human.Cores >= cost, $"{index}틱: 핵 {driver.Human.Cores} < {cost}");
        }
        Assert.True(driver.Human.BaseLevel < 2);
        Assert.True(driver.Status.IsDone(TutorialObjective.TrainEachForge), "핵을 실제로 쓰는 양성이 없었습니다.");
    }

    [Fact]
    public void ConstructionStageTopsUpOnlyTheMissingCost()
    {
        using var driver = new Driver();
        while (driver.Stage < TutorialStages.Construction) driver.Client.SkipTutorialStage();
        driver.Step();
        long expected = driver.Rules.BuildingCost(BuildingKind.Collector) + driver.Rules.BuildingCost(BuildingKind.NatureForge, 1);
        Assert.True(driver.Human.Cores >= expected);
        long before = driver.Human.Cores;
        driver.Step(driver.Rules.TickRate);
        Assert.Equal(before, driver.Human.Cores);
    }

    /// <summary>사람이 할 조작을 명령·보고로만 재현해 1~10단계를 모두 마치고 승리한다.</summary>
    [Fact]
    public void AllStagesCanBeCompletedInOrderUntilVictory()
    {
        using var driver = new Driver();
        GameRules rules = driver.Rules;
        int second = rules.TickRate;
        var stageTicks = new long[TutorialStages.Count];
        long stageStart = 0;
        void Finished(int stage)
        {
            Assert.True(driver.Stage > stage, $"{stage}단계가 끝나지 않았습니다.");
            stageTicks[stage] = driver.Ticks - stageStart;
            stageStart = driver.Ticks;
        }
        Vector2 Squad(int id) => driver.Human.Squads[id - 1].Position;

        // 1. 이동
        driver.Client.SendMove(driver.Next, 1, new Vector2(0, 1));
        driver.Step(second);
        driver.Client.SendMove(driver.Next, 1, Vector2.Zero);
        driver.Client.SendMoveTo(driver.Next, 1, Squad(1) + new Vector2(6, 0));
        driver.Step();
        driver.Client.SendMoveTo(driver.Next, 1, Squad(1) + new Vector2(6, 6), RouteMode.Append);
        driver.Step(2);
        Finished(TutorialStages.Movement);

        // 2. 카메라 3. 분대 선택 (서버가 볼 수 없는 조작은 클라이언트가 보고)
        driver.Client.ReportTutorialAction(TutorialObjective.Zoom);
        driver.Client.ReportTutorialAction(TutorialObjective.MinimapCamera);
        driver.Client.ReportTutorialAction(TutorialObjective.BaseFocus);
        Finished(TutorialStages.Camera);
        driver.Client.ReportTutorialAction(TutorialObjective.SelectFieldSquad);
        driver.Client.ReportTutorialAction(TutorialObjective.SelectGarrison);
        driver.Client.ReportTutorialAction(TutorialObjective.SelectAllField);
        Finished(TutorialStages.Squads);

        // 4. 병력 보내기
        driver.Client.SendQuickTransfer(driver.Next, 1, 2);
        driver.Client.SendRally(driver.Next);
        driver.Client.ReportTutorialAction(TutorialObjective.Dashboard);
        driver.Step(2);
        Finished(TutorialStages.Reinforce);

        // 5. 원소핵: 디렉터가 분대 앞에 놓은 핵으로 걸어간다.
        Assert.NotEmpty(driver.World.Cores);
        driver.StepUntil(() => driver.Stage > TutorialStages.Cores, 30 * second, "원소핵", () =>
        {
            if (driver.World.Cores.Count > 0) driver.Client.SendMoveTo(driver.Next, 1, driver.World.Cores[0].Position);
        });
        Finished(TutorialStages.Cores);

        // 6. 전투·전향: 놓인 중립에게 다가가면 자동 공격한다.
        Assert.Contains(driver.World.Units, unit => unit.OwnerId < 0);
        driver.StepUntil(() => driver.Stage > TutorialStages.Combat, 90 * second, "전투·전향", () =>
        {
            UnitState? target = driver.World.Units.FirstOrDefault(unit => unit.OwnerId < 0 && unit.Health > 0);
            if (target != null) driver.Client.SendMoveTo(driver.Next, 1, target.Position);
        });
        Finished(TutorialStages.Combat);
        // 남은 중립을 정리해 귀환 시전이 피격으로 취소되지 않게 한다.
        driver.StepUntil(() => !driver.World.Units.Any(unit => unit.OwnerId < 0 && unit.Health > 0), 60 * second, "잔여 중립", () =>
        {
            UnitState? target = driver.World.Units.FirstOrDefault(unit => unit.OwnerId < 0 && unit.Health > 0);
            if (target != null) driver.Client.SendMoveTo(driver.Next, 1, target.Position);
        });
        stageStart = driver.Ticks;

        // 7. 건설·철거
        Assert.True(TryBuild(driver, BuildingKind.Collector, TutorialObjective.BuildCollector));
        Assert.True(TryBuild(driver, BuildingKind.NatureForge, TutorialObjective.BuildForge));
        BuildingState collector = driver.World.Buildings.First(building =>
            building.OwnerId == TutorialScenario.HumanId && building.Kind == BuildingKind.Collector);
        driver.Client.SendDemolish(driver.Next, collector.Id);
        driver.Step(2);
        Finished(TutorialStages.Construction);

        // 8. 강화·양성: 미리 지은 응집로를 강화하고, 새 응집로가 완공되면 Shift 전체 양성을 낸다.
        driver.Client.SendUpgradeBase(driver.Next);
        driver.Step(2);
        Assert.True(driver.Human.BaseLevel >= 2);
        BuildingState firstForge = driver.World.Buildings.Where(building => building.OwnerId == TutorialScenario.HumanId &&
            building.Kind == BuildingKind.NatureForge).OrderBy(building => building.Id).First();
        driver.Client.SendUpgradeFacility(driver.Next, firstForge.Id, FacilityUpgradeBranch.A, 1);
        driver.Client.SendTrain(driver.Next, driver.Human.MainElement, 1, 1);
        driver.StepUntil(() => !driver.World.Buildings.Any(building => building.OwnerId == TutorialScenario.HumanId &&
            building.IsUnderConstruction), 15 * second, "응집로 완공");
        driver.Client.SendTrain(driver.Next, driver.Human.MainElement, 1, 1, TrainingForgeChoice.EachForge);
        driver.Step(2);
        Assert.True(driver.Status.IsDone(TutorialObjective.UpgradeFacility), "시설 강화");
        Assert.True(driver.Status.IsDone(TutorialObjective.Train), "양성");
        Assert.True(driver.Status.IsDone(TutorialObjective.TrainEachForge), "전체 양성");
        Finished(TutorialStages.Growth);

        // 9. 귀환·철수·메뉴
        driver.StepUntil(() => driver.Status.IsDone(TutorialObjective.Recall), 20 * second, "귀환", () =>
        {
            if (driver.Human.RecallSquad == 0) driver.Client.SendRecall(driver.Next, 1);
        });
        driver.StepUntil(() => driver.Status.IsDone(TutorialObjective.Evacuate), 30 * second, "철수", () =>
        {
            if (driver.Human.EvacuationEndTick == 0) driver.Client.SendEvacuate(driver.Next);
        });
        driver.Client.ReportTutorialAction(TutorialObjective.Menu);
        Finished(TutorialStages.Retreat);

        // 10. 공성 승리: 모든 야전 분대를 상대 원시핵 앞으로 보낸다.
        BuildingState target = driver.World.Buildings.Single(building => building.OwnerId == TutorialScenario.OpponentId);
        Vector2 front = target.Position + Vector2.Normalize(Squad(1) - target.Position) * (target.Radius + 3);
        bool warned = false;
        driver.StepUntil(() => driver.Client.Victorious, 180 * second, "공성", () =>
        {
            warned |= driver.Status.IsDone(TutorialObjective.SiegeWarning);
            if (driver.Client.State != ConnectionState.Connected) return;
            for (byte squad = 1; squad <= 3; squad++) driver.Client.SendMoveTo(driver.Next, squad, front);
        });
        Assert.True(warned, "공성 예고를 거치지 않았습니다.");
        stageTicks[TutorialStages.Siege] = driver.Ticks - stageStart;
        Assert.True(driver.Client.Victorious);
        // 튜토리얼 승리로 끝난 전장도 머문 시간을 경험치용으로 한 번만 내준다.
        TimeSpan played = driver.Client.ClaimLocalPlayed();
        Assert.True(played > TimeSpan.Zero);
        Assert.Equal(TimeSpan.Zero, driver.Client.ClaimLocalPlayed());
        Assert.Equal(ConnectionState.Disconnected, driver.Client.State);

        for (int stage = 0; stage < TutorialStages.Count; stage++)
            output.WriteLine($"단계 {stage + 1}: {stageTicks[stage] / (double)second:0.0}초");
        output.WriteLine($"자동 완주 월드 시간: {driver.Ticks / (double)second:0.0}초");
    }

    /// <summary>본진 주변 칸을 가까운 순으로 시도해 첫 유효 자리에 짓는다.</summary>
    private static bool TryBuild(Driver driver, BuildingKind kind, TutorialObjective objective)
    {
        GameRules rules = driver.Rules;
        Vector2 basePosition = driver.Human.BasePosition;
        float grid = rules.BuildGridSize;
        int range = (int)Math.Ceiling(rules.BuildRadius / grid);
        var cells = new List<(int X, int Z, float Distance)>();
        for (int dz = -range; dz <= range; dz++)
            for (int dx = -range; dx <= range; dx++)
            {
                int x = (int)Math.Round(basePosition.X / grid) + dx, z = (int)Math.Round(basePosition.Y / grid) + dz;
                float distance = Vector2.Distance(new Vector2(x, z) * grid, basePosition);
                if (distance > rules.BaseRadius + 4 && distance < rules.BuildRadius - 3) cells.Add((x, z, distance));
            }
        foreach (var cell in cells.OrderBy(item => item.Distance))
        {
            driver.Client.SendBuild(driver.Next, kind, cell.X, cell.Z);
            driver.Step();
            if (driver.Status.IsDone(objective)) return true;
        }
        return false;
    }
}

using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>인프로세스 싱글플레이 세션이 인터넷 방과 같은 월드·수신 경로를 쓰고 치트가 그 안에서만 동작하는지 검증한다.</summary>
public sealed class SingleplayerSessionTests
{
    private static (GameRules Rules, NetworkSettings Settings) Setup()
    {
        var data = GameRulesTests.Data();
        return (new GameRules(data), new NetworkSettings(data));
    }

    private static ClientConnection Connect(bool immediate, int ai = 1, bool opening = false)
    {
        var (rules, settings) = Setup();
        var client = new ClientConnection(rules, settings);
        client.ConnectSingleplayer(rules.StartingElements[0], "테스터", immediate, ai, opening);
        return client;
    }

    /// <summary>벽시계 대신 고정 틱 수를 직접 진행한 뒤 수신 경로를 비운다.</summary>
    private static void Advance(ClientConnection client, int ticks)
    {
        client.LocalSession.StepTicks(ticks);
        client.Poll();
    }

    [Fact]
    public void LobbyStartsWithOneAiAndReflectsEveryEdit()
    {
        var (rules, _) = Setup();
        using var client = Connect(immediate: false);
        Assert.True(client.IsSingleplayer);
        Assert.False(client.IsOnline);
        Assert.Equal(ConnectionState.Lobby, client.State);
        LobbyState lobby = client.Lobby!.Value;
        Assert.Equal(0, lobby.SelfIndex);
        Assert.Single(lobby.Members);
        Assert.Equal(1, lobby.AiCount);

        client.SetLobbyAiCount(3);
        Assert.Equal(3, client.Lobby!.Value.AiCount);
        client.SetLobbyAiCount(2);
        Assert.Equal(2, client.Lobby!.Value.AiCount);
        client.SetLobbyAiDifficulty(1, AiDifficulty.Hard);
        Assert.Equal(AiDifficulty.Hard, client.Lobby!.Value.AiDifficulties[1]);
        int color = Enumerable.Range(0, PlayerPalette.Count).First(id => id != client.Lobby!.Value.Members[0].ColorId &&
            !client.Lobby!.Value.AiColorIds.Contains(id));
        client.SetLobbyColor(color);
        Assert.Equal(color, client.Lobby!.Value.Members[0].ColorId);
        client.SetLobbyOpening(false);
        Assert.False(client.Lobby!.Value.OpeningEnabled);
        client.SetLobbyReady(rules.StartingElements[1], true);
        Assert.Equal(rules.StartingElements[1], client.Lobby!.Value.Members[0].Element);
        Assert.True(client.Lobby!.Value.Members[0].Ready);
        Assert.Null(client.LastLobbyError);
    }

    [Fact]
    public void ChoosingAnAiColorSwapsItAndStartRequiresTwoPlayers()
    {
        using var client = Connect(immediate: false);
        int aiColor = client.Lobby!.Value.AiColorIds[0];
        client.SetLobbyColor(aiColor);
        Assert.Equal(aiColor, client.Lobby!.Value.Members[0].ColorId);
        Assert.NotEqual(aiColor, client.Lobby!.Value.AiColorIds[0]);

        client.SetLobbyAiCount(0);
        client.StartRoom();
        Assert.Equal(LobbyError.NotEnoughPlayers, client.LastLobbyError);
        Assert.Equal(ConnectionState.Lobby, client.State);
    }

    [Fact]
    public void StartingTheLobbyBuildsTheSharedMainMapWorld()
    {
        using var client = Connect(immediate: false);
        client.SetLobbyAiCount(2);
        client.SetLobbyOpening(false);
        client.StartRoom();
        Assert.Equal(ConnectionState.Connected, client.State);
        Assert.Null(client.Lobby);
        Assert.Equal(3, client.WorldRules.RoomPlayers);
        Assert.Equal(WorldMapLayout.CurrentVersion, client.MapLayoutVersion);
        Assert.Equal(2, client.LocalSession.Network.LivingAiCount);
        Assert.False(client.OpeningBlocksPlay);
        Assert.Equal(client.LocalSession.Owner, client.PlayerId);
    }

    [Fact]
    public void OpeningHoldsTheWorldUntilThePlayerIsReady()
    {
        using var client = Connect(immediate: false, opening: true);
        client.StartRoom();
        Assert.Equal(MatchOpeningPhase.Preparing, client.Opening.Phase);
        long tick = client.LocalSession.Network.World.Metrics.Tick;
        Advance(client, 5);
        Assert.Equal(tick, client.LocalSession.Network.World.Metrics.Tick);
        client.ConfirmOpeningReady();
        Assert.Equal(MatchOpeningPhase.Scheduled, client.Opening.Phase);
    }

    [Fact]
    public void ImmediateStartEntersTheBattlefieldWithAtLeastOneAi()
    {
        using var client = Connect(immediate: true, ai: 0);
        Assert.Equal(ConnectionState.Connected, client.State);
        Assert.Null(client.Lobby);
        Assert.Equal(1, client.LocalSession.Network.LivingAiCount);
        Assert.Equal(WorldMapLayout.CurrentVersion, client.MapLayoutVersion);
        Assert.False(client.OpeningBlocksPlay);
    }

    [Fact]
    public void NormalCommandsAndObservationsUseTheOnlinePipeline()
    {
        using var client = Connect(immediate: true);
        var responses = new List<CommandAdmission>();
        int poses = 0, unitFrames = 0, gameplayFrames = 0;
        client.CommandResponse += (_, admission) => responses.Add(admission);
        client.PoseReceived += _ => poses++;
        client.UnitsReceived += units => { if (units.Count > 0) unitFrames++; };
        client.GameplayReceived += _ => gameplayFrames++;

        client.SendMove(1, Vector2.UnitX);
        client.SendTrain(2, client.WorldRules.StartingElements[0]);
        Assert.Equal(new[] { CommandAdmission.Accepted, CommandAdmission.Accepted }, responses);
        Advance(client, 40);
        Assert.True(poses > 0);
        Assert.True(unitFrames > 0);
        Assert.True(gameplayFrames > 0);
        Assert.True(client.Gameplay.State.Population > 0);
    }

    [Fact]
    public void WallClockPollAdvancesFixedTicksWithABoundedCatchUp()
    {
        using var client = Connect(immediate: true);
        long start = client.LocalSession.Network.World.Metrics.Tick;
        Thread.Sleep(1500);
        client.Poll();
        long advanced = client.LocalSession.Network.World.Metrics.Tick - start;
        Assert.InRange(advanced, 1, LocalSingleplayerSession.MaxStepsPerUpdate);
    }

    [Fact]
    public void CheatAddsOneHundredCores()
    {
        using var client = Connect(immediate: true);
        Advance(client, 2);
        long before = client.Gameplay.State.CoreBalance;
        Assert.True(client.TryApplySingleplayerCheatAddCores(100));
        Advance(client, 2);
        long gained = client.Gameplay.State.CoreBalance - before;
        Assert.InRange(gained, 100, 100 + 50);
        Assert.False(client.TryApplySingleplayerCheatAddCores(0));
        Assert.False(client.TryApplySingleplayerCheatAddCores(-5));
    }

    [Fact]
    public void CheatSpawnsEveryElementIntoSquadOneBeyondThePopulationCap()
    {
        using var client = Connect(immediate: true);
        Advance(client, 2);
        int elements = client.WorldRules.Elements.Count;
        int cap = client.Gameplay.State.PopulationCap;
        int before = client.Gameplay.State.Population;
        int squadBefore = client.Gameplay.State.Squads[0].MemberCount;
        Assert.True(client.TryApplySingleplayerCheatSpawnAllElementsSquad1(out int spawned));
        Assert.Equal(elements, spawned);
        Assert.Equal(14, spawned);
        Advance(client, 2);
        Assert.Equal(before + elements, client.Gameplay.State.Population);
        Assert.Equal(squadBefore + elements, client.Gameplay.State.Squads[0].MemberCount);

        for (int repeat = 0; repeat < 3; repeat++)
        {
            Assert.True(client.TryApplySingleplayerCheatSpawnAllElementsSquad1(out spawned));
            Assert.Equal(elements, spawned);
        }
        Advance(client, 2);
        Assert.True(client.Gameplay.State.Population > cap);
        Assert.Equal(cap, client.Gameplay.State.PopulationCap);
    }

    [Fact]
    public void RepeatedCheatSpawnStaysConnectedAndWithinThePlayerPopulationMaximum()
    {
        using var client = Connect(immediate: true);
        int max = client.WorldRules.MaxPopulation;
        for (int attempt = 0; attempt < 40; attempt++)
            Assert.True(client.TryApplySingleplayerCheatSpawnAllElementsSquad1(out _));
        Advance(client, 2);
        Assert.True(client.IsSingleplayer, client.Error);
        Assert.InRange(client.Gameplay.State.Population, client.Gameplay.State.PopulationCap + 1, max);
        Assert.True(client.TryApplySingleplayerCheatSpawnAllElementsSquad1(out int extra));
        Assert.Equal(0, extra);
    }

    [Fact]
    public void CheatSpawnNeverExceedsTheWorldUnitLimit()
    {
        var setup = WorldCoreTests.Setup();
        int room = 5;
        for (int index = 0; index < Protocol.MaxUnits - room; index++)
            setup.Units.Add(new UnitSpawn(-1, "fire", new Vector2(100 + index % 100 * 3, 600 + index / 100 * 3)));
        var world = new SimulationWorld(GameRulesTests.Rules(), setup, 1);
        Assert.True(world.TryCheatSpawnAllElementsToSquad1(1, out int spawned));
        Assert.InRange(spawned, 1, room);
        Assert.True(world.TryCheatSpawnAllElementsToSquad1(1, out int none));
        Assert.Equal(0, none);
        world.Step();
        Assert.True(world.Metrics.PlayerUnits + world.Metrics.NeutralUnits <= Protocol.MaxUnits);
        Assert.False(world.TryCheatSpawnAllElementsToSquad1(999, out _));
        Assert.False(world.TryCheatAddCores(999, 100));
    }

    [Fact]
    public void OverCapFramesAreRejectedUnlessTheReplicaIsSingleplayer()
    {
        var rules = GameRulesTests.Rules();
        var setup = WorldCoreTests.Setup(level: 1);
        var world = new SimulationWorld(rules, setup, 1);
        int cap = world.GetView(1).PopulationCap;
        while (world.GetView(1).Population <= cap)
            Assert.True(world.TryCheatSpawnAllElementsToSquad1(1, out _));
        world.Step();
        WorldView view = world.GetView(1);
        Assert.True(view.Population > view.PopulationCap);

        var fogSender = new FogReplicationState(rules);
        var writer = new LiteNetLib.Utils.NetDataWriter();
        fogSender.Prepare(view);
        fogSender.Commit();
        var sender = new GameplayReplicationState(rules);
        sender.Capture(view);
        sender.Prepare(view, fogSender.Revision);
        var chunks = new List<byte[]>();
        for (int part = 0; part < sender.ChunkCount; part++) { sender.WriteChunk(writer, part); chunks.Add(writer.CopyData()); }

        using var strict = new GameplayReplica(rules);
        foreach (byte[] chunk in chunks) strict.TryAccept(new LiteNetLib.Utils.NetDataReader(chunk), 0);
        Assert.NotEqual(string.Empty, strict.FailureReason);

        using var relaxed = new GameplayReplica(rules, allowOverPopulationCap: true);
        foreach (byte[] chunk in chunks) relaxed.TryAccept(new LiteNetLib.Utils.NetDataReader(chunk), 0);
        Assert.Equal(string.Empty, relaxed.FailureReason);
    }

    [Fact]
    public void TrainingIsRejectedByThePopulationCapAfterTheCheatAndLaterTicksStaySafe()
    {
        using var client = Connect(immediate: true);
        Advance(client, 1);
        for (int index = 0; index < 3; index++) Assert.True(client.TryApplySingleplayerCheatSpawnAllElementsSquad1(out _));
        Assert.True(client.TryApplySingleplayerCheatAddCores(5000));
        Advance(client, 2);
        GameplayFrame frame = client.Gameplay.State;
        Assert.True(frame.Population > frame.PopulationCap);

        client.SendTrain(1, client.WorldRules.StartingElements[0]);
        client.LocalSession.StepTicks(1);
        WorldView view = client.LocalSession.Network.World.GetView(client.PlayerId);
        Assert.Contains(view.Events, item => item.Kind == SimEventKind.CommandRejected && item.Detail == (int)CommandFailure.PopulationCap);
        client.Poll();

        Advance(client, 200);
        Assert.True(client.IsSingleplayer, client.Error);
        Assert.True(client.Gameplay.State.CoreBalance >= 0);
        Assert.True(client.Gameplay.State.Population >= 0);
        Assert.True(client.Gameplay.State.ReservedPopulation >= 0);
    }

    [Fact]
    public void CheatsAreRefusedOutsideAConnectedSingleplayerSession()
    {
        var (rules, settings) = Setup();
        using var idle = new ClientConnection(rules, settings);
        Assert.False(idle.IsSingleplayer);
        Assert.False(idle.TryApplySingleplayerCheatAddCores(100));
        Assert.False(idle.TryApplySingleplayerCheatSpawnAllElementsSquad1(out int spawned));
        Assert.Equal(0, spawned);

        using var lobby = Connect(immediate: false);
        Assert.False(lobby.TryApplySingleplayerCheatAddCores(100));
        Assert.False(lobby.TryApplySingleplayerCheatSpawnAllElementsSquad1(out _));

        lobby.Disconnect();
        Assert.False(lobby.IsSingleplayer);
        Assert.Equal(ConnectionState.Disconnected, lobby.State);
    }

    [Fact]
    public void NoCheatCommandOrPacketExistsOnTheNetworkProtocol()
    {
        foreach (string name in Enum.GetNames(typeof(CommandKind)).Concat(Enum.GetNames(typeof(PacketKind))))
            Assert.DoesNotContain("cheat", name, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void InvalidSetupFailsWithoutOpeningASession()
    {
        var (rules, settings) = Setup();
        using var client = new ClientConnection(rules, settings);
        client.ConnectSingleplayer(-1);
        Assert.Equal(JoinFailure.InvalidElement, client.JoinFailure);
        Assert.False(client.IsSingleplayer);
        client.ConnectSingleplayer(rules.StartingElements[0], " ");
        Assert.Equal(JoinFailure.InvalidNickname, client.JoinFailure);
        Assert.Equal(ConnectionState.Disconnected, client.State);
    }
}

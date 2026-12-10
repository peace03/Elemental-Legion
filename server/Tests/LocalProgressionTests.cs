using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>오프라인(싱글플레이·튜토리얼) 로컬 진행이 온라인과 같은 규칙을 쓰고, 잠긴 주력 원소를 막는지 검증한다.</summary>
public sealed class LocalProgressionTests
{
    private static readonly byte[] Key = Enumerable.Range(1, LocalProgression.KeyLength).Select(value => (byte)value).ToArray();

    private static (GameRules Rules, NetworkSettings Settings) Setup()
    {
        var data = GameRulesTests.Data();
        return (new GameRules(data), new NetworkSettings(data));
    }

    private static int Locked(GameRules rules) => rules.StartingElements.First(element => !rules.ProgressionDefaultUnlocked.Contains(element));

    private static ulong DefaultMask(GameRules rules) =>
        rules.ProgressionDefaultUnlocked.Aggregate(0UL, (mask, element) => mask | (1UL << element));

    [Fact]
    public void SessionXpMatchesTheOnlineRules()
    {
        var (rules, _) = Setup();
        var progression = new LocalProgression(rules);
        Assert.Equal(0, progression.Award(TimeSpan.FromMinutes(rules.ProgressionMinimumMinutes) - TimeSpan.FromSeconds(1)));
        long minimum = rules.ProgressionMinimumMinutes * rules.ProgressionXpPerMinute + rules.ProgressionMatchBonus;
        Assert.Equal(Math.Min(minimum, rules.ProgressionXpPerMatchCap), progression.Award(TimeSpan.FromMinutes(rules.ProgressionMinimumMinutes)));
        Assert.Equal(rules.ProgressionXpPerMatchCap, LocalProgression.SessionXp(rules, TimeSpan.FromHours(10)));
        Assert.Equal(DefaultMask(rules), progression.UnlockedMask);
    }

    [Fact]
    public void UnlockSpendsXpWithTheSameErrorsAsTheServer()
    {
        var (rules, _) = Setup();
        var progression = new LocalProgression(rules);
        int locked = Locked(rules);
        Assert.Equal("insufficientXp", progression.Unlock(locked));
        Assert.Equal("invalidElement", progression.Unlock(-1));
        Assert.Equal("alreadyUnlocked", progression.Unlock(progression.DefaultElement));
        while (progression.Xp < rules.ProgressionUnlockCost) progression.Award(TimeSpan.FromHours(1));
        long before = progression.Xp;
        Assert.Null(progression.Unlock(locked));
        Assert.True(progression.IsUnlocked(locked));
        Assert.Equal(before - rules.ProgressionUnlockCost, progression.Xp);
    }

    [Fact]
    public void SignedSaveRoundTripsAndRejectsTampering()
    {
        var (rules, _) = Setup();
        var progression = new LocalProgression(rules);
        while (progression.Xp < rules.ProgressionUnlockCost) progression.Award(TimeSpan.FromHours(1));
        Assert.Null(progression.Unlock(Locked(rules)));
        string saved = progression.Encode(Key);

        LocalProgression? loaded = LocalProgression.Decode(rules, saved, Key);
        Assert.NotNull(loaded);
        Assert.Equal(progression.Xp, loaded!.Xp);
        Assert.Equal(progression.UnlockedMask, loaded.UnlockedMask);

        // 경험치나 해금 비트를 손으로 고치거나 다른 키(다른 PC 사용자)로 읽으면 거절한다.
        string[] parts = saved.Split('.');
        Assert.Null(LocalProgression.Decode(rules, $"{parts[0]}.999999.{parts[2]}.{parts[3]}", Key));
        Assert.Null(LocalProgression.Decode(rules, $"{parts[0]}.{parts[1]}.{ulong.MaxValue >> 1}.{parts[3]}", Key));
        var otherKey = (byte[])Key.Clone();
        otherKey[0] ^= 0xff;
        Assert.Null(LocalProgression.Decode(rules, saved, otherKey));
        Assert.Null(LocalProgression.Decode(rules, "elp1.1.2", Key));
        Assert.Null(LocalProgression.Decode(rules, "", Key));
    }

    [Fact]
    public void SingleplayerRefusesALockedStartAndLobbySwitch()
    {
        var (rules, settings) = Setup();
        ulong allowed = DefaultMask(rules);
        int locked = Locked(rules);
        using var client = new ClientConnection(rules, settings);
        client.ConnectSingleplayer(locked, "테스터", allowedElements: allowed);
        Assert.Equal(JoinFailure.InvalidElement, client.JoinFailure);
        Assert.Equal(ConnectionState.Disconnected, client.State);

        client.ConnectSingleplayer(rules.ProgressionDefaultUnlocked[0], "테스터", allowedElements: allowed);
        Assert.Equal(ConnectionState.Lobby, client.State);
        client.SetLobbyReady(locked, true);
        Assert.Equal(LobbyError.InvalidState, client.LastLobbyError);
        Assert.Equal(rules.ProgressionDefaultUnlocked[0], client.Lobby!.Value.Members[0].Element);

        // 대기실에서 해금하면 세션 허용 범위가 넓어져 바로 고를 수 있다.
        client.UpdateLocalAllowedElements(allowed | (1UL << locked));
        client.SetLobbyReady(locked, true);
        Assert.Null(client.LastLobbyError);
        Assert.Equal(locked, client.Lobby!.Value.Members[0].Element);
    }

    [Fact]
    public void TutorialFallsBackToTheDefaultElementInsteadOfBlocking()
    {
        var (rules, settings) = Setup();
        using var client = new ClientConnection(rules, settings);
        client.ConnectTutorial(Locked(rules), "테스터", DefaultMask(rules));
        Assert.Equal(ConnectionState.Connected, client.State);
        Assert.Equal(rules.ProgressionDefaultUnlocked[0], client.LocalElement);

        client.ConnectTutorial(Locked(rules), "테스터", DefaultMask(rules) | (1UL << Locked(rules)));
        Assert.Equal(Locked(rules), client.LocalElement);
    }

    [Fact]
    public void LocalPlayTimeSurvivesTheEndOfTheSession()
    {
        var (rules, settings) = Setup();
        using var client = new ClientConnection(rules, settings);
        client.ConnectSingleplayer(rules.StartingElements[0], "테스터", startImmediately: true, openingEnabled: false);
        Assert.Equal(ConnectionState.Connected, client.State);
        Thread.Sleep(30);
        client.Disconnect();
        TimeSpan played = client.LocalPlayed;
        Assert.True(played > TimeSpan.Zero);
        Thread.Sleep(30);
        Assert.Equal(played, client.LocalPlayed);

        // 경험치용 시간은 한 판에 한 번만 꺼낼 수 있다(정리 경로가 여러 번 불러도 중복 지급 없음).
        Assert.Equal(played, client.ClaimLocalPlayed());
        Assert.Equal(TimeSpan.Zero, client.ClaimLocalPlayed());

        // 새 판을 시작하면 다시 꺼낼 수 있고, 대기실만 거친 세션은 0이다.
        client.ConnectSingleplayer(rules.StartingElements[0], "테스터");
        Assert.Equal(TimeSpan.Zero, client.ClaimLocalPlayed());
        client.ConnectSingleplayer(rules.StartingElements[0], "테스터", startImmediately: true, openingEnabled: false);
        Thread.Sleep(30);
        Assert.True(client.ClaimLocalPlayed() > TimeSpan.Zero);
    }
}

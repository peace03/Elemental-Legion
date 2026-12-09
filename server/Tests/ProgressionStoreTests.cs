using System;
using System.IO;
using System.Linq;
using ElementalLegion.Server;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>메타 진행(경험치·주력 원소 해금)은 서버 파일에만 저장되고 서버가 관측한 시간으로만 늘어난다.</summary>
public sealed class ProgressionStoreTests : IDisposable
{
    private const string Account = "0123456789abcdef0123456789abcdef";
    private readonly string directory = Path.Combine(Path.GetTempPath(), "el-progress-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    [Fact]
    public void NewAccountsStartWithTheDefaultElementOnly()
    {
        var rules = GameRulesTests.Rules();
        var store = new FileProgressionStore(directory, rules);
        ProgressionView view = store.Get(Account);
        Assert.Equal(0, view.Xp);
        Assert.Equal(new[] { "water" }, view.Unlocked);
        Assert.Equal(rules.ElementIndex("water"), store.DefaultElement);
        Assert.False(store.IsUnlocked(Account, rules.ElementIndex("fire")));
        Assert.Throws<ArgumentException>(() => store.Get("not-an-account"));
    }

    [Fact]
    public void ObservedPlayTimeAwardsCappedXpThatUnlocksAPersistedChoice()
    {
        var rules = GameRulesTests.Rules();
        var store = new FileProgressionStore(directory, rules);
        Assert.Equal(0, store.Award(Account, "room-a", TimeSpan.FromMinutes(rules.ProgressionMinimumMinutes) - TimeSpan.FromSeconds(1)));
        Assert.Equal("insufficientXp", store.Unlock(Account, "fire", out _));

        // 같은 방에서 아무리 오래 있어도 판 상한까지만 받는다.
        long first = store.Award(Account, "room-a", TimeSpan.FromHours(10));
        Assert.Equal(rules.ProgressionXpPerMatchCap, first);
        Assert.Equal(0, store.Award(Account, "room-a", TimeSpan.FromHours(10)));
        while (store.Get(Account).Xp < rules.ProgressionUnlockCost)
            Assert.True(store.Award(Account, "room-" + Guid.NewGuid().ToString("N"), TimeSpan.FromHours(10)) > 0);

        Assert.Equal("invalidElement", store.Unlock(Account, "no-such-element", out _));
        Assert.Null(store.Unlock(Account, "fire", out ProgressionView? unlocked));
        Assert.Contains("fire", unlocked!.Unlocked);
        Assert.Equal("alreadyUnlocked", store.Unlock(Account, "fire", out _));

        // 다시 열어도 파일에서 같은 진행을 읽는다.
        var reopened = new FileProgressionStore(directory, rules);
        Assert.True(reopened.IsUnlocked(Account, rules.ElementIndex("fire")));
        Assert.Equal(unlocked.Xp, reopened.Get(Account).Xp);
    }

    [Fact]
    public void CorruptRecordsAreRejectedInsteadOfTrusted()
    {
        var rules = GameRulesTests.Rules();
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, Account + ".progress"),
            "{\"Version\":1,\"Id\":\"" + Account + "\",\"Xp\":-5,\"Unlocked\":1,\"LastRoom\":null,\"RoomXp\":0}");
        var store = new FileProgressionStore(directory, rules);
        Assert.Throws<InvalidDataException>(() => store.Get(Account));
    }
}

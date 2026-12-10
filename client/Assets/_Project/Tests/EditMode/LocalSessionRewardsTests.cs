using System.Collections.Generic;
using System.Threading;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ElementalLegion.Client.Tests
{
    /// <summary>로컬 전장(싱글플레이·튜토리얼)이 어떤 경로로 끝나도 머문 시간만큼 경험치를 한 번만 주는지 검증한다.</summary>
    public sealed class LocalSessionRewardsTests
    {
        private GameRules rules;
        private NetworkSettings settings;
        private LocalProgression progression;
        private List<long> saved;
        private LocalSessionRewards rewards;

        [SetUp]
        public void SetUp()
        {
            var data = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text);
            // 짧은 테스트 판도 지급되도록 최소 시간만 0분으로 낮춘다(보너스·상한 규칙은 그대로).
            data.Root["progression"]["minimumMinutes"] = 0;
            data = new GameDataDocument(data.Root.ToString());
            rules = new GameRules(data);
            settings = new NetworkSettings(data);
            progression = new LocalProgression(rules);
            saved = new List<long>();
            rewards = new LocalSessionRewards(() => progression, value => { saved.Add(value.Xp); return true; });
        }

        [Test]
        public void FinishedSingleplayerBattleAwardsOnceEvenIfCleanedUpTwice()
        {
            using var connection = new ClientConnection(rules, settings);
            connection.ConnectSingleplayer(rules.StartingElements[0], "별의씨앗", startImmediately: true, initialAiCount: 1, openingEnabled: false);
            Assert.That(connection.State, Is.EqualTo(ConnectionState.Connected));
            Thread.Sleep(20);
            connection.Disconnect();
            long expected = LocalProgression.SessionXp(rules, connection.LocalPlayed);
            Assert.That(expected, Is.GreaterThan(0));

            Assert.That(rewards.Finish(connection), Is.EqualTo(expected));
            Assert.That(progression.Xp, Is.EqualTo(expected));
            Assert.That(rewards.Finish(connection), Is.Zero, "같은 판은 다시 지급하지 않는다");
            Assert.That(saved, Is.EqualTo(new[] { expected }));
        }

        [Test]
        public void BattleStillRunningAtTeardownIsAwardedForItsElapsedTime()
        {
            // 중도 이탈·게임 종료처럼 전장이 진행 중일 때 정리해도 그때까지의 시간을 준다.
            using var connection = new ClientConnection(rules, settings);
            connection.ConnectTutorial(rules.StartingElements[0], "별의씨앗", progression.UnlockedMask);
            Assert.That(connection.State, Is.EqualTo(ConnectionState.Connected));
            Thread.Sleep(20);
            Assert.That(rewards.Finish(connection), Is.GreaterThan(0));
            Assert.That(rewards.Finish(connection), Is.Zero);
            Assert.That(saved.Count, Is.EqualTo(1));
        }

        [Test]
        public void LobbyOnlyAndOnlineConnectionsAwardNothing()
        {
            using var lobby = new ClientConnection(rules, settings);
            lobby.ConnectSingleplayer(rules.StartingElements[0], "별의씨앗");
            Assert.That(lobby.State, Is.EqualTo(ConnectionState.Lobby));
            lobby.Disconnect();
            Assert.That(rewards.Finish(lobby), Is.Zero);

            using var online = new ClientConnection(rules, settings);
            Assert.That(rewards.Finish(online), Is.Zero);
            Assert.That(rewards.Finish(null), Is.Zero);
            Assert.That(saved, Is.Empty);
            Assert.That(progression.Xp, Is.Zero);
        }

        [Test]
        public void NewBattleOnTheSameConnectionCanBeAwardedAgain()
        {
            using var connection = new ClientConnection(rules, settings);
            connection.ConnectSingleplayer(rules.StartingElements[0], "별의씨앗", startImmediately: true, initialAiCount: 1, openingEnabled: false);
            Thread.Sleep(20);
            connection.Disconnect();
            long first = rewards.Finish(connection);
            connection.ConnectSingleplayer(rules.StartingElements[0], "별의씨앗", startImmediately: true, initialAiCount: 1, openingEnabled: false);
            Thread.Sleep(20);
            connection.Disconnect();
            Assert.That(rewards.Finish(connection), Is.GreaterThan(0));
            Assert.That(progression.Xp, Is.GreaterThan(first));
            Assert.That(saved.Count, Is.EqualTo(2));
        }
    }
}

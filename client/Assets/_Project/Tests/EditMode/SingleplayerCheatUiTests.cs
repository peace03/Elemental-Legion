using System.Linq;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using LiteNetLib.Utils;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    /// <summary>타이틀 모드 버튼, 싱글플레이 대기실 채팅 숨김, F1 개발자 치트 패널의 접근 제한을 검증한다.</summary>
    public sealed class SingleplayerCheatUiTests
    {
        private GameObject root;
        private ClientScreen screen;
        private ObservatoryUi skin;
        private TMP_FontAsset font;
        private GameRules rules;
        private NetworkSettings settings;
        private string[] names;

        [SetUp]
        public void SetUp()
        {
            var data = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text);
            rules = new GameRules(data);
            settings = new NetworkSettings(data);
            names = rules.Elements.Select((_, index) => (string)data.Root["elements"][index]["displayName"]).ToArray();
            font = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>("Assets/ThirdParty/NotoSansKR/NotoSansKR-Regular.otf"), 40, 5,
                UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            skin = new ObservatoryUi(font);
            root = new GameObject("Singleplayer cheat test");
            root.SetActive(false);
            screen = root.AddComponent<ClientScreen>();
            screen.Initialize(skin, 0, true);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            foreach (Texture2D texture in font.atlasTextures) if (texture != null) Object.DestroyImmediate(texture);
            Object.DestroyImmediate(font.material);
            Object.DestroyImmediate(font);
        }

        private Button Find(string caption) => root.GetComponentsInChildren<Button>(true)
            .Single(button => button.GetComponentInChildren<TMP_Text>(true).text == caption);

        [Test]
        public void TitleHasSeparateSingleplayerAndMultiplayerButtons()
        {
            int single = 0, multi = 0;
            screen.BuildTitle("별의씨앗_01", _ => { }, null, () => single++, () => multi++, () => { }, () => { }, () => { });
            Assert.That(root.GetComponentsInChildren<Button>(true)
                .Any(button => button.GetComponentInChildren<TMP_Text>(true).text == "시작하기"), Is.False);
            Find("싱글플레이").onClick.Invoke();
            Assert.That((single, multi), Is.EqualTo((1, 0)));
            Find("멀티플레이").onClick.Invoke();
            Assert.That((single, multi), Is.EqualTo((1, 1)));
            // 잘못된 닉네임이면 어느 모드도 시작하지 않는다.
            root.GetComponentInChildren<TMP_InputField>(true).text = "<b>x</b>";
            Find("싱글플레이").onClick.Invoke();
            Find("멀티플레이").onClick.Invoke();
            Assert.That((single, multi), Is.EqualTo((1, 1)));
        }

        private void BuildLobby() => screen.BuildLobby(rules.StartingElements.Select(index => names[index]).ToArray(), rules, 0,
            rules.MaxPlayers, (_, _) => { }, _ => { }, (_, _) => { }, () => { }, () => { }, _ => { });

        private GameObject LobbyChat() => root.GetComponentsInChildren<Transform>(true).First(item => item.name == "Lobby chat").gameObject;

        private LobbyState Lobby(int ai)
        {
            var writer = new NetDataWriter();
            M5Protocol.WriteLobbyState(writer, "대기실", 0, 2, rules.MaxPlayers,
                new[] { new LobbyMember("나", rules.StartingElements[0], false, 0) }, aiCount: ai,
                aiColorIds: ai > 0 ? new[] { 1 } : new int[0]);
            Assert.That(M5Protocol.TryReadLobbyState(new NetDataReader(writer.CopyData()), rules, out LobbyState lobby), Is.True);
            return lobby;
        }

        [Test]
        public void MultiplayerLobbyShowsChat()
        {
            BuildLobby();
            screen.ConfigureLobbyChat(100, _ => true);
            screen.SetLobby(Lobby(1), names, rules.StartingElements, null);
            Assert.That(screen.LobbySingleplayer, Is.False);
            Assert.That(LobbyChat().activeSelf, Is.True);
            Assert.That(root.GetComponentsInChildren<TMP_InputField>(true)
                .Single(field => field.name == "Lobby chat input").interactable, Is.True);
        }

        [Test]
        public void SingleplayerLobbyHidesChatAndReadyAndStartsWithoutReady()
        {
            BuildLobby();
            screen.ConfigureLobbySingleplayer();
            screen.SetLobby(Lobby(0), names, rules.StartingElements, LobbyError.NotEnoughPlayers);
            Assert.That(LobbyChat().activeSelf, Is.False);
            Assert.That(root.GetComponentsInChildren<Button>(true).Single(button => button.name == "준비").gameObject.activeSelf, Is.False);
            Assert.That(Find("게임 시작").interactable, Is.True);
            Assert.That(root.GetComponentsInChildren<TMP_Text>(true).Any(text => text.name == "Lobby status" &&
                text.text == "AI를 포함해 2명 이상이어야 시작할 수 있습니다."), Is.True);
        }

        private ClientConnection Connect(bool startImmediately)
        {
            var connection = new ClientConnection(rules, settings);
            connection.ConnectSingleplayer(rules.StartingElements[0], "별의씨앗", startImmediately, 1, false);
            connection.Poll();
            return connection;
        }

        [Test]
        public void CheatPanelOpensOnlyForConnectedSingleplayerAndRunsBothActions()
        {
            using ClientConnection connection = Connect(startImmediately: true);
            var panel = new DeveloperCheatPanel(root.transform, skin);
            Assert.That(panel.Buttons.Count, Is.EqualTo(2));
            Assert.That(panel.Toggle(true), Is.False, "연결 전에는 열 수 없다");
            panel.Bind(connection);
            Assert.That(panel.Toggle(false), Is.False, "입력이 막힌 상태에서는 열 수 없다");
            Assert.That(panel.Toggle(true), Is.True);
            Assert.That(panel.IsOpen, Is.True);

            panel.Buttons[0].onClick.Invoke();
            Assert.That(panel.Status, Is.EqualTo("원소핵 +100 지급"));
            panel.Buttons[1].onClick.Invoke();
            StringAssert.StartsWith("14종 원소 1분대 소환", panel.Status);

            panel.Tick(open: false, typing: false);
            Assert.That(panel.IsOpen, Is.False, "입력이 막히면 닫힌다");
            panel.Toggle(true);
            connection.Disconnect();
            panel.Tick(open: true, typing: false);
            Assert.That(panel.IsOpen, Is.False, "세션이 끝나면 닫힌다");
        }

        [Test]
        public void CheatPanelNeverOpensOrRunsForMultiplayerOrLobbyConnections()
        {
            using var online = new ClientConnection(rules, settings);
            var panel = new DeveloperCheatPanel(root.transform, skin);
            panel.Bind(online);
            Assert.That(online.IsSingleplayer, Is.False);
            Assert.That(panel.Toggle(true), Is.False);
            Assert.That(panel.IsOpen, Is.False);
            panel.Buttons[0].onClick.Invoke();
            panel.Buttons[1].onClick.Invoke();
            Assert.That(panel.Status, Is.Empty);
            Assert.That(online.TryApplySingleplayerCheatAddCores(100), Is.False);
            Assert.That(online.TryApplySingleplayerCheatSpawnAllElementsSquad1(out int spawned), Is.False);
            Assert.That(spawned, Is.Zero);

            using ClientConnection lobby = Connect(startImmediately: false);
            Assert.That(lobby.IsSingleplayer, Is.True);
            panel.Bind(lobby);
            Assert.That(panel.Toggle(true), Is.False, "싱글플레이 대기실에서는 열 수 없다");
        }
    }
}

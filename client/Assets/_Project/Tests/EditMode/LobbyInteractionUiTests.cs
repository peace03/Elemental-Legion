using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using LiteNetLib.Utils;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ElementalLegion.Client.Tests
{
    public sealed class LobbyInteractionUiTests
    {
        private GameObject root;
        private ClientScreen screen;
        private TMP_FontAsset font;
        private GameRules rules;
        private string[] names;

        [SetUp]
        public void SetUp()
        {
            var data = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            rules = new GameRules(data);
            names = rules.Elements.Select((_, index) => (string)data.Root["elements"][index]["displayName"]).ToArray();
            font = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(
                "Assets/ThirdParty/NotoSansKR/NotoSansKR-Regular.otf"), 40, 5,
                UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            root = new GameObject("Lobby interaction test");
            root.SetActive(false);
            screen = root.AddComponent<ClientScreen>();
            screen.Initialize(new ObservatoryUi(font), 0, true);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            foreach (Texture2D texture in font.atlasTextures) if (texture != null) Object.DestroyImmediate(texture);
            Object.DestroyImmediate(font.material);
            Object.DestroyImmediate(font);
        }

        [Test]
        public void HumanColorIsDimmedAndBlockedUntilReleasedWhileAiColorCanBeSelected()
        {
            var requests = new List<int>();
            BuildLobby(requests.Add);
            var self = new LobbyMember("나", rules.StartingElements[0], false, 0);
            var guest = new LobbyMember("손님", rules.StartingElements[1], false, 1);
            Button selfColor = ColorButton(0);
            Button guestColor = ColorButton(1);
            Button aiColor = ColorButton(2);
            Image guestSwatch = guestColor.transform.Find("Swatch").GetComponent<Image>();
            Color unused = guestSwatch.color;

            Display(new[] { self, guest }, new[] { 2 });
            Assert.That(selfColor.interactable, Is.True);
            Assert.That(guestColor.interactable, Is.False);
            Assert.That(guestSwatch.color.grayscale, Is.LessThan(unused.grayscale));
            Assert.That(guestColor.GetComponentInChildren<TMP_Text>(true).text, Is.Empty);
            Assert.That(aiColor.interactable, Is.True);
            guestColor.onClick.Invoke();
            aiColor.onClick.Invoke();
            Assert.That(requests, Is.EqualTo(new[] { 2 }));

            Display(new[] { self }, new[] { 2 });
            Assert.That(guestColor.interactable, Is.True);
            Assert.That(guestSwatch.color, Is.EqualTo(unused));
            guestColor.onClick.Invoke();
            Assert.That(requests, Is.EqualTo(new[] { 2, 1 }));
        }

        [Test]
        public void ChatDisplaysHistoryAsPlainTextAndSendsThroughTheLobbyAction()
        {
            BuildLobby(_ => { });
            var sent = new List<string>();
            screen.ConfigureLobbyChat(100, text => { sent.Add(text); return true; });
            screen.SetLobbyChat(new[]
            {
                new LobbyChatMessage("<b>방장</b>", "안녕하세요"),
                new LobbyChatMessage("손님", "<color=red>안녕하세요</color>")
            });

            TMP_Text history = root.GetComponentsInChildren<TMP_Text>(true).Single(text => text.name == "Lobby chat history");
            Assert.That(history.richText, Is.False);
            Assert.That(history.parseCtrlCharacters, Is.False);
            StringAssert.Contains("<b>방장</b>  ·  안녕하세요\n손님  ·  <color=red>안녕하세요</color>", history.text);

            TMP_InputField input = root.GetComponentsInChildren<TMP_InputField>(true).Single(field => field.name == "Lobby chat input");
            Assert.That(input.characterLimit, Is.EqualTo(100));
            input.text = "  출발 준비됐어요  ";
            input.onSubmit.Invoke(input.text);
            Assert.That(sent, Is.EqualTo(new[] { "출발 준비됐어요" }));
            Assert.That(input.text, Is.Empty);

            var self = new LobbyMember("나", rules.StartingElements[0], false, 0);
            Display(new[] { self }, System.Array.Empty<int>(), recovering: true);
            Assert.That(input.interactable, Is.False);
            input.SetTextWithoutNotify("복구 중 전송");
            input.onSubmit.Invoke(input.text);
            Assert.That(sent, Has.Count.EqualTo(1));
        }

        [Test]
        public void MenuInputIsConsumedUntilTheLobbyChatSelectionIsDismissed()
        {
            BuildLobby(_ => { });
            screen.ConfigureLobbyChat(100, _ => true);
            TMP_InputField input = root.GetComponentsInChildren<TMP_InputField>(true).Single(field => field.name == "Lobby chat input");
            var eventRoot = new GameObject("Lobby chat test event system", typeof(EventSystem));
            EventSystem previous = EventSystem.current;
            var events = eventRoot.GetComponent<EventSystem>();
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                typeof(EventSystem).GetMethod("OnEnable", hidden).Invoke(events, null);
                EventSystem.current = events;
                events.SetSelectedGameObject(input.gameObject);

                Assert.That(screen.ConsumeLobbyChatCancel(escapePressed: false), Is.True);
                Assert.That(events.currentSelectedGameObject, Is.SameAs(input.gameObject));
                Assert.That(screen.ConsumeLobbyChatCancel(escapePressed: true), Is.True);
                Assert.That(events.currentSelectedGameObject, Is.Null);
                Assert.That(screen.ConsumeLobbyChatCancel(escapePressed: true), Is.False);
            }
            finally
            {
                typeof(EventSystem).GetMethod("OnDisable", hidden).Invoke(events, null);
                Object.DestroyImmediate(eventRoot);
                if (previous != null) EventSystem.current = previous;
            }
        }

        [Test]
        public void MemberListReturnsToTheTopWhenRemainingRowsFitItsViewport()
        {
            BuildLobby(_ => { });
            var members = Enumerable.Range(0, rules.MaxPlayers)
                .Select(index => new LobbyMember($"참가자{index}", rules.StartingElements[0], false, index)).ToArray();
            var scroll = root.GetComponentsInChildren<ScrollRect>(true).Single(view => view.name == "Lobby member scroll");
            Display(members, System.Array.Empty<int>());
            Assert.That(scroll.content.anchoredPosition.y, Is.Zero);
            Assert.That(scroll.verticalScrollbar.gameObject.activeSelf, Is.True);
            Assert.That(scroll.verticalScrollbar.value, Is.EqualTo(1));

            scroll.content.anchoredPosition = new Vector2(0, 200);
            Display(members.Take(2).ToArray(), new[] { 2 });
            Assert.That(scroll.content.anchoredPosition.y, Is.Zero);
            Assert.That(scroll.verticalScrollbar.gameObject.activeSelf, Is.False);
        }

        private void BuildLobby(System.Action<int> chooseColor)
        {
            string[] starting = rules.StartingElements.Select(index => names[index]).ToArray();
            screen.BuildLobby(starting, rules, 0, rules.MaxPlayers, (_, _) => { }, _ => { }, (_, _) => { },
                () => { }, () => { }, chooseColor);
        }

        private Button ColorButton(int color) => root.GetComponentsInChildren<Button>(true)
            .Single(button => button.name == $"Owner color {color + 1:D2}");

        private void Display(LobbyMember[] members, int[] aiColors, bool recovering = false)
        {
            var writer = new NetDataWriter();
            M5Protocol.WriteLobbyState(writer, "대기실", 0, 2, rules.MaxPlayers, members, aiCount: aiColors.Length, aiColorIds: aiColors);
            Assert.That(M5Protocol.TryReadLobbyState(new NetDataReader(writer.CopyData()), rules, out LobbyState lobby), Is.True);
            screen.SetLobby(lobby, names, rules.StartingElements, null, recovering);
        }
    }
}

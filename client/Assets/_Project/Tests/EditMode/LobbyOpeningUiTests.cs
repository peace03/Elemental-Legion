using System.Collections.Generic;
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

namespace ElementalLegion.Client.Tests
{
    public sealed class LobbyOpeningUiTests
    {
        [Test]
        public void OpeningSettingUsesServerStateAndOnlyAcceptsTheCurrentHostInput()
        {
            var document = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            var rules = new GameRules(document);
            string[] names = rules.Elements.Select((_, index) => (string)document.Root["elements"][index]["displayName"]).ToArray();
            string[] starting = rules.StartingElements.Select(index => names[index]).ToArray();
            TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(
                "Assets/ThirdParty/NotoSansKR/NotoSansKR-Regular.otf"), 40, 5,
                UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            var root = new GameObject("Opening setting lobby test");
            root.SetActive(false);
            try
            {
                var screen = root.AddComponent<ClientScreen>();
                screen.Initialize(new ObservatoryUi(font), 0, true);
                var requests = new List<bool>();
                screen.LobbyOpeningRequested = requests.Add;
                screen.BuildLobby(starting, rules, 0, rules.MaxPlayers, (_, _) => { }, _ => { }, (_, _) => { },
                    () => { }, () => { }, _ => { });
                Button setting = root.GetComponentsInChildren<Button>(true).Single(button => button.name == "Game opening setting");
                TMP_Text caption = setting.GetComponentInChildren<TMP_Text>(true);
                var members = new[]
                {
                    new LobbyMember("방장", rules.StartingElements[0], false, 0),
                    new LobbyMember("참가자", rules.StartingElements[1], false, 1)
                };

                void Confirm(int selfIndex, bool enabled, bool recovering = false)
                {
                    var writer = new NetDataWriter();
                    M5Protocol.WriteLobbyState(writer, "시작 연출", selfIndex, 2, rules.MaxPlayers, members,
                        openingEnabled: enabled);
                    Assert.That(M5Protocol.TryReadLobbyState(new NetDataReader(writer.CopyData()), rules, out LobbyState lobby), Is.True);
                    screen.SetLobby(lobby, names, rules.StartingElements, null, recovering);
                }

                Confirm(0, true);
                Assert.That(setting.interactable, Is.True);
                StringAssert.Contains("켜짐", caption.text);
                setting.onClick.Invoke();
                Assert.That(requests, Is.EqualTo(new[] { false }));
                StringAssert.Contains("켜짐", caption.text);

                Confirm(1, false);
                Assert.That(setting.interactable, Is.False);
                StringAssert.Contains("꺼짐", caption.text);
                setting.onClick.Invoke();
                Confirm(0, false, recovering: true);
                Assert.That(setting.interactable, Is.False);
                setting.onClick.Invoke();
                Assert.That(requests, Is.EqualTo(new[] { false }));

                Confirm(0, false);
                Assert.That(setting.interactable, Is.True);
                setting.onClick.Invoke();
                Assert.That(requests, Is.EqualTo(new[] { false, true }));
                StringAssert.Contains("꺼짐", caption.text);
            }
            finally
            {
                Object.DestroyImmediate(root);
                foreach (Texture2D texture in font.atlasTextures) if (texture != null) Object.DestroyImmediate(texture);
                Object.DestroyImmediate(font.material);
                Object.DestroyImmediate(font);
            }
        }
    }
}

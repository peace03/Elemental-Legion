using System;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ElementalLegion.Client.Tests
{
    public sealed class CombatCursorTests
    {
        [Test]
        public void PointerFeedbackFollowsTheActiveInputTarget()
        {
            Assert.That(CombatCursorStyle.Select(CombatCursorIcon.System, false, false, true), Is.EqualTo(CombatCursorIcon.System));
            Assert.That(CombatCursorStyle.Select(CombatCursorIcon.Enemy, true, false, true), Is.EqualTo(CombatCursorIcon.Default));
            Assert.That(CombatCursorStyle.Select(CombatCursorIcon.Enemy, true, true, false), Is.EqualTo(CombatCursorIcon.Minimap));
            Assert.That(CombatCursorStyle.Select(CombatCursorIcon.Enemy, true, true, true), Is.EqualTo(CombatCursorIcon.Move));
            Assert.That(CombatCursorStyle.Select(CombatCursorIcon.BuildBlocked, false, false, true), Is.EqualTo(CombatCursorIcon.BuildBlocked));
            Assert.That(CombatCursorStyle.Select(CombatCursorIcon.Enemy, false, false, true), Is.EqualTo(CombatCursorIcon.Move));
            Assert.That(CombatCursorStyle.Select(CombatCursorIcon.Neutral, false, false, false), Is.EqualTo(CombatCursorIcon.Neutral));
        }

        [Test]
        public void SharedClientPrefabReferencesEveryCursorWithTheSameTip()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath);
            var client = prefab.GetComponent<ClientBootstrap>();
            var style = (CombatCursorStyle)new SerializedObject(client).FindProperty("combatCursor").objectReferenceValue;
            Assert.That(style, Is.Not.Null);
            Assert.That(style.TextureFor(CombatCursorIcon.System), Is.Null);
            foreach (CombatCursorIcon icon in Enum.GetValues(typeof(CombatCursorIcon)))
            {
                if (icon == CombatCursorIcon.System) continue;
                Texture2D texture = style.TextureFor(icon);
                Assert.That(texture, Is.Not.Null, icon.ToString());
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
                Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Cursor));
                Assert.That((texture.width, texture.height, texture.mipmapCount), Is.EqualTo((32, 32, 1)));
                Vector2 hotspot = style.HotspotFor(texture);
                Assert.That(hotspot, Is.EqualTo(new Vector2(3, 3)));
                Assert.That(texture.GetPixel((int)hotspot.x, texture.height - 1 - (int)hotspot.y).a, Is.GreaterThan(0.9f));
            }
        }
    }
}

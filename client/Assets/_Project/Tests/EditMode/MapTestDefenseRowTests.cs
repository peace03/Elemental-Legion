using System;
using System.Reflection;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.Legion;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    public sealed class MapTestDefenseRowTests
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject root;
        private CombatHud hud;
        private GameRules rules;
        private GameplayFrame frame;
        private BuildingView[] buildings;
        private Transform attackRow;
        private TMP_Text target;
        private RectTransform fill;

        [SetUp]
        public void SetUp()
        {
            root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            hud = root.GetComponentInChildren<CombatHud>(true);
            var settings = new SerializedObject(hud);
            settings.FindProperty("useElementalHudFrame").boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
            var data = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.elementallegion.shared/Data/gamedata.json").text);
            rules = new GameRules(data);
            hud.Configure(data, rules);
            hud.BuildObservatory(new ObservatoryUi(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/_Project/Settings/UI/LegionUiSDF.asset")), rules, root.GetComponent<ElementalVisuals>());

            Transform panel = hud.Map.transform.parent.parent.parent.Find("Base health");
            attackRow = panel.Find("Attacked building");
            Assert.That(panel.Find("Base garrison"), Is.Null);
            target = attackRow.Find("Attacked building name").GetComponent<TMP_Text>();
            fill = (RectTransform)attackRow.Find("Attacked building health track/Attacked building health fill");
            frame = (GameplayFrame)Activator.CreateInstance(typeof(GameplayFrame), Fields, null, new object[] { rules }, null);
            buildings = (BuildingView[])typeof(GameplayFrame).GetField("BuildingBuffer", Fields).GetValue(frame);
            SetProperty(nameof(GameplayFrame.BaseLevel), 1);
            SetProperty(nameof(GameplayFrame.GarrisonCount), 3);
            SetProperty(nameof(GameplayFrame.RallyingCount), 1);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        [Test]
        public void DefenseRowTracksActualOwnDamageAndClearsWhenTargetDisappearsOrExpires()
        {
            Apply(1, 1, OwnDome(100), EnemyForge(100));
            Assert.That(attackRow.gameObject.activeSelf, Is.False);

            Apply(2, 2, OwnDome(100), EnemyForge(40));
            Assert.That(attackRow.gameObject.activeSelf, Is.False);

            Apply(3, 3, OwnDome(50), EnemyForge(40));
            Assert.That(attackRow.gameObject.activeSelf, Is.True);
            Assert.That(target.text, Is.EqualTo(BuildingTooltip.Name(BuildingKind.Dome)));
            Assert.That(fill.anchorMax.x, Is.EqualTo(.5f));

            Apply(2, 4, OwnDome(25), EnemyForge(40));
            Assert.That(fill.anchorMax.x, Is.EqualTo(.5f));
            Apply(4, 5, EnemyForge(40));
            Assert.That(attackRow.gameObject.activeSelf, Is.False);

            Apply(5, 6, OwnDome(50), EnemyForge(40));
            Assert.That(attackRow.gameObject.activeSelf, Is.False);
            Apply(6, 7, OwnDome(25), EnemyForge(40));
            Assert.That(attackRow.gameObject.activeSelf, Is.True);
            Apply(7, 100, OwnDome(25), EnemyForge(40));
            Assert.That(attackRow.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void InvalidSnapshotsNewOwnersAndHudResetCannotReusePriorDamage()
        {
            Apply(1, 1, OwnDome(100));
            Apply(2, 2, OwnDome(60));
            Assert.That(attackRow.gameObject.activeSelf, Is.True);

            Apply(3, 3, false, 1, OwnDome(50));
            Assert.That(attackRow.gameObject.activeSelf, Is.False);
            Apply(4, 4, OwnDome(40));
            Assert.That(attackRow.gameObject.activeSelf, Is.False);
            Apply(5, 5, true, 2, new BuildingView(1, 2, BuildingKind.Dome, default, 1, 30, 100, -1, 0));
            Assert.That(attackRow.gameObject.activeSelf, Is.False);

            Apply(6, 6, OwnDome(90));
            Apply(7, 7, OwnDome(60));
            Assert.That(attackRow.gameObject.activeSelf, Is.True);
            hud.ResetHud();
            Assert.That(attackRow.gameObject.activeSelf, Is.False);
            Apply(1, 8, OwnDome(50));
            Assert.That(attackRow.gameObject.activeSelf, Is.False);
        }

        private static BuildingView OwnDome(float hp) => new BuildingView(1, 1, BuildingKind.Dome,
            new System.Numerics.Vector2(500, 500), 1, hp, 100, -1, 0);

        private static BuildingView EnemyForge(float hp) => new BuildingView(2, 2, BuildingKind.NatureForge, default, 1, hp, 100, -1, 0);

        private void Apply(long tick, double now, params BuildingView[] snapshot) => Apply(tick, now, true, 1, snapshot);

        private void Apply(long tick, double now, bool spatialReady, int ownerId, params BuildingView[] snapshot)
        {
            snapshot.CopyTo(buildings, 0);
            typeof(GameplayFrame).GetField("BuildingCount", Fields).SetValue(frame, snapshot.Length);
            SetProperty(nameof(GameplayFrame.Tick), tick);
            SetProperty(nameof(GameplayFrame.PlayerId), ownerId);
            SetProperty(nameof(GameplayFrame.SpatialReady), spatialReady);
            hud.Apply(frame, now);
        }

        private void SetProperty(string name, object value) => typeof(GameplayFrame).GetProperty(name).SetValue(frame, value);
    }
}

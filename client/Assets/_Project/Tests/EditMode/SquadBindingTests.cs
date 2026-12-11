using System;
using System.Linq;
using System.Reflection;
using ElementalLegion.Client.Input;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    /// <summary>분대 단축키의 저장 호환성과 설정 화면의 입력 영역을 확인한다.</summary>
    public sealed class SquadBindingTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void OrderedGuardToFirstChordIsRecognizedWithinOneInputUpdate(bool releaseBeforeReading)
        {
            var root = new GameObject("Guard chord input");
            var fixture = new InputTestFixture();
            fixture.Setup();
            try
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                var input = root.AddComponent<LegionInput>();
                input.Apply(new ControlBindings());
                input.ReadSquadShortcut(true);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit4));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit4, Key.Digit1));
                if (releaseBeforeReading) InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();

                var result = input.ReadSquadShortcut(true);
                Assert.That(result.FromSquad, Is.EqualTo(4));
                Assert.That(result.TargetSquad, Is.EqualTo(1));
                Assert.That(result.SelectionMask, Is.Zero);
                Assert.That(input.ReadSquadShortcut(true).TargetSquad, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(root);
                fixture.TearDown();
            }
        }

        [Test]
        public void SeparateTapsWithinOneInputUpdateOnlySelectEachSquad()
        {
            var root = new GameObject("Squad taps input");
            var fixture = new InputTestFixture();
            fixture.Setup();
            try
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                var input = root.AddComponent<LegionInput>();
                input.Apply(new ControlBindings());
                input.ReadSquadShortcut(true);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit4));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit1));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();

                var guard = input.ReadSquadShortcut(true);
                var first = input.ReadSquadShortcut(true);
                Assert.That(guard.SelectionMask, Is.EqualTo(8));
                Assert.That(guard.TargetSquad, Is.Zero);
                Assert.That(first.SelectionMask, Is.EqualTo(1));
                Assert.That(first.FromSquad, Is.Zero);
                Assert.That(first.TargetSquad, Is.Zero);
                Assert.That(input.ReadSquadShortcut(true).TargetSquad, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(root);
                fixture.TearDown();
            }
        }

        [TestCase(Key.W, 0, 1, false)]
        [TestCase(Key.S, 0, -1, false)]
        [TestCase(Key.A, -1, 0, false)]
        [TestCase(Key.D, 1, 0, false)]
        [TestCase(Key.UpArrow, 0, 1, false)]
        [TestCase(Key.DownArrow, 0, -1, false)]
        [TestCase(Key.LeftArrow, -1, 0, false)]
        [TestCase(Key.RightArrow, 1, 0, false)]
        [TestCase(Key.W, 0, 1, true)]
        public void HeldMovementDoesNotConsumeTransferOrSelection(Key movementKey, int x, int y, bool separateKeypad)
        {
            var root = new GameObject("Squad shortcuts while moving");
            var fixture = new InputTestFixture();
            fixture.Setup();
            try
            {
                var movementKeyboard = InputSystem.AddDevice<Keyboard>();
                var numberKeyboard = separateKeypad ? InputSystem.AddDevice<Keyboard>() : movementKeyboard;
                movementKeyboard.MakeCurrent();
                var input = root.AddComponent<LegionInput>();
                var serializedInput = new SerializedObject(input);
                serializedInput.FindProperty("actions").objectReferenceValue = AssetDatabase.LoadAssetAtPath<InputActionAsset>(
                    "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");
                serializedInput.ApplyModifiedPropertiesWithoutUndo();
                var controls = new ControlBindings();
                if (separateKeypad)
                {
                    for (int slot = ControlBindings.Squad1; slot <= ControlBindings.AllField; slot++)
                        Assert.That(controls.TrySet(slot, Key.Numpad1 + (slot - ControlBindings.Squad1), out _), Is.True);
                }
                input.Apply(controls);
                input.Initialize();
                input.ReadSquadShortcut(true);
                InputSystem.QueueStateEvent(movementKeyboard, new KeyboardState(movementKey));
                InputSystem.Update();
                var expected = new System.Numerics.Vector2(x, y);
                Assert.That(input.Read(true), Is.EqualTo(expected));

                for (byte from = 1; from <= 4; from++)
                    for (byte to = 1; to <= 4; to++)
                    {
                        if (from == to) continue;
                        Key origin = controls[ControlBindings.Squad1 + from - 1];
                        Key destination = controls[ControlBindings.Squad1 + to - 1];
                        NumberKeys(origin);
                        NumberKeys(origin, destination);
                        NumberKeys(origin);
                        NumberKeys();
                        if (separateKeypad)
                            InputSystem.QueueStateEvent(movementKeyboard, new KeyboardState(movementKey, Key.D));
                        InputSystem.Update();
                        var transfer = input.ReadSquadShortcut(true);
                        Assert.That((transfer.FromSquad, transfer.TargetSquad, transfer.SelectionMask),
                            Is.EqualTo((from, to, (byte)0)), $"{movementKey} + {from} → {to}");
                        Assert.That(input.ReadSquadShortcut(true).SelectionMask, Is.Zero);
                        Assert.That(System.Numerics.Vector2.Dot(input.Read(true), expected), Is.Positive);
                    }

                for (byte squad = 1; squad <= 5; squad++)
                {
                    NumberKeys(controls[ControlBindings.Squad1 + squad - 1]);
                    NumberKeys();
                    InputSystem.Update();
                    var selection = input.ReadSquadShortcut(true);
                    Assert.That(selection.SelectionMask, Is.EqualTo(squad == 5 ? 7 : 1 << (squad - 1)), $"{movementKey} + {squad}");
                    Assert.That(selection.TargetSquad, Is.Zero);
                    Assert.That(System.Numerics.Vector2.Dot(input.Read(true), expected), Is.Positive);
                }

                void NumberKeys(params Key[] keys) => InputSystem.QueueStateEvent(numberKeyboard,
                    new KeyboardState(separateKeypad ? keys : keys.Prepend(movementKey).ToArray()));
            }
            finally
            {
                Object.DestroyImmediate(root);
                fixture.TearDown();
            }
        }

        [Test]
        public void RemappedNumpadChordUsesSquadSlots()
        {
            var root = new GameObject("Squad binding input");
            var fixture = new InputTestFixture();
            fixture.Setup();
            try
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                keyboard.MakeCurrent();
                var input = root.AddComponent<LegionInput>();
                var controls = new ControlBindings();
                Assert.That(controls.TrySet(ControlBindings.Squad4, Key.Numpad4, out _), Is.True);
                Assert.That(controls.TrySet(ControlBindings.Squad2, Key.Numpad2, out _), Is.True);
                input.Apply(controls);
                input.ReadSquadShortcut(true);
                fixture.Press(keyboard.digit4Key);
                Assert.That(input.ReadSquadShortcut(true).FromSquad, Is.Zero);
                Assert.That(input.PendingFromSquad, Is.Zero);
                fixture.Release(keyboard.digit4Key);
                fixture.Press(keyboard.numpad4Key);
                input.ReadSquadShortcut(true);
                Assert.That(input.PendingFromSquad, Is.EqualTo(4));
                fixture.Press(keyboard.numpad2Key);
                var chord = input.ReadSquadShortcut(true);
                Assert.That(chord.FromSquad, Is.EqualTo(4));
                Assert.That(chord.TargetSquad, Is.EqualTo(2));
                fixture.Release(keyboard.numpad4Key);
                fixture.Release(keyboard.numpad2Key);
                Assert.That(input.ReadSquadShortcut(true).SelectionMask, Is.Zero);
            }
            finally
            {
                fixture.TearDown();
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void NewCommandsAppendAfterLegacySlotsWithDistinctDefaults()
        {
            Assert.That(new[] { ControlBindings.Rally, ControlBindings.Menu, ControlBindings.Dashboard,
                ControlBindings.Squad1, ControlBindings.Squad2, ControlBindings.Squad3, ControlBindings.Squad4,
                ControlBindings.AllField, ControlBindings.BaseFocus, ControlBindings.Recall, ControlBindings.Evacuation,
                ControlBindings.Training, ControlBindings.Construction, ControlBindings.Split, ControlBindings.Formation, ControlBindings.Count },
                Is.EqualTo(new[] { 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23 }));
            var controls = new ControlBindings();
            Assert.That(Enumerable.Range(0, ControlBindings.Count).Select(slot => controls[slot]), Is.EqualTo(new[]
            {
                Key.W, Key.S, Key.A, Key.D, Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow,
                Key.G, Key.Escape, Key.Tab, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.B, Key.R, Key.T,
                Key.Q, Key.E, Key.Space, Key.F
            }));
        }

        /// <summary>
        /// 판 3 이전 저장(22칸)에는 진형 전환 칸이 없다. 판 1 저장은 분열이 F라 복원 때 진형 전환이 기능 키를 받지만,
        /// 분열을 스페이스바로 옮겨 F가 비면 진형 전환에 F를 준다. F를 다른 조작에 쓰고 있으면 그대로 둔다.
        /// </summary>
        [Test]
        public void FormationToggleTakesTheFreedFKeyFromOlderSaves()
        {
            var defaults = new ControlBindings();
            string versionOne = string.Join(",", Enumerable.Range(0, ControlBindings.Formation)
                .Select(slot => slot == ControlBindings.Split ? Key.F : defaults[slot]));
            var controls = new ControlBindings();
            Assert.That(controls.Restore(versionOne), Is.True);
            Assert.That(controls[ControlBindings.Formation], Is.Not.EqualTo(Key.F));
            controls.MigrateSplitDefault();
            controls.MigrateFormationDefault();
            Assert.That(controls[ControlBindings.Split], Is.EqualTo(Key.Space));
            Assert.That(controls[ControlBindings.Formation], Is.EqualTo(Key.F));

            string versionTwo = string.Join(",", Enumerable.Range(0, ControlBindings.Formation).Select(slot => defaults[slot]));
            var current = new ControlBindings();
            Assert.That(current.Restore(versionTwo), Is.True);
            Assert.That(current[ControlBindings.Formation], Is.EqualTo(Key.F));

            string taken = string.Join(",", Enumerable.Range(0, ControlBindings.Formation)
                .Select(slot => slot == ControlBindings.BaseFocus ? Key.F : defaults[slot]));
            var other = new ControlBindings();
            Assert.That(other.Restore(taken), Is.True);
            other.MigrateFormationDefault();
            Assert.That(other[ControlBindings.BaseFocus], Is.EqualTo(Key.F));
            Assert.That(other[ControlBindings.Formation], Is.Not.EqualTo(Key.F));
            Assert.That(Enumerable.Range(0, ControlBindings.Count).Select(slot => other[slot]).Distinct().Count(), Is.EqualTo(ControlBindings.Count));
        }

        [Test]
        public void PreviousSplitDefaultFMovesToSpaceOnlyWhenSpaceIsFree()
        {
            var controls = new ControlBindings();
            string old = string.Join(",", Enumerable.Range(0, ControlBindings.Formation)
                .Select(slot => slot == ControlBindings.Split ? Key.F : controls[slot]));
            Assert.That(controls.Restore(old), Is.True);
            Assert.That(controls[ControlBindings.Split], Is.EqualTo(Key.F));
            controls.MigrateSplitDefault();
            Assert.That(controls[ControlBindings.Split], Is.EqualTo(Key.Space));

            // 스페이스바를 다른 조작에 쓰고 있으면 F를 유지한다.
            string taken = string.Join(",", Enumerable.Range(0, ControlBindings.Formation)
                .Select(slot => slot == ControlBindings.Split ? Key.F : slot == ControlBindings.BaseFocus ? Key.Space : controls[slot]));
            var other = new ControlBindings();
            Assert.That(other.Restore(taken), Is.True);
            other.MigrateSplitDefault();
            Assert.That(other[ControlBindings.Split], Is.EqualTo(Key.F));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LegacyCustomKeysSurviveWhenNewDefaultsConflict(bool hasDashboard)
        {
            string saved = "Digit1,Digit2,Digit3,Digit4,Digit5,B,R,F1,Tab,F2" + (hasDashboard ? ",H" : "");
            Key[] oldKeys = saved.Split(',').Select(value => (Key)Enum.Parse(typeof(Key), value)).ToArray();
            var controls = new ControlBindings();
            Assert.That(controls.Restore(saved), Is.True);
            Assert.That(Enumerable.Range(0, oldKeys.Length).Select(slot => controls[slot]), Is.EqualTo(oldKeys));
            Assert.That(controls[ControlBindings.Dashboard], Is.EqualTo(hasDashboard ? Key.H : Key.F3));
            Key firstFree = hasDashboard ? Key.F3 : Key.F4;
            for (int slot = ControlBindings.Squad1; slot < ControlBindings.Evacuation; slot++)
                Assert.That(controls[slot], Is.EqualTo(firstFree + slot - ControlBindings.Squad1));
            Assert.That(controls[ControlBindings.Evacuation], Is.EqualTo(Key.T));
            Assert.That(Enumerable.Range(0, ControlBindings.Count).Select(slot => controls[slot]).Distinct().Count(),
                Is.EqualTo(ControlBindings.Count));
        }

        [Test]
        public void PreviousFullSaveKeepsTAssignedAndFindsANewEvacuationKey()
        {
            const string saved = "T,K,J,L,UpArrow,DownArrow,LeftArrow,RightArrow,G,Escape,H," +
                "Numpad1,Numpad2,Numpad3,Numpad4,Numpad5,F8,F9";
            var controls = new ControlBindings();
            Assert.That(controls.Restore(saved), Is.True);
            Assert.That(controls[0], Is.EqualTo(Key.T));
            Assert.That(controls[ControlBindings.Recall], Is.EqualTo(Key.F9));
            Assert.That(controls[ControlBindings.Evacuation], Is.EqualTo(Key.F1));
        }

        [TestCase("W,S", Key.Q, Key.E)]
        [TestCase("Q,E", Key.F2, Key.F3)]
        public void NineteenSlotSaveKeepsBindingsAndAddsManagementShortcuts(string movement, Key training, Key construction)
        {
            string saved = movement + ",A,D,UpArrow,DownArrow,LeftArrow,RightArrow,G,Escape,Tab," +
                "Digit1,Digit2,Digit3,Digit4,Digit5,F1,R,T";
            var controls = new ControlBindings();
            Assert.That(controls.Restore(saved), Is.True);
            Assert.That(Enumerable.Range(0, ControlBindings.Training).Select(slot => controls[slot].ToString()),
                Is.EqualTo(saved.Split(',')));
            Assert.That(controls[ControlBindings.Training], Is.EqualTo(training));
            Assert.That(controls[ControlBindings.Construction], Is.EqualTo(construction));
            Assert.That(controls.TrySet(ControlBindings.Training, construction, out int conflict), Is.False);
            Assert.That(conflict, Is.EqualTo(ControlBindings.Construction));
            controls.Reset();
            Assert.That(controls[ControlBindings.Training], Is.EqualTo(Key.Q));
            Assert.That(controls[ControlBindings.Construction], Is.EqualTo(Key.E));
        }

        [Test]
        public void FullBindingSaveRoundTripsWithoutChangingPlayerPreferences()
        {
            const string preference = "ElementalLegion.Controls";
            bool existed = PlayerPrefs.HasKey(preference);
            string previous = PlayerPrefs.GetString(preference);
            const string saved = "I,K,J,L,UpArrow,DownArrow,LeftArrow,RightArrow,G,Escape,H," +
                "Numpad1,Numpad2,Numpad3,Numpad4,Numpad5,F8,F9";
            try
            {
                var controls = new ControlBindings();
                Assert.That(controls.Restore(saved), Is.True);
                Assert.That(controls.TrySet(ControlBindings.Recall, Key.F10, out _), Is.True);
                Assert.That(controls.TrySet(ControlBindings.Training, Key.F6, out _), Is.True);
                Assert.That(controls.TrySet(ControlBindings.Construction, Key.F7, out _), Is.True);
                controls.Save();
                var loaded = ControlBindings.Load();
                Assert.That(Enumerable.Range(0, ControlBindings.Count).Select(slot => loaded[slot]),
                    Is.EqualTo(Enumerable.Range(0, ControlBindings.Count).Select(slot => controls[slot])));
                Assert.That(loaded.TrySet(ControlBindings.BaseFocus, Key.F10, out int conflict), Is.False);
                Assert.That(conflict, Is.EqualTo(ControlBindings.Recall));
            }
            finally
            {
                if (existed) PlayerPrefs.SetString(preference, previous);
                else PlayerPrefs.DeleteKey(preference);
                PlayerPrefs.Save();
            }
        }

        [TestCase("B")]
        [TestCase("Enter")]
        [TestCase("None")]
        [TestCase("999")]
        public void InvalidFullSaveIsRejectedWithoutPartialChanges(string lastKey)
        {
            var controls = new ControlBindings();
            var saved = Enumerable.Range(0, ControlBindings.Count).Select(slot => controls[slot].ToString()).ToArray();
            saved[ControlBindings.Recall] = lastKey;
            Assert.That(controls.Restore(string.Join(",", saved)), Is.False);
            Assert.That(controls[ControlBindings.Recall], Is.EqualTo(Key.R));
            Assert.That(controls[ControlBindings.BaseFocus], Is.EqualTo(Key.B));
            Assert.That(controls.Restore(string.Join(",", saved.Take(17))), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SettingsExposeAllBindingsWithoutOverlappingStatusOrButtons(bool battlefield)
        {
            Assembly assembly = typeof(ControlBindings).Assembly;
            Type skinType = assembly.GetType("ElementalLegion.Client.UI.ObservatoryUi", true);
            Type settingsType = assembly.GetType("ElementalLegion.Client.UI.ClientSettingsScreen", true);
            Type preferencesType = assembly.GetType("ElementalLegion.Client.UI.ClientPreferences", true);
            object skin = Activator.CreateInstance(skinType, BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Settings/UI/LegionUiSDF.asset") }, null);
            object preferences = Activator.CreateInstance(preferencesType, true);
            var root = new GameObject("Squad binding settings test");
            root.SetActive(false);
            try
            {
                Component screen = root.AddComponent(settingsType);
                settingsType.GetProperty("UseBattlefieldPresentation", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(screen, battlefield);
                var controls = new ControlBindings();
                settingsType.GetMethod("Build", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(screen,
                    new[] { skin, preferences, controls, (Action)(() => { }), (Action)(() => { }), (Action<int>)(_ => { }) });
                Transform panel = root.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.name == "Keyboard bindings");
                var buttons = panel.GetComponentsInChildren<UnityEngine.UI.Button>(true);
                Assert.That(buttons.Length, Is.EqualTo(ControlBindings.Count + 2));
                var status = panel.GetComponentsInChildren<TMP_Text>(true).Single(text => text.name == "Keyboard status").rectTransform;
                var keyButtons = buttons.Take(ControlBindings.Count).Select(button => (RectTransform)button.transform).ToArray();
                foreach (RectTransform button in keyButtons)
                {
                    Assert.That(button.sizeDelta.x, Is.GreaterThan(0));
                    Assert.That(button.sizeDelta.y, Is.GreaterThan(0));
                    Assert.That(-button.anchoredPosition.y + button.sizeDelta.y, Is.LessThan(-status.anchoredPosition.y));
                    Assert.That(button.anchoredPosition.x + button.sizeDelta.x, Is.LessThanOrEqualTo(((RectTransform)panel).sizeDelta.x));
                }
                for (int first = 0; first < keyButtons.Length; first++)
                    for (int second = first + 1; second < keyButtons.Length; second++)
                        Assert.That(new Rect(keyButtons[first].anchoredPosition, keyButtons[first].sizeDelta)
                            .Overlaps(new Rect(keyButtons[second].anchoredPosition, keyButtons[second].sizeDelta)), Is.False);
                Assert.That(-status.anchoredPosition.y + status.sizeDelta.y,
                    Is.LessThan(-((RectTransform)buttons[ControlBindings.Count].transform).anchoredPosition.y));
                var captions = panel.GetComponentsInChildren<TMP_Text>(true).Select(label => label.text).ToArray();
                Assert.That(captions, Does.Contain("야전 병력 전체 선택"));
                Assert.That(captions, Does.Contain("기지 전체 양자 철수"));
                Assert.That(captions, Does.Contain("양성 창 열기·닫기"));
                Assert.That(captions, Does.Contain("건설 창 열기·닫기"));
                Assert.That(captions, Does.Contain("분대 진형 전환"));
                var training = buttons[ControlBindings.Training];
                var construction = buttons[ControlBindings.Construction];
                Assert.That(training.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo(controls.Label(ControlBindings.Training)));
                Assert.That(construction.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo(controls.Label(ControlBindings.Construction)));
                training.onClick.Invoke();
                Assert.That(status.GetComponent<TMP_Text>().text, Does.StartWith("양성 창"));
                construction.onClick.Invoke();
                Assert.That(status.GetComponent<TMP_Text>().text, Does.StartWith("건설 창"));
                buttons[ControlBindings.Count].onClick.Invoke();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}

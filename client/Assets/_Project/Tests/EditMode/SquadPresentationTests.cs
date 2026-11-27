using ElementalLegion.Client.Legion;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using NUnit.Framework;
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    public sealed class SquadPresentationTests
    {
        [Test]
        public void SelectionMaskIsIndependentOfPredictionAndClampedToFourSquads()
        {
            var go = new GameObject("selection test");
            try
            {
                var visuals = go.AddComponent<ElementalVisuals>();
                visuals.SetSelectedSquads(0xff);
                Assert.That(visuals.SelectedSquads, Is.EqualTo(15));
                visuals.SetSelectedSquads(4);
                Assert.That(visuals.SelectedSquads, Is.EqualTo(4));
                visuals.Clear();
                Assert.That(visuals.SelectedSquads, Is.EqualTo(4));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [TestCase(10, 20, 0, 21, 50, true)]
        [TestCase(10, 20, 0, 19, 50, false)]
        [TestCase(10, 20, 0, 21, 0, false)]
        [TestCase(21, 20, 0, 10, 50, false)]
        [TestCase(10, 20, 1, 21, 50, false)]
        public void RecallSuccessRequiresObservedCastCompletionAndNewCooldown(long previousTick, long endTick, byte squad, long tick, long readyTick, bool expected)
        {
            Assert.That(ElementalVisuals.IsRecallSuccess(previousTick, 1, endTick, 0, tick, squad, readyTick), Is.EqualTo(expected));
        }

        [TestCase(128, 32, true)]
        [TestCase(32, 32, false)]
        [TestCase(0, 32, false)]
        public void DefenseAlertOnlyReplacesLowerPriorityVoice(int current, int alert, bool expected)
        {
            Assert.That(CombatAudio.CanReplaceForAlert(current, alert), Is.EqualTo(expected));
        }

        [UnityTest]
        public IEnumerator DefenseAlertClampsPriorityAboveCombatAndCoalescesWithinItsExistingPool()
        {
            // EditMode에서는 공개 파라미터를 읽을 수 있어도 AudioMixer.SetFloat가 값을 적용하지 않는다.
            yield return new EnterPlayMode();
            yield return null;
            Exception failure = null;
            try { VerifyDefenseAlertMixer(); }
            catch (Exception exception) { failure = exception; }
            yield return new ExitPlayMode();
            Assert.That(failure, Is.Null, failure?.ToString());
        }

        private static void VerifyDefenseAlertMixer()
        {
            using var mixer = new CombatAudioMixerScope();
            var go = new GameObject("defense pool test");
            AudioClip clip = AudioClip.Create("test defense", 44100 * 5, 1, 44100, false);
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                var audio = go.AddComponent<CombatAudio>();
                typeof(CombatAudio).GetField("clips", hidden).SetValue(audio, new[] { clip, clip, clip, clip, clip, clip, clip });
                typeof(CombatAudio).GetField("maxVoices", hidden).SetValue(audio, 1);
                typeof(CombatAudio).GetField("defensePriority", hidden).SetValue(audio, 256);
                typeof(CombatAudio).GetMethod("OnValidate", hidden).Invoke(audio, null);
                audio.Initialize();
                mixer.Apply(audio);
                audio.Play(ElementalLegion.Shared.Sim.SimEventKind.Attack, Vector3.one);
                var sources = go.GetComponentsInChildren<AudioSource>();
                Assert.That(sources.Length, Is.EqualTo(1));
                Assert.That(sources[0].isPlaying, Is.True, "가득 찬 실제 음성 풀을 검사합니다.");
                mixer.AssertOutput(sources[0], "SFX", 1f);
                audio.DefenseAlert();
                Assert.That(audio.DroppedVoices, Is.Zero);
                Assert.That(sources[0].priority, Is.LessThan(128));
                Assert.That(sources[0].spatialBlend, Is.Zero);
                Assert.That(sources[0].transform.position, Is.EqualTo(Vector3.zero));
                mixer.AssertOutput(sources[0], "UI", 1f);
                mixer.AssertDecibels("MasterVolume", -6.02f);
                mixer.AssertDecibels("UIVolume", -4.44f);
                var deadline = typeof(CombatAudio).GetField("nextDefenseAlert", hidden);
                double firstDeadline = (double)deadline.GetValue(audio);
                audio.DefenseAlert();
                Assert.That((double)deadline.GetValue(audio), Is.EqualTo(firstDeadline));
                Assert.That(audio.DroppedVoices, Is.Zero);
                Assert.That(go.GetComponentsInChildren<AudioSource>().Length, Is.EqualTo(1));
                mixer.Apply(audio, muteUi: true);
                mixer.AssertDecibels("UIVolume", -80f);
                mixer.AssertDecibels("SFXVolume", -7.96f);
                mixer.AssertOutput(sources[0], "UI", 1f);
                audio.Clear();
                audio.DefenseAlert();
                Assert.That((double)deadline.GetValue(audio), Is.Zero);
                mixer.Apply(audio, muteSfx: true);
                audio.DefenseAlert();
                Assert.That((double)deadline.GetValue(audio), Is.GreaterThan(0));
                mixer.AssertDecibels("SFXVolume", -80f);
                mixer.AssertDecibels("UIVolume", -4.44f);
                mixer.AssertOutput(sources[0], "UI", 1f);
                audio.Clear();
                mixer.Apply(audio, muteMaster: true);
                mixer.AssertDecibels("MasterVolume", -80f);
                audio.DefenseAlert();
                Assert.That((double)deadline.GetValue(audio), Is.Zero);
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(clip); }
        }

        [Test]
        public void MutableFrameSuccessAndRollbackRespectObservationLifetime()
        {
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
            var rules = new GameRules(new GameDataDocument(data.text));
            var frame = (GameplayFrame)Activator.CreateInstance(typeof(GameplayFrame), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { rules }, null);
            var go = new GameObject("recall observation test");
            try
            {
                var visuals = go.AddComponent<ElementalVisuals>();
                SetFrame(frame, 10, 1, 20, 0);
                visuals.Observe(frame);
                SetFrame(frame, 21, 0, 0, 50);
                visuals.Observe(frame);
                var arriving = typeof(ElementalVisuals).GetField("recallArrivingSquad", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That((byte)arriving.GetValue(visuals), Is.EqualTo(1));
                SetFrame(frame, 5, 0, 0, 50);
                visuals.Observe(frame);
                Assert.That((byte)arriving.GetValue(visuals), Is.Zero);
                visuals.Clear();
                SetFrame(frame, 21, 0, 0, 50);
                visuals.Observe(frame);
                Assert.That((byte)arriving.GetValue(visuals), Is.Zero);
            }
            finally { Object.DestroyImmediate(go); }
        }

        private static void SetFrame(GameplayFrame frame, long tick, byte squad, long end, long ready)
        {
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.SpatialReady)).SetValue(frame, true);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.PlayerId)).SetValue(frame, 1);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.Tick)).SetValue(frame, tick);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.RecallSquad)).SetValue(frame, squad);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.RecallEndTick)).SetValue(frame, end);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.RecallReadyTick)).SetValue(frame, ready);
        }
    }

    internal sealed class CombatAudioMixerScope : IDisposable
    {
        private static readonly string[] Parameters = { "MasterVolume", "SFXVolume", "UIVolume", "BGMVolume", "AmbienceVolume" };
        private readonly AudioMixer mixer = Resources.Load<AudioMixer>("LegionAudio");
        private readonly float[] originalDecibels = new float[Parameters.Length];
        private readonly ClientPreferences preferences = new ClientPreferences();

        internal CombatAudioMixerScope()
        {
            Assert.That(mixer, Is.Not.Null);
            for (int index = 0; index < Parameters.Length; index++)
                Assert.That(mixer.GetFloat(Parameters[index], out originalDecibels[index]), Is.True, Parameters[index]);
            preferences.Volume[LegionAudioMixer.Master] = .5f;
            preferences.Volume[LegionAudioMixer.Effects] = .4f;
            preferences.Volume[LegionAudioMixer.Interface] = .6f;
        }

        internal void Apply(CombatAudio audio, bool muteMaster = false, bool muteSfx = false, bool muteUi = false)
        {
            preferences.Muted[LegionAudioMixer.Master] = muteMaster;
            preferences.Muted[LegionAudioMixer.Effects] = muteSfx;
            preferences.Muted[LegionAudioMixer.Interface] = muteUi;
            LegionAudioMixer.Apply(preferences.Volume, preferences.Muted);
            preferences.ApplyAudio(audio);
        }

        internal void AssertOutput(AudioSource source, string groupName, float sourceVolume)
        {
            var group = source.outputAudioMixerGroup;
            Assert.That(group, Is.Not.Null);
            Assert.That(group.audioMixer, Is.SameAs(mixer));
            Assert.That(group.name, Is.EqualTo(groupName));
            Assert.That(source.volume, Is.EqualTo(sourceVolume).Within(.0001f));
        }

        internal void AssertDecibels(string parameter, float expected)
        {
            Assert.That(mixer.GetFloat(parameter, out float volume), Is.True, parameter);
            Assert.That(volume, Is.EqualTo(expected).Within(.01f), parameter);
        }

        public void Dispose()
        {
            for (int index = 0; index < Parameters.Length; index++)
                mixer.SetFloat(Parameters[index], originalDecibels[index]);
        }
    }
}

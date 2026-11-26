using System;
using ElementalLegion.Client.Legion;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Net;
using UnityEngine;

namespace ElementalLegion.Client.Bootstrap
{
    public sealed partial class ClientBootstrap
    {
        [Header("전장 배경 음악")]
        [SerializeField, Tooltip("교전 조건이 없을 때 반복 재생할 일반 배경 음악입니다.")]
        private AudioClip battlefieldExplorationMusic;
        [SerializeField, Tooltip("상대 원소를 발견하거나 내 기지가 공격받을 때 반복 재생할 전투 배경 음악입니다.")]
        private AudioClip battlefieldCombatMusic;
        [SerializeField, Min(0), Tooltip("두 전장 배경 음악의 전환 시간(초)입니다.")]
        private float battlefieldMusicFadeSeconds = 1f;
        [SerializeField, Min(0), Tooltip("상대 원소가 시야에서 사라진 뒤 전투곡을 유지할 시간(초)입니다.")]
        private float combatMusicHoldSeconds = 5f;
        [SerializeField, Range(0, 1), Tooltip("BGM 믹서 음량과 별도로 두 전장 배경 음악에 공통으로 적용할 음량입니다.")]
        private float battlefieldMusicVolume = .35f;

        private readonly BattlefieldEnemySight battlefieldEnemySight = new();
        private AudioSource explorationMusicSource, combatMusicSource;
        private float explorationMusicFade, combatMusicFade, battlefieldMusicFallbackGain = 1f;
        private bool battleMusicEnemyVisible;
        private double battleMusicSightUntil, battleMusicDefenseUntil;

        private void ObserveBattleMusicSight()
        {
            if (connection.IsMigrating) return;
            SetBattleMusicEnemyVisible(battlefieldEnemySight.HasEnemy(timeline, connection.PlayerId,
                connection.WorldRules.VisionRadius), Time.unscaledTimeAsDouble);
        }

        private void SetBattleMusicEnemyVisible(bool visible, double now)
        {
            if (battleMusicEnemyVisible && !visible) battleMusicSightUntil = now + combatMusicHoldSeconds;
            battleMusicEnemyVisible = visible;
        }

        private void ObserveBattleMusicDefense(double now)
        {
            if (connection.IsMigrating) return;
            var worldRules = connection.WorldRules;
            // 서버의 반복 경보가 다음 전송에 실릴 때까지 전투곡을 유지한다.
            double alertInterval = (worldRules.DefenseAlarmRepeatTicks + settings.UnitsEveryTicks) * worldRules.DeltaTime;
            HoldBattleMusicForDefense(now + Math.Max(combatMusicHoldSeconds, alertInterval));
        }

        private void ObserveBattleMusicSiege(GameplayFrame frame, double now)
        {
            long remaining = frame.Evacuation.SiegeEndTick - frame.Tick;
            if (remaining > 0 && !connection.IsMigrating)
                HoldBattleMusicForDefense(now + remaining * connection.WorldRules.DeltaTime);
        }

        private void HoldBattleMusicForDefense(double until) => battleMusicDefenseUntil = Math.Max(battleMusicDefenseUntil, until);

        private void TickBattleMusic()
        {
            if (flow?.MenuMusicFadingOut == true || battlefieldExplorationMusic == null || battlefieldCombatMusic == null) return;
            AdvanceBattleMusic(Time.unscaledTimeAsDouble, Time.unscaledDeltaTime);
        }

        private void AdvanceBattleMusic(double now, float deltaTime)
        {
            if (explorationMusicSource == null) explorationMusicSource = CreateBattleMusicSource("Battlefield Exploration BGM");
            if (combatMusicSource == null) combatMusicSource = CreateBattleMusicSource("Battlefield Combat BGM");
            bool started = explorationMusicSource.clip != null || combatMusicSource.clip != null;
            bool fighting = started && (battleMusicEnemyVisible || now < battleMusicSightUntil || now < battleMusicDefenseUntil);
            float step = battlefieldMusicFadeSeconds > 0f ? deltaTime / battlefieldMusicFadeSeconds : 1f;
            FadeBattleMusic(explorationMusicSource, battlefieldExplorationMusic, ref explorationMusicFade, !fighting, step);
            FadeBattleMusic(combatMusicSource, battlefieldCombatMusic, ref combatMusicFade, fighting, step);
        }

        private AudioSource CreateBattleMusicSource(string sourceName)
        {
            var holder = new GameObject(sourceName);
            holder.transform.SetParent(transform, false);
            var source = holder.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.loop = true;
            source.priority = 96;
            source.volume = 0f;
            LegionAudioMixer.Route(source, LegionAudioMixer.Music);
            return source;
        }

        private void FadeBattleMusic(AudioSource source, AudioClip clip, ref float gain, bool audible, float step)
        {
            float nextGain = Mathf.MoveTowards(gain, audible ? 1f : 0f, step);
            if (nextGain == gain) return;
            ApplyBattleMusicGain(source, nextGain);
            if (nextGain == 0f) source.Pause();
            else if (gain == 0f)
            {
                if (source.clip == null)
                {
                    source.clip = clip;
                    source.Play();
                }
                else source.UnPause();
            }
            gain = nextGain;
        }

        private void ApplyBattleMusicPreferences(ClientPreferences preferences)
        {
            int channel = LegionAudioMixer.Music;
            battlefieldMusicFallbackGain = preferences.Muted[LegionAudioMixer.Master] || preferences.Muted[channel]
                ? 0f : preferences.Volume[LegionAudioMixer.Master] * preferences.Volume[channel];
            ApplyBattleMusicGain(explorationMusicSource, explorationMusicFade);
            ApplyBattleMusicGain(combatMusicSource, combatMusicFade);
        }

        private void ApplyBattleMusicGain(AudioSource source, float gain)
        {
            if (source != null)
                source.volume = battlefieldMusicVolume * gain * (source.outputAudioMixerGroup != null ? 1f : battlefieldMusicFallbackGain);
        }

        private void ResetBattleMusic()
        {
            ResetBattleMusicSource(explorationMusicSource);
            ResetBattleMusicSource(combatMusicSource);
            explorationMusicFade = combatMusicFade = 0f;
            battleMusicSightUntil = battleMusicDefenseUntil = 0;
            battleMusicEnemyVisible = false;
        }

        private static void ResetBattleMusicSource(AudioSource source)
        {
            if (source == null) return;
            source.Stop();
            source.clip = null;
            source.volume = 0f;
        }
    }
}

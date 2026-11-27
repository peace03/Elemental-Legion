using System;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    /// <summary>시야로 거른 전장 소리와 소유자 피드백을 재생한다.</summary>
    [ExecuteAlways]
    public sealed class CombatAudio : MonoBehaviour
    {
        [SerializeField, Tooltip("공격·피격·전향·사망·양성·UI·회복 순서의 기본 효과음입니다.")] private AudioClip[] clips;
        [SerializeField, Tooltip("메인 전장에서 사용하는 VARCO 음원 목록입니다.")] private VarcoAudioCatalog varcoCatalog;
        [SerializeField, Tooltip("기존 전장 효과음과 환경음을 재생합니다.")] private bool legacyBattlefieldSounds = true;
        [SerializeField, Tooltip("원소별 공격과 확정된 추가 효과에 사용하는 음원 목록입니다.")] private VarcoAudioCatalog elementalAttackCatalog;
        [SerializeField, Range(1, 128), Tooltip("동시 단발 음성 수 상한입니다.")] private int maxVoices = 32;
        [SerializeField, Range(1, 32), Tooltip("동시 공간 반복음 수 상한입니다.")] private int maxLoops = 12;
        [SerializeField, Range(0, 1), Tooltip("전체 음량입니다.")] private float master = .7f;
        [SerializeField, Range(0, 1), Tooltip("월드 효과음 음량입니다.")] private float sfx = .7f;
        [SerializeField, Range(0, 1), Tooltip("UI 효과음 음량입니다.")] private float ui = .5f;
        [SerializeField, Tooltip("전체 음소거입니다.")] private bool masterMute;
        [SerializeField, Tooltip("효과음 음소거입니다.")] private bool sfxMute;
        [SerializeField, Tooltip("UI 음소거입니다.")] private bool uiMute;
        [SerializeField, Min(1), Tooltip("월드 효과음 최대 거리(m)입니다. 게임 시야와 무관합니다.")] private float maxDistance = 65;
        [SerializeField, Range(0, 127), Tooltip("본진 경보의 우선순위입니다. 작은 숫자가 더 높습니다.")] private int defensePriority = 32;
        [SerializeField, Range(0, 1), Tooltip("UI 음량에 곱하는 본진 경보 음량입니다.")] private float defenseVolume = 1;
        [SerializeField, Range(.1f, 5), Tooltip("반복되는 본진 경보를 합치는 시간(초)입니다.")] private float defenseRepeatInterval = 1;
        [SerializeField, Range(0, 1), Tooltip("효과음 음량에 곱하는 전장 음악 음량입니다.")] private float musicVolume = .35f;
        [SerializeField, Range(0, 1), Tooltip("효과음 음량에 곱하는 전장 배경음 음량입니다.")] private float ambienceVolume = .24f;
        [SerializeField, Range(0, 1), Tooltip("효과음 음량에 곱하는 시설과 영역 반복음 음량입니다.")] private float loopVolume = .20f;

        private double nextDefenseAlert;
        private bool[] defenseVoices;
        private AudioSource[] sources;
        private bool[] userInterface;
        private ObservedEntityId[] entities;
        private AudioSource[] loopSources;
        private ObservedEntityId[] loopEntities;
        private AudioListener listener;
        private AudioSource music;
        private AudioSource ambience;

        public int ActiveVoices { get; private set; }
        public int DroppedVoices { get; private set; }
        public int MaxVoices => maxVoices;
        public float Master => master;
        public float Sfx => sfx;
        public float Ui => ui;
        internal VarcoAudioCatalog Catalog => varcoCatalog;
        internal bool LegacySoundsEnabled => isActiveAndEnabled && legacyBattlefieldSounds;
        internal bool ElementalAttackSoundsEnabled => isActiveAndEnabled && elementalAttackCatalog != null;
        private ClientPreferences audioPreferences;

        internal void ApplyAudioPreferences(ClientPreferences preferences)
        {
            audioPreferences = preferences;
            Volumes(preferences.Volume[0], preferences.Volume[1], preferences.Volume[2],
                preferences.Muted[0], preferences.Muted[1], preferences.Muted[2]);
        }

        private float BedGain(int channel) => audioPreferences == null ? WorldGain :
            masterMute || audioPreferences.Muted[channel] ? 0 : master * audioPreferences.Volume[channel];

        private float WorldGain => masterMute || sfxMute ? 0 : master * sfx;
        private float UiGain => masterMute || uiMute ? 0 : master * ui;

        public void Initialize()
        {
            if (sources != null || (!LegacySoundsEnabled && !ElementalAttackSoundsEnabled)) return;
            if (LegacySoundsEnabled)
            {
                if (clips == null || clips.Length != 7) throw new InvalidOperationException("CombatAudio 효과음 참조가 없습니다.");
                foreach (var clip in clips)
                    if (clip == null) throw new InvalidOperationException("효과음 파일이 없습니다.");
            }
            sources = new AudioSource[Mathf.Clamp(maxVoices, 1, 128)];
            userInterface = new bool[sources.Length];
            entities = new ObservedEntityId[sources.Length];
            defenseVoices = new bool[sources.Length];
            loopSources = new AudioSource[Mathf.Clamp(maxLoops, 1, 32)];
            loopEntities = new ObservedEntityId[loopSources.Length];
            listener = GetComponentInChildren<AudioListener>(true);
            for (int index = 0; index < sources.Length; index++)
                sources[index] = CreateSource("Combat Voice " + index, false);
        }

        private AudioSource CreateSource(string sourceName, bool loop)
        {
            var holder = new GameObject(sourceName);
            holder.transform.SetParent(transform, false);
            var source = holder.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = Mathf.Min(8, maxDistance);
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0;
            return source;
        }

        public void Volumes(float masterValue, float sfxValue, float uiValue, bool muteMaster, bool muteSfx, bool muteUi)
        {
            master = Mathf.Clamp01(masterValue);
            sfx = Mathf.Clamp01(sfxValue);
            ui = Mathf.Clamp01(uiValue);
            masterMute = muteMaster;
            sfxMute = muteSfx;
            uiMute = muteUi;
            UpdateVolumes();
        }

        public void Play(SimEventKind kind, Vector3 point, ObservedEntityId entity = default)
        {
            if (!LegacySoundsEnabled) return;
            (int fallback, string cue) = kind switch
            {
                SimEventKind.Attack => (0, "unit_basic_ranged_attack_launched"),
                SimEventKind.Converted => (2, "enemy_or_neutral_converted_to_ally"),
                SimEventKind.Death => (3, "unit_destroyed"),
                SimEventKind.Trained => (4, "element_unit_training_completed"),
                SimEventKind.Healed => (6, "ally_healed"),
                SimEventKind.ShieldPulse => (6, "unit_barrier_applied"),
                SimEventKind.CoreDropped => (1, "core_dropped_on_ground"),
                SimEventKind.CorePickedUp => (1, "core_picked_up"),
                SimEventKind.CoresProduced => (1, "collector_produced_core"),
                _ => (1, "unit_took_damage"),
            };
            AudioClip clip = varcoCatalog?.Find(cue);
            float pitch = clip != null ? 1 : fallback == 2 ? 1.35f : fallback == 3 ? .8f : 1;
            PlayClip(clip ?? clips?[fallback], point, false, entity, pitch);
        }

        public void Click()
        {
            if (LegacySoundsEnabled) PlayClip(varcoCatalog?.Find("menu_button_click") ?? clips?[5], Vector3.zero, true);
        }

        internal bool PlayUi(string cue) => LegacySoundsEnabled && PlayClip(varcoCatalog?.Find(cue), Vector3.zero, true);
        internal bool PlayWorld(string cue, Vector3 point, ObservedEntityId entity = default) =>
            LegacySoundsEnabled && PlayClip(varcoCatalog?.Find(cue), point, false, entity);
        internal bool PlayElementalAttack(string cue, Vector3 point, ObservedEntityId entity)
        {
            if (!ElementalAttackSoundsEnabled) return false;
            // 전장 초기화가 이 컴포넌트의 활성화보다 빨랐다면 첫 공격에서 풀이 준비된다.
            if (sources == null) Initialize();
            // 들리지 않는 원소가 가까운 원소의 단발음 슬롯을 차지하지 않게 한다.
            if (listener != null && listener.isActiveAndEnabled &&
                (point - listener.transform.position).sqrMagnitude >= maxDistance * maxDistance) return false;
            return PlayClip(elementalAttackCatalog.Find(cue), point, false, entity);
        }

        internal void StopCue(string cue)
        {
            AudioClip clip = varcoCatalog?.Find(cue);
            if (sources == null || clip == null) return;
            foreach (AudioSource source in sources)
                if (source.clip == clip) source.Stop();
        }

        private bool PlayClip(AudioClip clip, Vector3 point, bool isUi, ObservedEntityId entity = default, float pitch = 1)
        {
            float gain = isUi ? UiGain : WorldGain;
            if (sources == null || clip == null || gain <= 0) return false;
            for (int index = 0; index < sources.Length; index++)
            {
                AudioSource source = sources[index];
                if (source.isPlaying) continue;
                userInterface[index] = isUi;
                defenseVoices[index] = false;
                entities[index] = entity;
                source.transform.position = point;
                source.spatialBlend = isUi ? 0 : 1;
                source.clip = clip;
                source.priority = 128;
                source.volume = LegionAudioMixer.Route(source, isUi ? LegionAudioMixer.Interface : LegionAudioMixer.Effects) ? 1 : gain;
                source.pitch = pitch;
                source.Play();
                return true;
            }
            DroppedVoices++;
            return false;
        }

        /// <summary>공격자와 무관하게 소유자에게 들리는 우선순위가 높은 경보다.</summary>
        internal void DefenseAlert()
        {
            if (!LegacySoundsEnabled || sources == null || masterMute || uiMute || Time.realtimeSinceStartupAsDouble < nextDefenseAlert) return;
            int chosen = -1;
            for (int index = 0; index < sources.Length; index++)
            {
                if (!sources[index].isPlaying) { chosen = index; break; }
                if (CanReplaceForAlert(sources[index].priority, defensePriority) &&
                    (chosen < 0 || sources[index].priority > sources[chosen].priority)) chosen = index;
            }
            if (chosen < 0) { DroppedVoices++; return; }
            AudioSource source = sources[chosen];
            source.Stop();
            userInterface[chosen] = defenseVoices[chosen] = true;
            entities[chosen] = default;
            source.transform.position = Vector3.zero;
            source.spatialBlend = 0;
            source.clip = varcoCatalog?.Find("own_base_under_attack_alert") ?? clips[1];
            source.priority = defensePriority;
            source.volume = (LegionAudioMixer.Route(source, LegionAudioMixer.Interface) ? 1 : UiGain) * defenseVolume;
            source.pitch = 1;
            source.Play();
            nextDefenseAlert = Time.realtimeSinceStartupAsDouble + defenseRepeatInterval;
        }

        internal static bool CanReplaceForAlert(int currentPriority, int alertPriority) => currentPriority > alertPriority;
        internal void SetMusic(string cue) => SetBed(ref music, cue, "Battle Music", musicVolume, LegionAudioMixer.Music);
        internal void SetAmbience(string cue) => SetBed(ref ambience, cue, "Battle Ambience", ambienceVolume, LegionAudioMixer.Ambience);

        private void SetBed(ref AudioSource source, string cue, string sourceName, float gain, int channel)
        {
            if (!LegacySoundsEnabled) return;
            AudioClip clip = varcoCatalog?.Find(cue);
            if (source == null && clip != null && sources != null) source = CreateSource(sourceName, true);
            if (source == null || source.clip == clip) return;
            Stop(source);
            if (clip == null) return;
            source.clip = clip;
            source.volume = (LegionAudioMixer.Route(source, channel) ? 1 : BedGain(channel)) * gain;
            source.priority = 96;
            source.Play();
        }

        internal void SetLoop(ObservedEntityId key, string cue, Vector3 point)
        {
            if (!LegacySoundsEnabled || loopSources == null || key.Id == 0) return;
            AudioClip clip = varcoCatalog?.Find(cue);
            if (clip == null) return;
            bool hasListener = listener != null && listener.isActiveAndEnabled;
            Vector3 listenerPosition = hasListener ? listener.transform.position : Vector3.zero;
            float distance = (point - listenerPosition).sqrMagnitude;
            if (hasListener && distance >= maxDistance * maxDistance)
            {
                StopLoop(key);
                return;
            }

            int slot = -1;
            int vacant = -1;
            int farthest = -1;
            float farthestDistance = distance;
            for (int index = 0; index < loopSources.Length; index++)
            {
                if (loopEntities[index].Equals(key)) { slot = index; break; }
                if (loopEntities[index].Id == 0)
                {
                    if (vacant < 0) vacant = index;
                    continue;
                }
                if (!hasListener) continue;
                float otherDistance = (loopSources[index].transform.position - listenerPosition).sqrMagnitude;
                if (otherDistance > farthestDistance)
                {
                    farthest = index;
                    farthestDistance = otherDistance;
                }
            }
            // 관측 중인 시설이 많아도 더 가까운 반복음에 자리를 내준다.
            if (slot < 0) slot = vacant >= 0 ? vacant : farthest;
            if (slot < 0) return;
            AudioSource source = loopSources[slot] ??= CreateSource("Battle Loop " + slot, true);
            source.transform.position = point;
            bool sameEntity = loopEntities[slot].Equals(key);
            loopEntities[slot] = key;
            if (sameEntity && source.clip == clip) return;
            source.Stop();
            source.clip = clip;
            source.spatialBlend = 1;
            source.volume = (LegionAudioMixer.Route(source, LegionAudioMixer.Effects) ? 1 : WorldGain) * loopVolume;
            source.priority = 180;
            source.Play();
        }

        internal void StopLoop(ObservedEntityId key)
        {
            if (loopSources == null || key.Id == 0) return;
            for (int index = 0; index < loopSources.Length; index++)
                if (loopEntities[index].Equals(key))
                {
                    loopEntities[index] = default;
                    Stop(loopSources[index]);
                    return;
                }
        }

        private void UpdateVolumes()
        {
            if (sources == null) return;
            for (int index = 0; index < sources.Length; index++)
                sources[index].volume = (sources[index].outputAudioMixerGroup != null ? 1 :
                    userInterface[index] ? UiGain : WorldGain) * (defenseVoices[index] ? defenseVolume : 1);
            foreach (AudioSource source in loopSources)
                if (source != null) source.volume = (LegionAudioMixer.Route(source, LegionAudioMixer.Effects) ? 1 : WorldGain) * loopVolume;
            if (music != null) music.volume = (music.outputAudioMixerGroup != null ? 1 : BedGain(LegionAudioMixer.Music)) * musicVolume;
            if (ambience != null) ambience.volume = (ambience.outputAudioMixerGroup != null ? 1 : BedGain(LegionAudioMixer.Ambience)) * ambienceVolume;
        }

        private void Update()
        {
            ActiveVoices = 0;
            if (sources != null)
                foreach (AudioSource source in sources)
                    if (source.isPlaying) ActiveVoices++;
        }

        public void Clear()
        {
            if (sources != null)
                foreach (AudioSource source in sources) Stop(source);
            if (loopSources != null)
                foreach (AudioSource source in loopSources) Stop(source);
            if (loopEntities != null)
                Array.Clear(loopEntities, 0, loopEntities.Length);
            Stop(music);
            Stop(ambience);
            ActiveVoices = 0;
            nextDefenseAlert = 0;
        }

        public void Forget(ObservedEntityId entity)
        {
            if (sources == null || entity.Id == 0) return;
            StopLoop(entity);
            for (int index = 0; index < sources.Length; index++)
                if (entities[index].Equals(entity)) Stop(sources[index]);
        }

        private static void Stop(AudioSource source)
        {
            if (source == null) return;
            source.Stop();
            source.clip = null;
        }

        private void OnDisable()
        {
            Clear();
            if (sources != null)
                foreach (AudioSource source in sources) DestroySource(source);
            if (loopSources != null)
                foreach (AudioSource source in loopSources) DestroySource(source);
            DestroySource(music);
            DestroySource(ambience);
            sources = loopSources = null;
            music = ambience = null;
            listener = null;
        }

        private static void DestroySource(AudioSource source)
        {
            if (source == null) return;
            if (Application.isPlaying) Destroy(source.gameObject);
            else DestroyImmediate(source.gameObject);
        }

        private void OnValidate()
        {
            maxVoices = Mathf.Clamp(maxVoices, 1, 128);
            maxLoops = Mathf.Clamp(maxLoops, 1, 32);
            defensePriority = Mathf.Clamp(defensePriority, 0, 127);
            defenseVolume = Mathf.Clamp01(defenseVolume);
            defenseRepeatInterval = Mathf.Clamp(defenseRepeatInterval, .1f, 5);
        }
    }
}

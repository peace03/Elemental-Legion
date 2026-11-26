using ElementalLegion.Client.Legion;
using UnityEngine;

namespace ElementalLegion.Client.Bootstrap
{
    public sealed partial class ClientFlow
    {
        private const int MenuMusicBus = LegionAudioMixer.Music;
        private const string MenuClickCue = "menu_button_click";
        [SerializeField, Tooltip("타이틀부터 대기실까지 이어서 재생할 배경 음악입니다.")]
        private AudioClip menuBackgroundMusic;
        [SerializeField, Min(0), Tooltip("메뉴 배경 음악의 페이드 시간(초)입니다.")]
        private float menuMusicFadeSeconds = 1f;

        private AudioSource menuMusic;
        private float menuMusicGain, menuMusicTargetGain;
        private readonly AudioSource[] channelPreviews = new AudioSource[5];
        private bool menuVolumeReady;
        private bool InBattlefield => game != null && primary == game.gameObject.scene;
        private bool CanPlaySceneAudio => !InBattlefield || game.BattlefieldAudioEnabled;
        internal bool MenuMusicFadingOut => menuBackgroundMusic != null && menuMusic != null && menuMusic.clip == menuBackgroundMusic &&
            menuMusicGain > 0f && menuMusicTargetGain == 0f;

        private void InitializeMenuMusic()
        {
            if (!standalone && menuBackgroundMusic == null)
                Debug.LogError("ClientFlow의 메뉴 BGM(menuBackgroundMusic) 참조가 없습니다.", this);
            menuMusic = gameObject.AddComponent<AudioSource>();
            menuMusic.playOnAwake = false;
            menuMusic.spatialBlend = 0;
            LegionAudioMixer.Route(menuMusic, MenuMusicBus);
            menuVolumeReady = true;
            UpdateMenuAudioVolumes();
        }

        private void PlayMenuCue(string cue, bool fromButton = false)
        {
            if (InBattlefield)
                PlayMenuClip(varcoCatalog?.Find(cue), UiVolumeChannel);
            else if (fromButton)
                PlayMenuClip(varcoCatalog?.Find(MenuClickCue), UiVolumeChannel);
        }

        private void PlayMenuClip(AudioClip clip, int bus)
        {
            if (!CanPlaySceneAudio || clip == null || preview == null || preferences.Muted[0] || preferences.Muted[bus]) return;
            if (!InBattlefield) StopMenuOneShots();
            AudioSource source = bus == UiVolumeChannel ? preview : channelPreviews[bus];
            if (source == null)
            {
                source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                channelPreviews[bus] = source;
            }
            source.volume = LegionAudioMixer.Route(source, bus) ? 1 : PreviewGain(bus);
            source.PlayOneShot(clip);
        }

        private void StopMenuOneShots()
        {
            if (preview != null) preview.Stop();
            foreach (AudioSource source in channelPreviews)
                if (source != null) source.Stop();
        }

        private void PreviewAudio(int channel)
        {
            AudioClip clip = InBattlefield
                ? varcoCatalog?.Find("settings_volume_preview") ?? previewClip
                : varcoCatalog?.Find(MenuClickCue);
            PlayMenuClip(clip, channel);
        }

        private void PlayMenuBackgroundMusic()
        {
            if (menuBackgroundMusic == null) return;
            if (menuMusic.clip != menuBackgroundMusic)
                SetMenuMusic(menuBackgroundMusic, loop: true, gain: 0f);
            menuMusicTargetGain = 1f;
        }

        private void FadeOutMenuBackgroundMusic()
        {
            menuMusicTargetGain = 0f;
            if (menuMusicGain == 0f) SetMenuMusic(null, loop: false, gain: 0f);
        }

        private void UpdateMenuMusicFade(float deltaTime)
        {
            if (menuMusicGain == menuMusicTargetGain) return;
            float step = menuMusicFadeSeconds > 0f ? deltaTime / menuMusicFadeSeconds : 1f;
            menuMusicGain = Mathf.MoveTowards(menuMusicGain, menuMusicTargetGain, step);
            if (menuMusicGain == 0f)
                SetMenuMusic(null, loop: false, gain: 0f);
            else
                ApplyMenuMusicGain();
        }

        private void SetMenuMusic(AudioClip clip, bool loop, float gain)
        {
            menuMusic.Stop();
            menuMusic.clip = clip;
            menuMusic.loop = loop;
            menuMusicGain = menuMusicTargetGain = gain;
            ApplyMenuMusicGain();
            if (clip != null) menuMusic.Play();
        }

        private void ApplyMenuMusicGain()
        {
            float gain = menuMusic.outputAudioMixerGroup != null ? 1f : PreviewGain(MenuMusicBus);
            menuMusic.volume = gain * menuMusicGain;
        }

        private void UpdateMenuAudioVolumes()
        {
            if (!menuVolumeReady) return;
            LegionAudioMixer.Apply(preferences.Volume, preferences.Muted);
            ApplyMenuMusicGain();
            if (preview.outputAudioMixerGroup == null) preview.volume = PreviewGain(UiVolumeChannel);
            for (int channel = 0; channel < channelPreviews.Length; channel++)
            {
                AudioSource source = channelPreviews[channel];
                if (source != null && source.outputAudioMixerGroup == null) source.volume = PreviewGain(channel);
            }
        }

        private float PreviewGain(int channel) => preferences.Muted[0] || preferences.Muted[channel]
            ? 0 : channel == LegionAudioMixer.Master ? preferences.Volume[0] : preferences.Volume[0] * preferences.Volume[channel];
    }
}

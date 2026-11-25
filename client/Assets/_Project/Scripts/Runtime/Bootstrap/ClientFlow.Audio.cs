using System;
using ElementalLegion.Shared.Net;
using UnityEngine;

namespace ElementalLegion.Client.Bootstrap
{
    public sealed partial class ClientFlow
    {
        private const int MenuMusicBus = 1;
        private AudioSource menuMusic;
        private (float Effects, float Interface) menuAudioGains;

        private void InitializeMenuMusic()
        {
            menuMusic = gameObject.AddComponent<AudioSource>();
            menuMusic.playOnAwake = false;
            menuMusic.spatialBlend = 0;
            UpdateMenuAudioVolumes();
        }

        private void PlayMenuCue(string cue) => PlayMenuClip(varcoCatalog?.Find(cue), UiVolumeChannel);

        private void PlayMenuClip(AudioClip clip, int bus)
        {
            if (clip != null && preview != null && !preferences.Muted[0] && !preferences.Muted[bus])
                preview.PlayOneShot(clip, preferences.Volume[0] * preferences.Volume[bus]);
        }

        private void SetMenuMusic(string cue, bool loop = true)
        {
            AudioClip clip = cue == null ? null : varcoCatalog?.Find(cue);
            if (menuMusic == null || menuMusic.clip == clip) return;
            menuMusic.Stop();
            menuMusic.clip = clip;
            menuMusic.loop = loop;
            if (clip != null) menuMusic.Play();
        }

        private void UpdateMenuAudioVolumes()
        {
            float master = preferences.Muted[0] ? 0 : preferences.Volume[0];
            var gains = (Effects: preferences.Muted[MenuMusicBus] ? 0 : master * preferences.Volume[MenuMusicBus],
                Interface: preferences.Muted[UiVolumeChannel] ? 0 : master * preferences.Volume[UiVolumeChannel]);
            // PlayOneShot에 전달한 음량은 재생 도중 바뀌지 않는다.
            if (menuAudioGains != gains && preview != null) preview.Stop();
            menuAudioGains = gains;
            if (menuMusic != null) menuMusic.volume = gains.Effects;
        }

        private void UpdateLobbyAudio(LobbyMember[] previous, LobbyState lobby)
        {
            if (previous == null)
            {
                SetMenuMusic("lobby_waiting_background_music");
                PlayMenuCue("room_joined");
                return;
            }
            if (lobby.Members.Length > previous.Length) PlayMenuCue("player_joined_lobby");
            else if (lobby.Members.Length < previous.Length) PlayMenuCue("player_left_lobby");

            bool ready = false, unready = false;
            foreach (LobbyMember member in lobby.Members)
            {
                // 대기실에는 참가자 ID가 없으므로 소유 색과 닉네임이 모두 일치하는 동안만 준비 상태를 비교한다.
                foreach (LobbyMember old in previous)
                    if (old.ColorId == member.ColorId && string.Equals(old.Nickname, member.Nickname, StringComparison.Ordinal)
                        && old.Ready != member.Ready)
                    {
                        ready |= member.Ready;
                        unready |= !member.Ready;
                        break;
                    }
            }
            if (ready) PlayMenuCue("player_marked_ready");
            if (unready) PlayMenuCue("player_cleared_ready");
        }

        private void UpdateLobbyMigrationAudio(MigrationPhase previous, MigrationPhase current)
        {
            bool wasRecovering = previous is MigrationPhase.Recovering or MigrationPhase.Resyncing;
            bool recovering = current is MigrationPhase.Recovering or MigrationPhase.Resyncing;
            if (!wasRecovering && recovering) PlayMenuCue("host_migration_started");
            else if (wasRecovering && current == MigrationPhase.None) PlayMenuCue("host_migration_completed");
        }
    }
}

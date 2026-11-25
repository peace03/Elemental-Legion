using System;
using System.Collections.Generic;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    /// <summary>파일 이름으로 VARCO 클립을 찾아 주는 공용 목록이다.</summary>
    public sealed class VarcoAudioCatalog : ScriptableObject
    {
        [SerializeField, Tooltip("현재 빌드에서 사용할 VARCO 음원입니다.")]
        private AudioClip[] clips = Array.Empty<AudioClip>();
        private Dictionary<string, AudioClip> byName;

        public AudioClip Find(string cue)
        {
            if (string.IsNullOrEmpty(cue)) return null;
            if (byName == null)
            {
                byName = new Dictionary<string, AudioClip>(clips.Length, StringComparer.Ordinal);
                foreach (AudioClip clip in clips)
                    if (clip != null) byName.Add(clip.name, clip);
            }
            return byName.TryGetValue(cue, out AudioClip result) ? result : null;
        }

        private void OnValidate() => byName = null;
    }
}

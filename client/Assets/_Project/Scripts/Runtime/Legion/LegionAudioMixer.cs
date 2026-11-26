using UnityEngine;
using UnityEngine.Audio;

namespace ElementalLegion.Client.Legion
{
    internal static class LegionAudioMixer
    {
        internal const int Master = 0, Effects = 1, Interface = 2, Music = 3, Ambience = 4;

        private static readonly string[] GroupNames = { "Master", "SFX", "UI", "BGM", "Ambience" };
        private static bool initialized;
        private static AudioMixer mixer;
        private static AudioMixerGroup[] groups;

        internal static bool Route(AudioSource source, int channel)
        {
            Initialize();
            source.outputAudioMixerGroup = groups?[channel];
            return source.outputAudioMixerGroup != null;
        }

        internal static void Apply(float[] volume, bool[] muted)
        {
            Initialize();
            if (groups == null) return;
            for (int channel = 0; channel < GroupNames.Length; channel++)
            {
                float value = muted[channel] ? 0 : volume[channel];
                float decibels = 20 * Mathf.Log10(Mathf.Max(value, 0.0001f));
                if (!mixer.SetFloat(GroupNames[channel] + "Volume", decibels))
                    Debug.LogError($"AudioMixer 음량 파라미터가 없습니다. {GroupNames[channel]}Volume", mixer);
            }
        }

        private static void Initialize()
        {
            if (initialized) return;
            initialized = true;
            mixer = Resources.Load<AudioMixer>("LegionAudio");
            if (mixer == null) return;
            groups = new AudioMixerGroup[GroupNames.Length];
            for (int index = 0; index < groups.Length; index++)
            {
                string path = index == Master ? GroupNames[index] : $"Master/{GroupNames[index]}";
                AudioMixerGroup[] matches = mixer.FindMatchingGroups(path);
                foreach (AudioMixerGroup match in matches)
                    if (match.name == GroupNames[index])
                    {
                        groups[index] = match;
                        break;
                    }
            }
        }
    }
}

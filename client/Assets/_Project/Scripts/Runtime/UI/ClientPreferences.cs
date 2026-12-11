using System.Collections.Generic;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Sim;
using UnityEngine;

namespace ElementalLegion.Client.UI
{
    /// <summary>서버 월드와 별개로 이 PC의 음량·화면·가독성 설정을 보존한다.</summary>
    internal sealed class ClientPreferences
    {
        private const string Prefix = "ElementalLegion.";
        private const string NicknameKey = Prefix + "Nickname";
        internal static readonly int[] FrameLimits = { 60, 120, 144, -1 };
        internal readonly float[] Volume = { 0.7f, 0.7f, 0.5f, 0.7f, 0.7f };
        internal readonly bool[] Muted = new bool[5];
        /// <summary>
        /// 대장 중심 원형 진형에서 원소를 놓는 방식. 기본은 앞뒤(전열 앞·지원 뒤)다.
        /// 전장에서 진형 전환 키(기본 F)로 바꾸면 즉시 저장하고, 전장에 들어갈 때와 바꿀 때 서버에 보낸다.
        /// </summary>
        internal FormationMode Formation = FormationMode.FrontBack;

        /// <summary>진형 전환 때 화면에 잠깐 띄우는 이름이다.</summary>
        internal static string FormationName(FormationMode mode) => mode == FormationMode.OuterInner
            ? "바깥안 배치 · 전열 바깥, 지원 안쪽" : "앞뒤 배치 · 전열 앞, 지원 뒤";

        internal static FormationMode NextFormation(FormationMode mode) =>
            mode == FormationMode.OuterInner ? FormationMode.FrontBack : FormationMode.OuterInner;
        internal DisplayOptions Display;
        internal string Nickname { get; private set; } = LoadNickname();

        internal static string LoadNickname()
        {
            string saved = PlayerPrefs.GetString(NicknameKey, PlayerNickname.Default);
            return PlayerNickname.IsValid(saved) ? saved : PlayerNickname.Default;
        }

        internal void SaveNickname(string nickname)
        {
            if (nickname == Nickname) return;
            Nickname = nickname;
            PlayerPrefs.SetString(NicknameKey, nickname);
            PlayerPrefs.Save();
        }

        private const string TutorialKey = Prefix + "TutorialCompleted";

        /// <summary>튜토리얼에서 첫 승리를 거둔 적이 있는지다. 메뉴의 완료 표시에만 쓴다.</summary>
        internal bool TutorialCompleted { get; private set; } = PlayerPrefs.GetInt(TutorialKey) == 1;

        internal void SaveTutorialCompleted()
        {
            if (TutorialCompleted) return;
            TutorialCompleted = true;
            PlayerPrefs.SetInt(TutorialKey, 1);
            PlayerPrefs.Save();
        }

        internal struct DisplayOptions
        {
            internal Vector2Int Resolution;
            internal bool Fullscreen, VSync, ReduceMotion;
            internal int FrameLimit, UiPercent;
        }

        internal ClientPreferences()
        {
            for (int index = 0; index < Volume.Length; index++)
            {
                int fallback = index >= 3 ? 1 : index;
                float value = PlayerPrefs.GetFloat(Prefix + "Volume" + index, Volume[fallback]);
                if (!float.IsNaN(value) && !float.IsInfinity(value)) Volume[index] = Mathf.Clamp01(value);
                Muted[index] = PlayerPrefs.GetInt(Prefix + "Muted" + index, Muted[fallback] ? 1 : 0) == 1;
            }
            // 예전 설정 화면의 "EdgeScroll"(가장자리 이동 속도 배율)은 플레이어가 조절하는 값이 아니게 되어 읽지 않는다.
            // 저장된 값이 있어도 카메라 인스펙터의 기본 속도를 쓴다.
            int formation = PlayerPrefs.GetInt(Prefix + "Formation", (int)FormationMode.FrontBack);
            Formation = formation == (int)FormationMode.OuterInner ? FormationMode.OuterInner : FormationMode.FrontBack;
            Vector2Int resolution = new Vector2Int(PlayerPrefs.GetInt(Prefix + "Width"), PlayerPrefs.GetInt(Prefix + "Height"));
            if (!Resolutions().Contains(resolution)) resolution = new Vector2Int(Screen.width, Screen.height);
            Display = new DisplayOptions
            {
                Resolution = resolution,
                Fullscreen = PlayerPrefs.GetInt(Prefix + "Fullscreen", Screen.fullScreen ? 1 : 0) == 1,
                VSync = PlayerPrefs.GetInt(Prefix + "VSync", QualitySettings.vSyncCount > 0 ? 1 : 0) == 1,
                FrameLimit = FrameLimits[Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "FrameLimit"), 0, FrameLimits.Length - 1)],
                UiPercent = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "UiPercent", 100), 90, 110),
                ReduceMotion = PlayerPrefs.GetInt(Prefix + "ReduceMotion") == 1
            };
        }

        internal static List<Vector2Int> Resolutions()
        {
            var result = new List<Vector2Int> { new Vector2Int(Screen.width, Screen.height) };
            foreach (Resolution mode in Screen.resolutions)
            {
                var size = new Vector2Int(mode.width, mode.height);
                if (mode.width >= 1024 && mode.height >= 576 && !result.Contains(size)) result.Add(size);
            }
            result.Sort((first, second) => first.x == second.x ? first.y.CompareTo(second.y) : first.x.CompareTo(second.x));
            return result;
        }

        internal static void ApplyDisplay(DisplayOptions value)
        {
            QualitySettings.vSyncCount = value.VSync ? 1 : 0;
            Application.targetFrameRate = value.VSync ? -1 : value.FrameLimit;
            FullScreenMode mode = value.Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            if (Screen.width != value.Resolution.x || Screen.height != value.Resolution.y || Screen.fullScreenMode != mode)
                Screen.SetResolution(value.Resolution.x, value.Resolution.y, mode);
        }

        internal void ApplyAudio(CombatAudio audio)
        {
            if (audio != null) audio.ApplyAudioPreferences(this);
        }

        internal void Save()
        {
            for (int index = 0; index < Volume.Length; index++)
            {
                PlayerPrefs.SetFloat(Prefix + "Volume" + index, Volume[index]);
                PlayerPrefs.SetInt(Prefix + "Muted" + index, Muted[index] ? 1 : 0);
            }
            PlayerPrefs.SetInt(Prefix + "Formation", (int)Formation);
            PlayerPrefs.SetInt(Prefix + "Width", Display.Resolution.x);
            PlayerPrefs.SetInt(Prefix + "Height", Display.Resolution.y);
            PlayerPrefs.SetInt(Prefix + "Fullscreen", Display.Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "VSync", Display.VSync ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "FrameLimit", System.Array.IndexOf(FrameLimits, Display.FrameLimit));
            PlayerPrefs.SetInt(Prefix + "UiPercent", Display.UiPercent);
            PlayerPrefs.SetInt(Prefix + "ReduceMotion", Display.ReduceMotion ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}

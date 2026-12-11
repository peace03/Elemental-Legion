using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ElementalLegion.Client.Input
{
    /// <summary>조작에 사용하는 키를 검증하고 로컬에 보존한다.</summary>
    public sealed class ControlBindings
    {
        private const string Preference = "ElementalLegion.Controls";
        /// <summary>
        /// 저장된 키 배치의 기본값 판. 2부터 분열 기본 키가 F에서 스페이스바로 바뀌었고,
        /// 3부터 비게 된 F를 분대 진형 전환에 쓴다.
        /// </summary>
        private const string VersionPreference = "ElementalLegion.Controls.Version";
        private const int CurrentVersion = 3;
        private static readonly Key[] Defaults =
        {
            Key.W, Key.S, Key.A, Key.D, Key.UpArrow, Key.DownArrow,
            Key.LeftArrow, Key.RightArrow, Key.G, Key.Escape, Key.Tab,
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.B, Key.R, Key.T,
            Key.Q, Key.E, Key.Space, Key.F
        };
        private readonly Key[] keys = (Key[])Defaults.Clone();
        public const int Rally = 8, Menu = 9, Dashboard = 10;
        public const int Squad1 = 11, Squad2 = 12, Squad3 = 13, Squad4 = 14,
            AllField = 15, BaseFocus = 16, Recall = 17, Evacuation = 18;
        public const int Training = 19, Construction = 20, Split = 21, Formation = 22, Count = 23;
        internal int Revision { get; private set; }

        public Key this[int slot] => keys[slot];
        public bool Pressed(int slot) => Keyboard.current != null && Keyboard.current[keys[slot]].wasPressedThisFrame;
        public bool Released(int slot) => Keyboard.current != null && Keyboard.current[keys[slot]].wasReleasedThisFrame;
        internal bool Held(int slot) => Keyboard.current != null && Keyboard.current[keys[slot]].isPressed;

        public static ControlBindings Load()
        {
            var result = new ControlBindings();
            if (!result.Restore(PlayerPrefs.GetString(Preference))) return result;
            int version = PlayerPrefs.GetInt(VersionPreference, 1);
            if (version < 2) result.MigrateSplitDefault();
            if (version < 3) result.MigrateFormationDefault();
            return result;
        }

        /// <summary>
        /// 판 3 이전 저장에는 진형 전환 칸이 없어 복원 때 F가 분열(판 1)에 묶여 있으면 기능 키를 받는다.
        /// 분열을 옮긴 뒤 F가 비어 있으면 진형 전환에 F를 준다.
        /// </summary>
        internal void MigrateFormationDefault()
        {
            if (keys[Formation] == Key.F || Array.IndexOf(keys, Key.F) >= 0) return;
            keys[Formation] = Key.F;
            Revision++;
        }

        /// <summary>
        /// 판 1 저장은 분열에 옛 기본 키 F를 그대로 담고 있다. 스페이스바가 비어 있으면 새 기본 키로 옮긴다.
        /// 사용자가 판 2 이후에 F를 직접 고르고 저장했다면 판 표시가 있어 다시 옮기지 않는다.
        /// </summary>
        internal void MigrateSplitDefault()
        {
            if (keys[Split] != Key.F || Array.IndexOf(keys, Key.Space) >= 0) return;
            keys[Split] = Key.Space;
            Revision++;
        }

        public bool TrySet(int slot, Key key, out int conflict)
        {
            conflict = -1;
            if (slot < 0 || slot >= Count || !Valid(key)) return false;
            conflict = Array.IndexOf(keys, key);
            if (conflict >= 0 && conflict != slot) return false;
            keys[slot] = key;
            Revision++;
            return true;
        }

        public void Reset()
        {
            Array.Copy(Defaults, keys, Count);
            Revision++;
        }

        public bool Restore(string serialized)
        {
            string[] values = serialized?.Split(',');
            if (values == null || (values.Length != Count && values.Length != Formation && values.Length != Split &&
                values.Length != Training && values.Length != Evacuation &&
                values.Length != Dashboard && values.Length != Squad1)) return false;
            var restored = new Key[Count];
            for (int index = 0; index < values.Length; index++)
            {
                if (!Enum.TryParse(values[index], out Key key) || !Valid(key) ||
                    Array.IndexOf(restored, key, 0, index) >= 0) return false;
                restored[index] = key;
            }
            for (int index = values.Length; index < Count; index++)
            {
                // 기존 사용자 키를 보존하고 충돌하는 새 조작에는 비어 있는 기능 키를 배정한다.
                Key key = Defaults[index];
                if (Array.IndexOf(restored, key, 0, index) >= 0)
                {
                    key = Key.F1;
                    while (Array.IndexOf(restored, key, 0, index) >= 0)
                        key = key == Key.F12 ? Key.F13 : key + 1;
                }
                restored[index] = key;
            }
            Array.Copy(restored, keys, Count);
            Revision++;
            return true;
        }

        public void Save()
        {
            PlayerPrefs.SetString(Preference, string.Join(",", keys));
            PlayerPrefs.SetInt(VersionPreference, CurrentVersion);
            PlayerPrefs.Save();
        }

        public string Label(int slot) => Keyboard.current?[keys[slot]].displayName ?? keys[slot].ToString();

        internal void Apply(InputAction move)
        {
            move.Disable();
            for (int index = 0; index < move.bindings.Count; index++)
            {
                string path = move.bindings[index].path;
                for (int slot = 0; slot < Rally; slot++)
                {
                    if (!string.Equals(path, "<Keyboard>/" + Defaults[slot], StringComparison.OrdinalIgnoreCase)) continue;
                    string control = Keyboard.current?[keys[slot]].name ?? keys[slot].ToString();
                    move.ApplyBindingOverride(index, "<Keyboard>/" + control);
                    break;
                }
            }
            move.Enable();
        }

        private static bool Valid(Key key) => key != Key.None && key != Key.Enter && Enum.IsDefined(typeof(Key), key) &&
            (key <= Key.OEM5 || key >= Key.F13) && key != Key.LeftMeta && key != Key.RightMeta;
    }
}

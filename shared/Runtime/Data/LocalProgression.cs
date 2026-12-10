using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ElementalLegion.Shared.Data
{
    /// <summary>
    /// 인터넷 계정 없이 하는 싱글플레이·튜토리얼의 메타 진행(경험치·주력 원소 해금)이다.
    /// 규칙은 온라인 중계와 같다(<see cref="SessionXp"/>). 저장 문자열은 기기 사용자 범위 키로 HMAC 서명해
    /// 손으로 고친 파일을 거절하지만, 키가 같은 PC 사용자에게 있으므로 완전한 위조 방지는 아니다.
    /// </summary>
    public sealed class LocalProgression
    {
        private const string Format = "elp1";
        /// <summary>서명 키 길이(바이트)다.</summary>
        public const int KeyLength = 32;
        private readonly GameRules rules;
        private readonly ulong defaultMask;

        public long Xp { get; private set; }
        /// <summary>해금한 원소 비트다. 데이터의 기본 해금 원소는 항상 포함한다.</summary>
        public ulong UnlockedMask { get; private set; }

        public LocalProgression(GameRules rules)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            foreach (int element in rules.ProgressionDefaultUnlocked) defaultMask |= 1UL << element;
            UnlockedMask = defaultMask;
        }

        /// <summary>해금하지 않은 상태에서 쓰는 기본 주력 원소다(데이터 첫 기본 해금 원소).</summary>
        public int DefaultElement => rules.ProgressionDefaultUnlocked[0];

        public bool IsUnlocked(int element) => element >= 0 && element < rules.Elements.Count && (UnlockedMask & (1UL << element)) != 0;

        /// <summary>
        /// 한 판에서 받을 경험치다. 온라인 중계와 같은 규칙으로 최소 시간 미만이면 0이고 판 상한을 넘지 않는다.
        /// </summary>
        public static long SessionXp(GameRules rules, TimeSpan played)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (played <= TimeSpan.Zero) return 0;
            long minutes = (long)Math.Floor(played.TotalMinutes);
            if (minutes < rules.ProgressionMinimumMinutes) return 0;
            long earned = minutes * rules.ProgressionXpPerMinute + rules.ProgressionMatchBonus;
            return Math.Max(0, Math.Min(earned, rules.ProgressionXpPerMatchCap));
        }

        /// <summary>끝난 로컬 판 하나의 경험치를 더하고 준 양을 돌려준다.</summary>
        public long Award(TimeSpan played)
        {
            long grant = SessionXp(rules, played);
            if (grant > 0) Xp = Xp > long.MaxValue - grant ? long.MaxValue : Xp + grant;
            return grant;
        }

        /// <summary>경험치를 써서 시작 원소 하나를 해금한다. 실패하면 온라인과 같은 오류 코드를 돌려준다.</summary>
        public string Unlock(int element)
        {
            if (element < 0 || element >= rules.Elements.Count || !rules.StartingElements.Contains(element)) return "invalidElement";
            if (IsUnlocked(element)) return "alreadyUnlocked";
            if (Xp < rules.ProgressionUnlockCost) return "insufficientXp";
            Xp -= rules.ProgressionUnlockCost;
            UnlockedMask |= 1UL << element;
            return null;
        }

        /// <summary>저장 문자열을 만든다. 형식: elp1.경험치.해금비트.서명(16진수).</summary>
        public string Encode(byte[] key)
        {
            string body = Format + "." + Xp.ToString(CultureInfo.InvariantCulture) + "." + UnlockedMask.ToString(CultureInfo.InvariantCulture);
            return body + "." + ToHex(Sign(key, body));
        }

        /// <summary>
        /// 저장 문자열을 읽는다. 형식이 틀리거나 서명이 맞지 않거나 값이 범위를 벗어나면 null이다.
        /// 데이터에서 기본 해금이 늘어나면 읽을 때 함께 준다.
        /// </summary>
        public static LocalProgression Decode(GameRules rules, string text, byte[] key)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (text == null || text.Length > 256) return null;
            string[] parts = text.Trim().Split('.');
            if (parts.Length != 4 || parts[0] != Format) return null;
            byte[] expected = Sign(key, parts[0] + "." + parts[1] + "." + parts[2]);
            byte[] actual = FromHex(parts[3]);
            if (actual == null || !CryptographicOperations.FixedTimeEquals(expected, actual)) return null;
            if (!long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long xp) ||
                !ulong.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out ulong unlocked)) return null;
            if (rules.Elements.Count < 64 && (unlocked >> rules.Elements.Count) != 0) return null;
            var progression = new LocalProgression(rules) { Xp = xp };
            progression.UnlockedMask = unlocked | progression.defaultMask;
            return progression;
        }

        private static byte[] Sign(byte[] key, string body)
        {
            if (key == null || key.Length != KeyLength) throw new ArgumentException("서명 키 길이가 잘못됐습니다.", nameof(key));
            using var hmac = new HMACSHA256(key);
            return hmac.ComputeHash(Encoding.UTF8.GetBytes(body));
        }

        private static string ToHex(byte[] bytes)
        {
            var builder = new StringBuilder(bytes.Length * 2);
            foreach (byte value in bytes) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return builder.ToString();
        }

        private static byte[] FromHex(string text)
        {
            if (text.Length != 64) return null;
            var bytes = new byte[32];
            for (int index = 0; index < bytes.Length; index++)
                if (!byte.TryParse(text.Substring(index * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out bytes[index])) return null;
            return bytes;
        }
    }
}

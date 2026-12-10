using System;
using System.IO;
using System.Security.Cryptography;
using ElementalLegion.Shared.Data;
using UnityEngine;

namespace ElementalLegion.Client.Bootstrap
{
    /// <summary>
    /// 오프라인(싱글플레이·튜토리얼) 진행을 이 PC 사용자 폴더에 저장한다. 서명 키는 Windows DPAPI로 보호해 PlayerPrefs에 두고,
    /// 서명이 맞지 않는 파일은 버리고 기본 해금으로 되돌린다. 같은 PC 사용자가 키를 꺼내면 위조할 수 있으므로 온라인 진행과는 섞지 않는다.
    /// </summary>
    internal static class LocalProgressionStore
    {
        private const string KeyScope = "local-progression";
        private const string FileName = "local-progression.dat";

        private static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>저장된 로컬 진행을 읽는다. 없거나 손상·위조됐으면 기본 해금 상태를 돌려준다.</summary>
        internal static LocalProgression Load(GameRules rules)
        {
            try
            {
                var file = new FileInfo(FilePath);
                if (!file.Exists) return new LocalProgression(rules);
                if (file.Length > 512) throw new InvalidDataException("로컬 진행 파일이 너무 큽니다.");
                byte[] key = LoadKey(create: false);
                if (key == null) return new LocalProgression(rules);
                try
                {
                    LocalProgression loaded = LocalProgression.Decode(rules, File.ReadAllText(file.FullName), key);
                    if (loaded != null) return loaded;
                    Debug.LogWarning("로컬 진행 서명이 맞지 않아 기본 해금으로 되돌립니다.");
                }
                finally { Array.Clear(key, 0, key.Length); }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is CryptographicException ||
                                          error is PlatformNotSupportedException || error is FormatException)
            {
                Debug.LogWarning("로컬 진행을 읽지 못해 기본 해금으로 시작합니다: " + error.Message);
            }
            return new LocalProgression(rules);
        }

        /// <summary>로컬 진행을 원자적으로 저장한다. 실패하면 false이고 이번 실행 동안은 메모리 값만 쓴다.</summary>
        internal static bool Save(LocalProgression progression)
        {
            string path = FilePath, pending = path + ".tmp";
            try
            {
                byte[] key = LoadKey(create: true);
                try { File.WriteAllText(pending, progression.Encode(key)); }
                finally { Array.Clear(key, 0, key.Length); }
                if (File.Exists(path)) File.Replace(pending, path, null);
                else File.Move(pending, path);
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is CryptographicException ||
                                          error is PlatformNotSupportedException || error is FormatException)
            {
                Debug.LogWarning("로컬 진행을 저장하지 못했습니다: " + error.Message);
                try { File.Delete(pending); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return false;
            }
        }

        private static byte[] LoadKey(bool create)
        {
            byte[] key = LocalAccountKeys.Load(KeyScope);
            if (key != null || !create) return key;
            key = new byte[LocalProgression.KeyLength];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(key);
            LocalAccountKeys.Save(KeyScope, key);
            return key;
        }
    }
}

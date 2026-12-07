using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ElementalLegion.Client.Editor
{
    /// <summary>
    /// Editor가 자동 빌드한 방 서버가 현재 server/·shared/ 소스와 게임 데이터로 만든 것인지 판정한다.
    /// 증분 빌드는 실행 파일 시각을 바꾸지 않을 수 있으므로 시각 비교 대신 성공한 빌드 직후 기록한
    /// 입력 지문과 실행 파일 정보를 비교한다. bin/obj와 Unity .meta는 서버 출력에 영향이 없어 제외한다.
    /// </summary>
    internal static class RoomServerFreshness
    {
        private const string StampVersion = "room-server-stamp-v1";

        /// <summary>방 서버 빌드에 들어가는 폴더(저장소 기준)다. 테스트·봇 프로젝트는 서버 실행 파일에 포함되지 않는다.</summary>
        internal static readonly string[] InputDirectories =
        {
            "server/Server", "server/Shared.Build", "shared/Runtime", "shared/Data"
        };

        /// <summary>
        /// MSBuild·NuGet이 서버 프로젝트에서 위쪽 폴더로 찾아 적용하는 설정 파일이다. 지금 없는 파일도 생기면 감지한다.
        /// Windows 파일 시스템은 대소문자를 구분하지 않으므로 nuget.config도 같은 항목으로 감지된다.
        /// </summary>
        internal static readonly string[] InputFiles =
        {
            "global.json",
            "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "NuGet.config",
            "server/Directory.Build.props", "server/Directory.Build.targets", "server/Directory.Packages.props", "server/NuGet.config"
        };

        /// <summary>
        /// 입력 파일의 상대 경로·크기·수정 시각과 빌드에 쓸 SDK 버전을 정렬해 해시한다.
        /// 파일 추가·삭제·수정과 SDK 교체가 모두 다른 지문이 된다.
        /// </summary>
        internal static string Fingerprint(string repositoryRoot, string sdkVersion)
        {
            var entries = new List<string> { "sdk|" + (sdkVersion ?? "") };
            foreach (string directory in InputDirectories)
            {
                string root = Path.Combine(repositoryRoot, directory);
                if (Directory.Exists(root)) Collect(repositoryRoot, new DirectoryInfo(root), entries);
            }
            foreach (string file in InputFiles)
            {
                var info = new FileInfo(Path.Combine(repositoryRoot, file));
                if (info.Exists) entries.Add(Entry(repositoryRoot, info));
            }
            entries.Sort(StringComparer.Ordinal);
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", entries)));
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>지문이 같고 실행 파일이 기록 후 바뀌지 않았으면 최신이다. 기록이 없거나 손상되면 최신이 아니다.</summary>
        internal static bool IsFresh(string stampPath, string executable, string fingerprint)
        {
            var exe = new FileInfo(executable);
            if (!exe.Exists || !File.Exists(stampPath)) return false;
            string[] lines;
            try { lines = File.ReadAllLines(stampPath); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            return lines.Length == 4 && lines[0] == StampVersion && lines[1] == fingerprint &&
                lines[2] == exe.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
                lines[3] == exe.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 빌드 성공 후 호출한다. fingerprint는 빌드 시작 전에 계산한 값이어야 빌드 중 수정한 소스가 다음 확인에서 다시 빌드된다.
        /// 임시 파일에 쓴 뒤 교체해 중간에 실패해도 손상된 기록이 최신으로 읽히지 않게 한다.
        /// </summary>
        internal static void WriteStamp(string stampPath, string executable, string fingerprint)
        {
            var exe = new FileInfo(executable);
            if (!exe.Exists) throw new FileNotFoundException("빌드한 방 서버 실행 파일이 없습니다.", executable);
            string temporary = stampPath + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(stampPath));
            File.WriteAllLines(temporary, new[]
            {
                StampVersion, fingerprint,
                exe.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
                exe.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)
            });
            if (File.Exists(stampPath)) File.Delete(stampPath);
            File.Move(temporary, stampPath);
        }

        private static void Collect(string repositoryRoot, DirectoryInfo directory, List<string> entries)
        {
            foreach (FileInfo file in directory.EnumerateFiles())
                if (!file.Name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) entries.Add(Entry(repositoryRoot, file));
            foreach (DirectoryInfo child in directory.EnumerateDirectories())
            {
                if (IsBuildOutput(child.Name) || (child.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                Collect(repositoryRoot, child, entries);
            }
        }

        internal static bool IsBuildOutput(string directoryName) =>
            string.Equals(directoryName, "bin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(directoryName, "obj", StringComparison.OrdinalIgnoreCase);

        private static string Entry(string repositoryRoot, FileInfo file)
        {
            string relative = file.FullName.Substring(Path.GetFullPath(repositoryRoot).TrimEnd(Path.DirectorySeparatorChar).Length + 1)
                .Replace('\\', '/');
            return relative + "|" + file.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
                file.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}

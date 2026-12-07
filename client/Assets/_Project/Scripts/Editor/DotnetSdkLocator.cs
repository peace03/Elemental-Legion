using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ElementalLegion.Client.Editor
{
    /// <summary>
    /// 방 서버 자동 빌드에 쓸 .NET SDK를 고른다. global.json(10.0.401, latestPatch)은 저장소 기준으로 유지하고,
    /// 이 PC에 맞는 SDK가 없으면 Start-Server.ps1과 같이 설치된 .NET 10 SDK의 dotnet.dll을 직접 실행한다.
    /// SDK의 dotnet.dll을 직접 실행하면 global.json의 SDK 고정 검사를 거치지 않는다.
    /// </summary>
    internal static class DotnetSdkLocator
    {
        /// <summary>선택한 dotnet 호스트와 SDK다. Fallback이면 global.json 규칙 밖의 설치 SDK다.</summary>
        internal readonly struct Selection
        {
            internal Selection(string host, string sdkDll, string version, bool fallback)
            { Host = host; SdkDll = sdkDll; Version = version; Fallback = fallback; }
            internal string Host { get; }
            internal string SdkDll { get; }
            internal string Version { get; }
            internal bool Fallback { get; }
        }

        /// <summary>
        /// 설치된 SDK 버전 중 하나를 고른다. 먼저 global.json의 latestPatch 규칙(같은 주·부·기능 대역, 고정 패치 이상)에서
        /// 가장 높은 버전을, 없으면 같은 주·부 버전(예: 10.0.x)의 가장 높은 버전을 고른다. 쓸 수 있는 SDK가 없으면 null이다.
        /// </summary>
        internal static (string Version, bool Fallback)? SelectVersion(IEnumerable<string> installed, string pinned)
        {
            if (!TryParse(pinned, out Version wanted)) return null;
            var candidates = new List<Version>();
            foreach (string name in installed)
                if (TryParse(name, out Version version) && version.Major == wanted.Major && version.Minor == wanted.Minor)
                    candidates.Add(version);
            if (candidates.Count == 0) return null;
            Version patch = candidates.Where(version => version.Build / 100 == wanted.Build / 100 && version.Build >= wanted.Build)
                .OrderByDescending(version => version).FirstOrDefault();
            if (patch != null) return (patch.ToString(3), false);
            return (candidates.Max().ToString(3), true);
        }

        /// <summary>이 PC의 dotnet 설치 폴더와 global.json을 읽어 SDK를 고른다. 찾지 못하면 한국어 안내와 함께 실패한다.</summary>
        internal static Selection Locate(string repositoryRoot)
        {
            string pinned = ReadPinnedVersion(Path.Combine(repositoryRoot, "global.json"));
            string host = FindHost() ?? throw new InvalidOperationException(
                ".NET SDK(dotnet)를 찾지 못해 방 서버를 빌드할 수 없습니다. .NET 10 SDK를 설치하세요.");
            string sdkRoot = Path.Combine(Path.GetDirectoryName(host), "sdk");
            string[] installed = Directory.Exists(sdkRoot)
                ? Directory.GetDirectories(sdkRoot).Select(Path.GetFileName)
                    .Where(name => File.Exists(Path.Combine(sdkRoot, name, "dotnet.dll"))).ToArray()
                : Array.Empty<string>();
            var selected = SelectVersion(installed, pinned) ?? throw new InvalidOperationException(
                $".NET {Major(pinned)} SDK가 설치되어 있지 않아 방 서버를 빌드할 수 없습니다. .NET {Major(pinned)} SDK를 설치하세요.");
            return new Selection(host, Path.Combine(sdkRoot, selected.Version, "dotnet.dll"), selected.Version, selected.Fallback);
        }

        internal static string ReadPinnedVersion(string globalJson)
        {
            try
            {
                string version = (string)JObject.Parse(File.ReadAllText(globalJson))["sdk"]?["version"];
                if (TryParse(version, out _)) return version;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is Newtonsoft.Json.JsonException || error is InvalidCastException) { }
            throw new InvalidOperationException("global.json의 .NET SDK 버전을 읽지 못해 방 서버를 빌드할 수 없습니다.");
        }

        private static string FindHost()
        {
            var roots = new List<string>();
            string configured = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            if (!string.IsNullOrEmpty(configured)) roots.Add(configured);
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            roots.AddRange(path.Split(Path.PathSeparator).Where(entry => entry.Length > 0));
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrEmpty(programFiles)) roots.Add(Path.Combine(programFiles, "dotnet"));
            foreach (string root in roots)
            {
                string host;
                try { host = Path.Combine(root.Trim('"'), "dotnet.exe"); }
                catch (ArgumentException) { continue; }
                // Unity가 내장한 .NET 런타임에는 sdk 폴더가 없으므로 SDK가 있는 설치만 받는다.
                if (Path.IsPathRooted(host) && File.Exists(host) && Directory.Exists(Path.Combine(Path.GetDirectoryName(host), "sdk")))
                    return host;
            }
            return null;
        }

        private static bool TryParse(string value, out Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(value) || value.Contains("-")) return false;
            return Version.TryParse(value, out version) && version.Build >= 0 && version.Revision < 0;
        }

        private static string Major(string pinned) => TryParse(pinned, out Version version) ? version.Major + "" : "10";
    }
}

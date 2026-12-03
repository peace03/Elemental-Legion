using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ElementalLegion.Shared.Net;
using UnityEngine;

namespace ElementalLegion.Client.Bootstrap
{
    /// <summary>인터넷 방의 방장이 게임에 포함된 방 서버를 실행하고 승계 후보가 서버 실행 파일을 찾는 데 쓴다.</summary>
    internal static class LanRoomService
    {
        /// <summary>등록을 확인한 뒤 방장이 입장할 때까지 호출자가 프로세스를 관리한다.</summary>
        internal static async Task<HostedLaunch> LaunchHosted(string launchInput, bool useTestRelayBuild, CancellationToken stop)
        {
            var server = await HostedServerProcess.StartAsync(ServerExecutable(useTestRelayBuild), launchInput, false, stop);
            return new HostedLaunch(server, stop);
        }

        /// <summary>입장 취소 시 이번 요청이 시작한 서버만 정리한다.</summary>
        internal sealed class HostedLaunch : IDisposable
        {
            private HostedServerProcess process;
            private readonly CancellationTokenRegistration cancellation;
            internal HostedLaunch(HostedServerProcess process, CancellationToken stop)
            { this.process = process; cancellation = stop.Register(Stop); }
            internal void Detach() { cancellation.Dispose(); Interlocked.Exchange(ref process, null); }
            public void Dispose() { cancellation.Dispose(); Stop(); }
            private void Stop() => Interlocked.Exchange(ref process, null)?.Dispose();
        }

        internal static string ServerExecutable(bool useTestRelayBuild = false)
        {
            string executable = Path.Combine(Application.dataPath, "Server", "ElementalLegion.Server.exe");
#if UNITY_EDITOR
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            if (useTestRelayBuild)
            {
                // 5번 실행기가 방장 서버와 중계의 버전과 게임 데이터를 맞춘다.
                executable = Path.Combine(repo, ".artifacts", "relay-test", "build", "bin", "ElementalLegion.Server", "release", "ElementalLegion.Server.exe");
            }
            else if (!File.Exists(executable))
            {
                string[] candidates =
                {
                    Environment.GetEnvironmentVariable("ELEMENTAL_LEGION_LAN_SERVER"),
                    Path.Combine(repo, "client", "Temp", "ServerRun", "dotnet-artifacts", "bin", "ElementalLegion.Server", "release", "ElementalLegion.Server.exe"),
                    Path.Combine(repo, "server", "Server", "bin", "Release", "net10.0", "ElementalLegion.Server.exe")
                };
                executable = Array.Find(candidates, candidate => !string.IsNullOrEmpty(candidate) && Path.IsPathRooted(candidate) && File.Exists(candidate));
            }
#endif
            return executable;
        }
    }
}

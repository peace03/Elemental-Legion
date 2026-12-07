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
#if UNITY_EDITOR
        /// <summary>
        /// Editor 어셈블리가 등록하는 방 서버 준비 함수다. 인수는 (5번 실행기 중계 사용, 필요 시 빌드 허용, 진행 문구, 취소)이다.
        /// 빌드를 허용하지 않으면 최신 실행 파일이 없을 때 null을 돌려준다. Player 빌드에는 포함하지 않는다.
        /// </summary>
        internal static Func<bool, bool, Action<string>, CancellationToken, Task<string>> EditorServerPreparer;
#endif

        /// <summary>
        /// 방 만들기와 승계 후보가 같은 실행 파일을 쓰도록 이번 접속에서 사용할 방 서버 경로를 정한다.
        /// Player는 동봉한 서버를 그대로 쓰고, Editor는 소스보다 오래된 서버를 먼저 빌드한다.
        /// allowBuild가 false면 빌드하지 않으며 쓸 수 있는 최신 서버가 없을 때 null을 돌려준다.
        /// </summary>
        internal static Task<string> PrepareServer(bool useTestRelayBuild, bool allowBuild, Action<string> progress, CancellationToken stop)
        {
#if UNITY_EDITOR
            if (EditorServerPreparer != null) return EditorServerPreparer(useTestRelayBuild, allowBuild, progress, stop);
            if (allowBuild) throw new InvalidOperationException("Editor 방 서버 준비 도구가 로드되지 않았습니다. 스크립트 컴파일 오류를 확인하세요.");
            return Task.FromResult<string>(null);
#else
            return Task.FromResult(ServerExecutable());
#endif
        }

        /// <summary>등록을 확인한 뒤 방장이 입장할 때까지 호출자가 프로세스를 관리한다.</summary>
        internal static async Task<HostedLaunch> LaunchHosted(string executable, string launchInput, CancellationToken stop)
        {
            var server = await HostedServerProcess.StartAsync(executable, launchInput, false, stop);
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

        /// <summary>Windows Player 빌드 후 처리기가 `<게임>_Data/Server`에 넣은 방 서버 경로다.</summary>
        internal static string ServerExecutable() => Path.Combine(Application.dataPath, "Server", "ElementalLegion.Server.exe");
    }
}

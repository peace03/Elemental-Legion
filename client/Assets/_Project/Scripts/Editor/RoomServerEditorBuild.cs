using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ElementalLegion.Client.Bootstrap;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ElementalLegion.Client.Editor
{
    /// <summary>
    /// Editor의 방 만들기 전에 방 서버 실행 파일을 고르고, 자동 빌드 대상이 소스보다 오래됐으면 Release로 다시 빌드한다.
    /// 선택한 경로 하나를 방장 서버와 승계 예비 서버가 함께 쓰므로 "빌드한 파일과 실행한 파일이 다른" 일이 생기지 않는다.
    /// Editor 어셈블리에만 있으므로 Player 빌드에는 포함되지 않는다.
    /// </summary>
    [InitializeOnLoad]
    internal static class RoomServerEditorBuild
    {
        /// <summary>개발자가 직접 지정한 방 서버. 지정하면 자동 빌드 없이 그대로 쓴다.</summary>
        internal const string OverrideVariable = "ELEMENTAL_LEGION_LAN_SERVER";
        /// <summary>복원을 포함한 첫 빌드 여유다. 넘기면 빌드 프로세스를 종료하고 실패로 안내한다.</summary>
        internal static readonly TimeSpan BuildTimeout = TimeSpan.FromMinutes(5);
        private const int LogTailLines = 60;

        private static readonly SemaphoreSlim BuildGate = new SemaphoreSlim(1, 1);
        private static readonly object ActiveGate = new object();
        private static readonly string RepositoryRootPath;
        private static ActiveBuild activeBuild;
        /// <summary>출력 처리기가 마지막 줄을 받을 때까지 기다리는 최대 시간이다. 손자 프로세스가 파이프를 잡아도 멈추지 않게 한다.</summary>
        private static readonly TimeSpan OutputDrainTimeout = TimeSpan.FromSeconds(10);
        private static bool overrideNoticeShown;

        /// <summary>실행 중인 빌드와 Editor가 직접 중단했는지 여부다. 중단한 빌드는 실패가 아니라 취소로 처리한다.</summary>
        private sealed class ActiveBuild
        {
            internal ActiveBuild(Process process) => Process = process;
            internal Process Process { get; }
            private int stopped;
            internal bool StoppedByEditor => Volatile.Read(ref stopped) == 1;
            internal void MarkStopped() => Interlocked.Exchange(ref stopped, 1);
        }

        /// <summary>방 서버 선택 결과의 출처다.</summary>
        internal enum TargetKind { TestRelay, Override, AutoBuild }

        /// <summary>이번 요청에서 실행할 방 서버와 그 출처다.</summary>
        internal readonly struct Target
        {
            internal Target(TargetKind kind, string executable) { Kind = kind; Executable = executable; }
            internal TargetKind Kind { get; }
            internal string Executable { get; }
        }

        static RoomServerEditorBuild()
        {
            // Application.dataPath는 메인 스레드에서만 읽을 수 있으므로 로드 시점에 저장한다.
            RepositoryRootPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            LanRoomService.EditorServerPreparer = (testRelay, allowBuild, progress, stop) =>
                Prepare(RepositoryRootPath, testRelay, Environment.GetEnvironmentVariable(OverrideVariable), allowBuild, progress, stop);
            AssemblyReloadEvents.beforeAssemblyReload += StopActiveBuild;
            EditorApplication.quitting += StopActiveBuild;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode) StopActiveBuild();
            };
        }

        internal static string ArtifactsPath(string repositoryRoot) => Path.Combine(repositoryRoot, ".artifacts", "editor-room-server");

        internal static string AutoBuildExecutable(string repositoryRoot) =>
            Path.Combine(ArtifactsPath(repositoryRoot), "bin", "ElementalLegion.Server", "release", "ElementalLegion.Server.exe");

        internal static string StampPath(string repositoryRoot) => Path.Combine(ArtifactsPath(repositoryRoot), "editor-room-server.stamp");

        /// <summary>5번 실행기가 중계와 함께 빌드한 방 서버다. 실행 중인 중계가 같은 출력을 쓰므로 자동 빌드하지 않는다.</summary>
        internal static string TestRelayExecutable(string repositoryRoot) =>
            Path.Combine(repositoryRoot, ".artifacts", "relay-test", "build", "bin", "ElementalLegion.Server", "release", "ElementalLegion.Server.exe");

        /// <summary>
        /// 실행할 방 서버를 고른다. 우선순위: 5번 실행기 중계(같은 빌드의 중계와 버전·데이터를 맞춤) →
        /// ELEMENTAL_LEGION_LAN_SERVER(개발자가 명시) → Editor 자동 빌드 출력(.artifacts/editor-room-server).
        /// 예전 후보였던 Assets/Server, client/Temp/ServerRun, server/Server/bin/Release는 최신 여부를 보장하지 못해 쓰지 않는다.
        /// </summary>
        internal static Target Resolve(string repositoryRoot, bool useTestRelayBuild, string overridePath)
        {
            if (useTestRelayBuild) return new Target(TargetKind.TestRelay, TestRelayExecutable(repositoryRoot));
            if (!string.IsNullOrWhiteSpace(overridePath)) return new Target(TargetKind.Override, overridePath.Trim());
            return new Target(TargetKind.AutoBuild, AutoBuildExecutable(repositoryRoot));
        }

        /// <summary>
        /// 이번 요청의 방 서버 경로를 돌려준다. allowBuild가 true(방 만들기)면 쓸 수 없을 때 한국어 안내로 실패하고,
        /// false(승계 후보 준비)면 빌드하지 않고 null을 돌려준다.
        /// </summary>
        internal static async Task<string> Prepare(string repositoryRoot, bool useTestRelayBuild, string overridePath, bool allowBuild,
            Action<string> progress, CancellationToken stop)
        {
            Target target = Resolve(repositoryRoot, useTestRelayBuild, overridePath);
            switch (target.Kind)
            {
                case TargetKind.TestRelay:
                    if (File.Exists(target.Executable)) return target.Executable;
                    if (allowBuild) throw new InvalidOperationException("5번 실행기가 만든 방 서버가 없습니다. Start-Server.cmd의 5번을 다시 실행하세요.");
                    return null;
                case TargetKind.Override:
                    if (IsExecutable(target.Executable))
                    {
                        if (!overrideNoticeShown)
                        {
                            overrideNoticeShown = true;
                            Debug.Log($"{OverrideVariable}로 지정한 방 서버를 자동 빌드 없이 사용합니다: {target.Executable}");
                        }
                        return target.Executable;
                    }
                    if (allowBuild)
                        throw new InvalidOperationException($"{OverrideVariable}가 가리키는 방 서버 실행 파일이 없습니다. 경로를 고치거나 변수를 지우면 자동 빌드를 사용합니다.");
                    return null;
                default:
                    return await EnsureBuilt(repositoryRoot, target.Executable, allowBuild, progress, stop).ConfigureAwait(false);
            }
        }

        private static bool IsExecutable(string path) =>
            Path.IsPathRooted(path) && string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path);

        private static async Task<string> EnsureBuilt(string repositoryRoot, string executable, bool allowBuild, Action<string> progress, CancellationToken stop)
        {
            await BuildGate.WaitAsync(stop).ConfigureAwait(false);
            try
            {
                progress?.Invoke("방 서버가 최신인지 확인하는 중…");
                DotnetSdkLocator.Selection sdk;
                string fingerprint;
                try
                {
                    // 실제로 빌드할 SDK 버전도 지문에 넣어 SDK가 바뀌면 다시 빌드한다.
                    sdk = DotnetSdkLocator.Locate(repositoryRoot);
                    // 빌드 전에 지문을 잡아야 빌드 중 바뀐 소스를 다음 확인에서 다시 빌드한다.
                    fingerprint = await Task.Run(() => RoomServerFreshness.Fingerprint(repositoryRoot, sdk.Version), stop).ConfigureAwait(false);
                }
                catch (Exception error) when (!allowBuild &&
                    (error is InvalidOperationException || error is IOException || error is UnauthorizedAccessException))
                {
                    // 방 찾기 입장은 확인 실패로 막지 않고 승계 후보에서만 빠진다.
                    Debug.Log("Editor 방 서버의 최신 여부를 확인하지 못해 이번 방에서는 승계 후보가 되지 않습니다: " + error.GetType().Name);
                    return null;
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    throw new InvalidOperationException("방 서버 소스를 읽지 못해 최신 여부를 확인할 수 없습니다. 파일 잠금과 권한을 확인하세요.");
                }
                string stamp = StampPath(repositoryRoot);
                if (RoomServerFreshness.IsFresh(stamp, executable, fingerprint)) return executable;
                if (!allowBuild)
                {
                    Debug.Log("Editor 방 서버가 최신이 아니라 이번 방에서는 승계 후보가 되지 않습니다. 방 만들기를 하면 자동으로 빌드합니다.");
                    return null;
                }
                if (sdk.Fallback)
                    Debug.Log($"global.json의 .NET SDK가 이 PC에 없어 설치된 SDK {sdk.Version}로 방 서버를 빌드합니다. global.json은 바꾸지 않습니다.");
                await RunBuild(repositoryRoot, sdk, progress, stop).ConfigureAwait(false);
                if (!File.Exists(executable)) throw new InvalidOperationException("방 서버를 빌드했지만 실행 파일을 찾지 못했습니다.");
                try { RoomServerFreshness.WriteStamp(stamp, executable, fingerprint); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    // 빌드는 성공했으므로 방 만들기는 계속한다. 다음 확인에서 증분 빌드로 기록을 다시 쓴다.
                    Debug.LogWarning("방 서버 빌드 기록을 저장하지 못했습니다: " + error.GetType().Name);
                }
                return executable;
            }
            finally { BuildGate.Release(); }
        }

        private static async Task RunBuild(string repositoryRoot, DotnetSdkLocator.Selection sdk, Action<string> progress, CancellationToken stop)
        {
            var start = new ProcessStartInfo
            {
                FileName = sdk.Host, WorkingDirectory = repositoryRoot,
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (string argument in BuildArguments(repositoryRoot, sdk.SdkDll)) start.ArgumentList.Add(argument);
            PrepareEnvironment(start.Environment);

            var tail = new Queue<string>();
            void Record(string line)
            {
                if (line == null) return;
                lock (tail)
                {
                    if (tail.Count == LogTailLines) tail.Dequeue();
                    tail.Enqueue(line);
                }
            }

            using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            process.Exited += (_, __) => exited.TrySetResult(true);
            process.OutputDataReceived += (_, line) => Record(line.Data);
            process.ErrorDataReceived += (_, line) => Record(line.Data);
            stop.ThrowIfCancellationRequested();
            try { process.Start(); }
            catch (Win32Exception) { throw new InvalidOperationException("dotnet을 실행하지 못해 방 서버를 빌드할 수 없습니다."); }
            var build = new ActiveBuild(process);
            lock (ActiveGate) activeBuild = build;
            try
            {
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                var elapsed = Stopwatch.StartNew();
                while (!exited.Task.IsCompleted)
                {
                    ThrowIfStoppedByEditor(build);
                    progress?.Invoke($"방 서버를 최신 소스로 빌드하는 중… {elapsed.Elapsed.TotalSeconds:0}초 (처음 빌드는 1분 넘게 걸릴 수 있습니다)");
                    if (stop.IsCancellationRequested)
                    {
                        KillTree(process);
                        stop.ThrowIfCancellationRequested();
                    }
                    if (elapsed.Elapsed > BuildTimeout)
                    {
                        KillTree(process);
                        LogTail("방 서버 빌드 시간 초과", tail);
                        throw new InvalidOperationException($"방 서버 빌드가 {BuildTimeout.TotalMinutes:0}분 안에 끝나지 않아 중단했습니다. Console의 빌드 기록을 확인하세요.");
                    }
                    await Task.WhenAny(exited.Task, Task.Delay(500)).ConfigureAwait(false);
                }
                // 비동기 출력 처리기가 마지막 줄까지 받도록 기다린다. 파이프를 물려받은 자식이 남아도 시한 뒤 진행한다.
                Task drained = Task.Run(() => process.WaitForExit());
                if (await Task.WhenAny(drained, Task.Delay(OutputDrainTimeout)).ConfigureAwait(false) != drained)
                    Record("(빌드 출력의 마지막 부분을 기다리지 않고 진행합니다.)");
                ThrowIfStoppedByEditor(build);
                if (process.ExitCode == 0) return;
                LogTail($"방 서버 빌드 실패 (종료 코드 {process.ExitCode})", tail);
                throw new InvalidOperationException(FailureMessage(Snapshot(tail)));
            }
            finally
            {
                lock (ActiveGate) if (activeBuild == build) activeBuild = null;
            }
        }

        /// <summary>Start-Server.ps1과 같은 격리 출력·직렬 빌드 설정이다. 잠금 파일과 다른 패키지는 복원하지 않는다.</summary>
        internal static IReadOnlyList<string> BuildArguments(string repositoryRoot, string sdkDll) => new[]
        {
            sdkDll, "build", Path.Combine(repositoryRoot, "server", "Server", "ElementalLegion.Server.csproj"),
            "-c", "Release", "-p:RestoreLockedMode=true", "-p:UseArtifactsOutput=true", "-p:ArtifactsPath=" + ArtifactsPath(repositoryRoot),
            "-m:1", "-nodeReuse:false", "-p:UseSharedCompilation=false", "-nologo", "-v:minimal"
        };

        /// <summary>Unity 프로세스의 MSBuild 관련 변수가 외부 SDK 빌드를 다른 도구로 돌리지 않게 지운다.</summary>
        internal static void PrepareEnvironment(IDictionary<string, string> environment)
        {
            var removed = new List<string>();
            foreach (string key in environment.Keys)
                if (key.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("DOTNET_MSBUILD_SDK_RESOLVER", StringComparison.OrdinalIgnoreCase))
                    removed.Add(key);
            foreach (string key in removed) environment.Remove(key);
            environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            environment["DOTNET_NOLOGO"] = "1";
            environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";
            // 출력 인코딩과 무관하게 Console 기록을 읽을 수 있도록 영어 메시지를 받는다.
            environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        }

        internal static string FailureMessage(IEnumerable<string> output)
        {
            foreach (string line in output)
                if (line.Contains("MSB3027") || line.Contains("MSB3021") || line.Contains("being used by another process"))
                    return "방 서버 파일이 사용 중이라 다시 빌드하지 못했습니다. 실행 중인 ElementalLegion.Server를 종료한 뒤 다시 시도하세요.";
            return "방 서버 빌드에 실패했습니다. Console의 빌드 기록을 확인하세요.";
        }

        private static string[] Snapshot(Queue<string> tail)
        {
            lock (tail) return tail.ToArray();
        }

        private static void LogTail(string title, Queue<string> tail) =>
            Debug.LogError(title + "\n" + string.Join("\n", Snapshot(tail)));

        /// <summary>Play 종료·스크립트 다시 로드·Editor 종료 때 남은 빌드 프로세스를 정리한다.</summary>
        private static void StopActiveBuild()
        {
            ActiveBuild build;
            lock (ActiveGate) build = activeBuild;
            if (build == null) return;
            build.MarkStopped();
            KillTree(build.Process);
        }

        /// <summary>Editor가 직접 중단한 빌드는 종료 코드와 무관하게 실패 기록 없이 취소로 끝낸다.</summary>
        private static void ThrowIfStoppedByEditor(ActiveBuild build)
        {
            if (build.StoppedByEditor) throw new OperationCanceledException("Play 종료 또는 스크립트 다시 로드로 방 서버 빌드를 중단했습니다.");
        }

        /// <summary>dotnet build가 띄운 컴파일러 자식까지 종료한다.</summary>
        private static void KillTree(Process process)
        {
            try { if (process.HasExited) return; }
            catch (InvalidOperationException) { return; }
            try
            {
                using Process killer = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                    $"/PID {process.Id} /T /F") { UseShellExecute = false, CreateNoWindow = true });
                killer?.WaitForExit(5000);
            }
            catch (Win32Exception) { }
            catch (InvalidOperationException) { }
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { Debug.LogWarning("방 서버 빌드 프로세스를 종료하지 못했습니다."); }
        }
    }
}

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using Newtonsoft.Json.Linq;

namespace ElementalLegion.Shared.Net
{
    /// <summary>게임에 포함된 서버만 실행하고 이번 요청이 만든 자식 프로세스를 정리한다.</summary>
    public sealed class HostedServerProcess : IDisposable
    {
        private const string HostArgument = "--host-room";
        /// <summary>방 서버 자체의 시작 시한(20초)보다 길어야 자식이 보낸 실패를 시간 초과로 덮지 않는다.</summary>
        public const double DefaultStartupSeconds = 30;
        private IChild process;

        private HostedServerProcess(IChild process)
        {
            this.process = process;
            _ = Drain(process);
        }

        public int Id { get { try { return Volatile.Read(ref process)?.Id ?? -1; } catch (InvalidOperationException) { return -1; } } }
        public bool HasExited { get { try { return Volatile.Read(ref process)?.HasExited ?? true; } catch (InvalidOperationException) { return true; } } }

        public static string StandbyInput(Uri serviceOrigin, HostStandbyOffer offer)
        {
            if (serviceOrigin == null || !serviceOrigin.IsAbsoluteUri || serviceOrigin.Scheme != "https" ||
                serviceOrigin.UserInfo.Length != 0 || serviceOrigin.Query.Length != 0 || serviceOrigin.Fragment.Length != 0)
                throw new ArgumentException("보안 중계 주소가 필요합니다.", nameof(serviceOrigin));
            HostMigrationProtocol.WriteStandby(new LiteNetLib.Utils.NetDataWriter(), offer.RoomId, offer.Key, offer.Generation);
            return new JObject
            {
                ["serviceUrl"] = serviceOrigin.GetLeftPart(UriPartial.Authority), ["roomId"] = offer.RoomId,
                ["hostKey"] = offer.Key, ["standby"] = true, ["generation"] = offer.Generation
            }.ToString(Newtonsoft.Json.Formatting.None);
        }

        public static async Task<HostedServerProcess> StartAsync(string executable, string launchInput, bool standby, CancellationToken stop, double timeoutSeconds = DefaultStartupSeconds, string tracePath = null)
        {
            if (string.IsNullOrEmpty(executable) || !Path.IsPathRooted(executable) || !File.Exists(executable))
                throw new ArgumentException("설치된 방 서버 실행 파일이 필요합니다.", nameof(executable));
            if (string.IsNullOrEmpty(launchInput) || launchInput.Length > 1024)
                throw new ArgumentException("방 서버 실행 정보가 잘못됐습니다.", nameof(launchInput));
            if (double.IsNaN(timeoutSeconds) || double.IsInfinity(timeoutSeconds) || timeoutSeconds <= 0)
                throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));
            stop.ThrowIfCancellationRequested();
            IChild launched = StartChild(executable, tracePath);
            bool ready = false;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                Task<string> response = ReadStartup(launched, launchInput);
                _ = response.ContinueWith(task => { _ = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                Task completed = await Task.WhenAny(response, Task.Delay(Timeout.Infinite, timeout.Token)).ConfigureAwait(false);
                stop.ThrowIfCancellationRequested();
                if (completed != response || await response.ConfigureAwait(false) != (standby ? "STANDBY_READY" : "HOST_READY"))
                    throw new InvalidOperationException("방 서버에서 준비 응답을 받지 못했습니다.");
                ready = true;
                return new HostedServerProcess(launched);
            }
            finally { if (!ready) Stop(launched); }
        }

        private static IChild StartChild(string executable, string tracePath)
        {
#if UNITY_STANDALONE_WIN && ENABLE_IL2CPP && !UNITY_EDITOR
            // Windows IL2CPP의 System.Diagnostics.Process.Start는 프로세스 생성 호출을 구현하지 않는다.
            if (!string.IsNullOrEmpty(tracePath))
                throw new ArgumentException("Windows 게임 빌드에서는 방 서버 추적 경로를 지정할 수 없습니다.", nameof(tracePath));
            return WindowsHostedServerChild.Start(executable, HostArgument);
#else
            var start = new ProcessStartInfo
            {
                FileName = executable, WorkingDirectory = Path.GetDirectoryName(executable),
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardInput = true, RedirectStandardOutput = true
            };
            if (string.Equals(Path.GetExtension(executable), ".dll", StringComparison.OrdinalIgnoreCase))
            { start.FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet"; start.ArgumentList.Add(executable); }
            start.ArgumentList.Add(HostArgument);
            if (!string.IsNullOrEmpty(tracePath)) start.Environment["ELEMENTAL_LEGION_LOAD_TRACE"] = Path.GetFullPath(tracePath);
            return new ManagedChild(Process.Start(start) ?? throw new InvalidOperationException("방 서버를 실행하지 못했습니다."));
#endif
        }

        private static async Task<string> ReadStartup(IChild process, string input)
        {
            await process.Input.WriteLineAsync(input).ConfigureAwait(false);
            process.Input.Close();
            return await process.Output.ReadLineAsync().ConfigureAwait(false);
        }

        private async Task Drain(IChild process)
        {
            try
            {
                var buffer = new char[1024];
                while (await process.Output.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false) != 0) { }
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is InvalidOperationException) { }
            finally { Dispose(); }
        }

        private static void Stop(IChild value)
        {
            if (value == null) return;
            try { if (!value.HasExited) value.Kill(); }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { Trace.TraceWarning("이번 요청이 시작한 방 서버를 종료하지 못했습니다."); }
            finally { value.Dispose(); }
        }

        public void Dispose() => Stop(Interlocked.Exchange(ref process, null));

        /// <summary>방 서버 준비 신호를 주고받고 해당 자식만 종료하는 데 필요한 동작이다.</summary>
        internal interface IChild : IDisposable
        {
            int Id { get; }
            bool HasExited { get; }
            StreamWriter Input { get; }
            StreamReader Output { get; }
            void Kill();
        }

#if !UNITY_STANDALONE_WIN || !ENABLE_IL2CPP || UNITY_EDITOR
        /// <summary>Editor와 .NET에서는 기존의 관리 프로세스 API를 사용한다.</summary>
        private sealed class ManagedChild : IChild
        {
            private readonly Process process;

            internal ManagedChild(Process process) => this.process = process;
            public int Id => process.Id;
            public bool HasExited => process.HasExited;
            public StreamWriter Input => process.StandardInput;
            public StreamReader Output => process.StandardOutput;
            public void Kill() => process.Kill();
            public void Dispose()
            {
                try { Input.Dispose(); }
                finally
                {
                    try { Output.Dispose(); }
                    finally { process.Dispose(); }
                }
            }
        }
#endif
    }

    /// <summary>Windows IL2CPP에서 자식 방 서버와 표준 입출력 파이프를 소유한다.</summary>
    internal sealed class WindowsHostedServerChild : HostedServerProcess.IChild
    {
        private const uint HandleFlagInherit = 1;
        private const uint StartfUseStdHandles = 0x100;
        private const uint ExtendedStartupInfoPresent = 0x80000;
        private const uint CreateNoWindow = 0x08000000;
        private const int ProcThreadAttributeHandleList = 0x20002;
        private const uint GenericWrite = 0x40000000;
        private const uint ShareReadWrite = 3;
        private const uint OpenExisting = 3;
        private const uint WaitTimeout = 258;
        private const uint WaitFailed = uint.MaxValue;

        private readonly SafeFileHandle process;
        public int Id { get; }
        public StreamWriter Input { get; }
        public StreamReader Output { get; }
        public bool HasExited
        {
            get
            {
                uint result = WaitForSingleObject(process, 0);
                if (result == WaitFailed) throw LastError();
                return result != WaitTimeout;
            }
        }

        private WindowsHostedServerChild(SafeFileHandle process, int id, SafeFileHandle parentInput, SafeFileHandle parentOutput)
        {
            this.process = process;
            Id = id;
            Input = new StreamWriter(new FileStream(parentInput, FileAccess.Write)) { AutoFlush = true };
            Output = new StreamReader(new FileStream(parentOutput, FileAccess.Read));
        }

        internal static WindowsHostedServerChild Start(string executable, string arguments)
        {
            if (!Path.IsPathFullyQualified(executable) || !File.Exists(executable) ||
                !string.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("설치된 Windows 방 서버 실행 파일이 필요합니다.", nameof(executable));

            var attributes = new SecurityAttributes { Size = (uint)Marshal.SizeOf<SecurityAttributes>(), InheritHandle = 1 };
            using SafeFileHandle childInput = OpenPipe(ref attributes, parentWrites: true, out SafeFileHandle parentInput);
            SafeFileHandle parentOutput = null;
            SafeFileHandle process = null;
            bool transferred = false;
            try
            {
                using SafeFileHandle childOutput = OpenPipe(ref attributes, parentWrites: false, out parentOutput);
                // 표준 오류는 준비 신호를 읽는 표준 출력과 분리한다.
                using var childError = new SafeFileHandle(
                    CreateFileW("NUL", GenericWrite, ShareReadWrite, ref attributes, OpenExisting, 0, IntPtr.Zero), true);
                if (childError.IsInvalid) throw LastError();

                ProcessInformation started = CreateChild(executable, arguments, childInput, childOutput, childError);
                using var thread = new SafeFileHandle(started.Thread, true);
                process = new SafeFileHandle(started.Process, true);
                var child = new WindowsHostedServerChild(process, started.ProcessId, parentInput, parentOutput);
                transferred = true;
                return child;
            }
            finally
            {
                if (!transferred)
                {
                    if (process != null)
                    {
                        try { TerminateProcess(process, 1); }
                        finally { process.Dispose(); }
                    }
                    parentInput.Dispose();
                    parentOutput?.Dispose();
                }
            }
        }

        private static SafeFileHandle OpenPipe(ref SecurityAttributes attributes, bool parentWrites, out SafeFileHandle parent)
        {
            if (!CreatePipe(out IntPtr read, out IntPtr write, ref attributes, 0)) throw LastError();
            parent = new SafeFileHandle(parentWrites ? write : read, true);
            var child = new SafeFileHandle(parentWrites ? read : write, true);
            if (SetHandleInformation(parent, HandleFlagInherit, 0)) return child;
            Win32Exception error = LastError();
            parent.Dispose();
            child.Dispose();
            throw error;
        }

        private static ProcessInformation CreateChild(
            string executable, string arguments, SafeFileHandle input, SafeFileHandle output, SafeFileHandle error)
        {
            var size = IntPtr.Zero;
            // 첫 호출은 속성 목록에 필요한 크기를 돌려준다.
            InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            if (size == IntPtr.Zero) throw LastError();
            IntPtr attributes = Marshal.AllocHGlobal(size);
            IntPtr handles = IntPtr.Zero;
            IntPtr command = IntPtr.Zero;
            bool initialized = false;
            try
            {
                if (!InitializeProcThreadAttributeList(attributes, 1, 0, ref size)) throw LastError();
                initialized = true;
                // 게임이 열어 둔 다른 핸들은 자식 서버로 넘기지 않는다.
                var inherited = new[] { input.DangerousGetHandle(), output.DangerousGetHandle(), error.DangerousGetHandle() };
                int handleBytes = inherited.Length * IntPtr.Size;
                handles = Marshal.AllocHGlobal(handleBytes);
                Marshal.Copy(inherited, 0, handles, inherited.Length);
                if (!UpdateProcThreadAttribute(attributes, 0, new IntPtr(ProcThreadAttributeHandleList),
                        handles, new IntPtr(handleBytes), IntPtr.Zero, IntPtr.Zero))
                    throw LastError();

                var startup = new StartupInfoEx
                {
                    Startup = new StartupInfo
                    {
                        Size = (uint)Marshal.SizeOf<StartupInfoEx>(),
                        Flags = StartfUseStdHandles,
                        Input = inherited[0],
                        Output = inherited[1],
                        Error = inherited[2],
                    },
                    Attributes = attributes,
                };
                // CreateProcessW는 명령줄을 수정할 수 있으므로 쓰기 가능한 버퍼를 넘긴다.
                command = Marshal.StringToHGlobalUni("\"" + executable + "\" " + arguments);
                if (!CreateProcessW(executable, command, IntPtr.Zero, IntPtr.Zero, true,
                        ExtendedStartupInfoPresent | CreateNoWindow, IntPtr.Zero, Path.GetDirectoryName(executable),
                        ref startup, out ProcessInformation process))
                    throw LastError();
                return process;
            }
            finally
            {
                if (initialized) DeleteProcThreadAttributeList(attributes);
                Marshal.FreeHGlobal(handles);
                Marshal.FreeHGlobal(attributes);
                Marshal.FreeHGlobal(command);
                GC.KeepAlive(input);
                GC.KeepAlive(output);
                GC.KeepAlive(error);
            }
        }

        public void Kill()
        {
            if (!TerminateProcess(process, 1))
            {
                Win32Exception error = LastError();
                if (!HasExited) throw error;
            }
        }

        public void Dispose()
        {
            try { Input.Dispose(); }
            finally
            {
                try { Output.Dispose(); }
                finally { process.Dispose(); }
            }
        }

        private static Win32Exception LastError() =>
            new Win32Exception(Marshal.GetLastWin32Error(), "Windows 방 서버 실행 또는 입출력 설정에 실패했습니다.");

        [StructLayout(LayoutKind.Sequential)]
        private struct SecurityAttributes
        {
            internal uint Size;
            internal IntPtr Descriptor;
            internal int InheritHandle;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfo
        {
            internal uint Size;
            internal IntPtr Reserved, Desktop, Title;
            internal uint X, Y, XSize, YSize, XCount, YCount, FillAttribute, Flags;
            internal ushort ShowWindow, ReservedBytes;
            internal IntPtr ReservedData, Input, Output, Error;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfoEx
        {
            internal StartupInfo Startup;
            internal IntPtr Attributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInformation
        {
            internal IntPtr Process, Thread;
            internal int ProcessId, ThreadId;
        }

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreatePipe(out IntPtr read, out IntPtr write, ref SecurityAttributes attributes, uint size);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetHandleInformation(SafeFileHandle handle, uint mask, uint flags);

        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(
            string name, uint access, uint share, ref SecurityAttributes attributes, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, uint flags, ref IntPtr size);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UpdateProcThreadAttribute(
            IntPtr list, uint flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previousValue, IntPtr returnSize);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern void DeleteProcThreadAttributeList(IntPtr list);

        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateProcessW(
            string applicationName, IntPtr commandLine, IntPtr processAttributes, IntPtr threadAttributes,
            [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, IntPtr environment,
            string currentDirectory, ref StartupInfoEx startup, out ProcessInformation process);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern uint WaitForSingleObject(SafeFileHandle process, uint milliseconds);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TerminateProcess(SafeFileHandle process, uint exitCode);
    }
}

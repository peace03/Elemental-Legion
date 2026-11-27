using ElementalLegion.Shared.Net;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>방 서버가 쓰는 Windows 표준 입출력과 프로세스 종료를 검사한다.</summary>
public sealed class WindowsHostedServerChildTests
{
    [Fact]
    public async Task NativeChildCommunicatesOverRedirectedPipesAndStops()
    {
        if (!OperatingSystem.IsWindows()) return;
        string executable = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        const string arguments = "-NoProfile -NonInteractive -Command \"[Console]::WriteLine([Console]::ReadLine()); " +
            "if ($null -eq [Console]::ReadLine()) { [Console]::WriteLine('EOF') }; Start-Sleep -Seconds 60\"";

        using var child = WindowsHostedServerChild.Start(executable, arguments);
        try
        {
            Assert.True(child.Id > 0);
            await child.Input.WriteLineAsync("HOST_READY");
            child.Input.Close();
            Assert.Equal("HOST_READY", await child.Output.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal("EOF", await child.Output.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.False(child.HasExited);
        }
        finally { child.Kill(); }

        Assert.True(SpinWait.SpinUntil(() => child.HasExited, TimeSpan.FromSeconds(5)));
    }
}

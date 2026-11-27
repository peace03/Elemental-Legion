param(
    [Parameter(Mandatory)][string]$DotnetPath,
    [Parameter(Mandatory)][string]$ServerDll
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Import-Module (Join-Path $PSHOME 'Modules/Microsoft.PowerShell.Utility/Microsoft.PowerShell.Utility.psd1')
$repositoryRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $PSScriptRoot 'RelayDiscovery.ps1')
$work = Join-Path $repositoryRoot '.artifacts/relay-test'
$save = Join-Path $repositoryRoot '.server-data/relay-test'
$addressFile = Join-Path $work 'relay-test-url.txt'
$pendingFile = "$addressFile.pending"
$tunnelLog = Join-Path $work 'cloudflared.log'
$tunnelConfig = Join-Path $work 'cloudflared-test.yml'
$version = '2026.10.7'
$checksum = '2493DBC168923BB3E59E5E7716F71DECED92992EEA9ACD6E9D74F84AC7751343'
$cloudflared = Join-Path $work "cloudflared-$version.exe"

function Start-Child([string]$File, [string]$Arguments, [switch]$CaptureOutput) {
    # 실행기와 같은 콘솔을 사용해 콘솔을 닫을 때 자식도 종료 신호를 받는다.
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = $File
    $start.Arguments = $Arguments
    $start.WorkingDirectory = $repositoryRoot
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $CaptureOutput.IsPresent
    return [Diagnostics.Process]::Start($start)
}

function Update-RegisteredPlayerAddress([string]$ArtifactsRoot, [string]$RegistrationFile, [string]$AddressFile) {
    if (!(Test-Path -LiteralPath $RegistrationFile -PathType Leaf)) { return }

    $relativePath = ([string](Get-Content -LiteralPath $RegistrationFile -Raw -Encoding UTF8)).Trim()
    if ($relativePath -notmatch '\A[^/\\:\r\n]+[/\\][^/\\:\r\n]+\.exe\z') {
        throw '등록 파일에 .artifacts 기준으로 빌드 폴더와 게임 실행 파일 이름을 적으세요.'
    }

    $artifacts = Get-Item -LiteralPath $ArtifactsRoot
    $folderName, $playerName = $relativePath -split '[/\\]'
    $build = Get-Item -LiteralPath (Join-Path $artifacts.FullName $folderName)
    if (!$build.PSIsContainer -or $build.Parent.FullName -ne $artifacts.FullName) {
        throw '등록한 빌드 폴더가 .artifacts 바로 아래에 있어야 합니다.'
    }
    $player = Get-Item -LiteralPath (Join-Path $build.FullName $playerName)
    $data = Get-Item -LiteralPath (Join-Path $build.FullName ($player.BaseName + '_Data'))
    $target = Join-Path $data.FullName 'relay-test-url.txt'
    $previous = Get-Item -LiteralPath $target -ErrorAction SilentlyContinue
    if ($player.PSIsContainer -or !$data.PSIsContainer -or
        !(Test-Path -LiteralPath (Join-Path $build.FullName 'UnityPlayer.dll') -PathType Leaf) -or $previous.PSIsContainer) {
        throw '등록한 Windows 게임 빌드의 실행 파일, 데이터 폴더와 UnityPlayer.dll을 확인하세요.'
    }
    foreach ($item in @($artifacts, $build, $data, $previous)) {
        if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw '등록한 빌드의 주소 경로에 링크나 연결 지점을 사용할 수 없습니다.'
        }
    }

    # 플레이어가 읽는 동안 새 주소가 일부만 저장되는 일이 없도록 같은 폴더에서 교체한다.
    $staged = Join-Path $data.FullName ('.relay-test-' + [Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [IO.File]::Copy($AddressFile, $staged)
        Add-Type -AssemblyName Microsoft.VisualBasic
        [Microsoft.VisualBasic.FileIO.FileSystem]::MoveFile($staged, $target, $true)
    } finally {
        [IO.File]::Delete($staged)
    }
    Write-Host '등록한 게임 빌드의 중계 주소를 갱신했습니다.'
}

New-Item -ItemType Directory -Force -Path $work | Out-Null
try { $sessionLock = [IO.File]::Open((Join-Path $work 'relay.lock'), 'OpenOrCreate', 'ReadWrite', 'None') }
catch [IO.IOException] { throw '인터넷 친구 테스트가 이미 실행 중입니다. 먼저 실행 중인 창을 확인하세요.' }
$relay = $null
$tunnel = $null
$download = "$cloudflared.download"
$previousTls = [Net.ServicePointManager]::SecurityProtocol
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Remove-Item -LiteralPath $addressFile, $pendingFile, $tunnelLog -ErrorAction SilentlyContinue
    if (!(Test-Path -LiteralPath $cloudflared -PathType Leaf) -or (Get-FileHash -LiteralPath $cloudflared).Hash -ne $checksum) {
        Write-Host '공식 Cloudflare 터널 도구를 받습니다.'
        $release = "https://github.com/cloudflare/cloudflared/releases/download/$version/cloudflared-windows-amd64.exe"
        Invoke-WebRequest -UseBasicParsing -Uri $release -OutFile $download -TimeoutSec 90
        if ((Get-FileHash -LiteralPath $download).Hash -ne $checksum) { throw 'Cloudflare 도구의 SHA-256 검증에 실패했습니다.' }
        Move-Item -LiteralPath $download -Destination $cloudflared -Force
    }

    Write-Host '로컬 중계 서버를 시작합니다.'
    $relay = Start-Child $DotnetPath ('"{0}" --online --relay-test --save-dir "{1}"' -f $ServerDll, $save) -CaptureOutput
    $wait = [Diagnostics.Stopwatch]::StartNew()
    $origin = $null
    while ($wait.Elapsed.TotalSeconds -lt 15) {
        $line = $relay.StandardOutput.ReadLineAsync()
        while (!$line.Wait(200) -and $wait.Elapsed.TotalSeconds -lt 15) { }
        if (!$line.IsCompleted -or $null -eq $line.Result) { break }
        if ($line.Result -cmatch '^RELAY_ORIGIN=(http://127\.0\.0\.1:[1-9][0-9]{0,4})$') {
            $origin = $Matches[1]
            break
        }
    }
    if (!$origin) { throw '로컬 중계 서버가 준비되지 않았습니다.' }
    $null = $relay.StandardOutput.BaseStream.CopyToAsync([IO.Stream]::Null)

    Write-Host '임시 인터넷 주소를 준비합니다.'
    # 사용자의 기존 Cloudflare 설정 대신 이 테스트의 로컬 중계만 공개한다.
    Set-Content -LiteralPath $tunnelConfig -Value '{}' -Encoding Ascii
    $tunnel = Start-Child $cloudflared ('tunnel --config "{0}" --no-autoupdate --loglevel info --logfile "{1}" --url {2}' -f $tunnelConfig, $tunnelLog, $origin)
    $wait.Restart()
    $url = $null
    $available = $false
    while ($wait.Elapsed.TotalSeconds -lt 60 -and !$tunnel.HasExited -and !$relay.HasExited) {
        if (!$url -and (Test-Path -LiteralPath $tunnelLog -PathType Leaf)) {
            if ((Get-Content -LiteralPath $tunnelLog -Raw -Encoding UTF8) -cmatch 'https://[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com(?=\s|["|])') {
                $url = $Matches[0]
            }
        }
        if ($url) {
            try {
                $response = Invoke-WebRequest -UseBasicParsing -Uri "$url/rooms" -MaximumRedirection 0 -TimeoutSec 5
                $available = $response.StatusCode -eq 200 -and ($response.Content | ConvertFrom-Json).rooms -is [array]
            } catch { $available = $false }
            if ($available) { break }
        }
        Start-Sleep -Seconds 1
    }
    if (!$available -or $tunnel.HasExited -or $relay.HasExited) {
        throw "공개 주소에서 방 목록을 확인하지 못했습니다. 터널 로그를 확인하세요. $tunnelLog"
    }

    Set-Content -LiteralPath $pendingFile -Value $url -Encoding Ascii
    Move-Item -LiteralPath $pendingFile -Destination $addressFile
    $published = $false
    $publishFailed = $false
    try {
        $published = Publish-RelayDiscoveryAddress -RelayDirectory $work -RelayAddress $url
    } catch {
        $publishFailed = $true
        Write-Warning $_.Exception.Message
    }
    try {
        Update-RegisteredPlayerAddress -ArtifactsRoot (Split-Path $work -Parent) `
            -RegistrationFile (Join-Path $work 'player-path.txt') -AddressFile $addressFile
    } catch {
        Write-Warning "등록한 게임 빌드의 주소를 갱신하지 못했습니다. $($_.Exception.Message)"
    }
    if ($publishFailed) {
        Write-Host '중계기가 실행 중입니다. 친구에게 새 주소를 알리려면 위 오류를 해결한 뒤 5번을 다시 실행하세요.'
    } else {
        if ($published) { Write-Host '친구가 받을 중계 주소를 갱신했습니다.' }
        Write-Host "인터넷 친구 테스트 준비 완료: $url"
    }
    Write-Host '플레이하는 동안 이 창을 켜 두세요. 중계기를 종료하려면 Enter를 누르세요.'
    if (!$published -and !$publishFailed) { Write-Host "테스트 빌드에 복사할 주소 파일: $addressFile" }
    while (!$relay.HasExited -and !$tunnel.HasExited) {
        if (![Console]::IsInputRedirected -and [Console]::KeyAvailable -and [Console]::ReadKey($true).Key -eq [ConsoleKey]::Enter) {
            return
        }
        Start-Sleep -Milliseconds 500
    }
    throw "중계 서버 또는 터널이 종료됐습니다. $tunnelLog"
}
finally {
    foreach ($child in @($tunnel, $relay)) {
        if ($null -eq $child) { continue }
        try { if (!$child.HasExited) { $child.Kill(); $null = $child.WaitForExit(3000) } }
        catch [InvalidOperationException] { }
        finally { $child.Dispose() }
    }
    Remove-Item -LiteralPath $addressFile, $pendingFile, $download -ErrorAction SilentlyContinue
    $sessionLock.Dispose()
    [Net.ServicePointManager]::SecurityProtocol = $previousTls
}

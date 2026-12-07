# Cloudflare 상시 중계 주소를 확인해 Unity 편집기와 Windows 빌드가 읽는 파일에 저장한다.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

function Stop-Setup([string]$Reason) {
    Write-Host "실패: $Reason"
    Write-Host '주소를 저장하지 않았습니다.'
    exit 1
}

try {
    $repositoryRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent

    Write-Host 'Cloudflare 대시보드(Workers & Pages)에서 복사한 주소를 붙여넣으세요.'
    Write-Host '예: https://elemental-legion-online-v<번호>.<계정>.workers.dev'
    $entered = Read-Host '주소'
    $address = ([string]$entered).Trim().TrimEnd('/').ToLowerInvariant()

    # 거부한 입력에는 비밀값이 섞였을 수 있어 화면에 다시 출력하지 않는다.
    if (!$address.StartsWith('https://', [StringComparison]::Ordinal)) { Stop-Setup 'https:// 로 시작하는 주소만 사용할 수 있습니다.' }
    $rest = $address.Substring(8)
    if ($rest.Contains('#')) { Stop-Setup '프래그먼트(#)가 없는 주소를 넣으세요.' }
    if ($rest.Contains('?')) { Stop-Setup '쿼리(?)가 없는 주소를 넣으세요.' }
    if ($rest.Contains('@')) { Stop-Setup '사용자 정보(@)가 없는 주소를 넣으세요.' }
    if ($rest.Contains('/')) { Stop-Setup '경로가 없는 루트 주소를 넣으세요.' }
    # RelayDiscovery.cs의 CloudRelayAddress·MaxAddressBytes와 같은 조건이다. 어긋나면 편집기가 예외를 던진다.
    $pattern = '\Ahttps://elemental-legion-online(?:-v[1-9][0-9]{0,4})?\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.workers\.dev\z'
    if ($address -cnotmatch $pattern -or [Text.Encoding]::UTF8.GetByteCount($address) -gt 128) {
        Stop-Setup 'https://elemental-legion-online(-v번호).<계정>.workers.dev 형식(128바이트 이하)이 아닙니다.'
    }

    Write-Host '방 목록 응답을 확인합니다...'
    try {
        $response = Invoke-WebRequest -UseBasicParsing -Uri "$address/rooms" -UserAgent 'ElementalLegion-CloudRelaySetup/1.0' `
            -MaximumRedirection 0 -TimeoutSec 8
        $available = $response.StatusCode -eq 200 -and ($response.Content | ConvertFrom-Json).rooms -is [array]
        $detail = "HTTP $($response.StatusCode) 응답에 rooms 배열이 없습니다."
    } catch {
        $available = $false
        $detail = $_.Exception.Message
    }
    if (!$available) { Stop-Setup "$address/rooms 에서 방 목록을 받지 못했습니다. 주소·인터넷 연결·Worker 배포 상태를 확인하세요. ($detail)" }

    $source = [IO.File]::ReadAllText((Join-Path $repositoryRoot 'shared/Runtime/Net/Protocol.cs'))
    $version = [regex]::Match($source, 'public\s+const\s+ushort\s+Version\s*=\s*([0-9]+)\s*;')
    if (!$version.Success) { Stop-Setup 'shared/Runtime/Net/Protocol.cs에서 통신 버전을 읽지 못했습니다.' }
    $current = $version.Groups[1].Value

    if (!$address.Contains("-v$current.")) {
        Write-Host ''
        Write-Host "경고: 현재 통신 버전은 v$current 인데 주소에 -v$current 가 없습니다."
        Write-Host '- 중계기의 통신 버전이 다르면 게임 접속이 거부될 수 있습니다.'
        Write-Host '- dotnet test의 ProtocolTests.EditorCloudRelayMatchesProtocolVersion 검사가 실패합니다.'
        Write-Host '- client\Tools\CloudRelayWorker\Deploy-CloudRelay.ps1 로 재배포하면 현재 버전 주소가 저장됩니다.'
        if ((Read-Host '그래도 저장할까요? (y/N)') -ne 'y') { Stop-Setup '버전이 다른 주소의 저장을 취소했습니다.' }
    }

    $directory = Join-Path $repositoryRoot '.artifacts/cloud-relay'
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    $config = Join-Path $directory 'cloud-relay-url.txt'
    $pending = Join-Path $directory ('cloud-relay-' + [Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        # 임시 파일을 완성한 뒤 한 번에 교체해, 중간에 끊겨도 기존 주소가 남게 한다.
        [IO.File]::WriteAllText($pending, $address, (New-Object Text.UTF8Encoding($false)))
        if ([IO.File]::Exists($config)) { [IO.File]::Replace($pending, $config, [NullString]::Value) }
        else { [IO.File]::Move($pending, $config) }
    } finally {
        [IO.File]::Delete($pending)
    }
    Write-Host "성공: 주소를 저장했습니다. $config"
    exit 0
} catch {
    Stop-Setup $_.Exception.Message
}

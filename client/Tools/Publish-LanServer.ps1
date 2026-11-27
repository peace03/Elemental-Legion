param([Parameter(Mandatory)][string]$PlayerPath)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'RelayDiscovery.ps1')
$player = Get-Item -LiteralPath $PlayerPath
if ($player.PSIsContainer -or $player.Extension -ne '.exe') {
    throw 'Unity Windows Player 실행 파일을 지정하세요.'
}
$playerData = Join-Path $player.DirectoryName ($player.BaseName + '_Data')
if (!(Test-Path -LiteralPath $playerData -PathType Container)) {
    throw '실행 파일에 해당하는 Unity Player 데이터 폴더가 없습니다.'
}
$repositoryRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$project = Join-Path $repositoryRoot 'server/Server/ElementalLegion.Server.csproj'
$artifacts = Join-Path $repositoryRoot '.artifacts/room-server-publish'
$serverOutput = Join-Path $playerData 'Server'
New-Item -ItemType Directory -Force -Path (Join-Path $artifacts 'lock') | Out-Null
dotnet publish $project -c Release -r win-x64 --self-contained true --artifacts-path $artifacts -o $serverOutput -p:RoomServerPublish=true -m:1 -nodeReuse:false
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath (Join-Path $serverOutput 'ElementalLegion.Server.exe') -PathType Leaf)) {
    throw '방 서버 게시 실패'
}
Write-Host "자동 승계를 지원하는 방 서버 포함: $serverOutput"

$relayDirectory = Join-Path $repositoryRoot '.artifacts/relay-test'
$playerDiscoveryUrl = Join-Path $playerData 'relay-discovery-url.txt'
$playerRelayAddress = Join-Path $playerData 'relay-test-url.txt'
$cloudRelayFile = Join-Path $repositoryRoot '.artifacts/cloud-relay/cloud-relay-url.txt'
$playerCloudRelayFile = Join-Path $playerData 'cloud-relay-url.txt'
if (Test-Path -LiteralPath $cloudRelayFile) {
    $file = Get-Item -LiteralPath $cloudRelayFile
    if ($file.PSIsContainer -or $file.Length -gt 128) { throw 'Cloudflare 중계 주소 설정 파일이 올바르지 않습니다.' }
    $cloudUrl = ([string](Get-Content -LiteralPath $cloudRelayFile -Raw -Encoding UTF8)).Trim()
    if ($cloudUrl -cnotmatch '\Ahttps://elemental-legion-online(?:-v[1-9][0-9]{0,4})?\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.workers\.dev\z') {
        throw 'Cloudflare 중계 주소 설정이 올바르지 않습니다.'
    }
    Set-Content -LiteralPath $playerCloudRelayFile -Value $cloudUrl -Encoding Ascii
    foreach ($obsolete in @($playerDiscoveryUrl, $playerRelayAddress)) {
        if (Test-Path -LiteralPath $obsolete -PathType Leaf) { Remove-Item -LiteralPath $obsolete }
    }
    Write-Host 'Cloudflare 중계 주소를 빌드에 포함했습니다.'
    return
}
if (Test-Path -LiteralPath $playerCloudRelayFile -PathType Leaf) {
    Remove-Item -LiteralPath $playerCloudRelayFile
}
$discoveryUrl = Get-RelayDiscoveryUrl -RelayDirectory $relayDirectory
if ($discoveryUrl) {
    Set-Content -LiteralPath $playerDiscoveryUrl -Value $discoveryUrl -Encoding Ascii
    if (Test-Path -LiteralPath $playerRelayAddress -PathType Leaf) { Remove-Item -LiteralPath $playerRelayAddress }
    Write-Host '친구가 자동으로 확인할 중계 안내 주소를 빌드에 포함했습니다.'
    return
}
if (Test-Path -LiteralPath $playerDiscoveryUrl -PathType Leaf) {
    Remove-Item -LiteralPath $playerDiscoveryUrl
}
$relayAddress = Join-Path $relayDirectory 'relay-test-url.txt'
$address = Get-Item -LiteralPath $relayAddress -ErrorAction SilentlyContinue
if ($address -and !$address.PSIsContainer -and $address.Length -le 128) {
    try {
        $stopped = [IO.File]::Open((Join-Path $relayDirectory 'relay.lock'), 'Open', 'Read', 'ReadWrite')
        $stopped.Dispose()
    } catch [IO.IOException] {
        # 실행기가 잠금을 잡고 있을 때만 주소를 복사한다.
        if (($_.Exception.GetBaseException().HResult -band 0xffff) -eq 32) {
            $url = ([string](Get-Content -LiteralPath $relayAddress -Raw -ErrorAction SilentlyContinue)).Trim()
            if ($url -cmatch '\Ahttps://[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com\z') {
                Set-Content -LiteralPath $playerRelayAddress -Value $url -Encoding Ascii
                Write-Host '인터넷 친구 테스트 주소를 빌드에 포함했습니다.'
                exit 0
            }
        }
    }
}
if (Test-Path -LiteralPath $playerRelayAddress -PathType Leaf) { Remove-Item -LiteralPath $playerRelayAddress }

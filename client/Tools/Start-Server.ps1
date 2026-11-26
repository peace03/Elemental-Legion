[CmdletBinding(PositionalBinding=$false)]
param(
    [switch]$InternetTest,
    [switch]$MapTest
)
$ErrorActionPreference='Stop'
# MapTest.unity의 MapTestPlay.localPreviewPort와 일치해야 한다.
$mapTestPort=27946
if($InternetTest -and $MapTest) {throw '인터넷 친구 테스트와 MapTest 중 하나만 지정하세요.'}
if(!$InternetTest -and !$MapTest) {
    Write-Host '[5] 인터넷 친구 테스트 (자동 서버 승계)'
    Write-Host "[10] Unity MapTest 미리보기 서버 (UDP $mapTestPort)"
    Write-Host '[0] 종료'
    while(!$InternetTest -and !$MapTest) {
        $choice=Read-Host '실행할 서버 번호'
        if($null -eq $choice){exit 0}
        switch($choice) {
            '5' {$InternetTest=$true}
            '10' {$MapTest=$true}
            '0' {exit 0}
            default {Write-Host '5, 10, 0 중 하나를 입력하세요.'}
        }
    }
}
$clientRoot=Split-Path $PSScriptRoot -Parent
$repositoryRoot=Split-Path $clientRoot -Parent
$dotnetPath=(Get-Command dotnet -ErrorAction Stop).Source
$sdkRoot=Join-Path (Split-Path $dotnetPath -Parent) 'sdk'
$pinned=(Get-Content (Join-Path $repositoryRoot 'global.json') -Raw | ConvertFrom-Json).sdk.version
$selected=Join-Path $sdkRoot "$pinned/dotnet.dll"
if(-not(Test-Path -LiteralPath $selected)) {
    $available=Get-ChildItem -LiteralPath $sdkRoot -Directory | Where-Object {$_.Name -match '^10\.0\.\d+$'} | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
    if(-not $available){throw '.NET 10 SDK가 필요합니다.'}
    $selected=Join-Path $available.FullName 'dotnet.dll'
    Write-Host "고정 SDK $pinned 없음: 설치된 SDK $($available.Name)를 직접 사용합니다. global.json은 유지합니다."
}
$project=Join-Path $repositoryRoot 'server/Server/ElementalLegion.Server.csproj'
$artifacts=if($InternetTest) {
    Join-Path $repositoryRoot '.artifacts/relay-test/build'
} else {
    Join-Path $clientRoot 'Temp/ServerRun/maptest-dotnet-artifacts'
}
$buildSettings=@('-p:UseArtifactsOutput=true',"-p:ArtifactsPath=$artifacts",'-m:1','-nodeReuse:false','-p:UseSharedCompilation=false')
Write-Host '최신 소스를 복원·Release 빌드합니다.'
& $dotnetPath $selected restore $project --locked-mode @buildSettings
if($LASTEXITCODE -ne 0){throw '서버 패키지 복원 실패'}
& $dotnetPath $selected build $project --no-restore -c Release @buildSettings
if($LASTEXITCODE -ne 0){throw '서버 빌드 실패'}
$serverDll=Join-Path $artifacts 'bin/ElementalLegion.Server/release/ElementalLegion.Server.dll'
if($InternetTest) {
    & (Join-Path $PSScriptRoot 'Start-InternetTest.ps1') -DotnetPath $dotnetPath -ServerDll $serverDll
    exit 0
}
Write-Host '서버 배너의 프로토콜 번호를 확인하세요. 최신 서버와 클라이언트를 함께 사용합니다.'
Write-Host "Unity MapTest 접속 주소: 127.0.0.1:$mapTestPort"
$serverArgs=@('--listen','--scenario','m3-demo','--port',"$mapTestPort",'--report-network','--report-gameplay')
& $dotnetPath $serverDll @serverArgs
exit $LASTEXITCODE

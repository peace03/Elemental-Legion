param(
    [string]$WranglerPath,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path
$profile = & node (Join-Path $PSScriptRoot 'profile.mjs')
if ($LASTEXITCODE -ne 0) { throw '중계 프로토콜 설정을 읽지 못했습니다.' }

$settings = $profile | ConvertFrom-Json
$workerName = 'elemental-legion-online-v{0}' -f $settings.PROTOCOL_VERSION
$arguments = @('deploy', '--config', (Join-Path $PSScriptRoot 'wrangler.toml'), '--name', $workerName)
foreach ($setting in $settings.PSObject.Properties) {
    $value = [Convert]::ToString($setting.Value, [Globalization.CultureInfo]::InvariantCulture)
    $arguments += @('--var', ('{0}:{1}' -f $setting.Name, $value))
}
if ($DryRun) { $arguments += '--dry-run' }

if (!$WranglerPath) {
    $available = Join-Path $repositoryRoot '.artifacts/relay-worker-cli/node_modules/wrangler/bin/wrangler.js'
    if (Test-Path -LiteralPath $available -PathType Leaf) { $WranglerPath = $available }
}
$previousMetrics = $env:WRANGLER_SEND_METRICS
try {
    $env:WRANGLER_SEND_METRICS = 'false'
    if ($WranglerPath) {
        $lines = & node $WranglerPath @arguments
    } else {
        $lines = & npx.cmd --yes wrangler@4.168.0 @arguments
    }
    $result = $LASTEXITCODE
    $lines | Write-Output
    if ($result -ne 0) { throw 'Cloudflare 중계기 배포가 실패했습니다.' }
} finally {
    $env:WRANGLER_SEND_METRICS = $previousMetrics
}
if ($DryRun) { return }

$deployment = [regex]::Match(($lines -join "`n"),
    ('(?m)^\s*(https://{0}\.[a-z0-9](?:[a-z0-9-]{{0,61}}[a-z0-9])?\.workers\.dev)\s*$' -f [regex]::Escape($workerName)))
if (!$deployment.Success) { throw 'Cloudflare가 배포 주소를 반환하지 않았습니다.' }
$address = $deployment.Groups[1].Value
$available = $false
for ($attempt = 0; $attempt -lt 5; $attempt++) {
    try {
        $response = Invoke-WebRequest -UseBasicParsing -Uri "${address}/rooms" -UserAgent 'ElementalLegion-CloudRelayDeploy/1.0' `
            -MaximumRedirection 0 -TimeoutSec 8
        $available = $response.StatusCode -eq 200 -and ($response.Content | ConvertFrom-Json).rooms -is [array]
    } catch {
        $available = $false
    }
    if ($available) { break }
    if ($attempt -lt 4) { Start-Sleep -Seconds 2 }
}
if (!$available) { throw '배포한 중계기가 공개 방 목록을 반환하지 않았습니다.' }

# 공개 방 목록이 응답하는 주소만 새 게임 빌드에 기록한다.
$directory = Join-Path $repositoryRoot '.artifacts/cloud-relay'
New-Item -ItemType Directory -Force -Path $directory | Out-Null
$config = Join-Path $directory 'cloud-relay-url.txt'
$pending = Join-Path $directory ('cloud-relay-' + [Guid]::NewGuid().ToString('N') + '.tmp')
try {
    [System.IO.File]::WriteAllText($pending, $address, [System.Text.Encoding]::ASCII)
    Add-Type -AssemblyName Microsoft.VisualBasic
    [Microsoft.VisualBasic.FileIO.FileSystem]::MoveFile($pending, $config, $true)
} finally {
    [System.IO.File]::Delete($pending)
}
Write-Output 'Windows 빌드에 포함할 Cloudflare 중계 주소를 저장했습니다.'

function Get-RelayDiscoveryUrl([string]$RelayDirectory) {
    $path = Join-Path $RelayDirectory 'relay-discovery-url.txt'
    if (!(Test-Path -LiteralPath $path)) { return }
    $file = Get-Item -LiteralPath $path
    if ($file.PSIsContainer -or $file.Length -gt 160) { throw '중계 주소 안내 설정 파일이 올바르지 않습니다.' }
    $url = ([string](Get-Content -LiteralPath $path -Raw -Encoding UTF8)).Trim()
    if ($url -cnotmatch '\Ahttps://elemental-legion-relay\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.workers\.dev/relay\z') {
        throw '중계 주소 안내 서비스의 고정 주소를 확인하세요.'
    }
    return $url
}

function Publish-RelayDiscoveryAddress([string]$RelayDirectory, [string]$RelayAddress) {
    $url = Get-RelayDiscoveryUrl -RelayDirectory $RelayDirectory
    if (!$url) { return $false }
    if ($RelayAddress -cnotmatch '\Ahttps://[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com\z') {
        throw '안내 서비스에 등록할 임시 중계 주소가 올바르지 않습니다.'
    }

    $path = Join-Path $RelayDirectory 'relay-discovery-token.txt'
    $file = Get-Item -LiteralPath $path -ErrorAction SilentlyContinue
    if (!$file -or $file.PSIsContainer -or $file.Length -gt 80) { throw '중계 주소를 등록할 비공개 키 파일을 확인하세요.' }
    $token = ([string](Get-Content -LiteralPath $path -Raw -Encoding UTF8)).Trim()
    if ($token -cnotmatch '\A[0-9a-f]{64}\z') { throw '중계 주소를 등록할 비공개 키의 형식이 올바르지 않습니다.' }

    $headers = @{ Authorization = "Bearer $token" }
    for ($attempt = 0; $attempt -lt 3; $attempt++) {
        $status = $null
        try {
            $response = Invoke-WebRequest -UseBasicParsing -Uri $url -Method Put -Headers $headers -Body $RelayAddress `
                -ContentType 'text/plain; charset=utf-8' -UserAgent 'ElementalLegion-RelayLauncher/1.0' `
                -MaximumRedirection 0 -TimeoutSec 5 -ErrorAction Stop
            $status = [int]$response.StatusCode
        } catch {
            if ($_.Exception.Response) { $status = [int]$_.Exception.Response.StatusCode }
        }
        if ($status -eq 204) { return $true }
        # 연결 장애나 일시적인 응답은 재시도하고, 설정이 필요한 오류는 바로 알린다.
        if ($status -and $status -notin @(408, 429) -and ($status -lt 500 -or $status -gt 599)) { break }
        if ($attempt -lt 2) { Start-Sleep -Seconds 1 }
    }
    if ($status) { throw "중계 주소 안내 서비스가 등록 요청을 처리하지 못했습니다(HTTP $status)." }
    throw '중계 주소 안내 서비스에 연결하지 못했습니다.'
}

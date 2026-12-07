# Elemental-Legion
PvP 약탈형 거점 전략 + 액션 RTS (원소 진영 선택, 직접 조작)

관측소 UI는 타이틀, 방 찾기, 대기실, 전장, 설정, 현황을 연결한다. 현재 프로토콜은 **v35**이다. [프로토콜](Docs/protocol.md)

## 서버 실행 — 더블클릭

저장소 루트의 **[Start-Server.cmd](Start-Server.cmd)를 더블클릭**한다. 저장소 위치나 설치된 .NET 10 SDK 경로를 명령에 직접 적을 필요가 없다. .NET 10 SDK는 설치되어 있어야 한다.

- **5번 인터넷 친구 테스트**는 방 목록 중계와 임시 접속 주소를 준비한다. 명령줄에서는 `./Start-Server.cmd -InternetTest`를 실행한다. [친구 테스트 절차](#다른-집-친구와-테스트)
- **10번 Unity MapTest 미리보기 서버**는 `127.0.0.1:27946`에서 M3 데모를 실행한다. 명령줄에서는 `./Start-Server.cmd -MapTest`를 실행한다.
- **0번 종료**는 실행 메뉴를 닫는다.

런처는 최신 소스를 Release로 빌드한다. 고정 SDK가 없으면 설치된 .NET 10 SDK를 직접 호출한다. 5번은 `.artifacts/relay-test/build`, 10번은 `client/Temp/ServerRun/maptest-dotnet-artifacts`에 빌드한다. 다시 실행하기 전에 기존 인터넷 친구 테스트는 **Enter**, MapTest 서버는 **Ctrl+C**로 종료한다.

Unity에서 `Assets/_Project/Scenes/Bootstrap.unity`를 열고 Play를 누른 뒤 **시작하기**를 누르면 인터넷 방 목록이 열린다. 일반 서버와 각 데모를 로컬에서 실행하는 명령은 [빌드와 실행](#빌드와-실행)에 있다.

오른쪽 **양성 목록**에서 원소를 누른다. 양성 중에 원소를 더 누르면 핵과 인구 여유 내에서 누른 순서대로 예약된다. 대기열에서 해당 원소의 **취소**를 누르면 핵과 인구 슬롯을 돌려받는다. 기본 **G** 또는 **집결** 버튼으로 본진 수비대를 출발시킨다. 버튼 아래에 집결 중인 수와 본진 대기 수가 표시된다. 집결 도중에도 같은 버튼이나 키로 새 수비대를 출발시킬 수 있다.

일반 서버의 개편 시험은 1레벨·12기(야전 1번 8기·수비대 4기)·0핵에서 중립과 맵 핵을 탐색한다. 신규 참가자의 시작 위치는 서버가 안전거리를 확인해 배정한다. 같은 계정으로 재접속하면 저장된 군단으로 돌아온다. 시설이나 건설 목록에 커서를 올리면 시설의 역할을 확인할 수 있다. 건설 메뉴에서 시설을 선택하면 바로 배치 모드에 들어간다. 본진 주변을 좌클릭해 설치 위치를 확정하며, 타워의 원소는 확정하기 전에 바꿀 수 있다. 우클릭 또는 ESC로 배치 모드를 취소한다. 착공 후 남은 시간이 표시되고 완공되면 시설이 작동한다. `m3-demo`는 사전 양성소와 양성 비용을 제공한다. `m4-demo`는 1레벨에서 시작해 건설·업그레이드·양성을 확인할 초기 핵을 제공한다.

## 방 만들기와 접속

- **방 만들기**에서 방 제목과 최소 시작 인원, 정원을 정하면 방장 PC에서 서버가 자동으로 실행된다. 비밀번호 칸을 비워 누구나 입장할 수 있게 하거나, 숫자 4~8자리로 잠글 수 있다. 참가자는 **방 찾기**에서 방을 선택하고, 잠긴 방에 들어갈 때 비밀번호를 입력한다.
- Unity Editor에서 **방 만들기**를 누르면 방 예약 전에 방 서버(`.artifacts/editor-room-server`)가 `server/`·`shared/` 소스와 게임 데이터보다 오래됐는지 확인한다. 바뀐 입력이 있으면 Release로 자동 빌드하고 진행 시간을 표시하며, 최신이면 바로 방을 만든다. 빌드 중 **접속 취소**나 Play 종료는 빌드 프로세스를 정리한다. `global.json`의 SDK가 없는 PC에서는 설치된 .NET 10 SDK로 빌드하고 `global.json`은 바꾸지 않는다. 환경 변수 `ELEMENTAL_LEGION_LAN_SERVER`에 서버 실행 파일 절대 경로를 지정하면 자동 빌드 없이 그 파일을 쓴다. 5번 실행기 중계에 접속할 때는 실행기가 함께 빌드한 서버를 쓴다. 방 찾기로 들어간 Editor는 이미 최신인 방 서버가 있을 때만 승계 후보가 된다. Windows 빌드는 동봉한 서버를 그대로 쓴다.
- 방 서버가 준비 응답 전에 바로 실패하거나 기동 중에 취소하면 게임이 받은 방 예약을 바로 닫아 같은 계정으로 곧바로 다시 방을 만들 수 있다. 준비 응답을 30초 동안 기다리다 시간이 초과된 경우는 예약이 생성 후 30초에 자동으로 풀린 뒤 다시 만들 수 있다. [조건](Docs/protocol.md#플레이어가-여는-인터넷-방)
- 대기실에서 주력 원소를 선택한다. 방장은 **AI 추가**와 **AI 제거**로 빈자리를 채우고, 각 AI 행 오른쪽에서 **쉬움·보통·어려움**을 고를 수 있다. 새 AI는 보통으로 추가되고 AI 제거는 마지막 행부터 적용된다. 정원, 최소 시작 인원, 맵 크기는 플레이어와 AI를 합쳐 계산한다. AI는 자동으로 준비되며 플레이어가 모두 준비하면 방장이 시작한다. 각 AI는 별도의 적 군단으로 참가한다.
- 인터넷 방의 전투와 시야 판정은 방장 PC의 서버가 맡는다. 참가자들은 운영 중계에 연결하므로 공유기 포트 설정 없이 입장할 수 있다. 사람 참가자가 남아 있으면 예비 서버를 준비해 방장 종료 시 서버를 넘긴다. 강제 종료에서는 최근 백업 이후 진행이 일부 되돌아갈 수 있다. 마지막 사람이 나가면 방을 종료한다. 살아 있는 방에는 같은 계정으로 재접속할 수 있다.
- 전장에서 `Enter`로 채팅을 연다. 입력 중 `Tab`으로 근접·전체를 바꾸고 `Enter`로 전송하거나 빈 입력창을 닫는다. `Esc`로 취소한다. 받은 메시지는 기본 6초 동안 반투명하게 표시된다. 발신자 차단은 로컬에 적용하며 신고는 운영 서버가 판정하는 방에서 접수한다.
- 새 방의 맵 면적은 시작 인원에 비례한다. 2인 방의 시험값은 600×600m이며, 재접속과 복원 때 저장된 크기를 사용한다. 전장 카메라에는 지형 전체를 표시하고 미니맵에 현재 시야와 탐색 기록을 남긴다.
- 내 원시핵이나 시설을 좌클릭하면 시설 옆 카드에서 업그레이드할 수 있다. 원시핵 Lv2~5가 포집기·수호 위성·양성소의 1~4단계를 차례로 열고, Lv9에서 인구 상한은 300기다. 각 시설은 처음 고른 효과를 이어서 강화한다.
- 원시핵이 살아 있으면 `T`로 양자 철수를 3초간 시전할 수 있다. 서버가 현재 원시핵에서 200m 이상 떨어진 빈 곳을 찾으면 원시핵과 시설, 생존 수비대를 함께 옮긴다. 시설 배치, 보유 핵과 공사·생산·양성 진행은 유지된다. 기지를 옮겼을 때 철수권을 쓰며, 시전 중에는 `T`를 다시 눌러 취소할 수 있다. `R`은 야전 분대를 현재 원시핵으로 되돌리는 양자 이동이다. [양자 철수와 이동](Docs/Rules/gameplay.md)
- Unity 메뉴 **Elemental Legion → 밸런스 인스펙터**에서 **중립 무리 출현과 간격**에 있는 재생성 대기와 최소 보행 시간을 조절한다. **맵 원소핵 출현**에서는 추가 빈도, 기본 빈도와 묶음 사이 최소 보행 시간을 조절한다. 숫자를 바꾼 뒤 Enter로 확정하고 **JSON에 저장**을 누른다. 서버와 클라이언트를 같은 게임 데이터로 다시 빌드·실행한 뒤 새 방에서 확인한다. 저장된 방은 저장 당시의 데이터 해시를 사용한다.

### 다른 집 친구와 테스트

Cloudflare 중계 주소가 들어 있는 Windows 빌드에서는 친구가 게임에서 **방 만들기**를 누르고 다른 친구가 **방 찾기**에서 참가한다. 중계는 Cloudflare에서 실행되므로 빌드를 전달한 사람의 PC를 꺼도 친구들이 방을 열 수 있다. 방 서버는 방을 만든 사람의 게임이 자동으로 실행한다.

개발 PC에서는 [Cloudflare 중계 배포 도구](client/Tools/CloudRelayWorker/Deploy-CloudRelay.ps1)로 무료 Worker를 배포한다. 배포 도구는 현재 통신 버전을 이름에 붙여 `elemental-legion-online-v38`과 같은 Worker를 배포한다. 공개 방 목록이 응답하면 접속 주소를 `.artifacts/cloud-relay/cloud-relay-url.txt`에 저장한다. Unity 편집기는 이 파일을 읽고, Windows x64 빌드는 이 주소와 방 서버를 함께 넣는다. 통신 버전을 올리면 기존 배포판은 그 빌드에 포함된 주소로 계속 접속한다. 중계와 Windows 빌드는 같은 게임 데이터와 통신 버전으로 배포한다. [무료 한도](https://developers.cloudflare.com/durable-objects/platform/pricing/)

**새 PC 설정:** 이미 배포한 Worker가 있으면 저장소 루트의 [Set-CloudRelayUrl.cmd](Set-CloudRelayUrl.cmd)를 더블클릭하고 Cloudflare 대시보드(Workers & Pages)에서 복사한 주소를 붙여넣는다. 방 목록이 응답하는 주소만 위 파일에 저장한다. 주소의 `-vN`이 현재 통신 버전과 다르면 저장 전에 확인한다.

#### 5번 실행기로 직접 중계하는 테스트

1. [Start-Server.cmd](Start-Server.cmd)를 더블클릭하고 **5번 인터넷 친구 테스트**를 고른다. 런처가 중계 서버와 Cloudflare Quick Tunnel을 실행한다. 공개 주소에서 방 목록이 응답하면 새 주소를 Cloudflare Worker에 등록하고 **인터넷 친구 테스트 준비 완료**를 표시한다.
2. Worker 주소를 포함한 Windows 빌드 폴더 전체를 친구에게 한 번 전달한다. 게임에서 **방 만들기**로 방을 열면 친구는 **방 찾기**에서 방에 입장할 수 있다. 게임은 방 목록을 열거나 **새로고침**할 때 Worker에서 최신 중계 주소를 받아 온다.
3. 플레이하는 동안 5번 실행기 창을 켜 둔다. 창에서 **Enter**를 누르면 현재 중계가 종료된다. 다시 5번을 실행하면 Worker에 새 주소가 등록되므로 친구는 게임에서 방 목록만 새로고침하면 된다.

Worker를 처음 설정하는 개발 PC에서는 [Worker 설정](client/Tools/RelayDiscoveryWorker/wrangler.toml)으로 배포한 뒤 `https://elemental-legion-relay.<계정>.workers.dev/relay`를 `.artifacts/relay-test/relay-discovery-url.txt`에 저장한다. 주소를 등록할 키는 Worker의 `RELAY_PUBLISH_TOKEN` 비밀 값과 개발 PC의 `.artifacts/relay-test/relay-discovery-token.txt`에만 저장한다. Windows 빌드에는 공개 Worker 주소와 방 서버를 포함한다. `ClientFlow`의 **Online Service Url**을 지정한 빌드는 이 설정을 우선 사용한다.

Worker 설정을 하기 전에는 Unity Editor와 이 PC의 테스트 빌드에서 5번이 저장한 `relay-test-url.txt`를 사용할 수 있다. `.artifacts/relay-test/player-path.txt`에 `.artifacts` 기준의 실행 파일 경로를 한 줄 적으면 런처가 해당 빌드의 임시 주소 파일을 갱신한다.

Quick Tunnel의 공개 구간은 HTTPS/WSS이며, PC 안에서는 터널이 `127.0.0.1`의 자동 배정 포트로 연결한다. 테스트 데이터는 `.server-data/relay-test`에 따로 저장한다. 이 모드는 임시 공개 주소를 사용한다. [Cloudflare Quick Tunnels](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/)

### 온라인 서버 운영

배포자는 `--online`을 실행하는 HTTPS/WSS 중계 주소를 `Bootstrap.unity`의 `ClientFlow` **Online Service Url**에 한 번 설정한다. Windows x64 Player를 빌드하면 편집기가 `Publish-LanServer.ps1`로 .NET 런타임과 방 서버를 `<게임명>_Data/Server`에 함께 넣는다. 빌드하는 PC에는 .NET 10 SDK와 NuGet 복원 환경이 필요하다. 두 플레이어에게 같은 Player 출력 폴더를 배포한다. 플레이어에게 필요한 것은 이 게임 설치본이다.

`--online`은 TLS 인증서와 개인 키가 담긴 PKCS#12 파일을 `ELEMENTAL_LEGION_CERT_PATH`로 읽는다. 암호가 있으면 `ELEMENTAL_LEGION_CERT_PASSWORD`를 서버 프로세스의 비밀 환경 변수로 전달한다. `ELEMENTAL_LEGION_ONLINE_WORLD_TITLE`에 제목을 지정하면 상시 월드를 공개 목록에 함께 표시한다. `ELEMENTAL_LEGION_DISABLE_ROOM_CREATION=1`로 이용자의 새 방 생성을 중지할 수 있다.

```powershell
dotnet run --project server/Server -c Release -- --online --port 443 --save-dir <운영-전용-저장-폴더>
dotnet run --project server/Server -c Release -- --revoke-account <계정-ID> --save-dir <운영-전용-저장-폴더>
```

외부에는 HTTPS/WSS 443만 열고 UDP·저장·신고·관리 경로는 운영 권한으로 보호한다. 운영 서버가 판정하는 방과 상시 월드는 별도 체크포인트를 쓰며 신고 본문은 `reports`에 7일 동안 보관한다. 플레이어가 연 인터넷 방은 사람 참가자가 남아 있고 중계가 살아 있는 동안 서버를 승계한다. 방 종료 후의 이어 하기는 제공하지 않는다. 공개 전 검증은 [M5 계획의 완료 기준](Docs/Plans/2026-11-03-m5-online-rooms.md#완료-기준과-공개-순서)을 따른다.

현재 PC의 5번 중계에서 상시 서버로 옮길 때는 기존 방을 모두 마친다. 상시 서버에 같은 Release 중계와 유효한 HTTPS 인증서를 배치하고, 서버 프로세스에만 인증서 경로·암호를 주입해 위 `--online` 명령을 실행한다. `/rooms`가 HTTPS로 응답하고 WSS 연결이 가능한지 확인한 뒤 `ClientFlow`의 **Online Service Url**을 새 주소로 바꾸어 Windows Player를 다시 배포한다. 설정이 비었을 때 대신 사용하는 `<게임명>_Data/relay-test-url.txt`는 새 배포본에서 제거한다. 두 PC가 새 목록에서 같은 방에 입장하고 준비·시작·방장 퇴장 후 이동까지 이어지는지 확인한다. 새 주소는 새 방부터 사용하며 이미 열린 방을 중계 사이로 옮기지는 않는다. 중계 PC가 종료되면 그 중계의 방도 종료된다.

## 구형 월드 저장 변환

일반 로더는 저장 형식 2, 스키마 7과 현재 데이터 해시를 검사한다. 이관하려면 서버를 종료하고 아래 명령에 월드 파일이 **직접 들어 있는 폴더**, 새 출력 폴더, 옛 JSON을 지정한다. 계정 파일과 서버 실행 파일은 별도로 보관한다.

```powershell
dotnet run --project server/Server -c Release -- --migrate-world "<원본-worlds-폴더>" --migration-output "<새-worlds-폴더>" --source-data "<옛-gamedata.json>" --target-data shared/Data/gamedata.json
```

네 옵션은 한 번씩만 지정하고 다른 실행 모드와 섞지 않는다. 원본·출력이 같거나 상하위 경로인 경우, 루트 경로, 기존 출력, 링크 경로와 과대·손상 입력은 거절한다. 원본과 `.bak`를 먼저 검증한 뒤 임시 폴더에서 변환·복원을 확인하고 새 출력 폴더를 확정한다. 실패하면 원본과 기존 출력은 그대로다. 성공 시 `migration-report.json`에 파일 해시와 전후 개체·잔고 요약을 기록한다. 종료 기록(`.json.closed`)이 있는 월드는 변환하지 않고 기록만 복사하며, 변환할 월드가 하나도 없으면 거절한다.

시설 개편 전의 스키마 3 저장은 원본 JSON 해시가 저장 래퍼와 월드의 해시에 모두 일치하고, 목표 JSON의 변경이 시설 개편과 아래 호환 범위에 속할 때 이관한다. 기존 맵 크기·중립 자리·자원·원시핵 레벨을 보존하고, 완공한 포집기는 기본 주기부터 생산한다. 출력 파일에는 새 데이터 해시를 기록한다.

이전 스키마 4를 이관하면 저장된 맵 크기·기지와 시설 좌표·중립과 핵의 상태를 배치 0으로 유지한다. 배치 0은 기존 중립 재생성과 맵 핵의 근거리·공용 공급 방식을 사용한다. 새 방은 배치 1에서 시작하며 새 중립 위치와 맵 핵 위치를 무작위로 고른다. 중립·맵 핵의 도보 간격, 탐색 핵의 빈도·유지 시간, PvP 즉시 전향 설정 변경과 빠른 전송 필드 추가도 이관 범위에 포함된다. 이미 진행 중이던 전향 후보의 확보·구출은 이어진다.

스키마 5 저장은 게임 데이터가 같거나 아래 호환 범위만 바뀌었을 때 스키마 6 변환을 거쳐 현재 스키마 7로 이관한다. 원본 데이터에 없던 공용 이동속도 강화(`facilityUpgrades.forgeMoveSpeed`)의 추가도 호환 범위이며, 이관한 플레이어는 0단계에서 시작한다. 시설마다 선택했던 갈래의 단계를 그 갈래에 옮기고 다른 갈래는 0단계로 둔다. 공용 양성 대기열은 응집로·점화로 대기열로 나눈다. 지불한 비용·생산 타이머와 다른 상태는 그대로다. 스키마 4 이관도 같은 변환을 거친다.

스키마 6 저장은 계열별 양성 대기열 두 개를 스키마 7의 양성소별 대기열로 옮긴다. 각 대기열은 그 계열에서 가장 먼저 완공한 양성소로 옮기고, 다른 완공 양성소에는 빈 대기열을 만든다. 받을 완공 양성소가 없는 대기열의 주문은 지불액을 환불하고 비운다. 타이머·주문 번호·지불액은 그대로다.

신규 2인 방의 기준 크기가 달라진 경우에도 이관을 지원한다. 이관한 방은 저장 당시의 맵 크기와 좌표에서 이어 간다.

중립 재생성 대기 설정도 이관할 수 있다. 남은 대기 시간이 새 설정보다 길면 새 설정의 상한을 적용하고, 저장된 위치와 예약은 보존한다. 포집기의 남은 생산 대기도 새 주기보다 길면 새 주기로 줄인다. 새 설치 상한보다 많이 가진 포집기는 삭제하거나 환불하지 않으며 새 건설만 거절한다.

v1 저장은 보관된 JSON 해시 `46aadae359aed09a8022a3249cd90d2af29d7fa89ff2a65877c171e8a909be65`를 지원한다. 실제 보관된 v1 운영 저장 4개는 해시 불일치로 거절됐으며 원본이 보존됐다. 이관에는 해당 저장과 해시가 일치하는 옛 JSON이 필요하다. [v1 구현·검증 기록](Docs/Reports/2026-11-09-main-world-implementation.md)

## 개발 환경

이 프로젝트에서 사용하는 도구와 설치 버전은 [설치 도구 목록](Docs/tools.md)에서 확인한다.

- Unity **6000.6.0f1**: Unity Hub에서 저장소 루트가 아닌 `client/`를 연다.
- .NET SDK **10.0.401**: `global.json`으로 같은 기능 버전의 패치 업데이트만 허용한다.
- 공유 코드: **.NET Standard 2.1 / C# 9 / Nullable disable**, UnityEngine 참조 없음.
- LiteNetLib **1.3.5**: NuGet의 안정 1.x 중 최신 버전을 확인해 고정했다. 서버는 NuGet, Unity는 `shared/Plugins/LiteNetLib.dll`의 동일 버전을 사용한다.
- Newtonsoft.Json: 서버 **13.0.4**, Unity 패키지 `com.unity.nuget.newtonsoft-json` **3.2.2**.
- 클라이언트: URP **17.6.0**, VFX Graph **17.6.0**, URP에 포함된 Shader Graph, Input System.
- 테스트: xUnit. NuGet `packages.lock.json`과 Unity `Packages/packages-lock.json`을 함께 관리한다.

## 빌드와 실행

저장소 루트에서 실행한다.

```powershell
dotnet restore server/ElementalLegion.sln --locked-mode
dotnet build server/ElementalLegion.sln -m:1 -nodeReuse:false
dotnet test server/ElementalLegion.sln -m:1 -nodeReuse:false
dotnet run --project server/Server
```

마지막 명령은 공유 데이터를 읽고 틱 주기·포트·SHA-256을 출력한 뒤 종료하는 환경 확인용이다. UDP 포트를 열거나 게임을 진행하지 않는다.

Unity Editor에서 고정 중계 주소로 인터넷 방을 호스팅할 때 사용할 서버 실행 파일은 `dotnet build server/Server/ElementalLegion.Server.csproj -c Release --artifacts-path client/Temp/ServerRun/dotnet-artifacts`로 준비한다.

UDP 서버는 다음처럼 실행할 수도 있다. 포트·틱·전송 주기는 JSON을 사용한다. 서버와 클라이언트는 같은 소스와 JSON으로 실행한다.

```powershell
dotnet run --project server/Server -- --listen --report-network --report-gameplay
dotnet run --project server/Server -- --listen --scenario m3-demo --report-network --report-gameplay
dotnet run --project server/Server -- --listen --scenario m4-demo --report-network --report-gameplay
dotnet run --project server/Server -- --listen --scenario m5-demo
```

실행 중인 서버가 DLL을 잠그면 해당 터미널에서 Ctrl+C로 종료한 뒤 빌드한다.

`--report-network`, `--report-gameplay`와 normal/m3-demo/m4-demo/m5-demo 시나리오는 `--listen`과 함께 사용한다. main-world 시나리오는 아래 별도 측정 모드에서만 사용한다. 종료 보고는 틱 밖에서 출력한다. 네트워크는 플레이어별 앱/LiteNetLib bytes·packets·평균/최대1초 KiB/s·초기/정상 비용과 패킷 종류를 구분한다. LiteNetLib는 재전송 포함/UDP·IP 헤더 제외다. 게임플레이는 시작 지급을 제외한 실제 양성·전향 누적과 `전향/(양성+전향)`을 보고하며 분모0은 N/A다. 이 비율은 확정된 획득 결과이므로 PvP·중립 추첨 조건과 함께 해석한다.

M0 성능 측정은 Release에서 실행한다. 고정 시드 1로 각 시나리오를 1,000틱 워밍업하고 10,000틱 측정한다. 분산·밀집 배치의 각 표본은 750기와 중립 238기로 시작하며, 인구 감소 시 다음 표본 전에 초기화한다. 재설정 비용은 별도로 출력한다. 연속 진행은 인구 변화를 그대로 보고한다.

```powershell
dotnet run --project server/Server --configuration Release -- --bots 15 --report-tick

# 20Hz로 계속 실행. 시작 인구·자원은 JSON을 사용하고 양성소만 미리 배치한다.
dotnet run --project server/Server -- --bots 15

```

`--bots`는 1~15명이고 `--report-tick`은 `--bots`와 함께 사용한다. 잘못된 인수는 종료 코드 2, 최대 부하 p99가 10ms를 넘으면 3을 반환한다. 실시간 실행은 `Ctrl+C`로 정리·종료한다. M0는 UDP 소켓을 열지 않는다.

최대 부하의 혼합 원소 50기·최대 기지 레벨·양성소는 측정용 설정이다. 현재 개편 시험의 신규 시작은12기이며 정식 채택은 사람 플레이 결과로 판단한다. 측정용 봇은 시야 안 중립 사냥·핵 습득·양성·적 접근과 순찰을 수행한다. 대기실 AI는 일반 시작 규칙으로 포집기와 양성소를 짓고, 양성한 원소를 집결시키며 관측한 적 본진을 공격한다.

### 메인 월드 개선 시험

번호 1~4를 단독으로 눌렀다 떼면 조종 분대와 카메라를 바꾼다. 출발 번호를 누른 채 목적 번호를 누르면 최대 3기를 보낸다. 5는 야전 전체, B는 선택을 유지한 본진 확인, R은 선택한 야전 하나의 귀환이다. 양성할 1~4기와 목적 분대를 고르고, 수비대는 집결할 분대와 수량을 지정한다. PvP 처치 보상은 전향 또는 핵으로 즉시 결정한다. 현황의 개인 여정에는 전향·구출·손실·핵·시설 파괴·공성 결과가 남는다. 설명과 안내를 꺼도 명령·경보·체력·대기 시간은 사용할 수 있다.

다음 명령으로 각각 방어·근접 교전·최대 부하를 측정한다. 기존 M0의 750+238기 기준은 그대로다.

```powershell
dotnet run --project server/Server -c Release -- --bots 15 --report-tick --scenario main-world-defense
dotnet run --project server/Server -c Release -- --bots 15 --report-tick --scenario main-world-recovery
dotnet run --project server/Server -c Release -- --bots 15 --report-tick --scenario main-world-dense
```

새 측정도 시드1·워밍업1000틱·측정10000틱이다. dense는 15명×300기와 중립 2,036기를 합한 6,536기로 분산·밀집·연속 조건을 측정한다. 앞의 두 고정군은 표본 시작 인구가 줄면 다음 표본 전에 재생성한다. 이때 새 월드의 첫 틱과 전체 복제를 반복하는 비용임을 표시하며, 준비 시간·할당·GC도 함께 기록한다. defense/recovery는 사전 시설과 정규 원소를 배치해 생태·성장·유령·전향 흐름을 검사한다. 40대80은 별도 고정 입력 자동 검사로 비교한다.

시뮬레이션 단독 p99≤10ms와 복제·제한 큐·주기별 저장/승계 캡처를 포함한 서버 틱 p99≤50ms를 따로 판정한다. 소켓 I/O·압축·파일 쓰기는 이 CPU 측정 밖이다. 실제 유닛·예약·소유자 수, 공격·후보·전향·재생성·큐 바이트와 초과 틱을 함께 읽는다. 표본 시작 인원·개체 수가 요구한 최대 부하를 충족하지 않은 결과를 최대 부하 성공으로 세지 않는다. 실제 네트워크·Windows Player CPU/GPU와 사람 플레이 확인은 별도다.

### M6 네트워크 부하

UDP 일반 서버와 인터넷 방에 실제 연결을 각각 15개 연다. 테스트 전용 저장 경로, 새 표본 파일과 같은 Release 빌드를 사용한다. 기본 실행은 워밍업 30초와 측정 300초다. Linux 반복 실행과 외부 중계 명령은 [M6 실행 및 검증](Docs/Reports/2026-11-03-m6-validation.md)을 따른다.

```powershell
# 첫 터미널
New-Item -ItemType Directory -Force .artifacts/m6 | Out-Null
$env:ELEMENTAL_LEGION_LOAD_TRACE = '.artifacts/m6/udp.ticks.ndjson'
dotnet run --project server/Server -c Release -- --listen --save-dir .artifacts/m6/udp-store

# 둘째 터미널
dotnet run --project server/Bots -c Release -- --bots 15 --host 127.0.0.1 --server-trace .artifacts/m6/udp.ticks.ndjson --report .artifacts/m6/udp.json
```

파일 이름과 저장 경로는 실행마다 새로 지정한다. `--reconnect`를 붙이면 측정이 끝난 뒤 마지막 참가자의 복귀를 확인한다. `--help`로 전체 옵션을 본다. 종료 코드 0은 통과, 1은 실행 환경 오류, 2는 인수 오류, 3은 측정 실패다.

인터넷 방 승계 부하는 정상 인계와 서버 강제 종료를 각각 10회 실행한다. HTTPS 중계는 먼저 실행하고, `--host-server`에는 같은 소스의 Release 실행 파일 또는 DLL 절대 경로를 지정한다. DLL 실행에는 .NET 10 런타임이 필요하다. Windows 배포본의 자체 포함 EXE는 별도 런타임을 요구하지 않는다.

```powershell
$relay = 'https://<중계-주소>'
dotnet build server/Server -c Release
$hostServer = (Resolve-Path 'server/Server/bin/Release/net10.0/ElementalLegion.Server.dll').Path
dotnet run --project server/Bots -c Release -- --bots 15 --relay $relay --host-server $hostServer --migration-cycles 10 --migration-mode graceful --report .artifacts/migration/graceful.json
dotnet run --project server/Bots -c Release -- --bots 15 --relay $relay --host-server $hostServer --migration-cycles 10 --migration-mode crash --report .artifacts/migration/crash.json
```

정상 퇴장한 봇은 같은 계정으로 복귀하므로 각 회차는 다시 15명에서 시작한다. JSON은 세대별 틱 비용·할당, 백업 크기·압축·전송 비용, 참가자별 공백과 실제 되돌림, 요청하지 않은 세대 변경과 연결 종료를 구분한다. `FreezeToBaselineP95Ms`는 클라이언트가 전환 알림을 받은 시점부터 완성 기준 상태 수신까지이며, `LastPoseToBaselineP95Ms`는 마지막 정상 위치 수신부터의 보수적인 공백이다. `--profile netem`은 네트워크 조건을 주입하지 않으므로 실제 Linux `tc netem` 설정과 함께 사용한다. 추가 백업 바이트는 압축 본문 기준이며 TLS·WSS 헤더를 제외한다. 측정용 `.snapshot.br`에는 전체 월드가 들어 있으므로 결과 JSON과 달리 외부에 공개하지 않는다.

[2026-11-05 승계 검증](Docs/Reports/2026-11-05-host-migration-validation.md)에 로컬 TLS 15인 정상·강제 전환 각각 10회의 측정값, 실패 회귀와 남은 Unity·외부망 검증을 기록했다.

## Unity

1. Unity Hub에 `client/` 폴더를 추가하고 **6000.6.0f1**로 연다.
2. Package Manager가 로컬 공유 패키지와 잠금 파일의 패키지를 가져올 때까지 기다린다.
3. `Assets/_Project/Scenes/Bootstrap.unity`에서 Play를 누른다. 전투만 따로 확인하려면 `Legion.unity`에서 기존 주소 입력으로도 접속할 수 있다.
4. **설정 → 조작 키**에서 이동, 분대, 양성(Q), 건설(E) 등의 키를 바꾼다. 다른 조작과 같은 키를 고르면 해당 조작을 알려 준다. 키는 이 PC에 저장되며 **기본값 복원**을 누르면 원래 키 배치로 돌아간다.
5. 두 번째 Unity 클라이언트/Windows Player에서도 같은 서버에 접속한다. 두 화면의 미니맵에서 시작 위치를 확인하고 서로 향해 이동한다. 아군 소유자 링은 청록색, 적은 주황색, 중립은 회색이며 몸체는 원소별 표현을 사용한다.

Play와 Windows Player의 최종 시각·입력 검사는 사람이 수행한다. 자동 검증은 같은 `ClientConnection`을 쓰는 실제 루프백 UDP 2피어, 예측·보간 로직, Unity 컴파일과 EditMode 자산 계약을 검사한다.

일반 서버·M5 데모·LAN 및 인터넷 방에서 연결이 끊기면 군단과 본진이 유령으로 남아 제자리에서 방어한다. 같은 Windows 사용자로 같은 서버·방에 다시 입장하면 유령 기지가 남아 있는 동안 복귀한다. 유령은 서버에서 600초가 지나면 핵으로 변환된다. 일반 서버와 M5 데모는 각각 저장 경로를 사용하며, M5 데모 포트는 7778이다. 월드는 기본 60초마다 그리고 정상 종료 시 저장한다. 메인 전장에서 경기가 끝나면 결과 화면의 **방 목록으로**를 눌러 돌아간다.

`Assets/_Project/Scenes/ElementGallery.unity`는 서버와 분리된 14원소·6시너지 비교 씬이다. `Settings/Elements` 프로필에서 몸체·입자·색·크기를, 머티리얼에서 흐름·굴절을 조절한다. 전체·효과음·UI 음량과 음소거는 타이틀 또는 전장의 **설정**에서 조절한다. **Tab**을 누르는 동안 **현황**이 열리고 키를 떼면 닫힌다. 현황판은 전장 화면 위에 열리며 왼쪽은 내 상세 상태, 오른쪽은 접속 순위와 합산 점수다. **상성표**는 타이틀이나 전장에서 버튼으로 연 현황에서 확인할 수 있다. 메뉴나 현황을 열어도 서버는 진행하며 로컬 군단 명령은 잠시 차단된다.

메인 월드는 화면에 들어온 지형을 탐색 여부와 관계없이 표시한다. 미니맵에서 미탐색·누적 탐색·현재 시야를 구분한다. 적과 중립 표시는 서버의 현재 관측을 따른다. 유령 기지로 복귀할 때 탐색 기록도 이어진다. 장식 연무 품질과 UI 크기는 설정에서 조절한다.

상성 화면의 **상성 그래프**에서는 자연·에너지 고리에서 원소를 눌러 유리한 상대와 불리한 상대, 교차 상성을 확인한다. **피해 배율표**를 선택하면 전체 공격 원소와 방어 원소의 조합을 비교할 수 있다.

[M2 검증 보고서](Docs/Reports/2026-11-02-m2-validation.md)에 대역폭·M0 전후·GPU 측정과 한계를 기록한다. 실제 Play/Windows Player의 연무 품질·경계·파티클·UI·두 화면 시야 분리·60fps는 사람이 확인할 항목으로 보류한다.

직접 작성하는 Unity 자산은 `Assets/_Project`에 배치한다. [폴더 규칙](Docs/Rules/project.md#unity-assets-내부-구조)과 [외부 자료 고지](Docs/third-party.md)를 따른다. 폴더 이동 시 GUID를 보존하며 TMP 원본 자산과 외부 폰트는 별도 원본 경로에 유지한다.

`client/Packages/manifest.json`은 `com.elementallegion.shared`를 `file:../../shared`로 참조한다. `shared/Data/gamedata.json`은 서버 출력 폴더에 복사되며 Unity에서는 `Packages/com.elementallegion.shared/Data/gamedata.json`의 TextAsset으로 읽는다.

패키지 연결을 다시 설치해야 할 때만 아래 첫 번째 명령을 실행한다. 일반적으로는 저장된 manifest와 잠금 파일로 자동 복원된다. 두 번째 명령은 별도 Editor 프로세스에서 공유 어셈블리·TextAsset·LiteNetLib를 확인하며 PC API 호환성을 .NET Standard로 저장한다. 실행 전 이 프로젝트의 Editor를 닫는다.

```powershell
$unityEditor = 'C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor\Unity.exe'
Start-Process -FilePath $unityEditor -Wait -WindowStyle Hidden -ArgumentList "-batchmode -nographics -projectPath `"$PWD/client`" -executeMethod ElementalLegion.Client.Editor.ProjectBootstrap.InstallPackages -logFile `"$PWD/unity-packages.log`""
Start-Process -FilePath $unityEditor -Wait -WindowStyle Hidden -ArgumentList "-batchmode -nographics -projectPath `"$PWD/client`" -executeMethod ElementalLegion.Client.Editor.ProjectBootstrap.Validate -logFile `"$PWD/unity-validation.log`""
```

설치 메서드는 비동기 Package Manager 작업이 끝나면 직접 종료하므로 `-quit`을 추가하지 않는다. 검증 결과는 `client/Library/BootstrapValidation.txt`와 로그에서 확인할 수 있다. Play 테스트와 Windows Player 빌드는 별도로 확인해야 한다.

## 작업 기준

- [에이전트 규칙 인덱스](AGENTS.md) — 작업에 필요한 상세 규칙만 선택해 읽는다.
- [기획 요약](Docs/design-summary.md)
- [원본 기획서](Docs/기획서/Elemental%20Legion%20게임%20기획서.md)
- [네트워크 프로토콜 상태](Docs/protocol.md)

게임 수치의 단일 원본은 `shared/Data/gamedata.json`이다. M0 승인 사항으로 드롭 내림 정책, 전향 체력 비율 1.0, 핵 습득 반경 1.5m, 모래폭풍 선행 타격 인정 시간 4초를 추가했다. 새 숫자 경로는 `_meta.placeholderPaths`에 기록했다. 기존 수치는 유지한다. 데이터 해시는 UTF-8 텍스트의 줄바꿈을 LF로 정규화한 뒤 계산한다. `_`로 시작하는 설명 키는 규칙에서 사용하지 않으며 해시 계산에는 원문 전체를 포함한다.

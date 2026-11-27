# 메인 씬 독립 QA 결과와 수정 사항

2026-11-27 기준. 독립 서브에이전트가 `9c8cdd5`와 현재 작업 트리에서 `Bootstrap → 방 찾기·대기실 → Legion` 경로를 대상으로 QA를 실행했다. 서버는 .NET SDK `10.0.401`, 프로토콜 `v35`, Unity는 `6000.6.0f1`을 사용했다. 게임 데이터 해시는 `898d9f9524e95028eb33e794d0435b01b05bda5eba9eb727f96382f2c87cb37d`이다. 항목 ID는 원본 체크리스트를 따른다. [메인 씬 검증 체크리스트](../Plans/2026-11-27-main-scene-validation-checklist.md)

이 보고서는 수정 전 QA 기록이다. 적용한 변경과 재검증 결과는 아래 문서에 있다. [QA 수정 내역과 검증 결과](../Plans/2026-11-27-main-scene-qa-remediation.md)

## 수정 사항

### 높음 · B13 사람만 참가한 방에서 최후 생존자에게 승리 결과가 오지 않는다

현재 서버 DLL로 두 사람이 시작한 월드를 만들고, 실제 공성 판정으로 한쪽 원시핵을 파괴했다. `OnlineRooms.Tick` 이후 패자는 `BaseDestroyed` 결과를 받았다. 생존자가 한 명인데도 생존자의 결과 전송은 없었고 방은 다음 틱을 계속 진행했다. 승계 스냅샷을 복원한 월드에서도 같은 결과였다. 사람 1명과 AI 1명의 대조군에서는 생존자가 `Victory`를 받고 방이 종료됐다. [재현 로그](../../.artifacts/main-scene-qa-20261127/pvp/result.log) · [검증 드라이버](../../.artifacts/main-scene-qa-20261127/pvp/Program.cs)

승리 판정은 현재 AI가 있는지 확인한다. 서버가 확정하고 승계 때 복원하는 `Rules.RoomPlayers`로 고정 인원 방을 식별하고, 경기 시작 후 생존자가 한 명이 되면 기존 결과 전송과 방 종료 처리를 사용한다. 수정 후 사람 2인 방, 승계를 마친 사람 2인 방, AI 방에서 승자가 한 번만 결과를 받는지 각각 확인한다. 같은 판정을 쓰는 UDP 방과 경기 준비 중, 동시 전멸, 자유 입퇴장 상시 월드도 회귀 검사에 포함한다. [서버 승리 판정](../../server/Server/NetworkWorld.cs) · [인터넷 방 결과 전송](../../server/Server/OnlineRooms.cs) · [UDP 결과 처리](../../server/Server/UdpGameServer.cs) · [채택한 승리 규칙](../기획서/2026-11-23-nebula-survival.md)

### 높음 · S11 최대 부하에서 시뮬레이션 틱 예산을 넘는다

Intel Core i5-12400F 환경에서 Release 서버로 측정했다. 시드 1, 15명 4,500기와 중립 2,036기로 시작했다. 기준은 시뮬레이션 p99 ≤ 10ms, 복제·송신 큐와 저장·승계용 상태 캡처를 포함한 서버 틱 p99 ≤ 50ms다. [메인 월드 측정 기준](../../README.md#메인-월드-개선-시험)

| 배치 | 측정 틱 | 시뮬레이션 p99 | 서버 틱 p99 | 관측 |
| --- | --- | --- | --- | --- |
| 분산 | 정식 10,000 | 13.799ms | 29.267ms | 시뮬레이션 기준 초과 |
| 밀집 | 진단 100 | 90.396ms | 157.055ms | 100틱 모두 서버 틱 예산 초과 |
| 연속 | 진단 100 | 52.922ms | 95.374ms | 서버 틱 예산 2회 초과, 틱 시작 시 최소 1,398기 |

정식 실행은 워밍업 1,000틱을 사용했다. 분산에서 S11 기준 초과를 확인한 뒤 월드 재생성이 반복되던 밀집 배치를 1,000/10,000틱에서 중단했다. 이어 같은 Release DLL과 시드에서 워밍업 10틱, 측정 100틱으로 진단했다. 밀집·연속의 정식 검증은 남아 있다. [정식 로그](../../.artifacts/main-scene-qa-20261127/server/s11-dense.log) · [실행·중단 기록](../../.artifacts/main-scene-qa-20261127/server/s11-dense.meta.txt) · [진단 로그](../../.artifacts/main-scene-qa-20261127/server/diagnostic/diagnostic.log)

밀집 표본에서 평균 비용이 큰 대상 탐색·오라(50.879ms)와 복제(33.467ms)부터 프로파일링한다. 대상 선정만 39.558ms였고, 복제에서는 상태 캡처에 13.143ms가 들었다. 같은 개체 수에서 전투와 시야 판정이 유지되는지 확인한 뒤 두 p99 기준을 다시 측정한다. [단계별 측정 코드](../../server/Server/BenchmarkRunner.cs)

### 중간 · B10·B11 조명과 시설 렌더링 테스트 19개가 검증 전에 실패한다

`ElementLocalLightingTests` 2개 모두 `TargetParameterCountException`으로 실패했다. 테스트가 리플렉션으로 `UpdateLocalLights`에 인자를 하나 전달하지만, 현재 메서드는 표시 개수, 소유자와 철수 연출 정보를 받는다. 테스트가 뒤에서 읽는 `localLightSourceIds`도 현재 구현에서는 유형과 ID를 함께 저장하는 `localLightSources`로 바뀌었다. [EditMode 결과](../../.artifacts/main-scene-qa-20261127/unity/b11-element-local-lighting.json) · [테스트](../../client/Assets/_Project/Tests/EditMode/ElementLocalLightingTests.cs) · [조명 구현](../../client/Assets/_Project/Scripts/Runtime/Legion/ElementalVisuals.LocalLighting.cs)

시설 효과 6개, 시설 모델 8개, 소유자 색 3개도 같은 예외로 실패했다. `RenderBuilding`은 건물과 시간만 받지만 일부 테스트는 소유자를 추가로 넘긴다. 포집기 생산 연출 테스트는 `RenderCollectorBursts`의 두 번째 인자를 리플렉션 호출에서 빠뜨렸다. [전체 실패 목록](../../.artifacts/main-scene-qa-20261127/unity/full-editmode-failures.txt) · [건물 렌더링 구현](../../client/Assets/_Project/Scripts/Runtime/Legion/ElementalVisuals.cs) · [포집기 효과 구현](../../client/Assets/_Project/Scripts/Runtime/Legion/ElementalVisuals.FacilityEffects.cs)

현재 표시 경로를 사용해 조명 수와 위치, 유령 제외, 같은 숫자 ID를 가진 핵과 유닛의 구분, 시야 이탈 때의 조명 해제를 검사하도록 테스트를 고친다. 시설 연출을 검증하는 테스트는 현재 인자를 사용하거나 전장의 표시 진입점을 통해 실행한다. 19개가 실제 검증 구문까지 도달하게 한 뒤 전장 카메라에서 시설 기울기, 소유자 색, 포집기 생산 효과를 대조한다.

### 중간 · B11 전장 별 밝기 검사와 씬 자산의 기준이 다르다

`ClientAssetTests` 8개 중 7개가 통과했다. 남은 한 건은 `LegionSpace`의 `_StarIntensity`가 2.0인데 테스트가 미리보기의 1.3과 같아야 한다고 검사해서 실패했다. 메인 씬에 2.0을 지정한 커밋은 `4c3bf46`이다. [EditMode 결과](../../.artifacts/main-scene-qa-20261127/unity/b11-client-assets.json) · [자산 테스트](../../client/Assets/_Project/Tests/EditMode/ClientAssetTests.cs) · [메인 전장 재질](../../client/Assets/_Project/Materials/LegionSpace.mat) · [미리보기 재질](../../client/Assets/_Project/Art/MapTestSpace/MapTestSpace.mat)

실제 플레이 화면에서 메인 씬의 밝기 기준을 확인한 뒤 테스트가 해당 씬의 기준을 검사하도록 수정한다. 연출 종료 직후와 일반 플레이의 별 밝기를 같은 카메라에서 대조하고 `ClientAssetTests` 전체를 다시 실행한다.

### 중간 · F15 효과음과 경보 테스트가 바뀐 음량 적용 경로를 검사한다

시설 반복음의 `AudioSource.volume`은 기대값 0과 달리 0.2였고, 피격 경보는 기대값 0.3과 달리 1.0이었다. 현재 메인 씬은 반복음을 SFX 그룹, 경보를 UI 그룹에 연결하고 설정의 음량은 믹서 그룹에서 적용한다. 두 테스트는 그룹에 연결된 상태에서 소스 자체의 음량을 비교한다. [전체 EditMode 결과](../../.artifacts/main-scene-qa-20261127/unity/full-editmode.json) · [효과음 라우팅](../../client/Assets/_Project/Scripts/Runtime/Legion/CombatAudio.cs) · [믹서 음량 적용](../../client/Assets/_Project/Scripts/Runtime/Bootstrap/ClientFlow.Audio.cs)

테스트에서 그룹 연결과 해당 그룹의 음량·음소거를 함께 확인한다. 반복음은 대상이 시야에서 사라지면 정지하고, 경보는 같은 알림을 설정된 간격으로 묶는지 검사한다. 실제 출력에서 두 소리를 들으며 전체·효과음·UI 음소거가 의도한 경로에 적용되는지도 확인한다.

### 낮음 · F16 결과 화면 테스트의 안내 문구를 갱신한다

여정 기록이 없는 결과 화면의 테스트가 예전 문구인 “서버와 시작 원소”를 찾다가 실패했다. 현재 문구는 “방을 찾아 새 군단을 배치하세요.”다. 기록이 비어 있을 때 안내와 방 목록 복귀를 확인하고, 임의로 0인 여정 기록을 표시하는 경우도 계속 검출하도록 테스트를 수정한다. [결과 화면 테스트](../../client/Assets/_Project/Tests/EditMode/JourneyPresentationTests.cs) · [현재 안내 문구](../../client/Assets/_Project/Scripts/Runtime/UI/ClientScreen.cs)

### 낮음 · 실행 안내를 현재 코드와 맞춘다

README에 남은 프로토콜 v34를 v35로 정정한다. 양자 철수는 `T`로 시전하면 기지 전체가 빈 위치로 옮겨 가는 현행 규칙으로 바꾸고, 메인 결과 화면의 복귀 버튼은 **방 목록으로**로 적는다. 수정 후 README에서 실행을 시작한 사용자가 현재 화면과 같은 이름을 볼 수 있는지 확인한다. [README](../../README.md) · [프로토콜 버전](../../shared/Runtime/Net/Protocol.cs) · [양자 철수 규칙](../Rules/gameplay.md) · [결과 화면 버튼](../../client/Assets/_Project/Scripts/Runtime/UI/ClientScreen.MenuResult.cs)

## 실행 결과

| 범위 | 판정 | 실행 결과 |
| --- | --- | --- |
| .NET 솔루션 빌드 | 통과 | 경고 0, 오류 0. [빌드 로그](../../.artifacts/main-scene-qa-20261127/server/build.log) |
| .NET 전체 테스트 | 통과 | 로컬 TLS 테스트에 필요한 인증서 권한을 확보한 재실행에서 1,039개 모두 통과. 기본 권한의 첫 실행은 1,019개 통과, 20개 실패였으며 20개 모두 임시 PFX 로드에서 Windows가 접근을 거부했다. [통과 TRX](../../.artifacts/main-scene-qa-20261127/server/full-elevated.trx) · [첫 실행 TRX](../../.artifacts/main-scene-qa-20261127/server/full.trx) |
| Unity Editor 컴파일 확인 | 통과 | 활성 프로젝트가 최신 상태를 보고했고 컴파일 오류 0개, 경고 0개였다. [컴파일 결과](../../.artifacts/main-scene-qa-20261127/unity/editor-recompile.json) |
| Unity EditMode 전체 | 실패 | 409개 중 386개 통과, 23개 실패, 건너뜀 0개. CLI 종료 코드는 0이었으며, 판정은 Unity 테스트 결과를 기준으로 했다. [전체 결과](../../.artifacts/main-scene-qa-20261127/unity/full-editmode.json) · [NUnit XML](../../.artifacts/main-scene-qa-20261127/unity/native-test-results.xml) · [실패 목록](../../.artifacts/main-scene-qa-20261127/unity/full-editmode-failures.txt) |
| F01 Bootstrap Play | 부분 검증 | Editor Play에서 `Title`이 로드됐고 활성 Canvas와 **시작하기** 버튼이 생성됐다. 화면 캡처가 검게 나왔고 창을 조작할 수 없어 버튼 입력과 실제 화면은 미확인이다. Play를 종료하고 미저장 변경 없이 `Bootstrap`으로 돌아온 상태를 확인했다. [Play 씬 구조](../../.artifacts/main-scene-qa-20261127/unity/bootstrap-play-title-hierarchy.json) · [Play 중 콘솔 상태](../../.artifacts/main-scene-qa-20261127/unity/bootstrap-play-console-status.json) · [GameView 캡처](../../.artifacts/main-scene-qa-20261127/unity/bootstrap-play-title-after-start.png) · [종료 후 씬](../../.artifacts/main-scene-qa-20261127/unity/scenes-final.json) |
| B01 방 목록 UI, B02 빠른 전송 | 부분 검증 | 방 찾기·방 만들기 UI가 포함된 테스트 20개와 빠른 전송 2개가 집중 실행에서 통과했다. 실제 방 요청을 보내는 도중 취소하고 재시도하는 경우와 지연 중 HUD 전송은 Play에서 확인한다. [방 UI](../../.artifacts/main-scene-qa-20261127/unity/b01-room-ui.json) · [분대 전송](../../.artifacts/main-scene-qa-20261127/unity/b02-quick-transfer.json) |
| B12 과거 서버 실패 | 통과 | 시설 강화·인구 상한, 15인 인구 예약, 중립 재생성 두 사례, 재생성 대기시간의 저장 이관이 현재 전체 실행에서 통과했다. 로컬 TLS 방 승계의 집중 재실행 12개도 통과했다. [전체 TRX](../../.artifacts/main-scene-qa-20261127/server/full-elevated.trx) · [집중 재실행 TRX](../../.artifacts/main-scene-qa-20261127/server/hostmigration-retry.trx) |
| S11 메인 월드 최대 부하 | 실패 | 분산 배치의 정식 10,000틱 표본에서 시뮬레이션 p99 기준을 초과했다. [Release 측정 로그](../../.artifacts/main-scene-qa-20261127/server/s11-dense.log) |
| S12 로컬 UDP 15인 | 부분 검증 | LAN 통합 테스트에서 15계정이 시작하고 이동한 뒤 재접속했다. 표본은 4.79초이며 서버 step p99 27.862ms, 최대 RTT 90.30ms였다. 지연·손실을 주입한 네트워크와 외부망 Windows Player는 별도 확인이 필요하다. [LAN 테스트 결과](../../.artifacts/main-scene-qa-20261127/server/full-elevated.trx) |
| B13 사람 2인 승리 | 재현 | 실제 서버 판정과 결과 전송을 메모리에서 재현했다. 두 Windows Player의 결과 화면은 미실행이다. [재현 로그](../../.artifacts/main-scene-qa-20261127/pvp/result.log) |

빌드 설정에서 켜진 씬 6개의 GUID와 `Legion.unity`의 `LegionClient` 프리팹 참조가 현재 자산과 일치했다. [빌드 씬 설정](../../client/ProjectSettings/EditorBuildSettings.asset) · [전투 씬](../../client/Assets/_Project/Scenes/Legion.unity) · [전투 프리팹](../../client/Assets/_Project/Prefabs/LegionClient.prefab)

Play 검사 뒤 Editor는 `Bootstrap`이 열린 편집 상태로 돌아왔다. 검사 중 켜진 세션의 백그라운드 실행 값도 시작 전 값으로 복원했다. [최종 Editor 상태](../../.artifacts/main-scene-qa-20261127/unity/editor-status-restored.json)

### 서버와 게임 규칙에서 확인한 범위

| 항목 | 이번 실행에서 확인한 내용 | 남은 검증 |
| --- | --- | --- |
| S01–S03 | 로컬 UDP 접속과 데이터 불일치 거부, 비밀번호가 있는 인터넷 방, 대기실 준비와 방장 권한 | 실제 Windows Player 방 목록과 운영 중계 |
| S04, B07 | 로컬 UDP 방의 공통 시작 시각과 종료 시점, 서버 준비 시간 30초 초과 시 방 전체의 연출 생략, 로컬 TLS 승계 후 진행 | 두 화면의 첫 조작 틱과 연출 도중 실제 접속 끊김 |
| S05–S08, F05–F10 | 시작 위치 분리, 15인 시작과 재접속, 시야 필터, 양성·건설·교전·유령 규칙의 서버 자동 검사 | 2·8인 플레이 화면, 다른 방과 채팅 수신 범위, HUD와 서버 상태의 대조 |
| S09–S10 | 로컬 TLS 방에서 정상·장애 승계와 클라이언트 상태 연결, 저장 복원·이관 및 원본 보존 | Windows Player에서 승계 전후 자산과 입력 확인, 일반 UDP 서버 종료·재기동 후 직접 조작 |
| F11–F12, B03–B06, B08 | 이동 명령 순서와 건물 통과, 사상자 이후 진형, 귀환·철수 실패 조건, 시야 이탈과 경보를 서버 자동 검사로 확인 | 실제 입력과 보간, 귀환·철수 연출, 화면에서 보이는 적 시설과 파괴음 |

[전체 테스트 결과](../../.artifacts/main-scene-qa-20261127/server/full-elevated.trx) · [실제 UDP 통합 테스트](../../server/Tests/UdpIntegrationTests.cs) · [LAN 시작 연출 테스트](../../server/Tests/M5LanTests.cs) · [방 승계 통합 테스트](../../server/Tests/HostMigrationIntegrationTests.cs) · [경기 연출 준비 시간 테스트](../../server/Tests/MatchOpeningServerTests.cs)

### Unity와 실제 플레이에서 확인한 범위

| 항목 | 이번 실행에서 확인한 내용 | 남은 검증 |
| --- | --- | --- |
| F01–F02 | Bootstrap의 빌드 진입점과 프리팹 참조, Play의 타이틀 씬 로딩, 연출 카메라와 HUD 테스트 | 타이틀 버튼으로 방 목록 진입, 두 화면의 로딩·연출·조작 인계와 연출 생략 |
| F03–F04, F13–F14, B09 | 분대 입력과 선택, 미니맵과 HUD 배치의 EditMode 검사 | 실제 전장 조작, 네트워크 보간, 채팅 포커스와 창 전환, 해상도별 화면 |
| F15–F16 | BGM 전환 관련 테스트 5개와 스트리밍 참조 검사 통과. 음량 검사 2개와 결과 안내 문구 검사 1개 실패 | 실제 장치 청취, 양쪽 전장 결과 화면과 여정 기록 |
| B10–B11 | 화산 지형 캡처 테스트가 Editor Play에서 실제 전장 프리팹과 카메라를 실행했다. 고정 관측의 카메라 GPU 샘플 89개에서 p95는 8.05ms였다. 별 밝기와 조명·시설 테스트는 실패했다. [Editor 카메라 측정](../../.artifacts/main-scene-qa-20261127/unity/volcanic-camera-probe.json) | Windows Player에서 시작 연출과 밀집 교전의 화면·프레임 측정 |

[Unity 전체 테스트 결과](../../.artifacts/main-scene-qa-20261127/unity/full-editmode.json)

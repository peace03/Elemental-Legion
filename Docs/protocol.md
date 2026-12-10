# 네트워크 프로토콜 버전 40

로컬은 LiteNetLib **1.3.5**, 인터넷은 HTTPS와 WSS를 사용한다. 게임 메시지는 두 전송 방식 모두 little endian 바이너리이며 **1024B 이하**다. `u8/u16/u32/u64`, `i16/i32/i64`, `f32`를 사용한다. 좌표는 XZ 평면의 미터다. 게임 수치 원본은 JSON이다.

## 연결과 명령

- UDP Hello에서 version **40**, LF 정규화 UTF-8 gamedata SHA-256, 허용된 시작 자연 원소, 닉네임을 검사한다. 이전 버전은 VersionMismatch로 거절하고 닉네임이 유효하지 않으면 InvalidNickname으로 거절한다.
- 닉네임은 UTF-8로 1~48B, 최대 16자다. 한글을 포함한 기본 다국어 평면의 글자와 십진 숫자, ASCII 공백·`-`·`_`를 허용한다. 글자나 숫자가 하나 이상 있어야 하며 맨 앞과 뒤의 공백, 보이지 않는 한글 채움 문자는 허용하지 않는다. UTF-8 오류나 잘린 이름은 거절한다. 닉네임은 표시용이며 중복될 수 있다. 서로 다른 세션은 서버가 발급한 플레이어 ID로 구분한다.
- 클라이언트는 접속 중 Welcome 또는 LobbyState를 기다린다. LobbyState를 받으면 대기실을 열고, Welcome을 받으면 전장을 표시한다. v30부터 서버가 새 참가자의 안전한 시작 위치를 자동으로 정한다.
- 서버가 연결에 양수 playerId를 배정한다. 유령 복귀에는 기존 ID를 쓰고 새 입장에는 새 ID를 쓴다. 복귀 시 명령 순번과 복제 상태를 초기화한 뒤 현재 시야와 탐색을 다시 보낸다. Build는 격자 칸을 의도로 보내고 서버가 실제 위치를 계산한다. 전투 명령은 하나의 증가하는 sequence와 공용 큐를 쓴다. v27부터 방향·지점 이동과 그 외 명령에 `server.commandRateLimitPerSecond`를 각각 적용하며, 호스트 승계는 두 카운터를 모두 복원한다.
- Move는 유한한 방향을 안전하게 정규화한다. 분대는 야전 1~3과 수비대 4이며 마스크의 bit0~3이 각각 대응한다. 전체 야전 선택은 7이다. MoveTo는 유한한 맵 내부 지점만 받는다. `route`는 Replace0(경로를 비우고 교체)/Append1(경유점 추가)/ReplaceLast2(마지막 경유점, 없으면 현재 목적지 갱신)다. 지점 이동 중이 아닌 분대에는 셋 모두 일반 지점 이동과 같다. 현재 목적지와 경유점은 합쳐 `SquadView.MaxRoutePoints`(8)개까지이며, 선택한 분대 하나라도 넘치면 명령 전체를 `WaypointLimit`로 거절한다. Move(방향)는 경로를 비운다. Transfer는 본진 범위 안의 합류 병력을 즉시 재편한다. 목적이 수비대 4이면 먼 야전 병력도 요청할 수 있으며 본진으로 걸어와 합류한다. 복귀 중에는 SquadId=0, DestinationSquadId=4, IsReinforcing=true이며 수비대 상한을 선점한다. Rally는 목적 야전 분대와 수량을 받는다(0은 기존 호출의 대기 병력 전원). Focus는 자기 분대 1~3 또는 본진 4 중 하나만 받는다. Train은 유효한14원소이며, 모든 명령의 sequence는0보다 커야 한다. 중복·역행 입력은 거절한다.
- v40(전향 중심 개편)은 분대 대장·전향 가능·분열을 추가한다. 분대는 대장 원소 하나와 일반 원소로 이뤄지며, 대장이 곧 분대 중심이다. 대장이 없는 분대는 존재하지 않는 분대라 이동 명령을 거절 없이 무시하고, 전송·양성·집결로 원소가 처음 들어오는 순간 그 원소가 그 자리에서 대장이 된다. v40에서는 대장이 전송 대상에서 빠졌으나 v41부터 마지막 순서로 포함한다. 4분대(본진)는 상한 없는 일반 분대이며 본진 반경 이동 제한만 남는다(수비대 상한 검사 없음).
- v41(플레이 테스트 반영)은 `Formation`(패킷 56, `sequence:u64, mode:u8`, 본문 9B)을 추가한다. mode는 0 앞뒤 배치(기본)·1 바깥안 배치이며 그 밖의 값은 `InvalidInput`이다. 서버는 플레이어의 진형 방식을 바꾸고 네 분대 진형을 다시 짜며 `CommandApplied`(detail 17, amount 0)를 보낸다. 방식은 저장·승계한다. 대장도 전송·빠른 전송·집결 대상이며 일반 원소를 먼저 고르고 대장은 마지막에 고른다. 떠난 분대에 남은 원소가 있으면 가장 가까운 원소가 대장을 이어받고, 없으면 분대가 사라진다(어느 쪽도 `CaptainFallen` 없음). 관측 프레임의 인구는 상한을 넘지 않는다. 인구 상한에 찬 플레이어가 전향 가능 원소에 먼저 닿으면 그 원소는 사라지고 닿은 플레이어에게만 위치 없는 CorePickedUp(entityId 0, 아래 시야 밖 형태와 같다)을 보낸다.
- `Split`(패킷 55)은 `sequence:u64, squad:u8(1~4), target:f32×2`(본문 17B)다. 목표점은 맵 안의 유한한 좌표여야 하며 아니면 `InvalidInput`이다. 서버는 해금·무장·쿨다운·귀환 중 여부·대장 존재·일반 원소 2기 이상을 실행 시점에 확인하고, 실패하면 `CommandRejected`의 `SplitUnavailable`(12)로 알린다. 성공하면 일반 원소의 절반(내림)을 목표점에 가까운 순(동률 ID)으로 골라 돌진시키고 소유자에게 `SplitDash` 사건을 보낸다.
- Train은 플레이어의 양성 가능 목록(`roster`) 밖 원소를 `NotInRoster`(11)로 거절한다. 시작 목록은 주력 원소뿐이며, 어떤 전향으로든 얻은 원소 종류가 추가된다.
- v23은 빠른 전송 명령 `QuickTransfer`를 추가한다. 서버와 클라이언트의 버전이나 데이터 해시가 다르면 입장을 거절한다. 빈 분대의 중심 이동은 추가 카메라 시야를 만들지 않는다.
- `QuickTransfer`는 0보다 큰 순번과 서로 다른 분대 ID 1~4를 받는다. 길이·순번·ID 형식이 잘못되면 `InvalidInput`과 순번 0으로 거절한다. 형식이 맞아도 중복·역행 순번은 `StaleSequence`로 거절한다.
- 서버는 인증된 소유자의 출발 분대로 향하는 생존 원소부터 ID 오름차순으로 고르고, 부족하면 이미 합류한 원소(일반 원소 먼저, v41부터 대장은 마지막)로 채운다. 수량은 해당 인원과 `legion.squads.quickTransferCount`(현재 3기) 중 작은 값이다. 보낼 병력이 없으면 `Busy`로 거절한다. v40부터 4분대 목적에도 수비대 상한 검사가 없다.
- 빠른 전송 병력은 현재 위치에서 새 목적 분대로 걸어간다. 도착 전에는 `SquadId=0`, `DestinationSquadId=목적 분대`, `IsReinforcing=true`다. 도착 전에도 목적 분대의 총원에 포함한다. 합류 병력이 빠질 때만 출발 분대의 양자 이동 시전을 취소한다. 목적 분대의 시전은 이어지고, 합류 전 증원은 귀환 대상에서 제외된다. 접수 후 아직 실행하지 않은 빠른 전송은 호스트 승계에서 보존한다.
- `Accepted`는 접수를 뜻한다. 실행 실패는 Gameplay의 `CommandRejected`로 본인에게 전달한다. 건설 착공, 시설 철거, 원시핵·시설 업그레이드, 양성 취소, 양자 이동·철수 시전 시작, 수동 철수 취소, 여정 확인과 빠른 전송 출발은 `CommandApplied`로 본인에게 전달한다. 수동 취소 결과에는 취소 명령의 순번을 쓰며, 서버가 시전을 중단하거나 완료에 실패하면 시작 명령의 순번을 쓴다. 철수 완료는 자기 상태의 `used`와 새 본진 좌표로 반영한다.
- 건설이 시전 중이 아닌 자기 귀환 예약과 겹치면 서버는 겹친 자리만 바깥쪽으로 재배정할 수 있다. 전부 확보했을 때만 착공하고, 바뀐 좌표는 기존 Gameplay 귀환 슬롯 필드로 소유자에게 전송한다. 재배정할 수 없으면 기존 `InvalidPlacement`를 반환한다.
- `UpgradeFacility`는 소유자가 요청한 시설 ID, 갈래 A(1)·B(2)·C(3), 그 갈래의 목표 단계 1~4를 담는다. C는 응집로·점화로에서만 사는 플레이어 공용 분대 이동속도이며 현재 단계는 시설이 아니라 플레이어 단계다. 서버는 시설 소유·완공·해당 갈래의 현재 단계·원시핵 레벨·잔고를 검사한다. 갈래끼리는 독립이므로 다른 갈래를 이미 올렸어도 거절하지 않는다. 목표 단계가 그 갈래의 현재 단계 바로 다음일 때만 적용하므로 같은 목표에 새 순번을 붙여 보내도 중복 차감되지 않는다. 목표 단계 `n`의 최소 원시핵 레벨은 갈래마다 `n+1`이다.
- 양성 주문 ID는 플레이어별 `NextTrainingOrderId`에서 발급하며 입력 명령의 sequence와 독립적이다. 취소 요청은 0이 아닌 주문 ID를 보내고, 서버가 실행 시점에 본인 대기열의 대기 주문인지 확인한다. 접수 후 먼저 완료되거나 취소된 주문은 실행 결과로 거절하며, 정상 접수된 미적용 취소 명령은 승계할 수 있다.
- Pose.appliedSequence까지의 **이동 입력만** 예측에서 제거·재적용한다. Train, Rally, QuickTransfer는 이동 이력에 넣지 않는다. 이미 관측한 건물은 공유 선분–원 헬퍼로 중심을 예측하고 숨겨진 장애물은 서버 보정으로 처리한다.
- 종료 시 세션 복제·시야·탐색·보간·효과를 초기화한다. 새 Baseline 전에는 전체 미탐색이다. 유령이 유지되는 동안 슬롯을 점유하며 만료나 본진 파괴 뒤 슬롯을 재사용한다. UDP는 LiteNetLib 정상 연결 종료의 추가 데이터121B(reason1B+자기 여정120B)로 패배(1) 또는 승리(2)와 최종 결과를 알린다. WSS는 SessionEnded122B로 같은 정보를 보낸다. 연결을 정리한 뒤에도 마지막 결과는 보존하고 새 접속에서 초기화한다.

## 왕복 지연 측정

v37은 `Ping`/`Pong`을 추가한다. 전장에 접속한 클라이언트가 자기 시계의 시각을 담아 일정 간격(기본 1초)으로 보내면 서버는 길이(9B)와 종류를 확인하고 값을 해석하지 않은 채 보낸 연결에만 돌려준다. 게임 상태·명령 순번·월드는 바뀌지 않는다. 클라이언트는 받은 값과 현재 시각의 차이를 화면의 왕복 지연으로 표시한다. 이 값에는 중계 구간과 서버·클라이언트의 처리 대기가 포함된다. 싱글플레이는 보내지 않는다.

## 시설 갈래별 업그레이드

v38부터 시설은 갈래(A·B)마다 단계를 따로 가진다. 서로 다른 갈래는 함께 올릴 수 있고, 같은 갈래는 1단계씩 순서대로 오른다. `UpgradeFacility` 명령 형식은 그대로이며, 시설 관측 레코드의 `upgradeBranch:u8, upgradeRank:u8` 자리가 `upgradeRankA:u8, upgradeRankB:u8`로 바뀌었다(레코드 크기 57B 유지). 응집로·점화로의 갈래 C는 플레이어 공용 이동속도 단계(`moveSpeedRank`)이며 자기 상태에 1바이트로 보낸다. 체력이 남은 자기 응집로·점화로(건설 중 포함, 양자 철수로 가동 정지된 것 제외)가 하나도 없게 되면 0단계로 돌아간다. 이동속도 강화비는 시설 지불액에 넣지 않으므로 철거 환급 대상이 아니다.

## 메시지와 채널

디스크 저장은 파일 래퍼 `Format=2`와 `WorldCheckpoint.SchemaVersion=7`을 사용한다. 맵 크기·배치 버전, 지역 수급 일정, 공성·철수 상태와 시설의 실제 위치를 저장한다. 시설의 갈래별 단계(`UpgradeRankA`, `UpgradeRankB`), 플레이어 공용 이동속도 단계(`MoveSpeedRank`), 생산 타이머, 양성소 건물별 양성 대기열(`TrainingLanes`: `BuildingId`, `Orders`, `StartTick`, `EndTick`, `PausedAtTick`)과 주문의 지불액·공격 보너스도 저장한다. 디스크 재시작 후 유령 상태에서 양성과 포집기 생산을 정지하고, 같은 계정이 복귀하면 남은 시간부터 이어 간다. 디스크 유령화는 진행 중인 이동·철수 시전을 취소한다. 호스트 승계는 진행 중인 시전과 대기 명령, 무작위 배정에 쓰는 서버 난수 상태도 복원한다. 일반 로더는 스키마 7과 현재 데이터 해시를 확인한다. 스키마 6(v38) 저장은 이관 명령으로 계열별 대기열을 그 계열의 완공 양성소(v38에서는 계열당 1채)에 옮긴다. 양성소가 없는 계열의 대기 주문은 지불액을 핵으로 돌려준다. 스키마 4·5 이관도 같은 단계를 거친다. 스키마 5 저장은 이관 명령으로 선택 갈래의 단계를 해당 갈래에 옮기고 다른 갈래는 0단계로 둔다. 같은 이관에서 공용 양성 대기열을 원소 계열별 시설 대기열로 나눈다. 양성 중이던 주문의 시설은 기존 타이머를 유지하고, 다른 시설의 첫 주문은 이관 틱에 착수한다(유령이면 같은 틱에 정지). 철수 최소 거리 설정이 추가되기 전의 저장은 별도 이관 명령을 사용하며, 예전 철수로 남은 시설과 이미 사용한 철수권을 보존한다.

분대 간 전송 중인 병력은 기존 증원 필드와 선택 필드 `IsSquadTransfer`로 저장한다. 이 필드가 없는 저장도 기존 목적 분대와 이동 상태를 복원한다. 전향 후보의 무료 출처 역시 선택 필드로 보존한다. 탐색 핵의 생성 시점은 저장된 월드 틱으로 계산한다. 이관은 저장 해시와 옛 JSON이 일치해야 하며, 변환기는 별도 출력 폴더에서 일반 로더로 결과를 검증한다. [구형 월드 저장 변환](../README.md#구형-월드-저장-변환)

UDP 채널0은 대기실·대기실 채팅·명령·응답 및 비신뢰 위치, 채널1은 신뢰 시야·표시 해제, 채널2는 신뢰 자기 상태·정적 관측·전투 결과, 채널3은 전장 채팅이다. UDP 신뢰 메시지는 ReliableOrdered다. WSS는 같은 코덱을 쓰고 신뢰 메시지의 순서를 보존한다. 아직 보내지 않은 위치 데이터는 최신 묶음만 보관한다.

WSS 입장권 인증 메시지는 원본 32B다. 인증 뒤 게임 프레임은 `generation:u64`와 기존 게임 본문으로 구성하며 최대 1032B다. 중계 판정 방은 세대 0, 플레이어 방은 세대 1부터 사용한다. 이전 세대의 입력·관측은 적용하지 않는다. `/bridge`의 서버 연결은 중계가 세대에 묶어 관리하고 기존 1024B 이하 본문을 사용한다.

| ID | 메시지 | 필드 순서 | 크기/전송 |
| --- | --- | --- | --- |
| 1 | Hello C→S | kind:u8, version:u16, dataHash:32 bytes, startElement:u8, nickname, 선택 flags:u8, 선택 resumeKey:32B, 선택 hostProof:32B |UDP 연결 요청|
| 2 | Welcome S→C |kind:u8, playerId:i32, roomPlayers:u8, mapSize:f32, 선택 resumed:u8, keyLength:u8, key:0/32B, 선택 layout:u8|기존 배치 10/12/44B, 배치 1은 1B 추가, 채널0 신뢰|
| 3 | Move C→S |kind:u8, sequence:u64, squadMask:u8, directionX:f32, directionZ:f32|18B 채널0 신뢰|
| 4 | Pose S→C |kind:u8, tick:i64, playerId:i32, count:u8, (squadId:u8, appliedSequence:u64, centerX/Z:f32×2, directionX/Z:f32×2, movementRevision:u32)×count|14B +29B×1~4, 채널0 Unreliable|
| 5 | Units S→C |kind:u8, tick:i64, recipient:i32, anchorX:f32, anchorZ:f32, total:u16, part:u16, visionRevision:u32, records|29B +29B×최대34, 채널0 Unreliable|
| 6 | Rejected S→C |kind:u8, sequence:u64, admission:u8|10B 채널0 신뢰|
| 7 | FogBaseline S→C |kind:u8, tick:i64, recipient:i32, revision:u32, baseRevision:u32, totalBytes:i32, offset:i32, body|29B +최대995B 채널1|
| 8 | FogDelta S→C |FogBaseline과 같은 헤더, 변경분 body|채널1|
| 9 | Forget S→C |kind:u8, tick:i64, recipient:i32, revision:u32, count:u16, (entityKind:u8,id:i32)×count|19B +5B×최대201, 채널1|
|10|Train C→S|kind:u8, sequence:u64, element:u8, count:u8(1~4), targetSquad:u8(1~4), forge:i32(0=자동, -1=계열 양성소마다, 양수=건물 ID)|16B 채널0 신뢰|
|11|Rally C→S|kind:u8, sequence:u64, targetSquad:u8, count:i32|14B 채널0 신뢰|
|12|Gameplay S→C|kind:u8, tick:i64, recipient:i32, visionRevision:u32, batch:u32, totalBytes:i32, offset:i32, body|29B +최대995B 채널2|
|13|Accepted S→C|kind:u8, sequence:u64|9B 채널0 신뢰|
|14|Build C→S|kind:u8, sequence:u64, buildingKind:u8, cellX:i32, cellZ:i32, towerElement:u8|19B 채널0 신뢰|
|15|UpgradeBase C→S|kind:u8, sequence:u64|9B 채널0 신뢰|
|16|CancelTraining C→S|kind:u8, sequence:u64, orderId:u64|17B 채널0 신뢰|
|17|ChatSend C→S|kind:u8, global:u8, text|채널3 신뢰|
|18|ChatMessage S→C|kind:u8, id:u64, owner:i32, global:u8, anchorId:i32, nickname, text|채널3 신뢰|
|19|ChatReport C→S|kind:u8, id:u64, reason|WSS 전용|
|20|LobbyReady C→S|kind:u8, startElement:u8, ready:u8|채널0 신뢰|
|21|LobbyStart C→S|kind:u8|채널0 신뢰|
|22|LobbyState S→C|kind:u8, selfIndex:u8, count:u8, minimum:u8, capacity:u8, aiCount:u8, openingEnabled:u8(0/1), aiDifficulty:u8×aiCount, aiColorId:u8×aiCount, (element:u8, ready:u8, colorId:u8, nickname)×count, title|채널0 신뢰|
|23|RoomDiscovery C→S|kind:u8, version:u16, nonce:u32|제거된 LAN 검색용 예약 번호. 서버는 처리하지 않는다|
|24|RoomListing S→C|kind:u8, version:u16, nonce:u32, port:u16, count:u8, minimum:u8, capacity:u8, running:u8, title|제거된 LAN 검색용 예약 번호. 서버는 보내지 않는다|
|25|SessionEnded S→C|kind:u8, reason:u8, journey120B|WSS 종료122B, 패배 1 / 승리 2|
|26|LobbyError S→C|kind:u8, error:u8|채널0 신뢰|
|27|JoinError S→C|kind:u8, failure:u8|UDP 승인 후 비동기 계정 검증 실패로 종료할 때의 추가 데이터|
|28|LobbyAiCount C→S|kind:u8, aiCount:u8|채널0 신뢰|
|33|LobbyAiDifficulty C→S|kind:u8, aiIndex:u8, difficulty:u8|3B 채널0 신뢰|
|34|LobbyColor C→S|kind:u8, colorId:u8|2B 채널0 신뢰|
|35|MoveTo C→S|kind:u8, sequence:u64, squadMask:u8, route:u8, destinationX/Z:f32×2|19B 채널0 신뢰|
|36|Transfer C→S|kind:u8, sequence:u64, fromSquad:u8, targetSquad:u8, count:i32|15B 채널0 신뢰|
|37|Focus C→S|kind:u8, sequence:u64, anchor:u8|10B 채널0 신뢰|
|38|Recall C→S|kind:u8, sequence:u64, targetSquad:u8(1~3)|10B 채널0 신뢰|
|39|AcknowledgeJourney C→S|kind:u8, sequence:u64|9B 채널0 신뢰, 소유자와 카운터 입력 없음|
|40|QuickTransfer C→S|kind:u8, sequence:u64, fromSquad:u8(1~4), targetSquad:u8(1~4)|11B 채널0 신뢰|
|41|UpgradeFacility C→S|kind:u8, sequence:u64, buildingId:i32, branch:u8(1~3), targetRank:u8(1~4)|15B 채널0 신뢰|
|44|Evacuate C→S|kind:u8, sequence:u64|9B 채널0 신뢰|
|45|Demolish C→S|kind:u8, sequence:u64, buildingId:i32(양수)|13B 채널0 신뢰|
|46|CancelEvacuation C→S|kind:u8, sequence:u64|9B 채널0 신뢰|
|47|LobbyOpening C→S|kind:u8, enabled:u8(0/1)|2B 채널0 신뢰|
|48|OpeningReady C→S|kind:u8, openingId:u64, clientMilliseconds:i64|17B 채널0 신뢰|
|49|OpeningState S→C|kind:u8, openingId:u64, phase:u8, serverMilliseconds:i64, startMilliseconds:i64, echoMilliseconds:i64|34B 채널0 신뢰|
|50|LobbyChatSend C→S|kind:u8, text|채널0 신뢰|
|51|LobbyChatMessage S→C|kind:u8, nickname, text|채널0 신뢰|
|52|LobbyChatHistory S→C|kind:u8, count:u8(0~20)|2B 채널0 신뢰|
|53|Ping C→S|kind:u8, clientMilliseconds:i64|9B 채널0 신뢰, 전장 접속 중에만|
|54|Pong S→C|kind:u8, clientMilliseconds:i64(Ping 값 그대로)|9B 채널0 신뢰, 보낸 연결에만|

Build의 towerElement는 선택한 원소 인덱스다. 자연·에너지 타워는 해당 그룹의 인덱스가 필수이며 다른 시설은 255를 보낸다. 자기권은 cellX와 cellZ를 0으로 보내면 서버가 본진 중심을 사용한다.

문자열은 LiteNetLib 형식이다. `utf8BytesPlusOne:u16` 뒤에 지정된 UTF-8 바이트가 이어진다. 길이 필드에서 1을 뺀 값이 실제 UTF-8 바이트 수다. 방 제목은 한 줄 최대 32자다. 채팅은 시야 밖 발신자의 `anchorId`를 0으로 보낸다. 전체 채팅도 0이다. 발신 좌표는 메시지에 들어가지 않는다.

Hello flags의 bit0은 기존 계정 키, bit1은 로컬 서버 프로세스에 비공개로 넘긴 방장 증명, bit2는 계정 사용 요청이다. bit0과 bit1에 대응하는 고정 길이 값은 그 순서대로 붙인다. 방장은 LobbyState의 첫 참가자다.

`LobbyState.count`와 `selfIndex`는 사람 참가자 목록 기준이다. 대기 중인 방의 표시 인원은 사람과 AI를 합산한다. 방장만 시작 전에 `LobbyAiCount`로 AI 수를 정할 수 있으며, 합이 정원을 넘으면 `LobbyError.RoomFull`(6)로 거절한다. 사람 참가자가 모두 준비하고 합이 최소 인원에 도달하면 시작할 수 있다. 고정 인원 방에서 마지막까지 살아남은 플레이어에게 승리를 보낸다. `LobbyError.NotEnoughPlayers`(8)는 인프로세스 싱글플레이 대기실이 AI 포함 총 인원 2인 미만 시작을 거절할 때만 쓰며 서버는 보내지 않는다. 싱글플레이 세션은 같은 패킷을 메모리 큐로 주고받고 치트 명령·패킷은 정의하지 않는다. 튜토리얼도 같은 인프로세스 세션에 전용 월드를 주입해 돌리며, 단계 진행·클라이언트 행동 보고·단계 건너뛰기는 세션 메서드로만 다루고 패킷·게임 데이터 해시를 바꾸지 않는다.

`aiDifficulty`와 `difficulty`는 쉬움 0, 보통 1, 어려움 2다. `LobbyAiDifficulty.aiIndex`는 AI 목록 안의 0부터 시작하는 순번이며, 사람 참가자 수를 더하지 않는다. 방장만 대기 중인 AI의 난이도를 변경할 수 있다. 존재하지 않는 순번은 `InvalidState`, 0~2 밖 값이나 잘린 명령은 `InvalidPacket`, 다른 참가자의 변경은 `NotHost`로 거절한다. AI 추가 시 보통을 지정하고 마지막 AI부터 제거하며, 남은 AI의 선택은 유지한다. 난이도 목록과 AI별 판단 상태는 서버 승계에도 포함한다. v15 이하 클라이언트·서버와 혼용할 수 없다.

`colorId`는 공유 `PlayerPalette`의 0~14 ID다. 사람과 AI 전체에서 유일해야 하며, 새 참가자와 추가 AI는 서버가 남은 색을 자동 배정한다. `LobbyColor`는 인증된 자기 참가자만 변경한다. 다른 사람이 쓰는 색은 `ColorTaken`(7), 준비 완료 뒤 변경은 `InvalidState`(4), 범위 밖 값·잘림·추가 바이트는 `InvalidPacket`(5)로 거절한다. 사람이 AI 색을 선택하면 해당 AI를 남은 색으로 재배정한다. 복구 중에는 변경을 적용하지 않으며 시작 뒤에는 색을 고정한다. AI 색 목록과 사람의 선택은 대기실 승계 백업에 포함한다.

v36 대기실 채팅에서 서버는 인증된 발신자의 닉네임을 붙여 같은 대기실에 연결된 사람들에게만 전달한다. 한 줄의 `chat.maxLength`와 연결별 `chat.proximityCooldownSeconds` 발신 간격을 적용한다. 유효하지 않거나 간격을 지키지 않은 요청은 무시한다. 입장과 서버 승계 시 대상 연결에 `LobbyState`, `LobbyChatHistory`, 개수만큼의 `LobbyChatMessage`를 이 순서로 보낸다. 내역 메시지는 오래된 것부터 한 줄씩 보내고, 이후 실시간 메시지를 이어서 보낸다. 클라이언트는 전체 내역을 받은 뒤 기존 목록을 교체한다. 대기실은 최근 20개를 보관하고 인터넷 방은 주기적인 대기실 승계 백업에 내역을 포함한다. 전장 시작이나 방 종료 시 내역을 비운다.

배치 1은 v29부터 중앙 암반 충돌을 제거해 모든 지면에서 이동·건설 지형 판정을 통과한다. 건물 충돌·건설 범위와 월드 경계는 기존 규칙을 사용한다. 기존 배치 1 저장도 원래 시작·철수 좌표를 유지한 평지로 복원한다. 삭제된 지형을 우회하던 유닛의 저장 참조 -1·-2는 복원 때 해당 우회 목표와 방향만 해제하며, 다른 음수 참조는 거절한다.

v30은 정착지 메시지 42·43을 폐기했다. 서버는 점유된 권역과 안전거리 조건을 확인한 뒤 시작 위치를 배정한다. 고정 방은 모든 사람과 AI의 배정에 성공한 뒤 같은 틱에 시작한다. 저장된 참가자는 기존 기지로 복귀한다.

v31부터 양자 철수 명령에는 목적지가 없다. 시전 완료 때 서버가 목적지를 고르며 앞선 버전의 철수 명령과 상태 형식은 v31 연결에서 거절한다.

v32는 시설 철거 명령을 추가한다. 서버가 시설 소유권과 상태를 검사하고, 시설을 제거한 틱에 실제 지불 기록으로 계산한 환급액을 소유자 잔고에 반영한다. 지불 기록은 서버 저장과 호스트 승계에만 포함한다.

v34는 진행 중인 양자 철수를 취소하는 명령을 추가한다. 서버는 송신자의 시전만 명령 적용 단계에서 취소한다. 완료가 예정된 틱에도 명령 적용은 철수 완료보다 앞선다. 취소에 성공하면 기지 좌표와 철수 사용 여부를 보존한다. 취소할 시전이 없으면 `Busy`로 거절한다.

v35부터 고정 인원 방의 방장이 `LobbyOpening`으로 게임 시작 연출을 설정한다. 기본값은 켜짐이다. 상태는 `LobbyState`에 담기며, 승계한 대기실도 같은 값을 사용한다. 플레이어 호스트 방은 중계가 해당 설정의 백업을 승인한 뒤 상태를 공지하고, 확인 전 시작 요청에는 `NotReady`로 응답한다. 서버는 시작 요청을 확정한 뒤 그 경기의 설정을 고정한다.

연출을 켠 방은 `OpeningState`의 준비(1)를 알린 뒤 Welcome과 시야에 맞춘 첫 관측을 보낸다. 이때 초기 Pose·Units는 UDP에서 채널0 신뢰로 보낸다. 사람 참가자는 씬과 자기 시작 관측을 준비한 뒤 같은 `openingId`로 `OpeningReady`를 보낸다. 서버는 해당 세션에만 요청의 단조 시계 값을 에코해 시각 차이 추정을 돕는다. 전원이 준비하면 예약(2)과 시작 시각을 방 전체에 알린다. `startMilliseconds`는 예약 단계에서만 양수다. `echoMilliseconds`는 준비에 응답할 때만 양수이며 공지에서는 0이다.

서버는 시작 예약 기준 10초가 끝나면 완료(3)를 전송하고 명령과 월드 진행을 연다. 준비가 30초 안에 끝나지 않으면 완료를 전송하고 기존 경로로 진행한다. 준비와 재생 동안 틱 시계와 별개로 단조 시계를 사용한다. 연출을 끈 경기와 진행 중인 일반 서버 입장은 전장 상태를 바로 받는다. 준비·재생 중 복귀한 사용자는 현재 전장을 보면서 같은 완료 신호에 맞춰 조작을 시작한다.

## 온라인 방 접속

- 계정 진행(주력 원소 해금)은 온라인 중계 서버가 계정별 파일(`<저장소>/progression/<계정ID>.progress`)로 저장한다. `GET /progression`(인증 필요)은 `{ xp, unlocked[], choices[], unlockCost }`를, `POST /progression/unlock { element }`는 해금 후 같은 형식을 돌려준다. 실패 코드는 `invalidElement`·`alreadyUnlocked`·`insufficientXp`다. 경험치는 중계가 직접 관찰한 시작된 방 참여 시간(분 × `progression.xpPerMinute`, 최소 `minimumMinutes`분 이상이면 `matchBonus`, 방당 `xpPerMatchCap` 상한)으로만 지급한다. 입장권 발급은 계정이 해금하지 않은 시작 원소를 `lockedElement`로 거절한다(`startElement`가 없으면 데이터 첫 기본 해금 원소).
- Cloudflare Worker 중계도 같은 경로·형식·오류 코드와 같은 규칙으로 진행을 저장한다. 전역 디렉터리 Durable Object의 `progress:<계정ID>` 키에 `{ version:1, xp, unlocked(10진수 비트 문자열), lastRoom, roomXp }`를 트랜잭션으로 쓰고, 손상된 기록은 `unavailable`(503)로 거절한다. 경험치는 방 객체가 관찰한 시간(방이 처음 진행 중이 된 시각과 참가 시각 중 늦은 쪽부터 퇴장·방 종료까지)으로만 지급한다. 진행 수치는 배포 때 `gamedata.json`의 `progression.*`에서 Worker 변수로 넣는다.
- 플레이어 방: 중계(.NET·Worker)가 방장 서버에 보내는 `peer` 제어 메시지는 `allowedElements`(계정 해금 원소 비트, 입장권 원소 포함)를 함께 싣는다. 방장 서버는 이 범위 밖의 시작 원소 입장을 `lockedElement`로 거절하고, 대기실 원소 변경(`LobbyReady`)을 `InvalidState`로 거절한다. 진행 저장이 없는 .NET 중계는 이 필드를 보내지 않아(null) 제한하지 않는다. 방장 서버는 방장 PC에서 돌므로 방장이 이 검사를 고칠 수 있다(위조 한계).
- 싱글플레이·튜토리얼(인프로세스 로컬 세션)은 PC 사용자 폴더의 서명된 로컬 진행(`local-progression.dat`)으로 같은 규칙을 적용한다. 패킷은 바뀌지 않는다.
- Cloudflare 친구 중계 빌드는 동봉한 `cloud-relay-url.txt`의 고정 HTTPS 주소에 접속한다. 프로토콜 버전과 게임 데이터 해시는 Worker 배포 시 공유 코드와 데이터에서 읽는다. SQLite 기반 Durable Object가 계정과 방 목록을 관리하고, 방별 객체가 아래 플레이어 방의 입장권과 WSS 세션을 처리한다. 실제 경기 판정은 방장 PC에서 수행한다.
- Unity 편집기는 저장소의 `.artifacts/cloud-relay/cloud-relay-url.txt`를 읽는다. 통신 버전을 올려 중계를 임시 사본에서 배포했다면 이 파일도 새 `-vN` 주소로 갱신한다. `dotnet test`의 `ProtocolTests.EditorCloudRelayMatchesProtocolVersion`이 파일의 `-vN`과 `Protocol.Version`이 다르면 실패한다.
- 인터넷 친구 테스트에서 Worker가 설정되어 있으면 클라이언트는 방 목록을 열거나 새로고침하거나 새 방을 만들 때 고정 주소의 `GET /relay`로 현재 중계 주소를 조회한다. 응답은 `Cache-Control: no-store`가 적용된 `text/plain` 형식의 HTTPS 주소이며, 등록 전에는 `404`를 반환한다. 5번 실행기는 중계의 공개 방 목록이 응답하면 비공개 등록 키로 인증해 `PUT /relay`로 임시 주소를 갱신한다. 클라이언트는 목록에서 고른 방에 입장하거나 서버를 승계할 때 해당 방 목록을 받은 중계 주소를 사용한다.
- `POST /accounts`는 `{ nickname }`을 받아 32바이트 계정 키를 16진수 `token`으로 반환한다. `GET /rooms`는 방의 `id`, `title`, `count`, `minimumPlayers`, `capacity`, `running`, `persistent`, `playerHosted`, `passwordRequired`를 `rooms` 배열로 보낸다. 목록은 중계 주소 하나에서 제공하며 방장 주소와 비밀번호는 포함하지 않는다.
- `POST /rooms`에는 `{ title, minimumPlayers, capacity }`, `POST /rooms/{roomId}/tickets`에는 `{ version, dataHash, startElement, password? }`를 보낸다. 두 요청은 `Authorization: Bearer <token>`으로 인증한다. `startElement`는 상시 월드 새 입장에 필요하다. 응답의 `ticket`은 32바이트 16진수다.
- 같은 도메인의 `wss://…/rooms/{roomId}/play`에 연결한 뒤 첫 바이너리 메시지로 입장권 원본 32바이트를 보낸다. 서버는 발급 후 30초 동안 한 번만 받아들이며 계정·방·복귀 자격을 검사한다. 인증 전에는 방 데이터를 보내지 않는다. WSS 압축은 사용하지 않는다.
- 온라인 전송은 TCP 위에서 동작한다. 전송 대기 중인 위치 묶음은 최신 것만 유지한다. 명령 결과와 시야 변경의 순서를 유지하며, 신뢰 큐나 전송 제한을 넘긴 연결은 종료한다. Windows Player 지연과 외부망 검증은 공개 전 별도 기준을 따른다. [M5 계획](Plans/2026-11-03-m5-online-rooms.md)

### 플레이어가 여는 인터넷 방

- 인증된 `POST /hosted-rooms`에 `{ title, minimumPlayers, capacity, password, version, dataHash }`를 보내면 `{ room, hostKey }`를 받는다. `password`는 빈 값 또는 ASCII 숫자 4~8자리 문자열이다. 선행 0도 비밀번호에 포함된다. 중계는 방별로 분리한 다이제스트를 메모리에 보관하고 잘못된 시도 횟수를 제한한다. 잠긴 방은 올바른 비밀번호를 검증한 뒤 입장권을 발급한다. 방을 만든 계정은 자신의 방에 자동으로 입장할 수 있다.
- 클라이언트는 동봉한 서버를 `--host-room`으로 실행하고 표준 입력으로 `{ serviceUrl, roomId, hostKey }`를 전달한다. 방장 서버는 `/rooms/{roomId}/host`에 먼저 `hostKey` 원본 32바이트를 보내고 방 정보·버전·데이터 해시·세대를 검증한다. 상태 메시지는 `kind`, `count`, `running`, `tick`, `generation`을 포함한다. 중계의 목록 등록 확인을 받으면 자식 프로세스가 `HOST_READY`를 출력한다. 방장 서버는 시작 정보를 읽은 뒤 20초 안에 등록 확인까지 마치지 못하면 스스로 종료하고, 게임은 실행부터 30초까지 준비 응답을 기다린다(설치 직후 첫 실행 여유). 예비 서버는 승계 후보 시한을 따른다.
- 방 서버가 준비 응답 전에 종료하거나 잘못된 응답을 보내 **빨리 실패**했을 때, 또는 사용자가 기동 중에 취소했을 때는 게임이 자식 프로세스를 종료하고 같은 `hostKey`로 `/rooms/{roomId}/host`에 직접 접속해 `ready`를 받은 뒤 연결을 닫는다(`HostedRoomRelease`, 5초 시한). 중계는 참가자 없이 인증된 방장 연결이 끊기면 방을 닫고 목록 예약을 지우므로, 같은 계정으로 예약 시한(생성 후 30초) 전에 다시 만들 수 있다. 방 서버가 이미 키를 사용했으면 이 접속은 거절되고, 방 서버 종료로 방장 연결이 끊겨 같은 정리가 일어난다. 게임의 준비 대기(30초)를 다 채운 시간 초과 실패는 그 시점에 예약 시한도 거의 끝나 즉시 정리가 보장되지 않으며, 남은 예약은 중계의 예약 만료로 풀린다. 생성 요청의 응답을 받기 전에 연결이 끊기면 키가 없으므로 이때도 예약 만료에 맡긴다. 새 메시지나 경로가 없으므로 통신 버전과 Worker 배포는 바뀌지 않는다. 방장 키는 로그에 남기지 않는다.
- 입장권을 교환한 참가자가 연결되면 중계는 방장 서버에 그 참가자 전용 브리지 키를 보낸다. 방장 서버는 `/rooms/{roomId}/bridge`에 같은 원본 32바이트 키로 접속한다. 중계는 이 연결과 참가자의 `/play`를 묶어 1024B 이하의 기존 바이너리 메시지를 양방향 전달한다. 실제 게임 판정과 시야 필터는 방장 서버에서 실행한다. 게스트의 계정 키는 방장 서버에 전달하지 않는다.

### 인터넷 방 서버 승계

| ID | 메시지 | 게임 본문 |
| --- | --- | --- |
| 29 | HostCapability C→중계 | kind:u8, capable:u8 |
| 30 | HostStandbyOffer 중계→C | kind:u8, roomId:string, key:string, generation:u64 |
| 31 | HostLeave C→중계 | kind:u8 |
| 32 | HostMigration 중계→C | kind:u8, phase:u8, generation:u64, tick:i64, isHost:u8, backupAgeMs:i32, reason:string |

- phase는 None0/Preparing1/Recovering2/Resyncing3/Failed4다. backupAgeMs는 중계의 검증 백업 수신 후 경과 시간이며 백업이 없으면 -1이다. 승계 제어는 중계만 보낸다. 방장 서버와 참가자가 위장한 제어 메시지는 거절한다. 프레임의 세대 변경은 중계가 보낸 확정 알림에서 수행한다.
- 후보는 일회용 실행 권한으로 `/rooms/{roomId}/standby`에 연결한다. 표준 입력에 `standby:true`, `generation`을 추가하고 준비 뒤 `STANDBY_READY`를 출력한다. 단순 예비 상태에서는 전체 월드 데이터를 받지 않는다.
- 현재 서버의 `/migration/upload`와 확정된 후보의 `/migration/download`는 해당 방의 제어 권한으로 인증한다. 첫 메시지는 원본 32B 권한이며, 이후에는 길이·SHA-256을 담은 최대 256B JSON 헤더, 최대 32KiB 바이너리 청크, 빈 바이너리 종료 메시지를 주고받는다. 압축본은 8MiB, 해제 후에는 32MiB 이하이며 업로드 확인은 `OK`다. 업로드 연결은 다음 백업에도 재사용한다. 다운로드 연결도 예열·최종 복원에서 재사용하며 후보가 `NEXT` 텍스트를 보낼 때마다 중계가 해당 복원 요청의 일회용 권한을 확인하고 소비한다. 요청 사이 대기는 후보 제어 세션 수명에 묶이고, 각 전송에는 5초 제한을 적용한다.
- 제어 연결의 `backup`, `freeze`, `restore`, `activate`, `resume`, `retire`로 상태 이전을 조정한다. `restore`에는 `snapshotGeneration`, 현재 접속 계정 배열 `accounts`, 새 방장의 `creatorId`·`creatorNickname`을 담는다. 호스트는 최종 백업 업로드 확인 뒤 `checkpoint`를 보내고 후보는 실제 월드를 복원한 뒤에만 `readyForActivation`을 보낸다. `activate`는 준비한 참가자 중 그사이 끊긴 계정의 로그아웃을 반영하고 틱을 시작한다. 중계는 검증된 후보 하나에만 새 세대를 부여한다. 남은 참가자의 새 bridge 연결까지 확인하며, 세대 확정 이후 실패하면 이전 서버를 재개하지 않고 다음 세대로 복구한다. 서버 연결의 정리는 참가자의 `/play` 연결 수명과 분리된다.
- 정상 퇴장에서는 최종 틱과 대기 명령을 이전하고 퇴장자에게 `left`를 보낸다. 강제 종료는 최신 검증 백업을 사용해 틱이 되돌아갈 수 있다. 클라이언트는 새 세대의 시야·자기 상태·위치·유닛 기준 상태가 준비되면 한 번에 표시한다. 경제 명령은 자동 재전송하지 않는다.
- 마지막 사람 참가자가 나가면 AI 수와 관계없이 방·백업·입장권을 정리한다. 중계 종료나 복구 제한 초과도 종료 사유를 전달한다. 이전 호스트 세대는 새 방 상태를 게시하거나 제거할 수 없다.

CancelTraining의 orderId는 소유자별로 발급하는 양성 주문 번호다. 서버는 해당 소유자의 모든 양성소 대기열에서 아직 양성이 시작되지 않은 예약만 취소한다.

Welcome의 `roomPlayers`는 상시 월드에서 0이며, 방에서는 서버가 게임 시작 시 확정한 플레이어와 AI의 합이다. `mapSize`에는 서버가 사용하는 실제 맵 한 변을 보낸다. `layout`은 없으면 0, 있으면 1이다. 구형 저장을 이관한 방은 배치 0과 원래 맵 크기를 쓴다. 클라이언트는 길이가 유한한 양수이며 JSON의 월드 크기 이내인지 검사하고, 같은 방을 승계하는 중에는 기존 인원·맵 크기·배치가 달라지면 연결을 종료한다. Welcome보다 먼저 도착한 복제 패킷은 제한된 버퍼에 보관했다가 크기와 배치를 적용한 뒤 처리한다.

Units record는 `id:i32, owner:i32, element:u8, relativeX:i16, relativeZ:i16, flags:u8, health:f32, shield:f32, statusMask:u16, squadId:u8, movementRevision:u32`이다. 중립은 `owner=-1`, `squadId=0`이다. 증원도 합류 전까지 `squadId=0`이다. flags bit0=4분대(본진)/bit1=전향됨/bit2=유령/bit3=합류 중/bit4=분대 간 전송/bit5=양자 이동 시전 중/bit6=분대 대장/bit7=전향 가능이다. bit6은 소유자가 있고 합류를 마친 분대 1~4 원소에만, bit7은 `owner=-1`인 원소에만 설정하며 둘이 함께 켜질 수 없다. 대장의 체력 상한은 원소 체력 × `captain.healthMultiplier`다. bit5는 소유자가 있고 합류를 마친 분대 1~3의 원소에만 설정하며, 관측자의 시야 안 원소에만 실린다. bit4는 자기 원소가 이동 중이고 `squadId=0`일 때만 설정한다. 미니맵은 이 비트로 전송 병력을 점으로 그린다. 합류 중 병력의 목적 분대별 인원은 자기 분대 레코드에 포함한다. 상태 bit0..6=Wet/Chill/Burn/Radiation/Freeze/EarthMark/Smoke, bit7=Haste, bit8=Steam, bit9=Sand, bit10=분열 돌진·교전 중이다. bit10은 시야 안 관측자 모두에게 연출용으로만 보낸다.

- 상대 좌표는 `round((position-anchor)/mapSize*32767)`다. 축별 최대 오차는 `mapSize/65534`m이며 디코딩 반올림 경계만 보정한다.
- 기술 상한 7,168기, 청크당 34기, 최대 211청크다. 빈 관측도 헤더 한 청크를 보낸다.
- 동일 tick/recipient/anchor/total/revision의 모든 조각이 검증된 뒤 원자 반영한다. 잘림·추가 바이트·잘못된 인덱스/값·중복 완성·과거 프레임은 적용하지 않는다. 조각 역순과 내용이 같은 중복은 허용한다.
- 미래 시야 revision의 Units는 최신 완성 프레임 하나만 대기한다. 과거 revision은 폐기한다. Forget 이하 틱은 복원하지 않으며 새 재관측만 허용한다. 전향 결과는 ID를 유지하며 과거 소유자·체력 복원을 막고 최종 사망 ID는 다시 표시하지 않는다.

## 시야와 종류별 표시 해제

- 지형 격자의 한 변은 `ceil(mapSize/visionCellSize)`다. 원형 시야 또는 군단 카메라 시야와 겹치는 칸을 현재 시야로 표시하고, 지금까지 본 칸을 누적 탐색으로 보관한다. 유닛·건물·사건은 서버에서 원 거리와 카메라 직사각형으로 정확히 검사한다.
- 칸 번호는 x+z×width, 비트는 LSB부터다. Baseline body는 현재 packed bitmap 뒤에 누적 탐색 bitmap이다. 기본 1,680m 맵에서는 7,056B이며, 새 2인 방(600m)에서는 900B다. 720m 또는 240m의 옛 방을 복원하면 각각 1,296B와 144B를 사용한다. 총 초기 비용에는 별도의 Gameplay도 포함되므로 실제 플레이어별 보고를 사용한다.
- v24 Delta의 body는 `count:i32, (cellIndex:i32,flags:u8)×count, clearCount:u16, buildingId:i32×clearCount`다. 셀 번호와 건물 ID는 각각 오름차순이며 중복을 허용하지 않는다. 건물 ID는 양수다. flags는0=미탐색,2=탐색,3=현재 시야,1은 금지다. 탐색은 연결 안에서 감소하지 않는다.
- 최초 revision1/base0이며 시야 변경, Forget 또는 적 시설 기록 제거가 있을 때 revision이 1 증가한다. offset은995의 배수다. 동일 revision/tick/owner/kind/total, 마지막 길이, 모든 셀과 제거 ID를 검증한 뒤 함께 적용한다. 미완성·base 불일치로 현재 표시를 바꾸지 않는다.
- 서버는 해당 수신자에게 전송한 적 시설의 ID·좌표·최근 관측 틱을 연결당 1024개까지 보관한다. 시설이 현재 관측 목록에 없고 그 좌표가 정확한 시야에 들어오면 해당 ID의 마지막 관측 표시를 제거한다. 한 격자에서 다른 부분만 보이는 동안에는 기록을 유지한다. 상한을 넘으면 현재 시야 밖 기록을 관측 틱과 ID가 작은 순서로 정리한다. 이때 정리한 ID도 같은 제거 목록에 넣는다. 제거는 패킷 틱 이하의 시설 표시 기록에 적용한다. 새 접속이나 호스트 승계 때 관측 기록을 새로 시작한다.
- entityKind는 Unit0/Core1/Building2/Area3/Candidate4다. 건물·영역은 별도 ID 공간으로 안정적인 ID를 유지한다. 후보는 쓰러진 원소 ID를 보존하며 Unit과 Candidate의 같은 숫자 ID를 구분한다. Forget은 이전에 관측한 종류별 ID 중 사라진 것만 포함한다. 좌표·체력·시야 밖 사건은 없다. 같은 채널에서 시야 변경분보다 먼저 보낸다.
- 핵·건물·영역·후보도 Forget 틱 이하의 대기 프레임에서 복원하지 않는다. 지속 영역은 유효 관측 안에 있는 동안 유지하고 만료·시야 이탈·재관측을 구분한다. 건물 Forget은 현재 관측 표시와 충돌 예측에 적용한다. 확보·구출로 원소가 복귀하면 사망 틱보다 새로운 권위 Units 관측에서 같은 ID를 다시 표시하며, 구출을 전향으로 간주하지 않는다.

## Gameplay body

새 처치의 전향은 즉시 같은 원소 ID의 소유권을 바꾸고 `Converted` 사건을 보낸다. 이동 중인 증원의 막타는 피해·상태 부여 당시의 목적 분대에 귀속된다. 이전 저장에서 이어진 전향 후보는 기존 예약과 확보·구출 진행을 유지한다. 정식 생존자와 원래 처치 증원이 모두 사라지면 확보 권한을 잃으며, 서버는 이 상태와 타이머를 저장·승계한다.

공간적으로 움직이지 않는 관측과 중요 결과는 채널2에서 함께 보낸다. 자기 상태에는 상대의 경제·양성이 없다. count는 i32이며 record는 아래 고정 순서다.

| 부분 | 필드/기술 상한 |
| --- | --- |
|자기 상태389B + 경유점 + 귀환 슬롯 + 양성소 줄|기존80B(baseX/Z:f32×2, mainElement:i32, baseLevel:i32, cores:i64, population:i32, reserved:i32, cap:i32, garrison:i32, rallyingCount:i32, trained:i64, converted:i64, garrisonArrivals:i64, ownBuildingCount:i32, battleWins:i64), focusAnchor:u8, moveSpeedRank:u8, roster:u64(양성 가능 원소 비트, 주력 원소 포함), split:u8(bit0 해금, bit1 무장, 무장은 해금일 때만), splitReadyTick:i64(0 이상, 현재 틱+쿨다운 이하), 분대 레코드67B×4, waypoint:f32×2×(분대별 waypointCount 합), recallSquad:u8, recallEndTick:i64, recallReadyTick:i64, slotCount:u16, slot:f32×2×slotCount, laneCount:u8, (buildingId:i32, group:u8, element:i32, targetSquad:u8, startTick:i64, endTick:i64, waiting:u16)×laneCount 28B. 줄은 완공된 자기 응집로·점화로마다 하나이며 건물 ID 오름차순이고 계열별 수는 `maxCount` 이하다. 비어 있으면 element -1, 나머지 0이다|
|양성 대기열|(orderId:u64,element:u8,targetSquad:u8)×(줄별 waiting 합), 양성소 줄 순서대로 그 줄의 대기 주문, 줄 안에서는 접수 순서. 주문 ID는 소유자 안에서 중복될 수 없다. 각 줄의 원소 계열은 그 시설과 같아야 하고 양성 중인 시설에만 대기 주문이 있다. reserved는 진행·대기 양성과 전향 후보의 합계다. 후보 예약만 있어도 양성 중으로 해석하지 않는다|
|자기 여정120B|journeyId:i64, total:i64×7, sinceLast:i64×7. 순서: Converted/Rescued/Lost/CoresIn/CoresSpent/BuildingsDestroyed/SiegeWins|
|자기 철수25B|warningEndTick:i64, siegeEndTick:i64, endTick:i64, used:u8|
|구성|공유 원소 순서별 count:i32×14; 합은 population|
|접속 순위|count:i32, (playerId:i32,score:i64,colorId:u8,nickname)×count; 레코드 16~63B, 최대 server.maxPlayers|
|소유 색|count:i32, (playerId:i32,colorId:u8)×count; 레코드 5B, 최대 server.maxPlayers|
|건물|count:i32, (id:i32,owner:i32,kind:u8,position:f32×2,radius:f32,hp:f32,maxHp:f32,towerElement:u8,ghostEndTick:i64,constructionEndTick:i64,upgradeRankA:u8,upgradeRankB:u8,flags:u8,nextProductionTick:i64)×count; 레코드 57B, 최대1024|
|핵|count:i32, (id:i32,amount:i32,position:f32×2,endTick:i64)×count; 최대4096|
|영역|count:i32, (id:i32,reaction:u8,position:f32×2,radius:f32,endTick:i64)×count; 최대4096|
|전향 후보|count:i32, (id:i32,element:u8,position:f32×2,endTick:i64,role:u8,progressTicks:i32)×count; 레코드26B, 최대7,168|
|사건|count:i32, event71B×count; 최대14,336. 전체 본문은 1MiB 이하|

분대 레코드67B는 `id:u8, center:f32×2, direction:f32×2, heading:f32×2, destination:f32×2, order:u8, appliedSequence:u64, joined:i32, reinforcing:i32, reserved:i32, movementRevision:u32, lastCombatTick:i64, waypointCount:u8`다. ID 1~4 순서로 자기 분대만 보낸다. joined와 reinforcing의 전체 합은 population, reserved의 합은 예약 인구와 같아야 한다. order는 Hold0/MoveDir1/MoveTo2다. waypointCount는 destination 다음에 이어 갈 경유점 수로 0~7이며 MoveTo일 때만 0보다 클 수 있다. 네 레코드 뒤에 분대 ID 순서로 경유점 좌표를 이어 붙인다. 적의 목적지·경유점·명령·예약 수량은 전송하지 않는다.

`lastCombatTick`은 자기 분대의 공격 또는 피격을 서버가 마지막으로 처리한 틱이다. 중립과의 교전 및 합류 중인 원소도 포함하며, 증원은 목적 분대에 기록한다. 교전 기록이 없으면 0이고, 관측 틱보다 클 수 없다. Unity는 이 값으로 전장 경고를 표시한다. 전송에는 상대 ID나 위치를 추가하지 않는다.

양자 이동의 시전 분대·완료 틱·공유 대기와 귀환 슬롯도 자기 상태다. 미리 확보한 귀환 슬롯 수는 `RecallReservedSlotCount`이며, 이보다 큰 분대에 필요한 추가 슬롯은 서버가 귀환 완료 때 배치한다. 슬롯 사이에는 최소 원소 간격을 유지한다. 건물과 슬롯의 여유는 건물 반경에 `MinimumSeparation/2`를 더해 검사한다. 상대에게는 시야 안 시전 분대의 원소 bit5와 출발·도착 사건만 보내고, 완료 틱·진행률·목적지·공유 대기·귀환 구역은 전송하지 않는다. 시전이 이어지면 60틱 뒤 생존한 합류 원소 전체를 한 번에 옮기고, 성공 틱부터 1,200틱을 기다린다. 0 방향의 키 해제와 진형 정리·충돌 회피에 따른 위치 변화는 시전을 유지한다. 시전 분대의 새 방향 입력·지점 이동 명령과 유효한 적 피해는 시전을 취소한다. 결과는 실제 서버 틱과 JSON의 시전·대기 값을 따른다.

양자 철수의 `endTick`이 양수면 시전 중이다. 접수와 시전은 소유자의 승인·실행 사건과 상태로 전달한다. 성공하면 `used`가 켜지고 원시핵과 시설의 새 좌표가 기존 상태 필드에 반영된다. 미선정 후보나 미관측 점거 주체는 보내지 않는다. 시설 레코드의 flags bit0(`abandoned`)는 이전 규칙으로 옛자리에 정지한 시설을 복원하기 위해 유지한다. bit1은 양자 철수를 시전 중인 원시핵이며 원시핵에만 설정한다. 시설 레코드는 시야 안에서만 상대에게 가므로 bit1도 시야 안 원시핵에만 실린다. 상대에게 철수 `endTick`·진행률·목적지는 보내지 않는다.

양성 요청 하나는 1~4기를 한꺼번에 접수하거나 거절한다. 응집로(자연 원소)와 점화로(에너지 원소)는 계열마다 `maxCount`(기본 3)채까지 지을 수 있고 n번째 건설비는 `costMultipliers[n]`배다. 건물마다 대기열과 진행 타이머를 따로 갖고 병렬로 양성한다. `forge=0`이면 서버가 대기분까지 끝나는 시간이 가장 짧은 곳 → 할인(A) 단계가 큰 곳 → 공격력(B) 단계가 큰 곳 → 먼저 지은 곳 순으로 고른다(`TrainingForgeChoice`). 양수면 그 건물(다른 계열이면 InvalidPlacement), -1이면 같은 계열의 완공 양성소마다 count기씩 넣으며 인구·수비대·핵이 하나라도 모자라면 전부 거절한다. 가격·공격 보너스는 주문을 받은 건물의 단계를 따른다. 양성소가 파괴·철거되면 그 건물에서 양성 중이던 1기만 잃고 대기 주문은 환불한다. 양성소가 비어 있으면 그 시설의 진행 원소는 -1이고 시각·목적 분대는 0이다. 시설별 진행 항목과 각 대기 주문의 목적 분대를 따로 보낸다. 분대별 양성 예약은 그 분대의 전체 예약 이하여야 하며 나머지는 후보 예약이다. 수비대 목적은 대기 병력과 수비대 예약 하위 상한을 사용한다. 야전 목적은 본진에서 태어난 뒤 `squadId=0, IsReinforcing=true`로 이동하며 도착 때 해당 분대로 합류한다. 이동 중에도 실제 생존 인구에 한 번만 포함하고 각 대기 주문은 고유 ID로 취소한다. 주문 ID는 입력 sequence와 독립적이다.

후보는 현재 시야 안에서만 보낸다. role은 조회자 기준 Observer0/Secure1/Rescue2이며 Observer의 progressTicks는0이다. 해당 당사자에게도 자기 쪽 진행만 보내며 상대 ID·진행이나 경합 중단 사유는 포함하지 않는다. ID는 오름차순·중복 없이, 만료는 현재 틱 뒤부터 JSON 수명 이내, 진행은0부터 JSON 확보 시간까지 검사한다. 위치가 가려져도 본인의 예약 수량은 유지한다.

Pose는 자기 분대 1~4를 한 패킷에 묶어 WSS의 최신 위치 한 칸에서 분대별 상태가 덮어쓰이지 않게 한다. `TryReadPose`는 전체 묶음을 검증한 뒤 첫 레코드를 반환하고, 실제 클라이언트 연결은 `TryReadPoses`로 모든 레코드를 처리한다. 선택 변경 시 예측 기준을 새 분대로 바꾸며, 합류 중인 병력이나 다른 분대의 모델과 진형 표시에 보정값을 더하지 않는다. 이동 revision이 바뀌면 과거 위치와 보간하지 않는다.

event71B는 `kind:u8, owner:i32, sourceId:i32, targetId:i32, position:f32×2, amount:f32, detail:i32, commandSequence:u64, element:i16, hasSourcePosition:u8, sourcePosition:f32×2, entityKind:u8, entityId:i32, eventTick:i64, serial:u64, sourceKind:u8, targetKind:u8`다.

여정 ID는 현재 월드에서 재사용하지 않는 자기 playerId와 같아야 한다. 모든 카운터는0 이상, sinceLast는 항목별 total 이하다. 공개 순위에는 종합점수와 기존 공개 식별자만 유지하며 세부 여정은 없다. 확인 명령은 서버 실행 시점의 total을 기준으로 삼고 기존 인증·순번·제한·승계 큐를 통과한다. 결과 화면은 서버의 최종값만 사용한다. 사망 손실은 제거 시점에 기록하고 구출은 별도 획득으로 기록한다. 기존 trained/converted 통계는 합계가 i64 상한에 닿으면 증가를 멈추며 실제 생성·전향·여정 결과는 계속 처리한다.

- eventKind는 CommandRejected0, Attack1, Reaction2, Death3, Converted4, CoreDropped5, CorePickedUp6, Trained7, Healed8, ShieldPulse9, Impact10, CommandApplied11, BaseUnderAttack12, Rescued13, CoresProduced14, QuantumDeparted15, QuantumArrived16, CaptainFallen17, Neutralized18, SplitUnlocked19, SplitDash20다. Converted의 detail은 처치 전향0/접촉 전향1이다. CaptainFallen(대장 사망으로 분대 붕괴, detail=분대 번호, amount=전향 가능이 된 원소 수)과 SplitDash(amount=돌진 원소 수, detail=분대 번호, sourcePosition=목표점, element=대장 원소)는 분대 소유자에게만, SplitUnlocked는 해금된 본인에게만 보낸다. Neutralized(전향 가능 원소의 중립화)는 위치가 시야 안인 관측자에게 보낸다. Converted/Rescued는 확정 결과이며 후보 생성만으로 전송하지 않는다. CommandApplied의 detail은 Build3, UpgradeBase4, CancelTraining5, Recall9, AcknowledgeJourney10, QuickTransfer11, UpgradeFacility12, Evacuate13, Demolish14, CancelEvacuation15다. Demolish와 CancelEvacuation의 `amount`는 0이다.
- QuickTransfer 성공은 `CommandApplied`에 원래 `commandSequence`와 실제 출발 수량 `amount`를 담는다. `amount`는 f32 필드에 담은 1 이상 `QuickTransferCount` 이하의 정수다. 실패는 원래 순번의 `CommandRejected`에 `detail`로 사유를 담는다. 이 결과는 요청 소유자에게만 전송하며, 클라이언트는 자기 ID·양의 순번·허용 수량을 검증한다. 결과에는 출발·목적 분대 ID나 원소 ID를 담지 않는다.
- QuantumDeparted·QuantumArrived는 상대 화면의 양자 이동·철수 연출용이다. 서버는 출발 틱에 두 사건을 만들고 위치마다 따로 시야로 거른다. QuantumDeparted의 position은 출발 분대 중심 또는 옛 원시핵 좌표, QuantumArrived의 position은 귀환 분대 중심 또는 새 원시핵 좌표다. 시전자 본인에게는 보내지 않는다(자기 상태로 연출). owner는 -1, detail은 Recall0/Evacuation1, sourceId·targetId·entityId·amount·sequence는 0, element는 -1, hasSourcePosition은 0이다. 도착지가 시야 밖이면 QuantumArrived를 보내지 않으므로 목적지가 새지 않는다. 표시 사건이라 본문 한도를 넘으면 전투 표시와 함께 먼저 줄인다.
- BaseUnderAttack은 피격 시설의 소유자에게만 전달한다. position은 자기 피격 시설, amount는 실제 피해다. 첫 원시핵 타격이 공성 예고로 피해를 보류하면 amount는 0이다. sourceId·targetId·entityId·detail·sequence는0, element는-1, hasSourcePosition은0, sourcePosition은(0,0)이다. 같은 본진 구역의 경보는 JSON의 100틱 동안 모으며 소유자별 경보 시점을 저장·승계한다. 소리와 화면 안내는 이 사건만 사용하며 공격자의 좌표·방향을 추정해 표시하지 않는다.
- 건물 kind는 Base0/NatureForge1/EnergyForge2/Collector3/NatureTower4/EnergyTower5/Dome6이다. 타워 이외의 원소 필드는 255다. ghostEndTick은 유령이 아닌 경우 0이다. reaction은 JSON의 반응 순서(v40부터 9종: 기존 6종 뒤에 Fission·Crystallize·StellarFlash)다.
- 시설의 `upgradeRankA`와 `upgradeRankB`는 소유자에게만 보내며 미강화 갈래는 0이다. 수신자는 각 갈래 단계가 그 시설에 있는 단계이고 자기 원시핵 레벨 잠금을 지키는지, 건설 중이 아닌지 확인한다. `nextProductionTick`은 생산 중인 자기 포집기의 다음 지급 틱이다. 건설 중·유령 상태·다른 종류의 시설에서는 0이다. 적 시설의 세 필드는 시야 안에서도 모두 0이다.
- 건설 중인 시설은 시야 필터를 통과한 경우에만 전송한다. constructionEndTick은 완공 시 0이며 Build의 CommandApplied는 착공을 뜻한다.
- 소유 색 목록은 접속 순위에 이미 공개된 소유자와 해당 수신자의 실제 유닛·건물 관측에 필요한 소유자만 포함한다. 유령도 관측된 경우에만 추가하며, 숨겨진 유령의 존재나 위치를 공개하지 않는다. ID는 오름차순이며 소유자 ID와 색은 각각 중복되지 않는다. ID가 15를 넘어도 색 배열 인덱스로 사용하지 않는다. 색은 플레이어 체크포인트에 저장하므로 재접속·디스크 복구·전장 승계에서 유지한다. 색이 없는 기존 저장은 기존 색을 먼저 예약한 뒤 플레이어 ID 순서로 남은 색을 배정한다. 상시 월드 새 입장도 유령이 쓰는 색을 포함해 빈 색을 배정한다.
- 접속 순위는 합산 점수 내림차순, 동점은 플레이어 ID 오름차순이다. 접속 중인 플레이어의 닉네임·ID·합산 점수를 전역 공개한다. 유령과 패배자는 목록에서 빠진다. 위치와 합산 점수의 세부 항목은 상대에게 전송하지 않는다.
- 매20Hz 틱의 사건을 초기화 전에 수집하고10Hz로 묶는다. 같은 틱의 Death→Converted는 Converted 하나로 정리한다. Drop의 targetId는 죽은 유닛, entityId/Core는 생성된 핵이다. Heal/ShieldPulse의 amount는 실제 적용량이다. 여러 틱의 사건이 연결 대기 한도에 닿으면 Attack·Impact·Healed·ShieldPulse 연출을 오래된 것부터 줄인다. 명령·핵 지급·사망·전향·경보 등 확정 사건과 관측 상태를 보존한다. 확정 사건과 관측만으로 한도를 넘으면 해당 연결을 종료한다.
- 전송 시점에 획득한 핵이 수신자의 시야에 있으면 CorePickedUp의 position에 핵의 위치를 담고 entityId/Core로 핵을 식별한다. sourceId는 0, sourceKind는 Unit, hasSourcePosition은 0, sourcePosition은 (0,0), element는 -1이다. 획득한 본인에게 owner를 보내고 다른 관측자에게는 -1을 보낸다.
- 전송 시점에 핵이 시야 밖이면 획득한 플레이어에게만 CorePickedUp을 보내며 원래 eventTick, serial, owner, amount를 유지한다. entityKind는 Core, sourceKind와 targetKind는 Unit, element는 -1이다. entityId, sourceId, targetId, detail, commandSequence, hasSourcePosition은 모두 0이고 두 좌표는 (0,0)이다. 접촉 전향이 인구 상한에 막혀 원소가 핵으로 바뀐 경우도 같은 형태로 닿은 플레이어에게만 보낸다. 클라이언트는 entityId가 0인 이 사건을 자원 획득 안내에 사용하며 전장 효과와 음향은 재생하지 않는다. 두 형태의 amount는 양의 i32 핵 수량을 담은 f32 정수값이다. 2²⁴을 넘는 수량은 f32 변환에서 반올림될 수 있으며 전송값의 상한은 `(float)int.MaxValue`인 2³¹이다.
- 포집기는 정기 지급 시 소유자에게만 CoresProduced를 보낸다. amount는 실제 지급한 양의 정수이며, entityKind는 Building이다. 발행 시점과 전송 시점에 관측한 자기 포집기만 entityId로 식별하며, 전송 전에 시설이 없어졌으면 ID는 0이고 수량은 유지한다. 두 좌표와 sourceId·targetId·detail·commandSequence·hasSourcePosition은 0이고, sourceKind와 targetKind는 Unit, element는 -1이다. 클라이언트는 수량을 자원 획득 표시에 사용하고, 시설 발광은 현재 관측한 ID가 있을 때 재생한다.
- 연쇄·관통·범위·지속 피해는 Impact로 확정한다. 같은 틱의 추가 피해는 피격자별 합으로 표현하고 원인이 다른 경우 공격자·원소·시작점은 비운다. 개별 주 공격의 Attack은 별도로 유지한다. 흡혈도 실제 증가한 체력만 Healed로 보낸다.
- 전송 때 공간 사건이 **현재** 카메라 또는 원형 시야에 있는지 다시 검사한다. 숨겨진 공격자의 ID·소유자·원소·시작점을 제거한다(sourceId0/owner-1/element-1/hasSource0/sourcePosition0). 허용된 피격 위치만 남길 수 있다. 지형 탐색 기록은 사건의 공개 여부에 영향을 주지 않는다.
- 신뢰 프레임은 모든 길이·enum·ID 오름차순·위치·인구 합·시간·serial을 검증한 뒤 대기한다. 미래 fog revision이 준비될 때까지 **모든 결과 프레임**을 보존한다. 과거 revision의 완료 프레임은 자기 상태·ID 결과만 소비하며 `SpatialReady=false`로 이전 공간/VFX/음향 재생을 막는다.
- 미완성 신뢰 프레임을 다음 프레임으로 조용히 덮어쓰지 않는다. 연결당 미확인 전송/수신 대기는 **2초 또는1MiB**를 초과하면 연결을 종료한다. 서버는 LiteNetLib DeliveryEvent로 ACK 완료량을 추적한다. 결과를 버리고 연결을 유지하지 않는다.
- 매10Hz 프레임의 자기 수치는 도메인의 누적값이다. 신규 아군 전향 비율은 converted/(trained+converted), 초기3기 제외, 분모0은 N/A다.
- `rallyingCount`는 합류 중인 전체 증원 수다. `garrison`은 수비대에 합류한 인원과 합류 중인 증원의 합이므로 수비대의 합류 인원은 `garrison - rallyingCount`다. `rallyingCount`가 0 미만이거나 `garrison`보다 크면 본문을 거절한다.
- `garrisonArrivals`는 증원 상태에서 목적 분대에 실제로 합류한 누적 인원이다. 전사·즉시 전향으로 인구만 바뀌면 이 값은 증가하지 않는다.

## 실패와 실행

JoinFailure는 None0/Malformed1/VersionMismatch2/DataMismatch3/InvalidElement4/WorldFull5/InvalidNickname6/InvalidResumeKey7/AlreadyConnected8/RoomStarted9/StorageUnavailable10이다. LobbyError는 NotHost1/NotReady2/SpawnFailed3/InvalidState4/InvalidPacket5/RoomFull6/ColorTaken7이다. CommandAdmission은 Accepted0/UnknownPlayer1/InvalidInput2/StaleSequence3/RateLimited4/QueueFull5다. 형식 오류의 거절 sequence는 0일 수 있다. CommandFailure는 None0/InsufficientCores1/PopulationCap2/Busy3/NotUnlocked4/InvalidPlacement5/BuildingLimit6/MaxLevel7/TrainingNotWaiting8/RecallInterrupted9/WaypointLimit10/NotInRoster11/SplitUnavailable12이다.

서버와 클라이언트를 함께 갱신하는 절차는 [README](../README.md)를 따른다. 이전 M3 측정값은 [M3 검증](Reports/2026-11-03-m3-validation.md)에 있다.

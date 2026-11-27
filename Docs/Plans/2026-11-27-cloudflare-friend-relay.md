# Cloudflare 무료 친구 중계 구현 계획

사용자 PC와 5번 실행기가 꺼져 있을 때도 친구가 Windows 게임에서 방을 만들고 합류할 수 있게 한다. 이후 경기 계산과 시야 판정은 방장이 실행하는 .NET 방 서버에서 처리한다. Cloudflare에서는 무료 Workers와 SQLite 기반 Durable Objects를 사용한다.

## 구현

- `client/Tools/CloudRelayWorker`에 계정 인증과 방 목록을 맡는 객체, 방별 연결을 맡는 객체를 배포한다. 현재 인터넷 방의 HTTPS와 WSS 메시지 형식을 유지한다. 비밀번호, 일회용 입장권, 방장 승계와 마지막 플레이어 퇴장의 정리 동작을 검증한다.
- Windows 자동 패키징에 Cloudflare의 고정 접속 주소를 넣는다. 사용자 PC에서 5번을 실행할 필요 없이 게임이 이 주소의 중계에 연결한다. 방을 만들 때 기존의 동봉 서버를 시작한다.
- 새 Worker 주소로 Windows 빌드를 한 번 만들고 배포 파일을 확인한다. 배포된 Worker에 `--host-room` 방 서버와 별도 계정의 클라이언트들이 연결해 방 목록, 잠긴 방 입장, 플레이 시작, 입력·상태 교환, 방장 이전과 방 정리를 검증한다. 로컬 5번 중계에 기대는 요청은 검증에서 제외한다.

## 참고와 검증 범위

- 2026-11-27 기준 [Cloudflare Durable Objects WebSockets](https://developers.cloudflare.com/durable-objects/best-practices/websockets/)와 [Cloudflare의 예제](https://github.com/cloudflare/workers-chat-demo)는 연결 수명과 상태 저장에 참고했다. 계정, 입장 검증과 게임 프레임은 프로젝트의 기존 프로토콜을 적용한다. 외부 샘플 코드는 포함하지 않는다.
- [무료 한도](https://developers.cloudflare.com/durable-objects/platform/pricing/)를 기준으로 게임 메시지마다 영구 저장을 하는 경로를 피한다. 친구 테스트에서 관찰한 사용량과 동시 접속 한계는 검증 결과에 구분해 기록한다.

## 2026-11-27 검증 결과

- Worker 단위 테스트 18개, .NET 직렬 테스트 1,060개, Unity EditMode 접속 주소 테스트 26개를 통과했다. 로컬 Workerd에서 SQLite 계정, 잠긴 방의 비밀번호, WSS 양방향 전달도 확인했다.
- Cloudflare에서 Windows 빌드에 동봉된 방 서버와 테스트 클라이언트 두 개로 잠긴 방을 만들고 입장해 게임을 시작했다. 정상 퇴장과 방 서버 강제 종료에서 모두 세대 1에서 2로 이전했고, 테스트 후 방 목록에서도 정리됐다. 원본 실행 기록은 `.artifacts/cloud-relay-validation/live-20261127-055044-904.json`에 있다.
- Windows x64 빌드와 배포 ZIP을 확인했다. Unity 클라이언트가 빌드에 든 고정 주소로 방 목록을 조회했다. 라이브 플레이 검증은 한 PC의 별도 클라이언트 두 개로 실행했다. 서로 다른 집의 실제 플레이어와 장시간·다방 트래픽은 별도 확인이 필요하다.

# 메인 씬 QA 수정 내역과 검증 결과

[독립 QA 보고서](../Reports/2026-11-27-main-scene-qa-fixes.md)의 수정 순서를 따른다. 각 항목은 기존 실패나 재현 증거를 확보하고, 변경 후 같은 동작을 확인한 뒤 다음 항목으로 넘어간다. 기존 작업 트리의 변경을 보존한다.

## 수정 결과

1. [x] **B13 사람만 참가한 방의 승리 판정.** `NetworkWorld`에서 서버가 확정한 고정 인원 방을 승리 판정에 포함했다. 구형 저장은 인원 값이 0일 수 있어서 저장된 방 종류를 사용한다. 일반·승계·구형 복원 및 LAN을 포함한 집중 테스트 12개와 솔루션 빌드를 통과했다. [구형 방 수정 전](../../.artifacts/main-scene-qa-remediation/victory/legacy-red.trx) · [수정 후](../../.artifacts/main-scene-qa-remediation/victory/focused-legacy.trx)
2. [ ] **S11 최대 부하의 틱 비용.** 표적 탐색, 간격 보정, 핵 줍기, 시야, 상태 복제와 송신 큐를 최적화했다. 6,536기에서 시작한 세 배치의 Release 진단에서 p99가 모두 감소했다. 시뮬레이션 p99 ≤ 10ms는 세 배치에서 초과했고, 서버 틱 p99 ≤ 50ms는 밀집 배치에서 초과했다. 아래에 조건과 수치를 기록했다.
3. [x] **B10·B11 시설과 조명 테스트.** 현재 렌더링 인자와 광원의 유형·ID에 맞춰 테스트를 고쳤다. 기존 실패 19개를 포함해 조명, 시설 효과, 시설 모델, 소유자 색 등 EditMode 테스트 40개가 통과했다. 전장 카메라에서 시설 효과를 눈으로 대조하는 검증은 남아 있다. [조명](../../.artifacts/main-scene-qa-remediation/unity/ElementLocalLightingTests.json) · [시설 효과](../../.artifacts/main-scene-qa-remediation/unity/FacilityEffectsTests.json) · [시설 모델](../../.artifacts/main-scene-qa-remediation/unity/FacilityModelTests.json) · [소유자 색](../../.artifacts/main-scene-qa-remediation/unity/OwnerColorRenderTests.json)
4. [x] **B11 전장 별 밝기.** 메인 전장 2.0과 미리보기 1.3을 따로 검사한다. 메인 카메라가 쓰는 렌더링 값에서 시작 연출이 끝나면 일반 전장의 조명과 별 배치로 돌아오는 것을 확인했다. 자산·시작 카메라·우주 배경 테스트 29개가 통과했다. [씬 자산](../../.artifacts/main-scene-qa-remediation/unity/ClientAssetTests.json) · [시작 카메라](../../.artifacts/main-scene-qa-remediation/unity/MatchOpeningCameraTests.json) · [우주 배경](../../.artifacts/main-scene-qa-remediation/unity/MapTestSpacePreviewTests.json)
5. [x] **F15 음량과 피격 경보.** SFX에 연결된 시설 반복음이 시야 이탈 시 정지하는지 검사했다. 파라미터를 읽을 수 있어도 쓰기가 적용되지 않는 EditMode를 재현한 뒤, 실제 믹서 음량·음소거와 UI 경보의 우선순위·중복 제한을 Editor Play에서 확인했다. 관련 테스트 23개가 통과했다. 실제 출력 장치에서의 청취는 남아 있다. [시설 반복음](../../.artifacts/main-scene-qa-remediation/unity/DefenseHudTests.json) · [경보와 믹서](../../.artifacts/main-scene-qa-remediation/unity/SquadPresentationTests.json) · [Unity AudioMixer API](https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/audio/audiomixer/setfloat)
6. [x] **F16 결과 화면.** 여정 기록이 없을 때 현재 안내와 결과 문구를 검사한다. 기존 화면과 메인 결과 화면에서 기록 버튼·통계가 숨겨지고, 복귀 버튼이 콜백을 한 번 호출했다. 관련 테스트 17개가 통과했다. [결과 화면](../../.artifacts/main-scene-qa-remediation/unity/JourneyPresentationTests.json)
7. [x] **실행 안내.** README에 프로토콜 v35, `T`로 시전하는 기지 전체 철수, 메인 결과 화면의 **방 목록으로** 버튼을 적었다. [README](../../README.md)

## 전체 검증

- .NET 솔루션 빌드에서 경고와 오류가 없었다. 로컬 TLS를 포함한 전체 서버 테스트는 1,059개가 통과했다. [서버 테스트](../../.artifacts/main-scene-qa-remediation/server/full.trx)
- Unity 6000.6.0f1에서 컴파일 오류와 경고가 없었고, EditMode 전체 410개가 통과했다. 이 실행에 Editor Play로 전환하는 믹서 검사와 화산 지형 캡처 테스트가 포함됐다. [컴파일](../../.artifacts/main-scene-qa-remediation/unity/journey-recompile.json) · [Unity 전체 테스트](../../.artifacts/main-scene-qa-remediation/unity/full-editmode.json)
- Windows Player 두 대의 외부망 경기, 실제 전장에서의 시설·별 밝기 육안 대조, 출력 장치 청취는 남아 있다. [검증 기준](../Rules/workflow.md#작업별-검증)

## S11 Release 진단 결과

S11의 공간 탐색은 기존 `SpatialGrid`를 재사용한다. 고정 격자에서 밀집 구역에 후보가 몰리는 경우의 분할과, 거리 하한으로 탐색을 줄이는 원리를 참고했다. [Game Programming Patterns의 공간 분할](https://github.com/munificent/game-programming-patterns/blob/master/book/spatial-partition.markdown) · [Box2D의 공간 계층 탐색](https://box2d.org/documentation/group__tree.html)

시드 1, 참가자 15명과 총 6,536기에서 시작했다. 수정 전후 모두 워밍업 10틱 뒤 배치마다 100틱을 쟀다. 분산과 밀집은 측정 틱마다 같은 규모로 재생성했다. 연속은 전투 결과를 이어 갔으며 마지막에는 양쪽 모두 1,396기가 남았다. [수정 전 진단](../../.artifacts/main-scene-qa-20261127/server/diagnostic/diagnostic.log) · [수정 후 진단](../../.artifacts/main-scene-qa-remediation/performance/combined-3-diagnostic.log)

| 배치 | 시뮬레이션 p99 · 목표 10ms 이하 | 서버 틱 p99 · 목표 50ms 이하 |
| --- | ---: | ---: |
| 분산 | 25.307 → 20.516ms | 34.639 → 23.241ms |
| 밀집 | 90.396 → 52.743ms | 157.055 → 93.011ms |
| 연속 | 52.922 → 26.878ms | 95.374 → 41.087ms |

밀집에서 표적 선정 평균은 39.558ms에서 5.245ms로 줄었다. 수정 후에는 전투에 11.235ms, 오라 계산에 6.769ms, 복제에 23.820ms가 들었다. 월드를 99회 재생성하는 밀집 진단에서 시뮬레이션 틱당 할당은 63.4kB에서 431.7kB로 늘었고, 복제를 포함한 틱 전체 할당은 69.5MB에서 35.1MB로 줄었다. 10,000틱 정식 검증과 외부망 전송 검증은 남아 있다. [단계별 계측](../../.artifacts/main-scene-qa-remediation/performance/combined-3-diagnostic.log)

세 배치에서 8틱씩 재생해 계측 시간을 제외한 저장 상태와 전송 패킷의 해시가 수정 전후 24틱 모두 일치하는 것을 확인했다. 독립 리뷰에서 접속 종료 시 복제 저널 배열의 반환을 놓치는 경로를 찾았다. 저널을 연결이 직접 소유하게 한 뒤 복제 집중 테스트 73개와 패킷 바이트 비교를 다시 통과했다. [재생 비교](../../.artifacts/main-scene-qa-remediation/performance/replay/combined-3.txt) · [복제 집중 테스트](../../.artifacts/main-scene-qa-remediation/replication/dotnet-test-phase3.log) · [패킷 비교](../../.artifacts/main-scene-qa-remediation/replication/probe-phase3.log)

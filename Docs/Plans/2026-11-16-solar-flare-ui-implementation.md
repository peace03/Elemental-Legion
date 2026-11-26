# 태양 플레어 UI 디자인과 연출 구현 계획

2026-11-16 · Elemental Legion · 2026-11-17 미리보기 승인 및 플레이 씬 적용 완료

> 이 문서는 다음 작업의 구현 계획이다. 먼저 `SolarFlareUiPreview.unity`에서 직접 클릭해 확인할 수 있게 만든다. 사용자가 그 테스트 결과를 보고 플레이 화면 적용을 승인하면 [작업 5](#작업-5--승인한-연출을-플레이-화면에-연결한다)로 넘어간다.
>
> 구현 담당은 [프로젝트 작업 절차](../Rules/workflow.md)와 다음 채팅의 실행 방식에 맞는 `superpowers:executing-plans` 또는 `superpowers:subagent-driven-development`를 따른다. 체크 항목은 결과를 확인한 뒤 완료로 표시한다.

**목표** 클릭한 지점에서 청록빛 플레어가 분출하고, 빛줄기가 닿은 곳부터 창의 테두리와 바탕이 만들어진다. 창이 열린 뒤에는 같은 빛줄기가 모서리를 지나 다음 면으로 이어진다.

**구조** C#이 입력 위치와 창 둘레의 경로, 재생 시점을 계산한다. uGUI Canvas의 셰이더가 빛줄기의 이동과 창 바탕의 드러남을 처리하고, TextMeshPro가 제목·버튼·수치를 표시한다. 먼저 고정된 데이터로 테스트 씬을 구성한 뒤, 승인받은 프리팹과 재질을 기존 화면에 연결한다.

**기술** Unity 6000.6.0f1, URP 17.6.0, uGUI 2.6.0, Input System, TextMeshPro. [프로젝트 버전](../../client/ProjectSettings/ProjectVersion.txt) · [패키지 목록](../../client/Packages/manifest.json) · [Unity의 Canvas 셰이더 설명](https://docs.unity.com/en-us/engine/6000.3/manual/materials-and-shaders/built-in/shaders-in-universalrp/prebuilt-shader-graphs-urp/canvas)

## 시안 인덱스

| 자료 | 시안에서 확인할 부분 |
| --- | --- |
| [전투 HUD와 포집기 카드](../Art/Concepts/2026-11-16-solar-flare-ui/01-combat-hud-typography.png) | 작은 화면 요소의 배치, 시설 옆 정보창의 플레어, 제목·주요 숫자의 각진 획 |
| [Tab 현황판](../Art/Concepts/2026-11-16-solar-flare-ui/02-tab-dashboard-typography.png) | 큰 창을 감싸는 청록빛, 어두운 바탕, 분대 표와 원소 구성의 읽기 순서 |
| [전투 HUD 플레어 GIF](../Art/Concepts/2026-11-16-solar-flare-ui/01-combat-hud-flare-loop.gif) | 카드의 모서리에서 휘고 흩어지는 얇은 빛의 결 |
| [현황판 플레어 GIF](../Art/Concepts/2026-11-16-solar-flare-ui/02-tab-dashboard-flare-loop.gif) | 큰 창의 플레어 밀도와 밝기. GIF의 4.8초 반복은 질감 참고이며, 실제 현황판의 잔흐름은 아래 7~9초 조건을 사용한다. |

## 화면 디자인과 발동 조건

- 기존 전장 화면을 바탕으로 자원, 본진, 미니맵과 분대 버튼을 배치한다. 테두리는 청록색 빛줄기가 겹쳐 유기적인 윤곽을 만들고, 정보를 표시하는 면은 어두운 청록색으로 받친다. 양성·건설은 하단 버튼으로 열고, 시설 카드는 선택한 대상 옆으로 투사한다. 원소 안내 카드에도 같은 테두리와 글자 스타일을 사용한다.
- 제목과 핵·체력·분대의 주요 숫자는 각진 획, 넉넉한 자간, 밝은 청록빛으로 강조한다. 작은 설명·표·버튼은 획과 한글 받침이 떨어져 보이도록 발광을 낮춘다. 기존 `LegionUiSDF`를 바탕으로 제목의 두께·자간·발광을 맞춰 시안과 비교한다. 획 모양을 더 조정해야 한다면 글리프와 라이선스를 확인한 표시용 글꼴을 이 테스트 씬에서 먼저 비교한다. [현재 TMP 글꼴](../../client/Assets/_Project/Settings/UI/LegionUiSDF.asset) · [UI/UX Pro Max 가독성 기준](../../.agents/skills/ui-ux-pro-max/SKILL.md) · [외부 자료 규칙](../Rules/reuse.md)
- 분대 구성과 원소 구성은 현황판에서 읽는다. 전장의 숫자 조합은 기존대로 최대 3기를 보낸다. 양성·건설의 사거리·공격력 표기, 시설의 가동 상태·강화·기억 표기, 재화·경보·단축키는 기존 데이터와 입력 경로를 사용한다. [현재 게임 규칙](../Rules/gameplay.md) · [UI 조작 계획](2026-11-11-ui-controls.md)

| 상황 | 보여 줄 움직임 |
| --- | --- |
| 양성·건설·현황 버튼을 누르거나 시설을 클릭해 창을 연다 | 입력을 받아들인 화면 좌표에서 분출한다. 빛이 새 창의 가장 가까운 가장자리에 닿아 둘레를 그리며 창을 만든다. |
| 창이 열린 채 머무르거나 시설 카드를 클릭해 고정해 둔다 | 주된 빛줄기가 약한 밝기로 계속 같은 방향으로 흐른다. 현황판은 한 바퀴 **7~9초**가 목표다. 주된 빛이 모서리를 넘어가는 동안 가는 잔가지가 잠깐 바깥으로 퍼졌다 사라진다. |
| 마우스를 시설이나 원소 위에 올린다 | 기존 정보 안내가 표시된다. 시설의 클릭 분출은 첫 고정 또는 다른 시설로 고정 대상을 바꿀 때 한 번 발동한다. |
| 작은 HUD를 보는 중이다 | 고정 HUD는 묶음마다 바깥 테두리 하나에 은은한 청록빛이 흐른다. 분대를 고르면 선택 상태를 표시하고, 실제 전송이 확정되면 빛이 출발 칸에서 도착 칸까지 이어진 뒤 도착 칸만 잠깐 밝아진다. 경보는 아이콘·문구·상태색으로 읽힌다. |
| `Tab` 또는 키보드로 창을 연다 | 해당 버튼의 화면 중심에서 시작하는 것을 시안 기본값으로 삼는다. 현황판은 `Tab`을 누르는 동안 열리고 손을 떼면 닫힌다. 현황 버튼을 클릭해 연 경우 기존 닫기 동작을 사용한다. |
| `UI 동작 줄이기`를 켠다 | 완성된 창과 정적 윤곽을 바로 표시한다. 선택·경보는 상태색·아이콘·문구로 표현한다. 재생 중에도 전환할 수 있다. |

## 클릭부터 창이 완성될 때까지

아래 시간은 테스트 씬 인스펙터의 초기값이다. 전체 열기 **0.30초**, 현황판 잔흐름 **8초**로 시작해 화면을 보고 조정한다. 둘레 방향은 시계 방향을 시안 기본값으로 잡는다.

| 시간 | 화면에서 일어나는 일 |
| --- | --- |
| 0.00~0.06초 | 클릭한 자리에서 작은 청록색 분출이 시작한다. |
| 0.04~0.12초 | 분출에서 나온 빛줄기가 짧은 곡선을 그리며 창 가장자리까지 이어진다. |
| 0.10~0.28초 | 닿은 위치부터 강한 빛이 모서리를 지나 테두리를 만든다. 그 뒤를 따라 어두운 바탕이 펼쳐진다. 모서리마다 얇은 잔가지가 잠깐 밖으로 뻗는다. |
| 0.16~0.30초 | 드러난 바탕 위에 제목과 버튼이 선명해진다. 닫기·취소는 열린 요청을 받은 시점부터 작동한다. |
| 0.30초 이후 | 밝은 빛은 잦아들고 테두리의 잔흐름으로 이어진다. |

현황 버튼처럼 창을 비동기로 읽는 경우에도 클릭 지점의 분출은 요청을 수락한 프레임에 시작한다. 창의 배치가 확정되면 보관해 둔 클릭 좌표에서 연결선을 잇고, 그때부터 창을 만드는 시간을 센다. 로딩 중 닫힘·접속 종료·포커스 상실로 요청이 취소되면 연결선도 정리한다.

## 현재 코드와 변경 경계

| 역할 | 확인한 코드와 다음 작업의 연결 위치 |
| --- | --- |
| 공통 화면 틀 | [ObservatoryUi](../../client/Assets/_Project/Scripts/Runtime/UI/ObservatoryUi.cs)의 `Button`은 좌표 없는 `Action`으로 열기를 전달한다. [LegionUiFrame](../../client/Assets/_Project/Scripts/Runtime/UI/LegionUiFrame.cs)의 `Pulse`는 여덟 구간을 매 프레임 갱신한다. 새 효과는 승인한 화면에 명시적으로 붙인다. |
| 양성·건설 | [CombatHud.Panels](../../client/Assets/_Project/Scripts/Runtime/UI/CombatHud.Panels.cs)의 `BuildManagementPanels`, `SetPanel`. 유효한 열기 요청에 좌표를 함께 전달한다. 같은 버튼으로 닫는 경우에는 개방 연출을 종료한다. |
| 현황 | [CombatHud.Layout](../../client/Assets/_Project/Scripts/Runtime/UI/CombatHud.Layout.cs)의 현황 버튼에서 `DashboardRequested`가 [ClientBootstrap](../../client/Assets/_Project/Scripts/Runtime/Bootstrap/ClientBootstrap.cs)을 거쳐 [ClientFlow](../../client/Assets/_Project/Scripts/Runtime/Bootstrap/ClientFlow.cs)의 `OpenDashboard`, `OpenOverlay`로 이어진다. `PlayerDashboard`를 추가 로드한 뒤 [ClientScreen](../../client/Assets/_Project/Scripts/Runtime/UI/ClientScreen.cs)의 `BuildDashboard`로 화면을 만든다. |
| 시설·원소 카드 | [ConstructionPanel](../../client/Assets/_Project/Scripts/Runtime/UI/ConstructionPanel.cs)의 `TickPointer`가 실제 입력 좌표와 레이를 읽는다. [ElementTooltip](../../client/Assets/_Project/Scripts/Runtime/UI/ElementTooltip.cs)의 `WorldInfoCards.ShowClickedBuilding`과 `TickPointer`가 고정 선택을 판정하고, [BuildingTooltip](../../client/Assets/_Project/Scripts/Runtime/UI/BuildingTooltip.cs)의 `Project`가 시설 카드 위치를 확정한다. |
| 접근성·경보 | `ClientFlow.ApplyPreferences`와 `ObservatoryUi.ApplyMotion`에서 `UI 동작 줄이기`를 적용한다. 분대 선택·본진 경보는 [CombatHud.Squads](../../client/Assets/_Project/Scripts/Runtime/UI/CombatHud.Squads.cs)와 [CombatHud](../../client/Assets/_Project/Scripts/Runtime/UI/CombatHud.cs)의 기존 신호를 사용한다. |
| 씬과 캡처 | 플레이 전장은 [Legion.unity](../../client/Assets/_Project/Scenes/Legion.unity)와 [LegionClient.prefab](../../client/Assets/_Project/Prefabs/LegionClient.prefab)에서 구성한다. [UiPreviewRenderer](../../client/Assets/_Project/Scripts/Editor/UiPreviewRenderer.cs)는 임시 씬에 정지 화면을 만드는 도구다. 기존 `SurfaceFlare`와 `SurfaceReducedMotion` 캡처에서 이전 `flareProgress`에 접근하는 경로를 통합 때 함께 확인한다. |

테스트 승인 전 변경 범위는 **신규 테스트 씬, 그 씬이 참조하는 신규 UI 코드·재질·텍스처·프리팹, 관련 테스트**로 한정한다. 플레이 씬·기존 프리팹·런타임 연결·배포 Scene List 적용은 작업 5의 범위다. 시작할 때 기존 작업 트리의 변경을 기록해, 테스트 씬 작업이 플레이 경로에 추가한 차이만 판별한다. 서버와 `gamedata.json`은 기존 관측과 판정의 원본을 사용한다.

## 작업 1 · 테스트 씬을 열고 직접 조작한다

**새 파일** `client/Assets/_Project/Scenes/Preview/SolarFlareUiPreview.unity`, `client/Assets/_Project/Scripts/Runtime/UI/SolarFlare/SolarFlareUiPreview.cs`와 대응 `.meta`.

- [x] Unity Editor에서 테스트 씬을 만들고 `Screen Space - Overlay` Canvas, `CanvasScaler`, `EventSystem`과 `InputSystemUIInputModule` 하나를 둔다. `EditorBuildSettings.asset`의 활성 Scene List 밖에서 직접 연다.
- [x] 현재 게임의 바닥·시설 외형과 카메라 구도를 참고해 원시핵과 포집기가 보이는 고정 장면을 구성한다. HUD의 예시 데이터는 핵 128, 인구 28/100으로 고정한다. UI 생성에는 `ObservatoryUi`와 `RuntimeUiControls`를 재사용한다. `LegionClient`의 시각 요소를 참조할 경우 테스트 인스턴스에서 `ClientBootstrap.Start`가 실행되지 않도록 구성한다.
- [x] 양성·건설·현황 버튼 클릭, `Tab` 누름·해제, 포집기 클릭, `Esc` 닫기가 한 씬에서 각각 동작하게 한다. 테스트 조작으로 분대 선택, 본진 경보, `UI 동작 줄이기`를 전환할 수 있게 한다. 테스트 설정과 값은 장면 안에서만 사용한다.
- [x] Editor에서 씬을 직접 열어 Play하면 위 조작을 재현할 수 있고, 접속이나 월드 시작 없이 화면이 표시되는지 확인한다.

## 작업 2 · 둘레를 흐르는 플레어 재질을 만든다

**새 파일** `client/Assets/_Project/Scripts/Runtime/UI/SolarFlare/SolarFlareGraphic.cs`, `client/Assets/_Project/Shaders/SolarFlareUi.shader`, `client/Assets/_Project/Materials/UI/SolarFlare/SolarFlareUi.mat` 및 효과의 투명 질감. 경로·거리 검사는 `client/Assets/_Project/Tests/EditMode/SolarFlareUiTests.cs`에서 추적한다.

- [x] `SolarFlareGraphic`은 `MaskableGraphic`으로 얇은 띠를 그린다. 창 크기나 모서리 반경이 바뀔 때 로컬의 둥근 둘레를 구성하고, 각 정점의 UV에 둘레의 누적 거리와 띠 안쪽·바깥쪽 위치를 담는다. `PerimeterLength`와 `FindNearestDistance(Vector2 localPoint)`로 창 효과에 전체 길이와 출발 위치를 전달한다. 닫히는 구간의 정점은 처음과 끝 거리를 따로 가져 셰이더에서 자연스럽게 이어지게 한다.
- [x] 셰이더는 창 둘레의 거리로 빛줄기를 움직인다. 얇은 청록색 줄기의 밝은 부분은 직선과 모서리에 걸쳐 같은 속도로 지나간다. 흐름의 결은 같은 질감을 조금 다른 시점으로 두 겹 샘플링해 반복 경계를 자연스럽게 섞는다. 이 방법은 플로맵 자료의 원리를 참고해 프로젝트의 UI 코드로 작성한다. [Valve의 흐름 표현 발표](https://cdn.steamstatic.com/apps/valve/2010/siggraph2010_vlachos_waterflow.pdf)
- [x] 모서리 가까이에서만 바깥 방향으로 가는 잔가지를 드러내고, 주된 빛줄기가 지나가면 잦아들게 한다. 청록색 발광은 그려진 띠와 투명한 여백에서 합성하고, 콘텐츠는 별도 위젯에 표시한다.
- [x] 시간 값으로 재질을 갱신하고, 시간 변화만으로 UI 메시나 텍스트를 다시 만들지 않는다. 재질 값이 창 사이에 섞이지 않도록 재생 대상에 필요한 참조를 초기화 때 확보해 재사용하고, 종료할 때 정리한다. 연출은 현재 UI의 화면 배율과 마스크를 따른다. [Unity의 UI 성능 가이드](https://create.unity.com/Unity-UI-optimization-tips)
- [x] `SolarFlareUiTests`의 `FlowKeepsSpeedAcrossCornersAndWrap`에서 가로로 긴 창과 작은 카드의 둘레 길이, 모서리 진입·이탈, 처음과 마지막 지점의 반복을 검사한다. 각 창에서 동일한 시간 간격 동안 직선과 코너를 이동하는 둘레 거리가 같고, 루프 경계에서 빛이 순간 이동하지 않아야 한다.

## 작업 3 · 한 번의 클릭으로 창을 만든다

**새 파일** `client/Assets/_Project/Scripts/Runtime/UI/SolarFlare/SolarFlareWindowEffect.cs`, `client/Assets/_Project/Prefabs/UI/SolarFlare/SolarFlareWindowEffect.prefab`. 검증은 작업 2의 테스트에 추가한다.

- [x] `SolarFlareWindowEffect.BeginOpen(Vector2 screenOrigin)`으로 열기 요청을 받아 분출을 시작하고, 레이아웃이 준비되면 `RevealWindow(RectTransform window)`로 창까지 이어 그린다. 분대 선택·경보에는 `PlayAccent(Vector2 screenOrigin)`을 쓴다. `SetReducedMotion(bool enabled)`와 `Stop()`으로 동작 줄이기와 취소를 처리한다. 각 연출은 UI의 비스케일 시간으로 재생한다.
- [x] UI 버튼은 수락된 포인터 클릭의 `PointerEventData.position`을 한 번 취한다. 시설은 클릭 판정에 사용한 `cursor`를 저장한다. 화면 좌표를 대상 Canvas의 로컬 좌표로 바꾸고, 창의 최종 경계에서 가장 가까운 점을 구한다. 키 입력으로 열면 표의 기준점을 사용한다.
- [x] 창의 바깥 레이어에 화면 좌표를 따르는 분출과 연결선을 그리고, 창에 붙은 효과는 그 경계부터 진행한다. 배경 드러남은 창 모양 안에서 따로 마스크하며, 진행이 끝나면 완성된 테두리에서 약한 흐름을 바로 이어받는다. 연출 그래픽은 `raycastTarget=false`로 둔다. 창의 입력 경계와 닫기는 첫 프레임부터 활성화하고, 기능 버튼은 화면에 표시되는 시점부터 입력을 받는다.
- [x] 수락한 클릭 한 번에 열기 요청도 한 번 전달한다. 큰 창을 연다고 실제 클릭과 같은 프레임에 재차 `onClick`을 호출하지 않는다. 시설 호버에서 클릭 고정으로 전환할 때는 분출을 한 번 재생하고, 계속 들어오는 체력 갱신·카드 내부 클릭·재투영에는 기존 재생을 유지한다. 연속 전환·닫기·시야에서 사라짐·화면 전환 시 이전 효과를 정리한다.
- [x] 테스트 씬에서 현황판의 준비가 늦어지는 상황을 재현한다. 열기 요청이 취소되거나 교체되면 준비 완료 콜백과 함께 이전 효과를 정리한다. `OpenKeepsExactClickUntilLayoutReady`에서 마우스를 옮긴 뒤에도 최초 좌표를 쓰는지 검사하고, `CancelledOpenDoesNotReveal`에서 키를 떼거나 `Esc`로 취소한 요청이 준비 완료 뒤에도 다시 나타나지 않는지 확인한다.
- [x] 인스펙터에서 열기 시간, 잔흐름 한 바퀴 시간, 펼침 폭, 밝기, 모서리 잔가지 세기, 글자 강조를 조정할 수 있게 한다. 값과 단위는 한글 Tooltip으로 표시한다. 화면 배율 변화와 연속 열기를 확인하고, `ReducedMotionShowsCompletedWindow`로 재생 중 동작 줄이기를 켰을 때 효과가 정리되고 창이 완성되는지 검사한다. [Unity 설정 규칙](../Rules/unity.md)

## 작업 4 · 사용자에게 테스트 씬을 전달한다

**여기서 플레이 씬 적용 전 사용자 확인을 받는다.** Unity Hub에서 `client/`를 열고 Project 창의 `Assets/_Project/Scenes/Preview/SolarFlareUiPreview.unity`를 더블클릭한 뒤 Play를 누르면 된다.

| 조작 | 통과 기준 |
| --- | --- |
| 양성 버튼의 왼쪽과 오른쪽을 따로 클릭 | 클릭한 두 지점이 분출 위치로 구분된다. 최초 분출 중심은 해당 화면 좌표에서 2px 이내이고, 빛줄기가 열린 창 가장자리까지 이어진다. |
| 건설 버튼 클릭, 건설 창 열린 상태에서 시설 클릭 | 창 전환이 한 번 일어나고 새 카드가 가까운 쪽에 펼쳐진다. 배치 미리보기는 우클릭으로 취소한 뒤 시설을 선택한다. |
| 시설 호버 후 같은 시설을 클릭하고, 다른 시설로 빠르게 전환 | 호버는 정보 표시, 클릭은 분출 1회로 느껴진다. 연달아 선택하면 마지막 대상 옆의 카드와 빛만 화면에 남는다. |
| 현황 버튼의 가장자리를 클릭해 열고 이어서 `Tab`으로 열기·해제 | 클릭으로 열면 실제 클릭 지점, 키로 열면 버튼 중심에서 시작한다. 현황판의 약한 흐름은 7~9초에 한 바퀴를 돌고, 손을 떼면 창과 효과가 함께 닫힌다. |
| 창의 모서리를 따라 빛을 본다 | 같은 빛줄기가 모서리 다음 면까지 이어지고, 가는 잔가지가 짧게 퍼진다. 시작점으로 돌아올 때 멈춤이나 갑작스러운 점프가 없다. |
| 창 열기 도중 `Esc`, `Tab` 해제, 동작 줄이기 전환 | 닫힌 요청에서 분출이 다시 생기지 않는다. 동작 줄이기는 정적인 창을 바로 표시하며, 선택 상태와 경보를 명확히 읽을 수 있다. |
| 시설을 화면 좌우 끝에 두거나 창이 겹칠 때 확인 | 제목·상태·강화·닫기가 화면 안에서 읽힌다. 장식이 버튼이나 전장 입력을 가로채지 않고, 활성 UI 버튼 클릭은 이동으로 이어지지 않는다. |

- [x] `1920×1080 / UI 100%`와 `1280×720 / UI 110%`에서 평상시 HUD, 클릭 순간, 펼침 중, 완성, 동작 줄이기 화면을 남긴다. 일반 글자는 플레어가 가장 밝을 때에도 대비 **4.5:1**을 기준으로 확인한다. 필수 글자 잘림·누락, 활성 컨트롤의 겹침은 0건이어야 한다.
- [x] Unity Test Runner의 **EditMode**에서 `ElementalLegion.Client.Tests.SolarFlareUiTests`를 통과시킨다. 같은 테스트 씬에서 정적/재생 상태의 Canvas 갱신, 드로 콜, CPU·GPU 프레임 시간, GC 할당을 조건과 함께 비교한다. 매 프레임 형상이 바뀌는지와 연출 종료 후 잔류 객체를 확인한다. [작업별 검증 기준](../Rules/workflow.md#작업별-검증)
- [x] 사용자에게 씬 경로, 직접 확인할 조작, 클릭부터 완성까지 끝이 포함된 짧은 영상, 두 해상도의 캡처, 확인한 제한을 전달한다. 사용자 승인은 이 테스트 결과의 **표현과 타이밍을 실제 플레이 화면에 적용한다는 답변**으로 기록한다.

### 2026-11-16 미리보기 검증

- Unity 6000.6.0f1에서 [미리보기 씬](../../client/Assets/_Project/Scenes/Preview/SolarFlareUiPreview.unity)을 열어 Play했다. 포집기 두 개와 원시핵은 기존 시설 카탈로그의 메시·재질로 배치했다. 현황판의 취소를 재현할 수 있도록 시험용 대기 시간을 0.23초로 두었다.
- Editor 컴파일은 오류·경고 0건이다. Unity Test Runner의 EditMode는 전체 256/256, `SolarFlareUiTests`는 6/6 통과했다. 양성 버튼의 왼쪽과 오른쪽, 시설 클릭, `Tab`의 분출 위치를 실제 Game 뷰에서 확인했다. 시작 좌표 오차는 표본에서 0.001px 미만이었다. 건설 배치 우클릭 취소, 호버에서 클릭 고정, 같은 시설 재클릭, 빠른 시설 전환, 화면 양쪽에서의 카드 배치, `Tab`·`Esc` 취소와 동작 줄이기도 확인했다. [EditMode 검사 코드](../../client/Assets/_Project/Tests/EditMode/SolarFlareUiTests.cs)
- 1920×1080/UI 100%와 1280×720/UI 110%에서 활성 HUD·양성·현황판의 텍스트 잘림과 버튼 중심 가림은 각각 0건이었다. 720p 현황판이 열린 뒤 녹화한 일반 글자 두 곳에서 주변 바탕과의 대비는 4.5:1 이상이었다. 녹화와 두 해상도 캡처는 작업 채팅에 첨부했다. 닫기 버튼은 창이 펼쳐지는 동안에도 바로 쓸 수 있다.
- 1280×720/UI 110%, Unity Editor Game 뷰, Direct3D 11, RTX 3060 Ti에서 같은 현황판의 정적 상태와 잔흐름을 각각 120프레임 관측했다. 동작만 전환하고 0.35초가 지난 뒤 재었다. 정적/잔흐름 순으로 CPU 메인 스레드 1.87/1.71ms, GPU 0.90/0.90ms, 드로 콜 73/73회, GC 할당 약 10.3/10.3kB였다. 둘 다 `Canvas.BuildBatch` 호출이 없었고, 잔흐름 중 테두리 메시 갱신 요청도 0건이었다. 잔흐름의 환산 주기는 8.00초였다. 닫기 직후 활성 플레어 그래픽 0개를 확인했다. 수치는 이 Editor 세션에서 기록한 프레임당 관측값이다.
- 기존 uGUI 팩터리와 `LegionUiSDF`를 사용했다. Valve 발표의 두 위상 교차 합성을 참고해 텍스처와 셰이더를 새로 작성했다. GitHub UIEffect의 전환 효과와 Asset Store의 Edge Effects도 검토했다. 클릭점부터 둥근 둘레를 따라 이동하는 연출에 맞춰 기존 uGUI 위에 필요한 부분을 구현했다. 스텐실과 사각 클립을 포함한 셰이더 변형은 D3D에서 컴파일을 확인했다. [Valve 발표](https://cdn.steamstatic.com/apps/valve/2010/siggraph2010_vlachos_waterflow.pdf) · [UIEffect 원본](https://github.com/mob-sakai/UIEffect) · [Edge Effects 설명](https://assetstore.unity.com/packages/vfx/shaders/ui-shader-effects-edge-effects-291229)
- 사용자는 2026-11-17에 고정 HUD 테두리를 보정한 프리뷰를 확인하고 작업 5를 승인했다. 분대 전송은 실제로 유닛을 옮겼을 때 도착 칸만 잠깐 강조하기로 했다. [고정 HUD 보정 기록](2026-11-17-solar-flare-hud-flow.md)

## 작업 5 · 승인한 연출을 플레이 화면에 연결한다

- [x] 승인한 프리팹과 재질을 `Legion`의 HUD·양성·건설·시설 및 원소 카드와 `PlayerDashboard`에 연결했다. 플레이 Canvas에 맞춰 표현 길이를 환산했고, 선택한 창의 제목에는 프리뷰와 같은 글자 강조를 적용했다.
- [x] 양성·건설·현황은 수락한 포인터 좌표에서 시작한다. 현황판을 로드하는 동안 분출을 유지하고, 배치가 끝나면 같은 요청으로 창을 펼친다. `Tab` 해제·`Esc`·포커스 이탈·접속 종료·서버 승계를 대기 중인 요청의 취소 조건에 연결했다. 현황판과 상성표는 실제 HUD가 차지한 공간에 맞춰 배치한다.
- [x] 시설의 클릭 선택은 한 번만 처리하고, 투영 위치를 확정한 뒤 빛을 연결한다. 호버와 같은 시설의 재투영은 별도 분출을 만들지 않는다. 고정 카드가 표시되는 동안에는 카드 바탕도 전장 입력을 차단한다.
- [x] 본인 요청의 순번과 일치하고 실제 이동 수량이 양수인 `CommandApplied`로 분대 연출을 시작한다. 두 분대 칸의 실제 위치를 잇고, 도착 칸의 강조는 0.42초 동안 표시한다. `UI 동작 줄이기`에서는 서버 확정 시 도착 칸을 바로 표시한다.
- [x] `LegionClient.prefab`, `ObservatoryUi.ApplyMotion`과 `UiPreviewRenderer`에 새 효과를 연결했다. 프리뷰의 정지 캡처를 보관했고 새 화면을 1920×1080/UI 100%와 1280×720/UI 110%에서 확인했다.
- [x] 계획에 지정한 Unity 테스트를 포함해 EditMode 전체 269건이 통과했다. 서버의 분대 명령·프로토콜·UDP 루프백 59건이 통과했다. [EditMode 검사 결과](../../.artifacts/solar-flare-play/editmode-results.json)

### 플레이 씬 검증

- 실제 `Legion`을 로컬 UDP 서버에 연결해 73개 항목을 확인했다. 1번에서 3번으로 3기를 보냈을 때 서버 수량은 1번 8→5기, 3번 0→3기로 바뀌었다. 빛이 도착한 3번 칸만 강조됐다. 2번 선택은 선택 상태만, 빈 2번 분대의 전송 시도는 거절 문구만 표시했다. [Play 검사 기록](../../.artifacts/solar-flare-play/legion-checks.txt)
- 두 해상도에서 고정 HUD와 실제 현황판을 재생했다. 클릭 시작, 펼쳐짐, 열린 창의 잔흐름, `Tab` 해제와 `Esc` 닫기를 확인했다. 현황판을 열어 둔 채 화면 크기를 바꿔도 창 바탕은 미니맵과 분대 HUD를 가리지 않았다. 시설 카드 위 입력 차단과 동작 줄이기에서의 도착 표시도 실제 Play에서 확인했다.
- `UiPreviewRenderer`에서 고정 HUD 흐름, 동작 줄이기, 분대 전송, 현황판, 본진 경보 캡처를 생성했다. 검증 범위는 Unity Editor와 로컬 서버다. 본진 경보는 Editor 캡처의 재현 상태에서 확인했다.

## 작업 1~4에 전달한 문장

> 태양 플레어 UI 구현 계획의 작업 1~4를 진행해 `SolarFlareUiPreview.unity`를 열어 직접 조작할 수 있게 해줘. 클릭한 지점에서 창이 형성되는 장면과 열린 창의 잔흐름을 보여 주고 사용자 확인을 받아. 플레이 씬 연결은 그 승인 뒤 작업 5에서 진행해.

# Elemental Legion 시범 경기 소개 영상 제작 계획

약 8분 발표의 앞부분에서 **Elemental Legion**을 약 4분 동안 게임 중계 형식으로 소개한다. 메뉴에서 방을 열고 대기실에서 인사하는 장면부터 마지막 승부까지, 두 참가자의 시범 경기 흐름을 따라간다. 뒤이어 약 4분 동안 PPT로 게임을 만든 이유와 기획 과정, AI 활용, 기술과 코드 구조, 문제 해결 사례를 발표한다. 영상의 기획은 사용자와 합의했으며 Codex가 캡처, 해설 대본, 음성, 편집, 렌더링과 최종 재생 확인을 맡는다.

## 상영과 경기 구성

- 영상 제목은 `Elemental Legion`으로 표기한다. 16:9, 1920×1080 MP4, 목표 길이 **3분 55초**로 편집한다. 플레이 캡처는 60fps를 우선 시도하고, 짧은 재생 검사로 최종 프레임 속도를 정한다. 제목 화면에서 약 5초의 발표 전환 여유를 둔다. [Unity 제품 설정](../../client/ProjectSettings/ProjectSettings.asset)
- 같은 빌드의 Windows 실행본 두 개로 촬영용 방을 연다. 플레이어는 서로 다른 소유 색을 고른다. 청록은 먼저 정찰해 원소핵을 모으고, 주황은 포집기와 병력 양성을 거쳐 본진을 압박하는 흐름을 우선 촬영한다. 주력 원소와 모든 결과 표기는 실제 영상과 일치시킨다.
- 중계는 한국어 캐스터 한 명이 맡는다. 대기실에서는 대진과 준비 상태를 짚고, 인게임에서는 참가자가 무엇을 보고 어떤 선택을 했는지 말한다. 전향과 철수 장면에는 실제 색·체력·미니맵 상태를 사용한다. 중계용 그래픽에는 참가자와 소유 색, 필요한 입력, `리플레이`만 표시한다.

## 촬영 순서와 캐스터 대사 초안

아래 시간은 완성본 편집 기준이다. 플레이 중 대기 시간은 줄이되 교전, 전향, `T` 입력과 철수 완료의 인과관계가 이어지게 자른다. 캐스터 대사는 촬영본에서 확인한 행동에 맞춰 확정한다.

| 편집 시간 | 화면과 상황 | 캐스터 대사와 소리 |
| --- | --- | --- |
| 0:00–0:20 | 게임 메뉴에서 `시작하기`를 누른다. `방 찾기 → 방 만들기`를 따라가고, 참가자가 방에 들어오는 순간을 보여준다. | “Elemental Legion 시범 경기입니다. 방이 열렸고, 두 참가자가 대기실에 모였습니다.” 실제 메뉴음 위로 짧게 말한다. |
| 0:20–0:47 | 대기실에서 양쪽이 한 문장씩 인사한다. 주력 원소를 고르는 메뉴와 소유 색, 두 사람의 `준비 완료` 표시를 차례로 보여준다. 대진 그래픽은 채팅창을 피해 배치한다. | “서로 인사를 나눴고요. 왼쪽이 청록, 오른쪽이 주황입니다. 두 참가자 모두 준비됐습니다.” 원소는 화면에 나온 이름으로 한 번씩 소개한다. |
| 0:47–1:01 | 방장이 `게임 시작`을 누른 뒤 빅뱅에서 원시핵과 첫 군단이 나타나는 약 10초를 이어 보여준다. 카메라가 전장 구도로 넘어가고 HUD가 열리는 지점에서 조작 화면으로 전환한다. | “경기 시작합니다.” 이후 잠깐 말을 비우고 빅뱅과 원소 출현 소리를 살린다. |
| 1:01–1:37 | 청록이 분대를 고르고 처음 보는 구역으로 이동한다. 원소핵을 지날 때 획득이 표시되고 자원 수가 바뀌는 장면을 같은 카메라에서 보여준다. | “청록은 먼저 정찰에 나갑니다. 원소핵을 챙겼어요. 이 자원으로 시설을 짓거나 병력을 늘릴 수 있습니다.” |
| 1:37–2:14 | 주황 시점에서 포집기를 배치해 완공된 시설을 보여준다. 양성 메뉴에서 하나를 고른 뒤 원소가 실제로 출발해 분대에 합류하는 장면을 이어 붙인다. 전장 시점과 짧은 확대를 교차한다. | “주황은 본진 쪽에 포집기를 올립니다. 여기서 모은 핵으로 병력을 더 뽑으면, 중앙으로 나갈 때 숫자가 달라지겠죠.” |
| 2:14–2:56 | 두 분대가 만나 사거리 안에서 자동으로 공격한다. 소속이 바뀌는 원소를 같은 샷에서 찾을 수 있게 하고, 필요하면 짧은 리플레이에서 바닥의 소유 색을 짚는다. | “첫 교전입니다. 하나 쓰러졌는데, 어, 소속이 바뀝니다! 방금 전까지 상대 편이던 원소가 이제 이 분대와 함께 싸웁니다.” 발사음과 전향음이 들리도록 전환 앞뒤의 해설을 비운다. |
| 2:56–3:12 | 주황의 공세로 청록 본진에 피격 경보가 뜬다. 미니맵에서 야전 분대가 멀리 있는 것을 보여주고, 원시핵 체력과 수비를 같은 장면에서 확인한다. | “청록의 야전 분대가 멀리 있습니다. 주황이 그 사이 본진에 들어왔어요. 철수하려면 원시핵이 3초를 버텨야 합니다.” |
| 3:12–3:15 | 실제 `T` 입력에 맞춰 `T · 양자 철수`를 표시한다. **시전 3초를 정상 속도로 컷 없이** 보여준다. | 대사를 멈추고 실제 교전음과 철수 효과음을 들려준다. |
| 3:15–3:33 | 성공 직후 새 위치의 원시핵, 시설, 수비대를 보여준다. 같은 스케일의 미니맵 두 컷으로 출발지와 도착지를 대조한다. | “옮겼습니다! 원시핵과 시설, 수비대까지 같이 빠져나갔어요. 이번 경기의 철수권은 여기서 썼습니다.” |
| 3:33–3:50 | 철수 뒤 양쪽이 다음에 하는 행동과 마지막 공세를 보여주고, 촬영한 경기 결과 화면으로 마무리한다. | 실제 승부를 가른 선택을 한 문장으로 말한다. 화면에 나온 결과에 맞춰 승자를 읽는다. |
| 3:50–3:55 | 키아트 또는 실제 전장 위에 `Elemental Legion`과 `PC 실시간 PvP 군단 전략`을 표시한다. | 게임 소리를 짧게 정리하고, PPT 발표가 들어올 자리를 남긴다. |

대기실과 전장을 연결하는 기능은 [방 만들기와 접속](../../README.md#방-만들기와-접속)과 [대기실 채팅 검증](2026-11-27-battle-portraits-and-lobby.md#대기실-채팅)을 따른다. 시작 연출의 구도는 [기존 10초 캡처](../../.artifacts/opening-camera-approach-20261127/legion-opening-camera.mp4)를 참고한다. 전향은 실제 교전에서 확인한 경우를 고른다. 양자 철수는 성공할 때 해당 경기의 철수권을 소진한다. [전향과 철수 규칙](../Rules/gameplay.md)

## 제작 순서와 확인 기준

### 촬영할 경기 확보

- [x] v36 로컬 방에서 두 참가자의 한글 채팅 송수신을 확인하고, 현재 메인 씬의 시작 연출을 촬영했다. [프로토콜](../protocol.md)
- [x] 피격 경보 뒤 두 참가자 중 별빛이 `T`를 입력했다. 3초 시전과 철수 전후의 원시핵, 시설과 수비대가 보이도록 촬영했다.
- [x] 메뉴부터 정찰까지의 편집본에 후반 시범 경기를 이었다. 후반은 두 참가자의 시점을 녹화하고, 전향 때의 소유 색, 철수 입력과 완료, 최종 결과를 원본 시간으로 기록했다. 원시핵 설명창이 철수 연출을 가렸던 구간은 다시 촬영했다.

### Remotion 러프컷과 한국어 해설

- [x] `.artifacts/elemental-legion-showmatch/`에 원본과 편집 자료를 모았다. 후반 원본은 `capture-work/battle-takes/`, 편집 프로젝트는 `remotion/`, 한국어 대사와 음성은 `voice/`에 있다.
- [x] Remotion에서 화면과 게임음을 맞췄다. iArt의 모션 디자인 스킬을 참고해 대진 그래픽, 시점 전환과 전향 리플레이를 만들었다. 참가자의 소유 색을 유지하고 중요한 HUD나 채팅을 가리는지 화면을 확인했다. [Remotion 영상·음향](https://www.remotion.dev/docs/video-and-audio) · [iArt 모션 디자인 스킬](https://github.com/iart-ai/motion-design-skills)
- [x] 실제 화면과 경기 시간을 대조해 한국어 중계 대사를 쓰고 Supertonic 3 `M1` 목소리로 합성했다. 후반에도 같은 목소리를 적용하고 효과음과 해설이 겹치는 구간의 음량과 타이밍을 조정했다. [Supertonic 3 설치와 적용](../third-party.md#메뉴대기실의-한국어-해설)

### 상영본 확인

- [x] `Elemental-Legion-Showmatch.mp4`를 만들고 길이, 해상도, 영상과 오디오 트랙을 확인했다. 두 트랙을 끝까지 디코딩했다.
- [x] 완성본의 주요 화면을 순서대로 확인했다. `T` 시전 3초에는 해설을 쉬고, 두 참가자의 승패 화면과 마지막 제목을 확인했다.
- [ ] 발표 장소의 화면과 스피커로 상영 상태를 확인한다.

### 메뉴~대기실 1차 편집

- [x] 현재 `Legion.unity`, `Title.unity`, `ServerBrowser.unity`를 복사한 프로젝트에서 10컷을 렌더링했다. 같은 PC의 v36 UDP 방에서 별빛과 노을로 접속했다. 두 한글 메시지를 양쪽에서 받고, 별빛은 청록과 물, 노을은 주황과 불로 두 사람 모두 준비된 상태를 확인했다. 이 방에서 받은 상태를 현재 Unity 대기실 UI에 적용했다.
- [x] 0:00–0:47 구간에서 메인 메뉴, 방 목록, 2인 방 생성, 상대 입장, 대기실 채팅, 원소와 색상, 준비 완료를 보여준다. 한국어 캐스터 음성 6개와 게임 BGM·효과음을 편집했다. [대사와 시간](../../.artifacts/elemental-legion-showmatch/remotion/src/opening-cues.json) · [한국어 자막](../../.artifacts/elemental-legion-showmatch/voice/opening.ko.vtt)
- [x] 1920×1080, 30fps, 총 1410프레임을 내보냈다. 실제 MP4에서 영상·음성을 끝까지 디코딩했고, 최종 음원의 해설 6개가 편집에서 정한 시점에 들어 있는 것을 확인했다. `remotion/`에서 `npm.cmd run render:opening`으로 다시 렌더링할 수 있다. [47초 영상](../../.artifacts/elemental-legion-showmatch/out/Elemental-Legion-Menu-Lobby.mp4) · [검증 결과](../../.artifacts/elemental-legion-showmatch/verification/opening-final-report.json)

### 메뉴~대기실 e스포츠 중계 편집

- LCK GEN–BLG 결승 중계의 한국어 자동 자막에서 대진을 호명하는 구간과 첫 세트 직전의 진행을 확인했다. 별빛과 노을의 이름, 원소를 짧게 끊어 읽고 각 선수의 준비 완료 표시 뒤에 멘트를 배치했다. [대진 호명 1:21:26](https://www.youtube.com/watch?v=qQ4QqT20Ibs&t=4886s) · [경기 직전 1:53:33](https://www.youtube.com/watch?v=qQ4QqT20Ibs&t=6813s)
- Supertonic 3의 `M1` 목소리로 멘트 8개를 새로 합성했다. 대기실 인사는 가볍게 읽고, 대진 소개에서는 원소 사이의 호흡을 두며, 마지막 준비 완료에서 음높이와 말의 속도를 올렸다. `voice/synthesize-esports.py`에서 합성하고 `remotion/`에서 `npm.cmd run render:esports`로 출력한다. [중계 대사와 타이밍](../../.artifacts/elemental-legion-showmatch/remotion/src/opening-cues-esports.json) · [한국어 자막](../../.artifacts/elemental-legion-showmatch/voice/esports/opening-esports.ko.vtt)
- 영상은 47초, 1920×1080, 30fps로 출력했다. 전체 영상과 음성을 디코딩했고, 최종 MP4에 멘트 8개가 지정한 프레임에 들어 있는 것을 확인했다. 자막을 제외한 화면을 1차본과 전 프레임 비교한 유사도 SSIM은 0.998868이다. [중계 수정본](../../.artifacts/elemental-legion-showmatch/out/Elemental-Legion-Menu-Lobby-Caster-v2.mp4) · [검증 기록](../../.artifacts/elemental-legion-showmatch/verification/opening-esports-final-report.json)

### 게임 시작부터 첫 분대 이동까지

- 기존 47초 뒤에 별빛 시점의 로컬 2인 경기를 이었다. 0:47.87에 대기실의 `게임 시작`을 누른다. 현재 `Legion.unity`에서 0:48.37부터 10초 동안 빅뱅, 원시핵, 첫 군단 배치를 보여준다. 0:59.73에 `1` 키로 첫 분대를 선택하고 1:01.20에 우클릭으로 이동을 지시한다. 서버 응답과 목적지 도착까지 확인했다. [촬영 기록](../../.artifacts/elemental-legion-showmatch/capture-work/battle-takes/take-main-06/play-report.json)
- 기존 캐스터와 같은 Supertonic 3 `M1`으로 경기 시작, 분대 선택, 이동을 짧게 중계한다. 빅뱅에서는 중계를 쉬고, 게임에 쓰인 VARCO 효과음과 BGM을 편집에서 화면에 맞췄다. [새 장면의 한국어 자막](../../.artifacts/elemental-legion-showmatch/voice/esports/battle/battle-esports.ko.vtt)
- 이어 붙인 영상은 65.77초, 1920×1080, 30fps다. MP4를 끝까지 디코딩했고 기존과 새 중계 멘트 11개가 지정한 시점에 있는 것을 확인했다. Remotion에서 `npm.cmd run render:first-legion`으로 다시 출력할 수 있다. [첫 분대 이동까지 편집한 MP4](../../.artifacts/elemental-legion-showmatch/out/Elemental-Legion-Opening-FirstLegion.mp4) · [최종 검증 기록](../../.artifacts/elemental-legion-showmatch/verification/first-legion-final-report.json)

### 정찰과 첫 원소핵 획득

- 앞 영상과 같은 출발 위치로 로컬 2인 방을 열어 게임 시작부터 정찰까지 한 판을 다시 촬영했다. 별빛의 1번 분대가 정찰 중 자연 생성된 원소핵을 발견한다. 서버에서 획득 이벤트와 잔액 0 → 4를 확인했고, 실제 HUD에 뜨는 `+4`를 화면에 담았다. [촬영 기록](../../.artifacts/elemental-legion-showmatch/capture-work/battle-takes/take-scout-01/play-report.json)
- 연결본의 1:05.77부터 정찰이 시작된다. 1:25.77에 화면 오른쪽의 원소핵을 짚고, 1:29.93에 획득 효과음이 들린다. 기존 `M1` 캐스터가 교전 경고와 핵 발견을 짧게 전한다. 핵을 챙기는 순간에는 음악을 낮추고 획득음 뒤에 해설을 배치했다. [정찰 구간 자막](../../.artifacts/elemental-legion-showmatch/voice/esports/scout/scout-esports.ko.vtt)
- 정찰 클립은 29.53초이고, 메뉴부터 이어지는 영상은 95.30초다. 두 MP4의 전체 디코딩을 확인했고, 연결본에서 해설 16개와 원소핵 획득음의 시점을 대조했다. Remotion에서 `npm.cmd run render:scouting`으로 연결본을 다시 출력할 수 있다. [정찰 클립](../../.artifacts/elemental-legion-showmatch/out/Elemental-Legion-Scouting-FirstCore.mp4) · [메뉴부터 이어지는 영상](../../.artifacts/elemental-legion-showmatch/out/Elemental-Legion-Opening-Scouting.mp4) · [렌더 검증 기록](../../.artifacts/elemental-legion-showmatch/verification/scouting-final-report.json)

### 포집기 건설부터 경기 결과까지

- 기존 메뉴·정찰 편집본에 현재 `Legion.unity`에서 녹화한 후반을 붙였다. 후반은 별빛과 노을의 출발 위치를 유지하고 자원·병력과 별빛의 응집로를 미리 배치한 촬영용 2인 방이다. Windows 실행본 두 개로 각 선수의 화면을 받았고, 서버가 건설·양성·이동·교전·철수와 승패를 판정했다. [촬영 경기 이벤트](../../.artifacts/elemental-legion-showmatch/capture-work/battle-takes/take-finish-04/late-events.jsonl)
- 1:35에 노을 시점으로 전환한다. 포집기의 완공과 첫 생산, 응집로의 불 원소 양성과 1번 분대 합류를 보여준다. 2:21의 교전에서 별빛의 원소 하나가 노을로 전향하고, 같은 장면을 확대해 한 번 더 보여준다.
- 2:59.57에 별빛 본진의 피격 경보가 뜬다. 3:03.53에 실제 `T` 입력을 보여주고 철수가 끝날 때까지 속도나 시점을 바꾸지 않았다. 서버에서 60틱, 3초를 확인했다. 원시핵과 응집로, 수비대 4기가 290.66m 이동하고 야전 분대는 기존 위치에 남았다. 같은 배율의 철수 전후 미니맵을 함께 보여준다. [서버 경기 검증](../../.artifacts/elemental-legion-showmatch/capture-work/battle-takes/take-finish-04/late-proof.json) · [별빛 화면 기록](../../.artifacts/elemental-legion-showmatch/capture-work/battle-takes/take-finish-04/teal-report.json)
- 노을이 이전한 본진을 다시 발견하고 파괴한다. 별빛의 탈락과 노을의 승리 화면을 차례로 보여주며, 3:50부터 5초간 게임 제목을 띄운다. 같은 `M1` 캐스터의 해설을 붙이고, 전향과 철수 순간에는 게임에 쓰인 VARCO 효과음을 들을 수 있도록 해설과 배경 음악의 타이밍을 조정했다. [후반부 자막](../../.artifacts/elemental-legion-showmatch/voice/esports/finish/finish-esports.ko.vtt) · [노을 화면 기록](../../.artifacts/elemental-legion-showmatch/capture-work/battle-takes/take-finish-04/orange-report.json)
- 완성본은 3분 55초, 1920×1080, 30fps다. 영상과 음성을 끝까지 디코딩했고 최종 MP4에서 해설 37개와 주요 효과음 5개가 정해진 시점에 들어 있는 것을 확인했다. [완성 영상](../../.artifacts/elemental-legion-showmatch/out/Elemental-Legion-Showmatch.mp4) · [최종 검증 기록](../../.artifacts/elemental-legion-showmatch/verification/showmatch-final-report.json)

# 전장 일반·전투 BGM

- [x] 사용자 MP3 두 곡을 `Audio/Music`에 Streaming으로 가져와 `LegionClient` 프리팹에 연결한다. 전장 접속 후 일반곡을 반복 재생하고 기본 1초 동안 음량을 올린다. 타이틀에서 넘어올 때는 메뉴곡의 페이드아웃을 마친 뒤 시작한다.
- [x] 서버에서 받은 최신 유닛 관측을 기준으로 내 원소의 시야 반경에 상대가 소유한 원소가 있으면 전투곡을 재생한다. 중립 원소와 잔류 원소, 카메라나 시설 시야에만 보이는 원소는 제외한다. 서버가 보내는 내 기지 피격 경보와 원시핵 공성 상태도 전투곡을 시작하고 유지하는 데 사용한다.
- [x] 상대 원소가 모두 시야에서 사라지고 기지 피격이 멎으면 약 5초 뒤 일반곡으로 돌아간다. 두 곡의 음량을 동시에 바꾸고, 전환 도중 조건이 바뀌면 현재 음량에서 이어서 전환한다. 음량이 0에 도달한 곡은 일시 정지하고 다시 사용할 때 이어서 재생한다.
- [x] `ClientBootstrap`에서 접속·승계·종료 시 음악 상태를 관리한다. 새 재생 소스는 `LegionAudio`의 BGM 그룹을 사용한다. 교전·환경·UI 효과음은 공용 프리팹의 기존 `CombatAudio` 설정을 따른다.
- [x] Unity Editor에서 임포트 및 프리팹 참조, 중립 원소 제외, 시야와 경보의 전환 조건, 5초 대기, 전환 재개, BGM 그룹과 종료 시 정리를 확인한다.

시야를 새로 전송할 필요 없이 `SnapshotTimeline`이 제공하는 유닛과 게임 데이터의 시야 반경을 이용한다. 공간 격자로 가까운 원소만 검사한다. 기본 `AudioSource`의 반복 재생과 믹서 연결이 필요한 기능을 제공하므로 Unity 오디오 API와 기존 믹서를 사용한다. [Unity AudioSource](https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/audiosource) · [오디오 임포트 로드 방식](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityeditor/audioimportersamplesettings/loadtype)

## 검증

- Unity Editor 컴파일 오류 0건. `BattlefieldMusicTests` 5개와 `UiReconstructionTests` 17개가 통과했다. 테스트용 서버 관측으로 중립·잔류 원소와 카메라 시야를 검사하고, 경과 시간을 지정해 BGM 전환과 기지 피격 유지 시간을 확인했다.
- `ClientAssetTests` 8개 중 7개가 통과했다. 두 MP3의 참조와 Streaming 설정을 확인했고 원본과 복사본의 SHA-256이 일치했다. 별 밝기 검사 1건은 `LegionSpace`의 `_StarIntensity`가 2.0이고 상위 `MapTestSpace`의 값은 1.3이라 실패했다.
- 두 씬을 미리보기로 열어 메뉴곡이 페이드 중일 때 전장 재생 소스를 만들지 않고, 페이드가 끝나면 두 소스를 BGM 그룹에 연결하는 것을 확인했다. 실제 매치에서의 청취는 미확인이다.

## 전투곡 반복 구간

- [x] 원본 MP3에서 1분 32초부터 2분 48초 직전까지 잘라 76초짜리 WAV를 만들었다. 반복 지점에서 파형이 갑자기 바뀌는 소리를 줄이기 위해 양 끝에 3밀리초 페이드를 적용했다. Unity의 기존 클립 GUID와 Streaming 설정을 이어서 사용했다. [Unity AudioClip.GetData](https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/audioclip/getdata)
- [x] `Legion` 씬에서 WAV가 44.1kHz 스테레오로 임포트된 것을 확인했다. 클립의 3,351,600샘플 길이와 BGM 라우팅 및 반복 설정을 검사한 EditMode 테스트 6개가 통과했다.

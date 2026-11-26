# AudioMixer로 음량 설정 분리

- [x] Master 아래 BGM, Ambience, SFX, UI 그룹을 두고 메뉴와 전장이 같은 믹서를 사용한다.
- [x] 기존 전체·효과음·UI 저장 키를 유지한다. BGM과 환경음의 저장 키가 없으면 기존 효과음의 음량과 음소거를 가져온다.
- [x] 타이틀과 단독 전장에서 여는 공통 설정에 다섯 채널을 연결한다. 재생 소스에 그룹을 지정하고 기존 연출 음량과 경보 우선순위를 유지한다.
- [x] 기존 설정 복원, 각 그룹의 음량 독립성, 전체 음소거 파라미터, 타이틀과 전장의 단독 Play를 검증한다.

Unity 기본 AudioMixer와 기존 음원 카탈로그를 사용한다. 재생 그룹은 AudioSource.outputAudioMixerGroup으로 지정하고, 노출된 음량 파라미터는 Start 이후 SetFloat로 적용한다.


## 믹서 에셋 연결

Unity에서 `Assets/_Project/Audio/Resources/LegionAudio.mixer`를 만들고 Master 바로 아래에 BGM, Ambience, SFX, UI 그룹을 만든다. 각 그룹의 Attenuation을 노출하고 파라미터를 `MasterVolume`, `BGMVolume`, `AmbienceVolume`, `SFXVolume`, `UIVolume`으로 지정한다. 에셋이 없을 때도 채널별 소스 음량으로 설정을 적용한다.

## 2026-11-26 Play 검증

- Unity에서 믹서 에셋과 하위 그룹 네 개를 만들고 음량 파라미터 다섯 개를 노출했다.
- Bootstrap Play의 설정 화면에서 슬라이더와 음소거 버튼을 각각 동작시켰다. 해당 그룹의 dB 값만 바뀌고 음소거 해제 시 슬라이더 값이 복원되는지 확인했다. 미리 듣기 및 타이틀 음악의 재생 그룹도 확인했다.
- 이전 저장 키만 있는 상황을 만들어 전체·효과음·UI 설정을 읽고, BGM과 환경음이 효과음 값과 음소거를 이어받는지 확인했다. 새 값으로 저장 후 설정을 다시 읽었다. 테스트가 끝난 뒤 원래 PlayerPrefs 값을 복원했다.
- Legion 단독 Play에서 저장된 전체 음량을 읽었다. 전장 오디오 진입 코드를 호출해 BGM, 환경음, 효과음, UI 출력 그룹을 확인했다. 서버 접속 경기와 스피커·헤드폰 청취는 검증 범위에 포함하지 않았다.

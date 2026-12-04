# 외부 자료와 고지

## 원소 사실풍 확장 CC0 에셋 (2026-12-02)

- **Unity Labs Paris 연기·구름 플립북 (CC0):** Houdini 시뮬레이션 VFX 이미지 시퀀스 배포본에서 `WispySmoke03-flipbooks.zip`(3,626,957B, SHA-256 `489e3158a5c082fa87d5f768bb4bd3065b595c0a0768ba63706d46cce883c69b`), `WispySmoke03b-flipbooks.zip`(3,180,122B, SHA-256 `c44a90dc82742b686cd2272fcb613ffca587e26c11b8106aaf5860391802c6e2`), `Cloud02-flipbooks.zip`(3,433,127B, SHA-256 `99ce5ed3ec21646dd4a0644c2149978ed4f2fd9ab2ef269b5cfcc89a7a9cc036`) 안의 `8x8` TGA 시트(1024×1024 RGBA, 64프레임)를 각각 무손실 PNG로 변환해 `client/Assets/_Project/Art/Elements/Smoke/WispySmoke03_8x8.png`, `WispySmoke03b_8x8.png`, `Cloud02_8x8.png`에 저장했다. Phase 3(2026-12-03)부터 연기 본체는 세 시트를 시차 3층으로 함께 쓴다: `Cloud02`(뒤 뭉게 층), `WispySmoke03`(가운데 층), `WispySmoke03b`(앞 가닥 층). `WispySmoke03b`는 바람 원소 먼지 입자(`windLiveParticles`·`windParticles`)도 쓴다. CC0이라 고지 의무는 없다. [배포 글](https://unity.com/blog/engine-platform/free-vfx-image-sequences-flipbooks)
- **Poly Haven 대지 달 암석·먼지 (CC0):** [Moon Rock 01](https://polyhaven.com/a/moon_rock_01) 1K FBX(321,388B, SHA-256 `b972e8eb36bb5a1da5c7fa4c4c4f6562c283d5fe209fbf12a5d29018fcb74b83`) 및 1K JPG 색상·OpenGL 노멀·거칠기 3장, [Moon Rock 03](https://polyhaven.com/a/moon_rock_03) 1K FBX(189,244B, SHA-256 `205e932fa3f0c6f76a96cb1fc83c80e24a9cf6fd56937ad669f66a43db1ecc8f`) 및 1K JPG 3장, [Moon Dusted 01](https://polyhaven.com/a/moon_dusted_01) 1K JPG 3장을 `client/Assets/_Project/Art/Elements/Earth/`에 저장했다. 처음에는 `Tools/Art/element_earth_rocks.py`로 `moon_rock_01_1k.fbx`를 정규화해 대지 FBX를 만들었다. **2026-12-03 정정:** 현재 `EarthDetail.fbx`·`EarthBattle.fbx`는 Phase 2 부유 대지섬 스크립트 `Tools/Art/element_earth_island.py`가 만든 자체 메시이고, 대지 재질은 아래 `brown_mud_dry` 질감을 쓴다. Moon Rock·Moon Dusted 파일은 저장소에 남아 있지만 현재 원소 재질·메시가 참조하지 않는다. [Poly Haven CC0 조건](https://polyhaven.com/license)
- **ambientCG 생명 잎·이끼 질감 (CC0 1.0):** [Leaf 001](https://ambientcg.com/a/Leaf001) `Leaf001_1K-JPG.zip`(5,098,282B, SHA-256 `9f5fbaf05e0f5049bc6d17681ee522ab87e3f642990d91c027643440acecdda8`)에서 1024×1024 `Color`, `NormalGL`, `Roughness`, `Opacity`, `AmbientOcclusion`, `Displacement` JPG 6장을, [Moss 002](https://ambientcg.com/a/Moss002) `Moss002_1K-JPG.zip`(10,391,949B, SHA-256 `727d4e3134f604837c2e11aa3bf12417a022d3c668a6d7339efa572fdbb056bb`)에서 1024×1024 `Color`, `NormalGL`, `Roughness`, `AmbientOcclusion` JPG 4장을 추출해 `client/Assets/_Project/Art/Elements/Life/`에 저장했다. [ambientCG CC0 조건](https://docs.ambientcg.com/license/)
- **Poly Haven 부패 녹 질감 (CC0):** [Rust Coarse 01](https://polyhaven.com/a/rust_coarse_01) 1K JPG `diff`(845,196B, SHA-256 `369f69eb86a7dcc4e5b6e30b1f3a4da5ce6ba50cf417de937efb4f09101f88d4`), `nor_gl`(763,053B, SHA-256 `08ae69576b453b0970f5982d359897f09aae41c7cb18c19c02de37324160625c`), `rough`(712,003B, SHA-256 `f5b4a23044af1b49284e6adb082f49e6ea1a33c3753d5641e36f72de1ebf323e`) 3장을 `client/Assets/_Project/Art/Elements/Decay/`에 저장했다. [Poly Haven CC0 조건](https://polyhaven.com/license)

## 대지 원소의 마른 갈색 흙 질감 (CC0, 2026-12-02)

- **Poly Haven [Brown Mud Dry](https://polyhaven.com/a/brown_mud_dry)**, **CC0** — [Poly Haven CC0 조건](https://polyhaven.com/license). 상업 이용·수정이 가능하고 고지 의무는 없다. 공식 API(`https://api.polyhaven.com/files/brown_mud_dry`)의 1K JPG 3장을 수정 없이 `client/Assets/_Project/Art/Elements/Earth/`에 저장했고 MD5가 API 값과 일치했다.
  - [`brown_mud_dry_diff_1k.jpg`](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/brown_mud_dry/brown_mud_dry_diff_1k.jpg): 920,456B, SHA-256 `a56281b644de614787340f3db45e28d2f72ec32fc19a442f99002bae0ab11398`
  - [`brown_mud_dry_nor_gl_1k.jpg`](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/brown_mud_dry/brown_mud_dry_nor_gl_1k.jpg): 1,539,092B, SHA-256 `4dd82ecb3e810d4de49d34c7d6cc30152129434a58b3bd786bc9952bc8874877`
  - [`brown_mud_dry_rough_1k.jpg`](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/brown_mud_dry/brown_mud_dry_rough_1k.jpg): 390,385B, SHA-256 `31fb99629f533924b1150a7dac8d9432de85450bb45cda5033e3eb723f8dda04`
- 사용: `earthLiveBody`·`earthSolidBody`·`earth` 머티리얼의 색·노멀(NormalMap)·거칠기(선형). 대지 FBX(`EarthDetail`·`EarthBattle`)는 Phase 2부터 `Tools/Art/element_earth_island.py`(부유 대지섬)로 직접 만든다(이전 흙덩이 스크립트 `element_earth_soil.py`는 더 쓰지 않는다). 깊은 틈 속흙·겉흙 톤 대비와 부스러기 모션은 `ElementBodyRealism.hlsl`·`ElementBody.shader`의 대지 분기에서 프로젝트 코드로 더한다.
- 후보 중 따뜻한 갈색 알갱이와 작은 흙뭉치가 가장 뚜렷해 채택했다(`brown_mud_03`·`brown_mud`는 젖은 암갈색 진흙). 이전에 쓰던 `rock_boulder_cracked`는 돌처럼 보여 제거했다.
- 검증: Unity 6000.6.0f1 D3D11 배치 렌더(전투 줌), `fxc` vs_5_0·ps_5_0 컴파일.

## 대지 원소 절벽 옆면 흙 단면 질감 (CC0, 2026-12-04)

- **Poly Haven [Excavated Soil Wall](https://polyhaven.com/a/excavated_soil_wall)**(작성자 Amal Kumar, 실측 2m × 2m), **CC0** — [Poly Haven CC0 조건](https://polyhaven.com/license). 상업 이용·수정이 가능하고 고지 의무는 없다. 공식 API(`https://api.polyhaven.com/files/excavated_soil_wall`)의 1K JPG 2장을 수정 없이 `client/Assets/_Project/Art/Elements/Earth/`에 저장했고 MD5가 API 값과 일치했다(확인일 2026-12-04).
  - [`excavated_soil_wall_diff_1k.jpg`](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/excavated_soil_wall/excavated_soil_wall_diff_1k.jpg): 639,659B, MD5 `d54b94d47cbe687a0a41853b2f9b29db`, SHA-256 `5840562eda67d0be4bdc48bba953abce9ffbe394a358e0911f4875bf9f0ed72a`
  - [`excavated_soil_wall_nor_gl_1k.jpg`](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/excavated_soil_wall/excavated_soil_wall_nor_gl_1k.jpg): 1,320,275B, MD5 `102de7c8d31a1c845082b8163e85938a`, SHA-256 `6af85127ddad29aa2ba5d9cdcba9de60a0d0f08dea9b2b8d5742ef5b4f5d8c50`
- 사용: `earthLiveBody`·`earthSolidBody`·`earth` 머티리얼의 `_EarthSideTex`(색)·`_EarthSideNormal`(OpenGL 노멀). 대지 트라이플래너의 X·Z(절벽 옆면) 투영에만 쓰고, 윗면(Y)은 기존 `brown_mud_dry`를 쓴다. 거칠기 맵은 넣지 않았다(기존 `brown_mud_dry_rough` 유지).
- 후보 비교(같은 날 Poly Haven 썸네일): `dirt`·`forest_ground_05`는 회갈색으로 평평했고, `cracked_red_ground`·`red_mud_stones`는 붉은 기가 강해 층리 램프와 어긋났다. 파낸 흙벽의 세로 긁힘과 흙덩이가 퇴적 절벽 옆면에 가장 가까워 채택했다.

## 원소 8종 사실풍 개편의 재사용 자산과 참고 기법 (2026-12-02)

- 새 외부 파일·패키지는 들이지 않았다. 프로젝트에 이미 있는 CC0 자산만 다시 썼다: ambientCG `Leaf001` 색·노멀·거칠기(생명 꽃의 잎·꽃잎맥), Poly Haven `rust_coarse_01`(붕괴 파쇄암), Unity Labs `WispySmoke03`·`WispySmoke03b`(연기·바람 입자). 출처·해시는 위 CC0 에셋 절과 같다. `Moss002`와 `MyceliumMask`는 저장소에 남아 있지만 생명 셰이더가 더는 참조하지 않는다.
- 결정·생명·붕괴 FBX는 `Tools/Art/`의 자체 Blender 스크립트로 만들었다.
- 확인일: 2026-12-02.
- 아래는 공개된 원리·공식만 참고해 HLSL·C#을 새로 작성했다. 원본 코드·텍스처는 복사하지 않았다.
  - Schneider & Vos, *Nubis*(SIGGRAPH 2015): 연기의 Beer-Powder·전방 산란 근사. [발표 자료](https://www.guerrilla-games.com/read/the-real-time-volumetric-cloudscapes-of-horizon-zero-dawn)
  - Jimenez, *Next Generation Post Processing in Call of Duty: Advanced Warfare*(SIGGRAPH 2014): URP 내장 고품질 Bloom 사용 근거. [발표 자료](https://www.iryoku.com/next-generation-post-processing-in-call-of-duty-advanced-warfare/)
  - Epic *Pivot Painter* 원리: 붕괴 조각의 피벗을 정점 UV에 구워 정점 셰이더에서 강체 회전. 패키지는 도입하지 않았다. [Pivot Painter 문서](https://dev.epicgames.com/documentation/en-us/unreal-engine/pivot-painter-tool-2.0-in-unreal-engine) · [maxartz15/VertexAnimation(MIT, 참고)](https://github.com/maxartz15/VertexAnimation)
  - 물 코스틱: Shadertoy *Tileable Water Caustic*(`MdlXz8`)의 간섭 원리만 참고. **Shadertoy 원본 코드는 복사하지 않았다**(기본 라이선스 CC BY-NC-SA). [원본 페이지](https://www.shadertoy.com/view/MdlXz8)
  - 자기장 쌍극자 장선 r = L cos²λ, SIS 중력 렌즈: 교과서·학술 공식.
  - 바람 실사화(확인일 2026-12-02): Battlefield 2042·Just Cause 4의 바람·회오리 표현에서 알려진 원리(다층 볼륨 쉘, 서로 교차 스크롤하는 난류 노이즈 침식, 공기 굴절 왜곡)만 참고해 `ElementBody` 셰이더를 새로 작성했다. 원본 코드·에셋은 사용하지 않았다.

## 원소 Phase 3 재사용 자산 (2026-12-03)

- 새 외부 파일·패키지(유료·무료 모두)는 들이지 않았다. 저장소에 이미 있는 CC0 자산과 자체 생성 자산만 다시 썼다. 출처·해시는 위 CC0 에셋 절과 Unity Labs 화염 플립북 절과 같다.
  - Unity Labs `Cloud02`·`WispySmoke03`·`WispySmoke03b`(CC0): 연기 본체 시차 3층(뒤 뭉게·가운데·앞 가닥). `Cloud02`는 이번에 처음 사용한다.
  - Unity Labs `Flame02`(CC0): 불 본체의 비대칭 혀 2~3갈래, 심지 아래 그을음 층, 불씨. 그을음은 같은 플립북 밀도 모양을 어둡게 칠한다.
  - ambientCG `Leaf001`(CC0): 생명 잎의 밝기 결만 쓰고 색은 셰이더에서 `#1E8A55`로 고정한다.
  - 자체 생성 `WindFlowNoise`(`Tools/Art/element_wind_noise.py`): 바람 침식·세로 속도선.
- 바람·얼음 FBX는 자체 Blender 스크립트 `Tools/Art/element_wind_vortex.py`(원뿔 + 끊긴 나선 호)·`Tools/Art/element_ice_cluster.py`(가늘고 비대칭인 칼날)로 다시 만들었다. 기존 `.meta`(GUID·가져오기 설정)는 그대로 두었다.
- 확인일: 2026-12-03.

## 태양 셰이더 (2026-12-01)

- sidigrid의 "2d Sun with Bloom filter Coronal flares"(Godot 셰이더) 코드를 HLSL로 옮겨 빛 원소 본체(`client/Assets/_Project/Shaders/ElementBodyCosmic.hlsl`의 `CosmicSunNoise`·`CosmicSunFbm`, 3D 광구 `LightStarBody`)에 썼다. 페이지에 셰이더 코드가 CC0라고 명시돼 있어 고지 의무는 없다. 주연 감광을 관측 2차 법칙으로 바꾸고, 색·크기·LOD별 옥타브 수를 프로젝트에 맞게 고쳤다. [원본](https://godotshaders.com/shader/2d-sun-with-bloom-filter-coronal-flares/)

## Unity Labs 화염 플립북 (2026-12-01)

- Unity Labs Paris가 Houdini로 만든 VFX 이미지 시퀀스 중 `Flame02-flipbooks.zip`(8,838,111B, SHA-256 `f37b12cdae090591d537ed3bb50396f03833a49864362bf665d6817b7282c954`)의 `Flame02_16x4.tga`를 PNG로 무손실 변환해 `client/Assets/_Project/Art/Elements/Fire/Flame02_16x4.png`로 넣었다. 16×4칸, 64프레임이 끊김 없이 반복된다. 불 원소 본체와 효과 입자가 쓴다. CC0이라 고지 의무는 없다. [배포 글](https://unity.com/blog/engine-platform/free-vfx-image-sequences-flipbooks)
- 비교용으로 받은 `Flame03-flipbooks.zip`은 프로젝트에 넣지 않았다.

## 전장 성운과 행성 표면 (2026-11-30)

- 돛자리 초신성 잔해의 관측 사진에서 가스의 밀도를 추출하고 별과 넓은 바탕광을 줄였다. 게임에서는 청색 계열로 채색한다. 표기 원문은 “ESO/VPHAS+ team. Acknowledgement: Cambridge Astronomical Survey Unit”이다. [ESO 관측 사진](https://www.eso.org/public/images/eso2214a/) · [ESO의 이용 조건](https://www.eso.org/public/outreach/copyright/)
- Solar System Scope / INOVE의 Moon Color Map을 회색조로 변환하고 구형 행성에 조명을 적용했다. 두 이미지 모두 CC BY 4.0으로 배포된다. 게임 설정의 ‘표현’ 탭과 Player에 동봉하는 고지에 출처를 표시한다. [Solar System Scope](https://www.solarsystemscope.com/textures/) · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) · [배포용 고지](../client/Assets/StreamingAssets/ThirdParty/SpaceImagery.txt)

## UI/UX Pro Max (2026-11-16)

- 공식 npm 패키지 `ui-ux-pro-max-cli@2.15.0`의 Codex 템플릿으로 생성한 `ui-ux-pro-max` 스킬을 프로젝트의 `.agents/skills/ui-ux-pro-max/`에 설치했다. 배포본의 `gitHead`와 릴리스 태그가 가리키는 커밋은 `a38d04c3d5c298c851dbe5e6ee1965ee3de42cb5`이다. [고정 릴리스](https://github.com/nextlevelbuilder/ui-ux-pro-max-skill/releases/tag/v2.15.0) · [Codex 템플릿](https://github.com/nextlevelbuilder/ui-ux-pro-max-skill/blob/a38d04c3d5c298c851dbe5e6ee1965ee3de42cb5/cli/assets/templates/platforms/codex.json)
- 생성된 스킬 파일을 그대로 사용하고, MIT 라이선스 전문을 스킬 폴더에 보존했다. [원본 라이선스](https://github.com/nextlevelbuilder/ui-ux-pro-max-skill/blob/a38d04c3d5c298c851dbe5e6ee1965ee3de42cb5/LICENSE)
- Python 3.14.7에서 키보드 조작과 포커스 표시를 검색하고, 프로젝트 이름으로 디자인 기준을 출력하는 명령을 확인했다. 대기실과 전투 HUD의 검토 기준에 참고하며, 실제 화면을 바꿀 때는 프로젝트의 기획과 [Unity 설정 규칙](Rules/unity.md)을 적용한다.

## Agent Desktop (2026-11-09)

- [Vercel Labs Agent Desktop](https://github.com/vercel-labs/agent-desktop)의 공식 npm 패키지 **1.2.0**을 사용자 Node.js 경로에 전역 설치했다. Windows UI Automation을 사용하는 개발 도구이며 게임 빌드에 포함하지 않는다. Node.js 18 이상이 필요하고, 현재 Windows 10 22H2 x64와 Node.js 24.21.0에서 확인했다. [고정 릴리스](https://github.com/vercel-labs/agent-desktop/releases/tag/v1.2.0)
- CLI 설치 경로는 `C:/Users/mbc/AppData/Local/Programs/NodeJS/node-v24.21.0-win-x64/node_modules/agent-desktop/`다. 공식 설치 스크립트를 검토한 뒤 실행해 `.cmd`와 PowerShell 명령이 네이티브 실행 파일을 직접 호출하도록 연결했다. 원본 코드 수정은 없다.
- Codex용 `skills/agent-desktop`은 커밋 `2b0a7334fc111730454b726e6800aa41cdafc093`으로 고정해 `C:/Users/mbc/.codex/skills/agent-desktop/`에 설치했다. [원본 스킬](https://github.com/vercel-labs/agent-desktop/tree/2b0a7334fc111730454b726e6800aa41cdafc093/skills/agent-desktop)
- 라이선스는 Apache-2.0이다. npm 배포본과 스킬 폴더에 빠져 있던 원본 `LICENSE` 전문을 위 두 설치 경로에 각각 보존했다. [원본 라이선스](https://github.com/vercel-labs/agent-desktop/blob/2b0a7334fc111730454b726e6800aa41cdafc093/LICENSE)
- npm 배포본의 SRI는 `sha512-sp8hHs8JfnuZe8ZQwiKZrqSOlu26SSeZXkjDog4KsU31L09G3uZJa8pITGN2vORif9uuh0iOSJHD146CEyTqag==`다. 설치된 `bin/agent-desktop-win32-x64.exe`의 SHA-256은 `d274667031322e50b9c2b1ab81c2ca46835d52cc932769a5c34bd4d481fd94c3`이며 배포본의 해시와 일치했다.
- 2026-11-09에 [공개 보안 권고 목록](https://github.com/vercel-labs/agent-desktop/security/advisories)을 확인했으며 게시된 권고는 없었다. 최근 릴리스와 Windows 관련 공개 이슈도 확인했다.
- Codex 전역 설정 `C:/Users/mbc/.codex/config.toml`의 `[mcp_servers.agent-desktop]`에 STDIO 서버로 등록했다. 실행 파일은 위 CLI 설치 경로의 `bin/agent-desktop-win32-x64.exe`이며 인수는 `["mcp"]`다. 기존 MCP 항목은 보존했으며 기본 설정에서 물리 입력을 허용하는 `--headed`는 추가하지 않았다.
- `agent-desktop.cmd version`과 `status`가 성공했고, 접근성 권한은 `granted`로 확인했다. 임시 MCP 서버에서 초기화, 도구 67개 조회, `desktop_status` 호출이 성공했으며 검사 후 서버를 종료했다. Codex의 `skills/list`에서 사용자 스킬이 활성화된 것을 확인했고, 전역 설정을 읽은 Codex의 `mcpServerStatus/list`에서도 도구 67개와 오류 없는 조회를 확인했다. 이미 열린 채팅에 새 도구가 나타나지 않으면 Codex 설정의 MCP 서버에서 재시작한다. [Codex MCP 설정](https://learn.chatgpt.com/docs/extend/mcp)
- 앱의 화면 요소와 상태를 읽고, 버튼·메뉴·선택 항목·입력칸을 조작하며, 창 관리·스크린샷·클립보드 작업에 사용할 수 있다. 앱이 제공하는 접근성 정보에 따라 가능한 조작이 달라진다. 창의 포커스를 바꾸거나 실제 키보드·마우스 입력을 보내는 작업은 물리 입력에 대한 별도 조건을 따른다. [공식 사용 안내](https://github.com/vercel-labs/agent-desktop/blob/2b0a7334fc111730454b726e6800aa41cdafc093/README.md)
- 실제 앱의 클릭·입력·스크린샷은 검증하지 않았다. Windows에서는 최소화한 창, 관리자 권한 경계, 화면 요소의 식별 가능 여부에 따라 조작이 제한된다. 실제 작업 전 `agent-desktop.cmd skills get platform`과 해당 명령의 도움말을 확인한다.
- 재설치는 `npm.cmd install --global agent-desktop@1.2.0`으로 시작하고 `agent-desktop.cmd version`으로 확인한다. Codex 스킬은 공식 `skill-installer`로 같은 커밋의 `skills/agent-desktop`을 설치하며, 전역 도구와 사용자 스킬은 Git 체크아웃만으로 복원되지 않는다.

## LiteNetLib

- 원본: https://github.com/RevenantX/LiteNetLib / https://www.nuget.org/packages/LiteNetLib/1.3.5
- 고정 버전: **1.3.5**, MIT. 기존 의존성을 M1에서도 재사용했다.
- 고지: `shared/Plugins/LiteNetLib.LICENSE.txt`, 배포 DLL 설명은 `shared/Plugins/README.md`.
- 사용: 공유 Net 패킷·ClientConnection, .NET UDP 호스트. 원본 수정 없음.
- 검증: 동일 소스로 서버와 클라이언트 루프백 UDP 통합 테스트, .NET 빌드와 Unity 컴파일.

## Noto Sans KR

- 원본: https://github.com/notofonts/noto-cjk/tree/Sans2.004/Sans/SubsetOTF/KR
- 고정 태그: **Sans2.004**, `NotoSansKR-Regular.otf` 원본 파일.
- 원본 SHA-256: `69975a0ac8472717870aefeab0a4d52739308d90856b9955313b2ad5e0148d68` (4,644,748B).
- 라이선스: SIL Open Font License 1.1. 고지는 `client/Assets/ThirdParty/NotoSansKR/OFL.txt`에 포함한다. 원본 폰트의 저작권 정보는 폰트 메타데이터에도 유지한다.
- 사용: `client/Assets/ThirdParty/NotoSansKR/`의 수정하지 않은 원본과 `_Project/Settings/UI/LegionUiSDF.asset` 정적 TMP 아틀라스. 한글 원소명·접속 화면 글리프를 구성한다.
- 새 UPM/NuGet 패키지는 추가하지 않았다. 기존 TMP·uGUI와 Unity TextCore에서 사용한다.
- 검증: Unity 가져오기·아틀라스 생성과 EditMode의 데이터 표시 이름·화면 문구 검사. Player의 최종 시각 동작은 사람의 Play 검사 대상이다.

## Unity 제공 리소스

- 기존 `com.unity.inputsystem` 1.20.0, `com.unity.ugui` 2.6.0, URP 17.6.0을 사용한다. 각 패키지의 LICENSE/Notices와 잠금 파일을 유지한다.
- 설치된 `com.unity.visualeffectgraph` 17.6.0의 `Editor/Templates/Simple_Burst.vfx`를 시작 연출에 맞춰 수정했다. 입자 수명과 개수를 조정한 [OpeningDust.vfx](../client/Assets/_Project/Art/MapTestSpace/OpeningDust.vfx)는 전경과 원시핵 주위의 먼지를 그린다. Unity Technologies ApS의 저작권과 패키지 고지는 [배포 고지](../client/Assets/StreamingAssets/ThirdParty/UnityVFXGraph/License.txt)에 보존한다. [Unity Companion License](https://unity.com/legal/licenses/unity-companion-license)
- 사용자가 설치된 uGUI의 **TMP Essential Resources**를 가져왔다. `client/Assets/TextMesh Pro/`의 원본 고지·패키지 구조를 유지하며 직접 수정하지 않는다. Liberation Sans 라이선스도 해당 폴더에 보존한다.
- UI 기본 컨트롤과 URP 파티클·Unlit 셰이더는 설치된 Unity API·자산을 재사용한다. 외부 코드 복사나 대형 VFX 팩 도입은 하지 않았다.

## M2 볼륨 연무 조사와 재사용

- MIT [URP-Fog-Volumes](https://github.com/sinnwrig/URP-Fog-Volumes)의 [package.json](https://raw.githubusercontent.com/sinnwrig/URP-Fog-Volumes/main/package.json)은 URP10.x를 선언한다. URP17.6 RenderGraph와 직접 호환되지 않아 통째 도입하거나 코드를 복사하지 않았다.
- 무료 [Fog of War & Field of View](https://assetstore.unity.com/packages/tools/particles-effects/fog-of-war-field-of-view-269976)도 조사했으나 원본2022.3/현재 URP17 호환성을 검증하지 못해 도입하지 않았다.
- 설치된 URP17.6 `FullScreenPassRendererFeature`의 공개 RenderGraph/프로퍼티 블록/DrawProcedural 방식을 재사용한다. 외부 패키지 추가 없음. 직접 작성한3D 밀도장·반복 노이즈 자산은 `_Project` 안에 둔다.
- 검증: D3D11 셰이더 컴파일, 실제 RenderRequest의 세 상태, 기존 SSAO 보존과 카메라 자원 분리·해제. 측정 조건과 한계는 M2 보고서에 기록한다.

확인일: 2026-11-02. 조사 후보·미채택 이유는 M1/M2 계획과 이 문서에 기록한다.

## M3 원소 표현·효과음 (2026-11-03)

- [Unity 공식 Particle Pack Starter Assets](https://assetstore.unity.com/packages/vfx/particles/particle-pack-starter-assets-127325) **3.3**, Standard Unity Asset Store EULA. 사용자 로컬 다운로드의 SHA-256은 `a023e358cf8cfc53de10be7b8880c611e5e15a571fb6f18201cbef6c3ba52300`이다. 원본 package 전체를 임포트하지 않았다. 원본 GUID·파일을 보존한 텍스처만 `Assets/UnityTechnologies/ParticlePack/EffectExamples/` 고유 경로에 추렸다.
- 최초 M3에서는 `LargeFlame02.tif`와 `SmokePuff01.tif`를 8×8로 분할했다. **2026-11-05 정정:** 원본 시트의 실제 프레임을 다시 확인하니 현재 사용하는 `MediumFlame03.tif`는 12×6, `SmokePuff01.tif`는 5×5다. 사실주의 작업에서 두 시트의 분할을 각각 맞췄다. `Legacy Particles/Textures/WaterDropParticle.tif`, `Water Effects/Textures/WaterNormal.tif`도 재사용하며 URP17.6용 머티리얼·배치 표현은 `_Project`에서 작성한다. 원본 prefabs/scripts/materials를 무차별 임포트하지 않았다.
- 호환 검토용으로 `FireExplosion.tif`, `MediumFlame03.tif`, `WaterRippleEdgeParticle.tif`, Fire/Smoke 각 `SmokePuffNormal.tif`도 추출했다. 각 파일·GUID·해시는 [M3 asset lock](Reports/M3/assets.lock.json)에 기록한다. 전체 Pack3.3의 모든 효과를 검증했다고 주장하지 않는다. 사용한 부분은 Unity6000.6/URP17.6/D3D11 컴파일·갤러리 RenderRequest 대상으로 검증한다.
- [Kenney Particle Pack1.0](https://kenney.nl/assets/particle-pack), **CC0**. 압축 원본 SHA-256 `b631d4b07f7002549fdcf155f01141ad482f79f3440e4e301eed49ce5f1d8958`. `circle_01/fire_01/magic_01/scorch_01/smoke_01/spark_01/star_01/trace_01.png`를 원본 `PNG (Transparent)` 경로에서 사용한다. 고지는 `Assets/ThirdParty/Kenney/ParticlePack/License.txt`다.
- [Kenney Impact Sounds1.0](https://kenney.nl/assets/impact-sounds), **CC0**. 압축 원본 SHA-256 `029d734af1582474edf3a694d1b0cebc97c1c152f2f39fa34d4c2bafc5de77f8`. `impactMetal_light_000/impactSoft_medium_000/impactBell_heavy_000/impactMining_000/impactGlass_light_000/impactWood_light_000/impactGeneric_light_000.ogg`를 각각 공격/피격/전향/사망/양성/UI/회복에 연결했다. 원본을 수정하지 않았으며 음높이·볼륨은 표현 설정이다. 고지는 `Assets/ThirdParty/Kenney/ImpactSounds/License.txt`다.
- 몸체 메시·셰이더·풀·노이즈·소유자 링은 프로젝트 제작 자산이다. [공식 VFX Graph 샘플](https://github.com/Unity-Technologies/VisualEffectGraph-Samples/blob/master/Packages/manifest.json)은 HDRP 의존성 때문에 통째 도입하지 않았다. 새 UPM/NuGet·물리 유체·VFX Graph 패키지를 추가하지 않았다.
- 검증 보고는 [M3](Reports/2026-11-03-m3-validation.md). 최종 아트·효과음의 사람 수용과 Windows Player 전체 프레임 확인은 별도 보류다.

## PixelFX (2026-11-03)

- `client/Tools/PixelFX/`에 Node.js용 이펙트 생성 도구 **0.3.0**을 설치했다. GitHub 커밋 `a84159688af3ca37a4be05a0d422b94451b2e24e`와 배포본 무결성 해시는 npm 잠금 파일에 고정했다. [원본 저장소](https://github.com/patch-gg/pixelfx/tree/a84159688af3ca37a4be05a0d422b94451b2e24e)
- 생성 도구와 효과 코드는 MIT다. 설치본의 `LICENSE`와 `NOTICE.md`에 Patch, Hugo Duprez, Hollow Crown 출처가 보존된다. 갤러리의 Patch Pixel 폰트에는 별도 저작권 고지가 적용된다. [라이선스](https://github.com/patch-gg/pixelfx/blob/a84159688af3ca37a4be05a0d422b94451b2e24e/LICENSE), [고지](https://github.com/patch-gg/pixelfx/blob/a84159688af3ca37a4be05a0d422b94451b2e24e/NOTICE.md)
- Node.js 18 이상에서 저장소 루트를 기준으로 아래 명령을 실행한다. 첫 줄은 새 체크아웃에서 설치할 때 사용한다. Unity에서는 생성된 PNG를 스프라이트로 가져오고 JSON에서 프레임 위치와 재생 시간을 확인한다.

```powershell
npm.cmd ci --prefix client/Tools/PixelFX --ignore-scripts
npm.cmd --prefix client/Tools/PixelFX run render -- ice/frost-nova --sheet --no-actor --bg none --out ../../../.artifacts/pixelfx
```

- 잠금 파일로 설치를 재현했고, `ice/frost-nova`의 원본 검사가 통과했다. 103프레임 투명 PNG와 JSON의 프레임 영역·재생 시간을 확인했다. Unity 임포트·씬 연결·Play 검증은 별도다.

## Graphify (2026-11-03)

- 설치된 `graphifyy` **0.9.63**을 코드 관계 탐색에 사용한다. 설치본의 라이선스 식별자는 Apache-2.0이며 `LICENSE`, `LICENSE-MIT`, `NOTICE`를 포함한다. [고정 버전 배포본](https://pypi.org/project/graphifyy/0.9.63/)
- 프로젝트의 [분석 범위와 갱신 절차](Rules/graphify.md)를 적용해 로컬 AST 색인을 만들었다. Unity·서버·공유 코드가 포함되며, `UdpGameServer → NetworkWorld → SimulationWorld` 조회 경로를 확인했다.

## .NET 시드 호환 난수 (2026-11-05)

- [dotnet/runtime v10.0.0의 Random.CompatImpl.cs](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Private.CoreLib/src/System/Random.CompatImpl.cs)의 시드 기반 알고리즘을 `shared/Runtime/Sim/StatefulRandom.cs`에 맞게 옮겼다. 출처 버전은 `v10.0.0`으로 고정하며 내부 상태의 복사·복원과 입력 검증을 추가했다.
- 원본과 수정본에는 MIT 라이선스가 적용된다. 고지는 `shared/Runtime/Sim/StatefulRandom.LICENSE.txt`에 보존한다. C# 9와 netstandard2.1에서 기존 공유 난수 인터페이스를 유지하고 새 패키지를 추가하지 않았다. [원본 라이선스](https://github.com/dotnet/runtime/blob/v10.0.0/LICENSE.TXT)
- .NET 10에서 0·양수·음수·정수 최솟값·최댓값 시드를 사용해 `Random`의 범위·실수·바이트 추출을 교차 비교했다. 승계 전후에는 생태·AI·전투 진행의 상태 일치를 검증한다. Unity Editor 검증은 승계 통합 검증에서 확인한다.

## Cloudflare Quick Tunnel (2026-11-03)

- [Cloudflare cloudflared 2026.10.7](https://github.com/cloudflare/cloudflared/releases/tag/2026.10.7) Windows x64 실행 파일을 친구 테스트에 사용한다. 런처가 공식 릴리스의 SHA-256과 일치하는지 확인한 뒤 저장소의 무시된 작업 폴더에서 실행한다. 게임 빌드에는 임시 주소만 포함한다. [Apache-2.0 라이선스](https://github.com/cloudflare/cloudflared/blob/2026.10.7/LICENSE) · [보안 권고](https://github.com/cloudflare/cloudflared/security/advisories)
- 이 도구를 이용해 공개 HTTPS 주소와 WebSocket 중계를 구성한다. 공개 주소 확인과 Unity 빌드 연동은 기존 프로젝트 실행기에 연결한다. [Quick Tunnel](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/) · [WebSocket 지원](https://developers.cloudflare.com/network/websockets/)

## Colorcet 소유 색상 팔레트 (2026-11-05)

- [Colorcet](https://colorcet.holoviz.org/user_guide/Categorical.html)의 `glasbey_light`에 해당하는 [원본 CSV](https://github.com/holoviz/colorcet/blob/076eb84bf86c222cdac830073990f1a08c99778b/assets/Glasbey/glasbey_bw_minc_20_minl_30_n256.csv)를 참고했다. 커밋 `076eb84bf86c222cdac830073990f1a08c99778b`로 고정했다. HoloViz / Peter Kovesi 출처와 [CC BY 4.0](https://github.com/holoviz/colorcet/blob/076eb84bf86c222cdac830073990f1a08c99778b/LICENSE.txt) 전문은 `client/Assets/_Project/Resources/ColorcetNotice.txt`에 보존한다.
- 앞 15색을 선택하고, 어두운 색만 흰색 방향으로 보정해 네이비 `#192B42` 바탕에서 3.2:1 이상의 sRGB 대비를 확보했다. 적용 값은 `shared/Runtime/Data/PlayerPalette.cs` 한 곳에서 관리한다. 대기실에 출처·수정 사실을 표시하며 별도 런타임 라이브러리는 추가하지 않았다.
- 이 대비는 지정 UI 바탕의 평면 색 기준이다. 실제 3D 조명·바탕과 모든 색각 조건에서 15색 구별을 보장하지 않는다. 색상 번호·참가자 이름·적/중립 마커 형태를 함께 유지한다.

## Poly Haven 원소 표면 (2026-11-05)

- Rob Tuytel의 [Rock 08](https://polyhaven.com/a/rock_08)과 [Mossy Rock](https://polyhaven.com/a/mossy_rock) 1K JPEG 색상·OpenGL 노멀·거칠기 맵 총 6개를 `client/Assets/_Project/Art/Surfaces/`에 보존한다. [공식 CC0 조건](https://polyhaven.com/license)에 따라 사용하며 전문은 같은 폴더의 `CC0-1.0-legalcode.txt`에 있다.
- 원본 파일은 수정하지 않았다. 공식 API의 크기·MD5, 1024×1024 이미지 디코딩을 확인했다. 파일별 다운로드 URL과 SHA-256은 [표면 자료 기록](Art/Concepts/2026-11-05-realism/material-sources.md)에 고정했다. 셰이더에서 색상·노멀·거칠기 맵을 각각 읽어 알파·부드러움 채널을 혼동하지 않는다.
- 프로젝트 생성 도구에서 노멀을 NormalMap, 거칠기를 선형 데이터, 색상을 sRGB로 가져온다. 별도 런타임 패키지는 추가하지 않는다. 실제 적용과 검증은 원소 사실주의 작업 보고에 기록한다.
- 같은 CC0 자료인 [Studio Small 08](https://polyhaven.com/a/studio_small_08)의 1K Radiance HDR도 반사 환경으로 사용한다. 원본 1,508,872바이트의 크기·MD5와 SHA-256은 표면 자료 기록에 보존한다. Unity에서는 256면 RGBAHalf·선형·Specular mip Cubemap으로 가져와 원소 머티리얼에만 연결한다. 씬의 전역 하늘·조명 설정은 변경하지 않는다.

## 원소 사진 본체 실험 보관 (2026-11-05~06)

- 사용자가 승인한 대기·이동 시안을 내장 imagegen으로 편집해 `client/Assets/_Project/Art/BakedElements/`의 자연·에너지 대기·이동 아틀라스 네 장을 제작했다. 1774×887 RGBA, 4×2 배치이며 마지막 칸은 사용하지 않는다. 생성 PNG를 사후 픽셀 편집하지 않았다.
- 외부 사진·에셋의 파일을 이 시트에 복사하지 않았다. 참조 시안, 프롬프트, SHA-256과 알파 여백의 한계는 [자연 원소 제작 기록](Art/Concepts/2026-11-05-realism/baked-atlases.md), [에너지 원소 제작 기록](Art/Concepts/2026-11-05-realism/energy-baked-atlases.md)에 남겼다. AI 시안과 실제 Unity 화면의 검증 결과는 구분한다.
- 2026-11-06에 사진 본체 이미지와 연결을 프로젝트에서 제거하고 `.artifacts/live-elements/before/`로 옮겼다. 현재 원소는 실시간 3D 재질과 Particle System을 사용한다. 설치된 Particle Pack의 플립북은 개별 연기·불꽃 입자에 쓰인다. [실시간 원소 그래픽](Reports/2026-11-06-live-elements.md)

## 제공 시설과 인게임 목표 시안 적용 (2026-11-10)

- 사용자가 지정하고 이 프로젝트에 적용을 요청한 원시핵·점화로·수호 위성·포집기·응집로를 `client/Assets/_Project/Art/Facilities/`의 사본으로 가져왔다. 재질별 원본 이름과 연결 맵은 같은 폴더 `manifest.json`에 기록했다. 외부 패키지를 도입하거나 원본 모델 파일을 수정하지 않았다.
- 원시핵의 지정 FBX에는 메시가 없어 같은 폴더 `Primitive_Nucleus.blend`에 있는 두 저폴리 메시를 별도 FBX 사본으로 내보냈다. 다른 네 FBX 사본은 제공 파일과 SHA-256이 일치한다. FBX에 패킹된 이미지는 작업 공간에 추출했으며, 원시핵은 원래 팀 마스크를 사용한다. 다른 시설은 청록 인셋을 선택하는 프로젝트 셰이더로 소유색을 적용한다.
- 기존 CC0 Rock 08과 Studio Small 08을 `BattlefieldGround.mat`, `BattlefieldRock.mat` 및 시설 재질에서도 재사용한다. 원본 이미지와 고지는 유지한다. 새 텍스처를 다운로드하지 않았으며, 전장 셰이더·시설 셰이더와 원소 접지 그림자는 프로젝트 코드로 작성했다.
- URP 17.6의 설치된 조명 API를 호출한다. [Unity 조명 함수 설명](https://docs.unity.com/en-us/engine/6000.0/manual/materials-and-shaders/shaders/writing-custom-shaders-urp/use-built-in-shader-methods/lighting), [Unity Graphics의 Lighting.hlsl](https://github.com/Unity-Technologies/Graphics/blob/master/Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl)과 기존 VFX 조사 기록을 참고했다. 외부 샘플 소스를 새로 복사하지 않았다.
- 원소 본체에 생성 이미지 아틀라스를 다시 연결하지 않았다. 개별 불꽃·연기 입자는 기존 Particle Pack의 프레임과 노멀을 재사용하고, 본체의 위치·실루엣·유체 변형과 조명은 실제 메시·Particle System·셰이더가 계산한다.

## 화산 전장 시제품 (2026-11-17)

- Dimitrios Savva의 Rock Face 04 색상·OpenGL 노멀·거칠기 2K JPEG를 `client/Assets/_Project/Art/VolcanicTextures/`에 넣었다. 순서대로 원본 MD5는 `f36bdad56238f317d953b7a30047d7d1`, `7ad16065485924612421054a1a0422dc`, `e38ba02c4396186cb5abb94240df4b88`다. 파일 원본은 유지하고 Unity에서 색조, 표면 방향과 혼합을 조절한다. [Rock Face 04](https://polyhaven.com/a/rock_face_04) · [Poly Haven CC0 조건](https://polyhaven.com/license)
- Rico Cilliers의 Boulder 01 공식 1K FBX에서 LOD3(8,264 삼각형)을 골랐다. 원본 MD5는 `e6079d3ddb9a71716d88274808e2d92c`다. Blender에서 바닥 중심과 축을 정리하고 재질을 제거한 뒤 `client/Assets/_Project/Art/VolcanicMeshes/BasaltBoulder.fbx`로 내보냈다. 시제품에서는 기존 장애물 안의 용암 둑에 배치한다. [Boulder 01](https://polyhaven.com/a/boulder_01) · [Poly Haven CC0 조건](https://polyhaven.com/license)
- Blender에서 조형한 `client/Assets/_Project/Art/VolcanicMeshes/VolcanicBend.fbx`에도 위 스캔을 잘게 부서진 둑 암석으로 사용했다. 굽이, 판형 암반과 굳은 용암은 기존 장애물의 실측 단면을 기준으로 제작했고, 용암의 흐름과 발광은 Unity 재질에서 표현한다.
- ambientCG Lava 002의 1K JPG 발광 맵을 `VolcanicTextures/Lava002_1K-JPG_Emission.jpg`에 넣었다. 원본 SHA-256은 `7edb096947a870d74f56844b1148f46e1d56ea2565ee3b508e0bd182de7043c8`이며 Unity에서는 선형 마스크로 읽는다. 굳은 용암의 색상 맵 `pahoehoe_generated_color.png`는 인게임 시안 우측의 주름을 참고해 imagegen으로 만든 표면 텍스처다. [Lava 002](https://ambientcg.com/view?id=Lava002) · [ambientCG CC0 조건](https://docs.ambientcg.com/license/)

### 리디바탕

- 원본: [리디주식회사 공식 배포본](https://ridicorp.com/ridibatang/), SHA-256 `f13a49c0815d254ac15e392953a0b056613dec08ceb378e54eeed14c4fda9a54`.
- 사용: `client/Assets/ThirdParty/RIDIBatang/RIDIBatang.otf` 원본을 MapTest 전장 HUD의 TextMesh Pro 글꼴로 사용한다.
- 라이선스: SIL Open Font License 1.1. 배포용 고지는 `client/Assets/StreamingAssets/ThirdParty/RIDIBatang/OFL.txt`에 포함한다.

## MiDasheng으로 생성한 게임 사운드 (2026-11-24)

- [midasheng-gen-mcp](https://github.com/sandraschi/midasheng-gen-mcp/tree/fc401316fd8bb7f33d190a41e630a9a12d547a99)의 프롬프트 구성과 생성 기능을 사용했다. [Xiaomi Research의 MiDashengLM-Gen 가중치](https://huggingface.co/mispeech/midashenglm-gen/tree/598b91a0abbdf15b5f979a0f8d8b0ef86533dbc1)를 로컬에서 실행했다. 래퍼와 모델은 Apache 2.0으로 표시되며, 원저자의 [모델 이용 제한](https://huggingface.co/mispeech/midashenglm-gen#use-restrictions)을 함께 확인했다.
- `client/Assets/_Project/Audio/MiDasheng/`에 재생 상황별 16kHz 모노 PCM WAV를 저장했다. 래퍼와 가중치는 Unity의 Assets 밖에서 사용했다. 로컬 실행에서는 GPU 추론에 BF16을 사용하고 역푸리에 변환을 수행하는 출력 단계는 FP32로 계산했다. WAV에는 길이·음량 조정과 시작·끝 처리를 적용했다.

## VARCO Sound MCP로 생성한 게임 사운드 (2026-11-24)

- NC AI의 [VARCO Sound MCP](https://sound.varco.ai/en)로 [사운드 생성 프롬프트 115개](Art/sound-generation-prompts.md)를 실행했다. 효과음·배경음은 텍스트 효과음 생성, 음악은 보컬을 끈 음악 생성으로 요청했다. 공식 안내에 따르면 결과물의 상업 이용과 권리 범위는 요금제에 따라 달라질 수 있다. [MCP 출시 안내](https://sound.varco.ai/ko/blog/261109-releasenote)
- `client/Assets/_Project/Audio/VARCO/`에는 원본 샘플레이트와 채널을 유지한 16비트 PCM WAV를 저장했다. 재생 상황에 맞춰 길이와 시작·끝을 다듬었다. 음악 원본은 MP3로 받아 필요한 구간을 WAV로 변환했다.
- 2026-11-27에 같은 VARCO Sound MCP로 원소별 기본 공격음 14개와 추가 효과음 6개를 제작했다. 재생용 48kHz 모노 16비트 PCM WAV는 `client/Assets/_Project/Audio/ElementAttacks/`에 저장했다. [원소별 공격 효과음](Plans/2026-11-27-elemental-attack-sounds.md)

## Button Sounds 클릭음 (2026-11-26)

- Josh Comeau의 [`raddy-medium.wav`](https://github.com/joshwcomeau/button-sounds/blob/e0fd81a459cb7ecacd0aa677e477ba8730d6bcdc/package/audio/raddy-medium.wav)에서 첫 번째 누름 소리인 1.000~1.200초 구간을 잘랐다. 48kHz 스테레오를 유지하고 24비트 PCM으로 저장한 파일은 `client/Assets/ThirdParty/ButtonSounds/Audio/menu_button_click.wav`다. 기존 카탈로그의 기본 클릭음에 연결한다.
- 제작자가 [원본 음원 사용 안내](https://github.com/joshwcomeau/button-sounds/blob/e0fd81a459cb7ecacd0aa677e477ba8730d6bcdc/docs/raw-audio-files.md)에서 음원에도 MIT를 적용한다고 명시한다. 배포용 라이선스 전문은 `client/Assets/StreamingAssets/ThirdParty/ButtonSounds/LICENSE.txt`에 포함한다.

## Elemental Legion 영상 제작 도구 (2026-11-28)

영상 작업 폴더는 `.artifacts/elemental-legion-showmatch/`다. 아래 설치 경로는 이 폴더를 기준으로 한다. PowerShell에서 `. ./Activate-VideoTools.ps1`을 실행하면 현재 세션에서 FFmpeg, FFprobe, `azd`, Audio Descriptions 전용 Python을 사용할 수 있다.

- **Remotion 4.0.547**과 `@remotion/cli`, `@remotion/media`를 `remotion/`에 설치했다. npm 버전은 `remotion/package-lock.json`에 고정했다. Remotion Studio는 해당 폴더에서 `npm.cmd run dev`로 연다. 개인 포트폴리오 제작에는 Remotion Free License 조건이 적용된다. [npm 배포본](https://www.npmjs.com/package/remotion/v/4.0.547) · [Remotion 라이선스](https://www.remotion.dev/docs/license/pricing)
- **iArt 스킬 4개**는 `motion-skills`가 안내하는 `motion-design-skills` 팩에서 가져왔다. 커밋 `b85e50c4cef5ff17aa2187a10d49d2dae9226c74`의 `remotion-video`, `motion-art-direction`, `shot-composition`, `beat-sync-editing`을 `%USERPROFILE%/.codex/skills/`에 설치했다. MIT 고지는 `tools/licenses/iart-motion-design-skills.LICENSE`에 있다. [팩 목록](https://github.com/iart-ai/motion-skills#the-19-packs) · [고정 커밋](https://github.com/iart-ai/motion-design-skills/tree/b85e50c4cef5ff17aa2187a10d49d2dae9226c74)
- **FFmpeg·FFprobe 9.1**은 `tools/ffmpeg/`에 설치한 Gyan Windows x64 Essentials 배포본이다. 공식 SHA-256과 대조했고 GPL v3 이상 고지는 `tools/ffmpeg/LICENSE`에 있다. [Windows 배포본](https://www.gyan.dev/ffmpeg/builds/)
- **OBS Studio 33.0.3** Windows x64 ZIP을 `tools/obs/`에 풀었다. 공식 SHA-256과 대조하고 `portable_mode.txt`로 휴대용 모드를 설정했다. 실행 파일은 `tools/obs/bin/64bit/obs64.exe`이며 GPL v2 고지는 `tools/licenses/obs-studio-COPYING.txt`에 있다. [공식 릴리스](https://github.com/obsproject/obs-studio/releases/tag/33.0.3) · [휴대용 모드 안내](https://obsproject.com/kb/portable-mode)
- **Microsoft AI Audio Descriptions**는 커밋 `be76687c6cc4ee9667328bcc380d76c1bb95ab94`를 `tools/ai-audio-descriptions/`에 설치했다. 원본 MIT 고지는 `license.md`에 있다. Python 3.14.7 가상환경과 Studio 웹 의존성을 설치했다. 잘못된 WebVTT 시간 표기를 오류로 처리하도록 원본이 허용하는 `webvtt-py` 0.5.1을 선택했다. Python 패키지는 `tools/ai-audio-descriptions.requirements.lock.txt`에 고정했다. [고정 커밋](https://github.com/microsoft/ai-audio-descriptions/tree/be76687c6cc4ee9667328bcc380d76c1bb95ab94) · [webvtt-py 0.5.1](https://pypi.org/project/webvtt-py/0.5.1/)
- **Azure Developer CLI 1.40.0**은 `tools/azd/`에 설치했다. 공식 SHA-256과 대조했으며 설정 디렉터리는 영상 작업용 `tools/azd/config/`로 지정했다. MIT 라이선스는 `tools/licenses/azure-developer-cli.LICENSE`에, 제3자 고지는 `tools/azd/NOTICE.txt`에 있다. [공식 릴리스](https://github.com/Azure/azure-dev/releases/tag/azure-dev-cli_1.40.0)

Remotion은 기존 오프닝 영상에서 한글을 얹은 대표 프레임과 1초 MP4를 렌더링했다. FFprobe에서 H.264, 1280×720, 30fps, 30프레임을 확인했다. Audio Descriptions는 원본 오프라인 테스트 33개와 Studio 빌드를 통과했다. 로컬 테스트 음으로 한글 WebVTT 시점에 음성을 얹고 원본 음량을 낮추는 과정도 확인했다. 검증 기록은 `verification/`에 있다.

### 메뉴·대기실의 한국어 해설

- **Supertonic 3**의 Python 패키지 `supertonic` 1.3.1과 모델 리비전 `3cadd1ee6394adea1bd021217a0e650ede09a323`을 영상 작업 폴더의 `tools/supertonic/`에 설치했다. Python 패키지에는 MIT가, 모델에는 OpenRAIL이 적용된다. 고지는 `.venv/Lib/site-packages/supertonic-1.3.1.dist-info/licenses/LICENSE`와 `model/LICENSE`에 있다. 고정한 의존성은 `requirements.lock.txt`에, 모델 파일의 해시는 `model/download-manifest.json`에 기록했다. [Python 배포본](https://pypi.org/project/supertonic/1.3.1/) · [고정 모델과 라이선스](https://huggingface.co/Supertone/supertonic-3/tree/3cadd1ee6394adea1bd021217a0e650ede09a323)
- 기본 제공 `M3` 목소리에 한국어 `ko` 옵션을 썼다. 대사에 맞춰 만든 WAV 6개가 각 자막의 시간 안에 끝나는 것을 확인했다. 대사 원본은 `remotion/src/opening-cues.json`, 합성 스크립트는 `voice/synthesize-opening.py`, 자막은 `voice/opening.ko.vtt`에 있다. Unity 메뉴 BGM과 프로젝트의 VARCO UI·대기실 효과음을 편집본에 함께 사용했다. [프로젝트에 적용한 VARCO 사운드](#varco-sound-mcp로-생성한-게임-사운드-2026-11-24)

# 외부 자료와 고지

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

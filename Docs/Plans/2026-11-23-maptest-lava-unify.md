# MapTest 용암 지면과 유닛·건물의 조명 통일 (1·2단계)

## 목표

MapTest 지면이 "식은 현무암"으로 보이고 유닛·건물이 지면 위에 합성된 것처럼 보이는 문제를 해결한다. 3단계 아트 방향 전환(용암 강·웅덩이 확장, 페인팅 타일 교체)은 이 계획의 결과를 보고 결정한다.

완료 조건:
- 같은 카메라 위치에서 지면이 청회색이 아니라 따뜻한 짙은 숯색으로 읽히고, 열린 용암과 균열이 블룸과 함께 발광한다.
- 지면·시설·원소 유닛이 같은 환경광을 받는다.
- 열린 용암과 가까운 시설·유닛의 아래쪽 면에 주황 반사광이 보이고, 멀어지면 사라진다.
- 다른 씬(Legion, ElementGallery 등)의 화면은 바뀌지 않는다.
- 같은 해상도·분대 수에서 GPU 시간 증가가 0.3ms 이하다.

## 원인 요약

| 원인 | 위치 |
| --- | --- |
| 암석 색이 차가운 청회색 | `MapTestBasalt.mat` `_PlateTint (.435,.455,.49)`, `_AshTint` |
| 사진의 주황색을 일부러 제거 | `MapTestBasalt.shader` 131행 `rope * half3(.86,1.19,1.32)` |
| 용암 밝기를 중앙에서 멀어질수록 감쇠 | 같은 파일 264행 `intensity` |
| 지면만 별도의 푸른 앰비언트 하한 사용 | 같은 파일 274행 `max(half3(.34,.41,.49), SampleSH(geom))` |
| 씬 환경광이 기본 스카이박스(차가운 회색) | `MapTest.unity` `m_AmbientMode: 0`, `m_AmbientSkyColor (.212,.227,.259)` |
| 사진 질감이 18~28m로 늘어나 유닛 대비 스케일이 깨짐 | `_SurfaceMeters 18`, `FanSurface`의 `/28` 고정값 |
| 시설·유닛이 용암의 빛을 받지 않음 | `Facility.shader` 131행, `ElementBody.shader` 309행 `bakedGI` |

## 1단계: 지면 수치·색 조정

수정 파일: `client/Assets/_Project/Scenes/Preview/MapTestBasalt.shader`, `MapTestBasalt.mat`

### 1-1. 암석 색을 따뜻한 숯색으로
- `_PlateTint`: `(.435,.455,.49)` → `(.37,.35,.335)`.
- `_AshTint`: `(.47,.475,.485)` → `(.43,.415,.40)`.
- 적용 결과: `(.28,.23,.20)`은 너무 어둡고, `(.38,.34,.31)`은 흙·사막 암석처럼 보였다. 태양색 `(1,.81,.63)`이 이미 따뜻하므로 암석은 거의 중성으로 두는 편이 용암과의 대비가 좋다.
- `basalt *= lerp(half3(.85,.89,1.01),half3(1.16,1.03,.92),coarse)`(335행)의 푸른 쪽 끝 `(.85,.89,1.01)`을 `(.90,.86,.84)`로 바꿔 넓은 영역의 청색 얼룩을 없앤다.
- `FanSurface`는 `_PlateTint * (photo.rgb / .083)`으로 사진의 원래 색을 그대로 곱한다. 사진 자체가 청회색이면 1-1만으로 부족하므로, 사진 색에서 채도를 빼고 `_PlateTint`만 남기는 `_PhotoSaturation`(0~1, 기본 .35) 속성을 추가한다.

### 1-2. 주황색 제거와 거리 감쇠 삭제
- 131행: `rope * half3(.86,1.19,1.32)` → `rope`. 주름 사진의 주황빛 잔열을 그대로 둔다. 발광이 아니라 알베도이므로 균열 밖에서 빛나지는 않는다.
- 264행: `intensity`를 1로 고정하고 해당 줄을 삭제한다. 외곽 용암도 같은 밝기로 읽혀야 한다.
- 380행: `shade *= 1 - (.83-crustReflectance) * ...`의 `.83` → `.60`. 용암 위 껍질이 너무 검게 눌리지 않게 한다.

### 1-3. 디테일 밀도와 스케일
- `_DetailStrength`: 1 → .45.
- `_SurfaceMeters`: 18 → 26.
- `FanSurface`의 `/ 28`, `RegionalRock`의 `* float2(.43,.54)`는 하드코딩이다. `_FanMeters`(기본 28, 범위 20~60) 속성으로 빼서 인스펙터에서 조정할 수 있게 한다. 첫 값은 38.
- `stoneGrain` 대비(334행 `lerp(.27,.41,fold)`) → `lerp(.18,.28,fold)`. 미세 명암을 낮춰 유닛이 텍스처 노이즈에 묻히지 않게 한다.

### 1-4. 발광 강도
- `_EmissionStrength`: 1 → 1.6.
- 블룸은 따로 만들지 않는다. 플레이 중에는 `ElementalVisuals.Glow.cs`가 카메라 후처리를 켜고 Bloom(threshold .85, intensity .55, scatter .55)·ACES·ColorAdjustments를 붙인다. 씬 카메라의 `m_RenderPostProcessing: 0`은 편집 화면에서만 적용된다.

### 1-5. 지면의 앰비언트 하한을 중성으로
- 274행 `max(half3(.34,.41,.49), SampleSH(geom))`의 푸른 하한을 `half3(.30,.28,.27)`로 바꾼다. 하한을 바로 지우면 어두운 `_PlateTint`와 겹쳐 지면이 검게 눌리므로, 2-1에서 씬 환경광을 바꿀 때 공식 전체를 교체한다.

### 1단계 검수
- 기존 대표 구간 4곳을 수정 전·후로 캡처한다: 본진 앞 (656, 355.5), 중앙 (840, 840), 동쪽 통로 (980, 355), 남동 외곽 (1430, 150).
  - 수정 전: `.artifacts/maptest-flow/after/*-final-ground.png` (현재와 같은 셰이더 해시, 같은 카메라).
  - 수정 후: Unity 메뉴 `Tools/MapTest/지면 캡처 (대표 구간 4곳)` → `.artifacts/maptest-lava-step1/after/`. 에디터가 열린 상태에서는 `.artifacts/maptest-lava-step1/capture.request` 파일을 만들면 2초 안에 촬영한다.
  - 비교 시트: `.artifacts/maptest-lava-step1/compare-v1~v3.jpg` (v3가 최종). 수정 전 캡처는 다른 시점에 찍은 것이라 노출이 완전히 같지는 않다.
- 1단계 결과: 청회색이 사라지고 용암·균열이 지면과 분리되어 읽힌다. 다만 외곽의 사진 잔디테일(깃털 모양 주름)은 `_DetailStrength`가 노멀만 줄이므로 거의 그대로다. 사진 질감 자체의 밀도는 3단계 텍스처 교체에서 다룬다.
- 임시 도구 `Scripts/Editor/MapTestLookCapture.cs`는 2단계 검수까지 쓰고 삭제했다.
- `_GreyMode`로 지형 형태가 바뀌지 않았는지 확인한다(이번 단계는 색·질감만 바꾼다).
- 본진·분대가 있는 화면에서 유닛 실루엣이 지면보다 먼저 읽히는지 확인한다.

## 2단계: 조명 통일과 용암 반사광

### 2-1. 환경광 출처를 하나로
지면·시설·원소 유닛은 모두 `SampleSH`를 쓴다. 따라서 씬 환경광 하나를 바꾸면 셋이 같이 바뀐다.

- `MapTest.unity` Lighting 설정: `m_AmbientMode` 0(Skybox) → 1(Trilight).
  - Sky `(.20,.21,.24)`: 위쪽은 약간 차갑게 유지해 형태를 읽히게 한다.
  - Equator `(.16,.11,.08)`
  - Ground `(.30,.10,.03)`: 아래쪽은 용암에서 올라오는 따뜻한 빛.
- 지면 셰이더 274행을 시설과 같은 식으로 바꾼다.
  `ambient = SampleSH(geom) + _AmbientFill * lerp(half3(.42,.52,.68), half3(.95,.92,.8), geom.y*.5+.5)`
  `_AmbientFill` 속성(기본 .14)을 지면 셰이더에 추가한다.
- `MapTestTerrain.PrepareTiles()`가 `lightProbeUsage = Off`로 두므로 지면의 `SampleSH`는 환경광만 읽는다. 시설·유닛도 같은 환경광을 받는지 프레임 디버거로 확인한다.
- `MapTest Sun`의 `(1,.81,.63)`, 강도 1.35는 유지한다.

### 2-2. 용암 반사광 (지면 → 시설·유닛)
지면의 열린 용암 지도를 전역 텍스처로 공개하고, 시설·유닛 셰이더가 자기 위치 아래의 열을 읽어 아래쪽 면에 주황빛을 더한다. 광원을 추가하지 않으므로 비용은 텍스처 1회 샘플이다.

`MapTestTerrain.cs`
- 직렬화 필드 추가(인스펙터 노출): `lavaBounceColor`(HDR, 기본 `(1.0,.35,.06)`), `lavaBounceStrength`(0~2, 기본 .6), `lavaBounceHeight`(m, 기본 3), `lavaBounceBlurMip`(0~6, 기본 3, 약 8m 번짐).
- `OnEnable`·`Bind`에서 전역값을 설정한다.
  - `Shader.SetGlobalTexture("_LavaHeatMap", surface.GetTexture("_FlowField"))`: b 채널이 열린 용암 바닥이다.
  - `Shader.SetGlobalVector("_LavaHeatRect", new Vector4(0, 0, 1f/MapSize, 1f/MapSize))`
  - `Shader.SetGlobalVector("_LavaBounce", new Vector4(strength, height, blurMip, 1))`, `Shader.SetGlobalColor("_LavaBounceColor", color)`
- `OnDisable`에서 `_LavaBounce.x = 0`으로 되돌린다. 다른 씬에서는 전역값이 0이라 계산이 꺼진다.
- `_FlowField` 텍스처의 import 설정에 mipmap이 켜져 있는지 확인한다. 꺼져 있으면 `blurMip`이 동작하지 않는다.

공용 HLSL 추가: `client/Assets/_Project/Shaders/LavaBounce.hlsl`
```hlsl
TEXTURE2D(_LavaHeatMap); SAMPLER(sampler_LavaHeatMap);
float4 _LavaHeatRect, _LavaBounce; half4 _LavaBounceColor;

// 지면의 열린 용암을 번진 밉으로 읽어, 아래를 향한 면에 주황빛을 더한다.
half3 LavaBounce(float3 positionWS, half3 normalWS, float groundY)
{
    if (_LavaBounce.x <= 0) return 0;
    float2 uv = (positionWS.xz - _LavaHeatRect.xy) * _LavaHeatRect.zw;
    if (any(uv < 0) || any(uv > 1)) return 0;
    half heat = SAMPLE_TEXTURE2D_LOD(_LavaHeatMap, sampler_LavaHeatMap, uv, _LavaBounce.z).b;
    half facing = saturate(.35 - normalWS.y * .65);           // 아래·옆면일수록 강하게
    half falloff = saturate(1 - (positionWS.y - groundY) / max(.1, _LavaBounce.y));
    return _LavaBounceColor.rgb * (_LavaBounce.x * heat * facing * falloff * falloff);
}
```
- `groundY`는 우선 0으로 두고 높이 감쇠를 오브젝트 원점 기준으로 근사한다. MapTest 높이 범위가 −4~5m라 오차가 보이면 `_HeightMap`도 전역으로 공개해 같은 함수에서 읽는다(2-4 참조).

`Facility.shader` 131행 근처
- `#include "LavaBounce.hlsl"`
- `lighting.bakedGI = SampleSH(normal) + _AmbientFill*... + LavaBounce(input.world, normal, 0);`
- 금속성이 높은 금장 부분은 `bakedGI`가 거의 반영되지 않으므로, 확인 후 필요하면 `color += LavaBounce(...) * albedo * metal * .5`를 추가한다.

`ElementBody.shader` 309행 근처
- `lighting.bakedGI = SampleSH(normal) + _AmbientFill*fill + LavaBounce(input.world, normal, 0);`
- 투명 원소(물·얼음 등)는 `bakedGI` 경로가 다를 수 있다. 원소별로 ElementGallery에서 확인하고, 투명 경로에도 같은 값을 더한다.

### 2-3. 건물 접지감
- `ElementalVisuals.Facilities.cs`의 `facilityGroundGlowStrength .052`, `facilityGroundGlowRange 1.85`를 MapTest에서 .12 / 2.2로 올려 비교한다. 직렬화 필드라 인스펙터에서 조정한다.
- 시설 발광이 없는 상태(건설 중·비활성)에서도 접지감이 필요하면 `FacilityGroundGlow` 재질에 그을림(어두운 반지름)을 추가하는 안을 별도로 검토한다. 이번 범위에서는 수치 조정까지만 한다.

### 2-4. 필요할 때만: 지면 높이 반영
2-2의 `groundY = 0` 근사로 언덕 위 유닛이 반사광을 못 받거나 낮은 곳에서 과하게 받으면, `MapTestTerrain`이 `_HeightMap`도 `_LavaGroundHeight`로 전역 공개하고 `LavaBounce`가 `height*9-4`로 지면 높이를 읽게 한다. 텍스처 샘플이 1회 늘어난다.

### 2단계 검수
- 1단계와 같은 4곳을 캡처한다. 그중 동쪽 통로처럼 열린 용암 바로 옆에 분대와 시설을 둔 장면을 추가로 캡처한다.
- `_LavaBounce.x = 0`과 기본값을 같은 프레임에서 비교해 효과만 따로 확인한다.
- Legion, ElementGallery, SolarFlareUiPreview 씬을 열어 화면이 수정 전과 같은지 확인한다(전역값 0 확인).
- 프레임 디버거에서 시설·유닛 패스의 `_LavaHeatMap` 바인딩을 확인한다.
- GPU 시간: 같은 해상도·분대 수에서 수정 전·후를 비교한다(목표 +0.3ms 이하).
- EditMode 테스트: `MapTestTerrain`이 활성화 시 `_LavaBounce.x > 0`, 비활성화 시 0을 설정하는지 확인하는 테스트 1개를 `Tests/EditMode`에 추가한다.

### 2단계 적용 결과 (2026-11-23)
- 환경광: Trilight Sky `(.26,.28,.33)`, Equator `(.16,.11,.08)`, Ground `(.30,.10,.03)`. 처음 정한 Sky `(.20,.21,.24)`는 건물의 푸른색이 지나치게 죽어 올렸다.
- 지면 셰이더: `ambient = SampleSH + _AmbientFill(.14) * 시설과 같은 색 보간`.
- `LavaBounce.hlsl`
  - 위에서 내려다보는 카메라에는 지붕이 주로 보이므로 윗면도 .4를 받게 했다(`facing = .7 - n.y*.3`).
  - 번진 밉 값은 용암 강 옆에서 .2~.3으로 낮아 두 배로 올렸다.
  - 높이는 `_HeightMap`을 전역(`_LavaGroundMap`)으로 받아 실제 지면 기준으로 줄인다(2-4를 함께 적용).
- 시설·유닛: 푸른 석재에 붉은빛을 곱하면 청록으로 탁해진다(강도 3으로 진단해 확인). 그래서 표면색과 무관한 열기 `.12`와 윤곽 `rim²*.8`을 더한다.
- `MapTestTerrain` 값: 세기 1.5, 높이 5m, 번짐 밉 4.5(약 22m). `MapTestFlow.png`의 밉맵을 켰다. 지면 셰이더는 LOD 0만 읽으므로 지면에는 영향이 없다.
- 2-3(건물 접지 발광)은 보류했다. LegionClient 프리팹 값이라 모든 씬에 영향을 주고, 캡처 도구가 접지 발광을 그리지 않아 검증할 수 없다.
- 검수
  - `.artifacts/maptest-lava-step2/compare-final.jpg`: 전후 비교.
  - `bounce-only.png`, `zoom.png`: 반사광 끔·켬만 다른 비교.
  - 용암 밝기는 같고(R 194→193), 건물의 파란 채널은 51→35로 줄어 주변과 같은 색조로 묶였다.
- 테스트: `MapTestGroundTests.LavaBounceIsPublishedOnlyWhileMapTestTerrainIsEnabled` 추가. 기존 FacilityEffects·FacilityModel·M3Asset 테스트와 함께 통과했다.
- 남은 확인: 플레이 모드에서 실제 분대·HUD와 함께 볼 것, 다른 씬(Legion·ElementGallery)을 직접 열어 보는 회귀 확인. 코드상으로는 전역값이 0이면 반사광이 꺼진다.

## 작업 순서와 예상 시간

| 순서 | 작업 | 예상 |
| --- | --- | --- |
| 1 | 수정 전 캡처 4곳 + GPU 시간 기록 | 0.5h |
| 2 | 1-1 ~ 1-3 색·디테일·스케일 | 1.5h |
| 3 | 1-4 Volume·블룸, 1-5 앰비언트 하한 제거 | 1h |
| 4 | 1단계 검수 캡처 → 사용자 확인 | 0.5h |
| 5 | 2-1 씬 환경광 통일 | 1h |
| 6 | 2-2 `LavaBounce.hlsl`, `MapTestTerrain` 전역값, 시설·유닛 셰이더 연결 | 2.5h |
| 7 | 2-3 접지 발광 수치 | 0.5h |
| 8 | 2단계 검수, 다른 씬 회귀 확인, 테스트 | 1.5h |

1단계가 끝나면 사용자 확인을 받고 2단계로 넘어간다. 1단계만으로 "식은 용암" 문제가 해결되지 않으면, 2단계 전에 3단계(용암 면적 확대)를 앞당길지 결정한다.

## 위험과 대응

- **사진 질감의 색이 tint로 덮이지 않음**: 1-1의 `_PhotoSaturation`으로 해결한다. 그래도 남으면 3단계 텍스처 교체 대상으로 넘긴다.
- **블룸이 HUD까지 번짐**: HUD가 오버레이 캔버스인지 확인한다. 카메라 렌더 캔버스라면 HUD를 블룸 이후 레이어로 분리한다.
- **원소 유닛 색 정체성 훼손**: 불·용암 계열이 아닌 원소(얼음·물)는 주황 반사광이 섞이면 색이 탁해진다. `ElementBody`의 투과 원소에는 `LavaBounce` 강도를 .5배로 낮춘다.
- **환경광 변경이 UI 프리뷰에 영향**: MapTest 씬 Lighting만 바꾸고 다른 씬의 Lighting 설정은 건드리지 않는다.

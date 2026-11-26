# 우주 전장의 부유 시설

승인된 [시설 시안](../../.artifacts/legion-floating-facilities-20261124/01-facility-lineup.png)을 기준으로 원시핵, 포집기, 응집로, 점화로, 수호 위성, 자기권을 만든다. 시설은 관측된 서버 좌표에 머물며 높이만 천천히 바뀐다. 자기권은 원시핵과 함께 움직인다.

- [x] HLSL에서 시설의 입체 형상과 재질, 자기권의 투명한 표면, 부유 높이를 계산한다. 실제 형상의 깊이를 써서 시설과 유닛이 화면에서 올바르게 겹치게 한다.
- [x] Unity에서 절차적 드로를 연결한다. 우주 카메라가 활성화된 Legion과 MapTest에서 시설, 건설 미리보기, 마지막 관측을 같은 경로로 표시한다. 지상 씬은 기존 메시 경로를 사용한다.
- [x] 부유 주기와 진폭을 프리팹 인스펙터에 노출한다. 화면 선택과 전투 효과의 시작점은 시각 높이에 맞춘다. 점유·시야·사거리의 기준은 서버 좌표를 따른다.
- [x] Unity 임포트와 EditMode 테스트를 실행한다. 실제 전장 카메라에서 시설별 형태, 자기권과 원시핵의 겹침, 서로 다른 시점의 부유를 확인한다.

Unity 6의 `Graphics.RenderPrimitives`와 URP 셰이더를 사용한다. uRaymarching의 프록시 경계와 깊이 기록 방식을 검토했다. Asset Store의 Raymarcher는 범용 도구다. 기존 렌더링에 맞춘 원본 HLSL을 작성한다. [Unity API](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/graphics/renderprimitives) · [uRaymarching URP](https://github.com/hecomi/uRaymarching/blob/master/Documents/UniversalRP.md) · [Raymarcher](https://assetstore.unity.com/packages/tools/game-toolkits/raymarcher-168069)

## 조정과 확인 결과

- 시안과 Unity 캡처를 대조해 원시핵의 하부 장갑과 결정 면, 포집기의 비대칭 집게, 응집로의 소용돌이, 점화로의 두 고리, 수호 위성의 정면 방패와 번개를 보정했다. 자기권의 앞뒤 자력선은 각각의 깊이로 그린다. 시안과 실제 렌더 사이에는 금속의 잔질감과 발광의 번짐에 차이가 남는다. [시설별 비교](../../.artifacts/legion-space-facility-validation-20261124/concept-comparison.png)
- 시설의 평균 높이는 2.2m, 부유 진폭은 0.65m, 주기는 7.8초다. 자기권에 원시핵과 같은 위상을 사용했고 외형에는 서버 반경의 83%를 적용했다. 점화로 확대 캡처의 최고점과 최저점에서 XZ 좌표는 같았고 화면에서 세로 66.19px, 가로 0.08px 차이가 났다. [부유 영상](../../.artifacts/legion-space-facility-validation-20261124/facility-hover.webp) · [측정값](../../.artifacts/legion-space-facility-validation-20261124/hover-measurement.json)
- RTX 3060 Ti·Direct3D 11 환경에서 셰이더 진단 0건과 시설·마지막 관측·MapTest EditMode 테스트 41개 통과를 확인했다. 서버 관측 프레임을 재현한 Unity 렌더에서 시설 6종을 비교했다. 별도 로컬 일반 서버에 접속한 Legion Play에서는 서버가 보낸 원시핵이 부유 셰이더로 표시됐다. [전장 검토 화면](../../.artifacts/legion-space-facility-validation-20261124/field.png) · [Legion Play](../../.artifacts/legion-space-facility-validation-20261124/live-legion.png)

## Shadertoy 사례를 참고한 외형 보정

이전 비교에서 금속의 굽은 면이 평평하게 보이고, 결정 내부의 밝기가 고르며, 응집로의 소용돌이가 단단한 관처럼 보였다. 시안에서 시설마다 다른 외곽선, 좁은 금빛 반사, 반투명한 결정과 에너지의 깊이를 각각 확인한다.

- 원작자가 설명한 이미지 기반 조명과 굴절 원리를 참고해 절차적 반사, 면 사이의 가림, 결정의 빛 통과를 HLSL로 구현한다. 외부 셰이더 코드와 텍스처는 도입하지 않는다. [Reinder Nijhoff의 Image-Based Lighting](https://reindernijhoff.net/2018/04/image-based-lighting/) · [Felix Zhu의 Refractive Ray Marching](https://codezhu.space/?p=619)
- Reinder Nijhoff의 `Himalayas`에서 부피 안의 밀도와 빛을 누적하는 방법을 참고했다. 응집로는 곡선의 안개 밀도를 직접 계산한다. 자기권은 얇은 자력선, 곡면을 타는 이온층과 밝은 마디를 보정하고 앞뒤의 깊이를 구분한다. [Himalayas](https://github.com/reindernijhoff/shadertoy/blob/master/himalayas/README.md)
- 같은 Unity 카메라와 시설 배치에서 보정 전후를 비교한다. RTX 3060 Ti·Direct3D 11에서 셰이더 컴파일, 근접 실루엣과 전투 거리, 부유 및 투명 효과의 깊이를 확인한다.

### 재촬영 결과

- 같은 카메라와 시각으로 네 차례 대조했다. 원시핵은 장갑의 반경과 각도를 다르게 두고 핵 아래로 앞 장갑을 연장했다. 포집기에 안쪽 집게와 28개의 금빛 입자를 넣었다. 응집로는 약 20° 기울인 삼각 틀 안에서 밀도와 발광을 누적한다. 점화로는 두 굴절층에 전류를 그렸고, 수호 위성은 전면 방패를 줄이고 번개 끝을 갈랐다. 자기권에는 빛나는 마디와 옅은 이온층을 추가했다. [같은 조건의 전후 비교](../../.artifacts/legion-shadertoy-facilities-20261124/review/round4/concept-before-after.png)
- 카메라의 8비트 타깃에서 밝은 부분이 약해지는 것을 확인해 HDR도 별도로 촬영했다. 시안에 비해 원시핵 장갑의 사선 겹침, 응집로의 가는 빛줄기 밀도, 금속의 밝은 반사 무늬에 차이가 남는다. [시안과 HDR 근접 비교](../../.artifacts/legion-shadertoy-facilities-20261124/review/round4-hdr/reference-current.png) · [HDR 전장](../../.artifacts/legion-shadertoy-facilities-20261124/review/round4-hdr/field.png)
- 전투 거리에서 시설을 읽기 쉽도록 포집기 1.35배, 응집로 1.18배, 수호 위성 1.38배의 외형 크기를 적용했다. 자기권 외형은 서버 반경의 70%다. 위치, 이동 점유와 공격 판정에는 서버 데이터를 사용한다. 점화로는 같은 월드 XZ에서 반 주기 동안 화면의 세로 방향으로 63.14px 움직였다. [측정값](../../.artifacts/legion-shadertoy-facilities-20261124/review/round4/hover-measurement.json)
- Unity에서 시설 본체, 자기권, 응집로 셰이더 메시지 0건과 EditMode 테스트 42개 통과를 확인했다. 로컬 일반 서버에 접속한 Legion Play 화면에서 서버가 보낸 원시핵의 표현도 확인했다. [셰이더 진단](../../.artifacts/legion-shadertoy-facilities-20261124/shader-diagnostics.json) · [Legion Play](../../.artifacts/legion-shadertoy-facilities-20261124/live-legion.png)

## 시안의 입체 형상 검토

이번 보정은 시안의 외곽선과 부품 배치에 집중한다. 각 시설에서 앞뒤 장갑의 겹침과 열린 공간을 확인하고, 단면에 폭과 두께를 주어 정면에서 비스듬한 방향으로 돌아가도 같은 구조로 보이게 한다.

- 원시핵의 감싸는 장갑, 포집기의 크기가 다른 두 집게, 응집로의 열린 삼각 틀, 점화로의 긴 양끝 결정과 두 고리, 수호 위성의 바깥쪽 방패를 시설별 HLSL에서 정의한다.
- 단색으로 그린 시설을 시안과 대조한다. 같은 시설을 비스듬한 시점에서 그려 부품의 깊이와 겹침을 확인한다. 자기권은 원시핵을 감싸는 투명 구의 크기와 중심을 확인한다.
- 실제 전장 카메라에서 형상과 부유, 프리팹 연결을 검사한다. 전투 화면에는 기존 색과 효과를 적용한다.

단색 검토에서는 색과 발광을 빼고 고정된 정면 17° 및 사선 방위각 38°에서 촬영했다. 정면 외곽의 가로/세로 비율은 원시핵 0.98, 포집기 0.92, 응집로 1.22, 점화로 0.53, 수호 위성 0.99다. 자기권의 지름 대비 원시핵 높이는 65%다. 원시핵 전면 장갑의 비틀림과 수호 위성의 옆 방패 연결부에는 시안과 차이가 남는다. [시안과 단색 형상](../../.artifacts/legion-facility-shapes-20261124/review/round2/shape-comparison.png) · [Legion 기본 카메라](../../.artifacts/legion-facility-shapes-20261124/review/round2/field-game.png)

RTX 3060 Ti·Direct3D 11에서 셰이더 진단 0건과 관련 EditMode 테스트 42개 통과를 확인했다. 프리팹의 세 재질은 일반 전투 화면에서 단색 검토를 끈 상태로 로드된다. [프리팹 검사](../../.artifacts/legion-facility-shapes-20261124/prefab-shape-preview.json)

## 원시핵의 정면·후면·좌우 보정

새 [원시핵 멀티뷰](../../.artifacts/legion-nucleus-multiview-20261124/reference.png)를 기준으로 우주 전장의 원시핵 형상과 재질을 보정한다. 기존 부유와 시설 배치를 사용한다. 셰이더에서 입체 장갑, 적도 고리, 양끝 장식, 다면 결정을 정의한다. 판의 단면과 금속 모서리를 따로 잡고, 결정 안으로 들어온 광선의 이동 거리를 써서 청록색과 내부 밝기를 계산한다.

같은 전장 재질로 정면·후면·좌우·사선을 촬영한다. 측면은 상부 마름모와 하부 V자, 정면과 후면은 결정 앞을 지나가는 장갑과 감싸는 순서를 확인한다. 기본 전장 카메라에서도 청록색 핵, 청회색 판, 황동 테두리를 구분할 수 있는지 살핀다.

최종 렌더의 가로/세로 비율은 정면 0.957, 후면 0.952, 우측 0.579, 좌측 0.579다. 시안은 같은 순서로 0.965, 0.965, 0.522, 0.549다. 수정 전 양 측면은 0.715였다. 최종안에서 양쪽 상판이 드러나며, 시안보다 하부 장갑이 더 벌어져 있고 결정 내부의 빛이 고르다. [시안과 4방향 비교](../../.artifacts/legion-nucleus-multiview-20261124/round4/comparison.png) · [기본 전장 카메라](../../.artifacts/legion-nucleus-multiview-20261124/round4/field-nucleus.png)

RTX 3060 Ti·Direct3D 11에서 본체와 자기권, 응집로 셰이더 진단 메시지가 없었고, 시설과 마지막 관측, MapTest 관련 EditMode 테스트 42개가 통과했다. 우주 전장 렌더는 서버 관측 프레임을 재현해 확인했다. [셰이더 진단](../../.artifacts/legion-nucleus-multiview-20261124/round4/diagnostics.json)

## 원시핵 장갑 이미지 텍스처

멀티뷰의 청회색 강판과 황동 테두리를 참고해 밝기가 고른 반복용 이미지 텍스처 두 장을 만든다. 표면에 닿은 위치를 원시핵의 로컬 좌표 세 축으로 투영하고 표면 방향으로 섞는다. 이미지에서 읽은 색과 밝기로 금속색과 반사 폭을 조절한다. [Unity의 삼축 투영 설명](https://docs.unity3d.com/Packages/com.unity.shadergraph@17.0/manual/Triplanar-Node.html)

같은 형상, 시간, 카메라에서 텍스처 적용 전후를 정면·후면·좌우로 비교한다. 근접 캡처에서 강판의 마모와 황동의 흐린 얼룩이 구분되는지 확인하고, 기본 전장 거리에서 밝은 반사와 결정이 잘 보이는지 확인한다.

ImageGen으로 만든 강판과 황동 PNG를 `SpaceFacility` 재질에 연결했다. Unity는 PC에서 각 이미지를 1024×1024 sRGB BC7 텍스처와 11개 밉 레벨로 임포트했다. 같은 시각과 카메라에서 재질 복제본의 질감 강도를 0과 1로 바꿔 촬영했다. 좌측 상판에서 강판 결, 후면 하단 고리에서 황동의 마모가 뚜렷하다. 기본 전장 거리에서는 두 금속의 색 차이가 주로 보인다. [생성 프롬프트](../../.artifacts/legion-nucleus-textures-20261124/imagegen-prompts.txt) · [4방향 비교](../../.artifacts/legion-nucleus-textures-20261124/final/comparison.png) · [황동 확대](../../.artifacts/legion-nucleus-textures-20261124/final/brass-detail.png) · [전장 카메라](../../.artifacts/legion-nucleus-textures-20261124/final/field-nucleus.png)

RTX 3060 Ti·Direct3D 11에서 시설 셰이더 진단 메시지는 없었고 관련 EditMode 테스트 42개가 통과했다. [재질과 텍스처 연결](../../.artifacts/legion-nucleus-textures-20261124/final/material-binding.json) · [셰이더 진단](../../.artifacts/legion-nucleus-textures-20261124/final/diagnostics.json)

## 제공 FBX 5종의 우주 전장 배치

원시핵, 응집로, 점화로, 포집기, 수호 위성의 FBX 사본을 단순화하고 외곽선과 원본 UV를 확인한다. 파일에 들어 있는 색상과 노멀 이미지를 풀어 Unity 재질에 연결한다. 우주 표현 카탈로그에서 같은 시설 종류로 대응하고, 서버 관측 좌표와 기존 부유 높이를 사용해 그린다.

Unity에서 삼각형 수와 텍스처 연결을 확인한다. 정면·사선·전장 카메라에서 실제 시설을 비교하고, 건설 중과 마지막 관측 상태, 부유의 위아래 위치, 자기권과 시설의 겹침을 검증한다. [Unity 모델 임포트 기준](https://docs.unity3d.com/6000.0/Documentation/Manual/FBXImporter-Model.html)

원본은 각 500,000삼각형이다. 게임용 사본은 원시핵 12,000, 응집로 10,500, 점화로 10,000, 포집기 12,000, 수호 위성 14,000으로 합계 58,500삼각형이다. 원본의 색상과 탄젠트 공간 노멀을 새 UV에 2K로 구웠다. Blender 정면·사선에서 외곽이 겹치는 면적을 전체 외곽 면적으로 나눈 값은 99.42~99.66%다. [원본과 경량화 모델](../../.artifacts/legion-imported-facilities-20261124/art/render-comparison.jpg) · [Unity 임포트 기록](../../.artifacts/legion-imported-facilities-20261124/unity-import.json)

`LegionClient`에 우주 시설 카탈로그를 연결했다. 두 종류의 수호 위성이 같은 모델을 사용한다. 열린 원시핵 중앙과 응집로의 삼각 틀 안에는 기존 청록 결정과 소용돌이 셰이더를 그린다. 자기권과 원시핵은 같은 부유 위상을 사용한다. RTX 3060 Ti·Direct3D 11에서 전장 카메라와 근접 뷰를 확인했고 EditMode 테스트 48개가 통과했다. [전장 카메라](../../.artifacts/legion-imported-facilities-20261124/review/final/field-game.png) · [시설별 정면과 사선](../../.artifacts/legion-imported-facilities-20261124/review/final/facility-views.png)

## 부위별 색과 우주 시설 발광

[시설 시안](../../.artifacts/legion-floating-facilities-20261124/01-facility-lineup.png)의 청회색 강철, 황동, 주결정, 청록 홈을 각 모델의 UV 마스크로 구분한다. 부위의 기본색과 반사, 결정과 홈을 따라 흐르는 색을 재질에서 조절한다. 포집기에는 금빛 미립자, 점화로에는 고리의 흐르는 빛, 수호 위성에는 짧은 전류를 추가한다. 원시핵 결정의 굴절광, 응집로의 청록 소용돌이, 자기권의 얇은 자력선은 중심과 윤곽이 읽히도록 조정한다.

시설과 원소는 기존 최대 4개의 점광원을 공유한다. 가동 중인 시설에서 주결정 색의 빛이 주변 표면에 닿도록 한다. 블룸은 우주 카메라의 기존 볼륨으로 확인한다. 시안과 실전 거리, 동일 시점의 근접 전후, 시간에 따른 색 변화, 건설·유령 상태를 촬영한다. [URP 블룸 설정](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/post-processing-bloom.html) · [URP 광원 한도](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/lighting/light-limits-in-urp.html)

5종 재질은 1024×1024 선형 RGBA 마스크를 사용한다. 재질에서 강철, 황동, 주결정, 인레이, 흐르는 빛의 색을 각각 조절할 수 있다. 수호 위성은 장착한 원소의 색을 주결정과 방전에 섞는다. 건설·유령 상태에서는 외부 장식 효과를 줄이고 기존 표시를 사용한다. [부위별 마스크](../../.artifacts/legion-facility-pbr-20261124/masks/surface-mask-check.jpg) · [재질 연결](../../.artifacts/legion-facility-pbr-20261124/review/round2/mask-bindings.json)

최신 코드의 전장 캡처에서 시설 점광원 3개가 활성화됐다. 7.8초 간격으로 같은 부유 높이에서 촬영해 결정과 홈, 입자, 방전이 시간에 따라 달라지는 모습을 확인했다. Direct3D 11에서 관련 셰이더 5종의 진단 메시지는 없었고 EditMode 테스트 48개가 통과했다. [시안 및 적용 전후](../../.artifacts/legion-facility-pbr-20261124/review/round2/comparison.png) · [시간별 변화](../../.artifacts/legion-facility-pbr-20261124/review/round2/time-comparison.png) · [전장 카메라](../../.artifacts/legion-facility-pbr-20261124/review/round2/field-game_arc.png)

고정 노출 정면에서 세 색상 채널이 모두 250 이상인 시설 픽셀의 비율은 포집기 1.59%에서 0.09%, 점화로 2.70%에서 0.34%, 수호 위성 0.95%에서 0.15%로 줄었다. 점광원을 끄면 시설 인접 표면의 색이 달라졌다. 임시 카메라에서 블룸 볼륨 강도 0.48과 0을 각각 적용했으나 편집기 캡처에서는 두 화면의 픽셀이 같았다. [점광원 대조](../../.artifacts/legion-facility-pbr-20261124/review/round2/field-game_noLights.png) · [셰이더 진단](../../.artifacts/legion-facility-pbr-20261124/review/round2/diagnostics.json)

## 수호 위성 수정 위의 원소

메인 전장과 MapTest의 수호 위성에 건설할 때 지정한 원소를 띄운다. 완공 시설의 실제 관측 상태에서 기존 원소 메시와 입자를 그린다. FBX의 중앙 수정 끝을 부착점으로 사용하며, 절차형 시설에서는 셰이더의 수정 높이를 사용한다. 시설의 부유 위치와 기울기를 따라가고 기존 인스펙터의 원소 크기·수정과의 간격·상하 진폭을 적용한다.

기존 원소 배치와 인스턴스 렌더링을 재사용한다. 서버는 기존 방어 규칙을 적용하고 Unity는 현행 시설 모델에 원소를 그린다. 두 계열의 장착 원소, 미완공 상태, 기울어진 수정 위의 간격과 시간에 따른 높이 변화를 검사하고 실제 전장 카메라에서 확인한다.

기존 구현에서 완공 위성의 원소가 그리기 목록에 들어가지 않는 것을 불·암흑 물질·물 회귀 테스트로 재현했다. 수정 후 모델과 절차형 대체 경로 모두 위성의 기울기를 따랐고, 수정 위의 간격이 시각에 따라 바뀌었다. 시설과 건물 기억 관련 EditMode 31개가 통과했다. 전체 365개 중 363개가 통과했으며 실패한 두 항목은 기존 조명 테스트다. [EditMode 결과](../../.artifacts/2026-11-26-guarding-satellite-element/editmode.json)

메인 전장 카메라의 기본 줌에서 왼쪽 불꽃과 오른쪽 암흑 물질을 구분할 수 있었다. 최대 확대에서는 부유의 위쪽과 아래쪽 시점 모두에서 원소가 수정 위에 표시됐다. 확인 범위는 실제 카메라를 사용한 Editor 프리뷰다. [기본 줌](../../.artifacts/2026-11-26-guarding-satellite-element/battlefield.png) · [부유 상단](../../.artifacts/2026-11-26-guarding-satellite-element/near-high.png) · [부유 하단](../../.artifacts/2026-11-26-guarding-satellite-element/near-low.png)

### 장착 원소에 따른 방전

우주 모델을 그릴 때 번개를 지정한 수호 위성에서만 수정 밖으로 갈라지는 방전 선을 그린다. 장착 원소의 색과 수정 발광은 기존 표시를 사용한다. 기존 번개 장착 플래그를 셰이더에서 읽고, 같은 카메라와 시간에 불·암흑 물질·번개 위성을 비교한다.

동일한 전장 카메라와 시각의 Editor 프리뷰에서 수정 전에는 세 위성이 방전했고, 수정 후에는 번개 위성에만 방전 선이 보였다. 세 위성의 장착 원소와 수정 발광을 확인했다. 셰이더 진단 0건, 시설 모델 EditMode 테스트 21개 통과. [수정 전](../../.artifacts/2026-11-26-guarding-satellite-lightning/before.png) · [수정 후](../../.artifacts/2026-11-26-guarding-satellite-lightning/after.png) · [EditMode 결과](../../.artifacts/2026-11-26-guarding-satellite-lightning/facility-editmode.json)

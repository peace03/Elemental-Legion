# 원소 8종 사실풍 개편 · 유동 모션 · HDR 발광 구현 계획

상태: **구현 완료 (Unity Editor Play 시각 확인 대기)** · 작성 2026-12-02

승인된 시안 3장([어두운 배경 시인성](../Reports/2026-12-02-concept-dark-visibility.jpg), [결정·생명](../Reports/2026-12-02-concept-crystal-life.jpg), [자기장·붕괴](../Reports/2026-12-02-concept-magnetism-decay.jpg))과 사용자 확정 피드백을 바탕으로, 정적인 외형이 아니라 **실제 전장에서 유동적으로 살아 움직이고 물리적으로 빛을 내는 8종 원소**를 구현한다.

---

## 1. 확정 방향 요약

| 원소 | 확정 외형 | 유동 모션(Living Motion) | 발광·조명 포인트 |
| --- | --- | --- | --- |
| **결정 (`crystal`)** | **자수정 보라(Amethyst Purple)** 육각 수정 군집 | 시야각·회전·결정별 위상에 따른 내부 패싯 반짝임·은은한 맥동 | 내부 자색 굴절핵 + 라벤더-화이트 모서리 스페큘러 + 약한 자수정 점광원 |
| **물 (`water`)** | 청록 내부 코스틱 + 백청 Fresnel 림 + 반짝이는 물방울 궤도 | 공중에서 표면이 부드럽게 넘실거리는 구면조화 진동 + 궤도 물방울 순환 | 내부 수면 굴절광(Caustic) + 백청 림 + 은은한 청록 국소광 |
| **바람 (`wind`)** | 은백색~연청색 고속 공기 응축 리본 소용돌이 | **이동 시 하단 중심이 먼저 가고 상단 소용돌이가 관성(`h²`)으로 지연 추종**, 정지 시 탄성 복원 | 고속 리본 가장자리 은백색 하이라이트 + 미세 공기 광점 |
| **연기 (`smoke`)** | **중성~밝은 회색 톤** 뭉게구름 + 빅뱅 역광 테두리(Silver Lining) | 다층 플립북의 팽창·회전·밀도 일렁임으로 뭉게뭉게 피어오름 | 자체 발광 없음(불과 구분), Beer-Powder + 역광 산란으로 어두운 우주 대비 확보 |
| **암흑물질 (`dark_matter`)** | 칠흑 공허 중심 + 휘어진 청백 별빛 아인슈타인 링 아크 | 시차 회전하는 별빛 호 + 숨 쉬는 중력 렌즈 반경 맥동 | 보라 덮개 제거, 휘어진 별빛 호만 절제된 HDR 청백광(자수정·중력과 완전 분리) |
| **생명 (`life`)** | **꽃 A안** (에메랄드 잎 + 코랄-핑크 발광 꽃잎 + 황금 꽃술 + 포자) | 꽃잎이 숨 쉬듯 미세하게 열리고 흔들리는 호흡 모션 + 상승하는 황금 포자 | 따뜻한 황금 꽃술 HDR 코어 + 꽃잎 반투과 산란 + 황금 점광원 |
| **자기장 (`magnetism`)** | **자기장 A안** (금속 자석 구체 + N 코발트 블루 / S 웜 크림슨 양극 + 3D 쌍극자 자력선) | 자력선 아치가 미세하게 흔들리고 양극 사이로 플라스마 펄스가 연속 순환 | N/S 극점 HDR 글로우 + 청백색 자력선 펄스 + 코발트 블루 점광원 |
| **붕괴 (`decay`)** | **시안 3 승인** (어두운 탄화·녹슨 파쇄암 + 깊은 백열/우라늄 초록 내부 발광) | **파쇄된 돌 조각들이 각자 독립적으로 미세 부유·회전·떨림** + 내부 우라늄 호흡 맥동 | 백열 심지 → 우라늄 초록 HDR 블룸 + 내부 암석 벽면 조광 + 우라늄 초록 점광원 |

---

## 2. 기존 자산 재사용 및 외부 자료 조사 (`Docs/Rules/reuse.md`)

확인일: 2026-12-02. 유료 에셋·라이선스 불명·상업 이용 불가(CC BY-NC-SA 원본 복사)는 제외하고, **기존 프로젝트 자산 재사용 + CC0 자산 + 논문/공개 기법의 독자 HLSL 구현**을 원칙으로 한다.

### 2.1 이미 프로젝트에 있는 재사용 자산
- **CC0 플립북**: `Art/Elements/Smoke/WispySmoke03_8x8.png`, `WispySmoke03b_8x8.png`, `Cloud02_8x8.png` (Unity Labs Paris CC0) → 바람 리본·연기 뭉게구름 본체에 직접 재사용.
- **CC0 PBR 질감**: `Art/Elements/Life/Leaf001_*` (ambientCG CC0, 잎맥·노멀·거칠기) → 생명 꽃 A안의 잎받침·꽃잎 미세 잎맥에 재사용. `Art/Elements/Decay/rust_coarse_01_*` (Poly Haven CC0) → 붕괴 파쇄암의 탄화/녹 표면에 재사용.
- **기존 메시·파이프라인**: `CrystalDetail.fbx` / `CrystalBattle.fbx` (`Tools/Art/element_crystal_cluster.py`), `WaterDropParticle.tif`, `ElementBody.shader`, `ElementBodyRealism.hlsl`, `ElementMatterParticles.shader`, `ElementCosmicBody.shader`, `ElementCosmicRiftField.hlsl`, `ElementCosmicLightDark.hlsl`, `ElementalVisuals.Motion.cs`, `ElementalVisuals.Glow.cs`, `ElementalVisuals.LocalLighting.cs`, Blender 5.2.

### 2.2 외부 논문 · 공개 기법 · 오픈소스 조사 결과

| 대상 | 출처 / 참고 자료 | 라이선스 / 이용 판단 | 적용 방식 |
| --- | --- | --- | --- |
| **연기 역광·볼륨 조명** | Andrew Schneider & Nathan Vos, *"The Real-Time Volumetric Cloudscapes of Horizon Zero Dawn (Nubis)"*, SIGGRAPH 2015 | 학술 발표(수학 공식 자유 활용) | **참고 후 독자 HLSL 구현**: Beer-Lambert + Beer-Powder(`1 - exp(-2*d)`) + Henyey-Greenstein 전방 산란을 `ElementMatterParticles.shader` 연기 분기에 적용 |
| **물 내부 코스틱·진동** | Rayleigh(1879)·Lamb(1932) 무중력 액적 진동(기존 코드 반영됨); Shadertoy *"Tileable Water Caustic"* (`MdlXz8`, Dave Hoskins) | Shadertoy 기본 CC BY-NC-SA → **원본 코드 복사 금지**, 반복 위상 간섭 원리만 참고 | **독자 HLSL 구현**: 2-옥타브 3D 구면 간섭 코스틱 + Schlick Fresnel 림 + 기존 `WaterDropletOscillation` 유휴 넘실거림 강화 |
| **바람 상단 지연·와류** | 높이 가중치(`pow(h, p)`) 기반 정점/입자 관성 벤딩 기법 (Unity URP 커뮤니티·VFX 기법) | 일반 수학 기법 | **독자 C#/HLSL 구현**: `ElementalVisuals.Motion.cs`에 스프링 감쇠 `TrailLag` 벡터 추가, `WriteBodyParticles`에서 바람 입자 높이 비율 `h²`에 비례해 지연 오프셋 적용 |
| **암흑물질 중력 렌즈** | Bartelmann & Schneider(2001) SIS 렌즈(기존 코드 반영됨); Eric Bruneton·Shadertoy Einstein Ring 기법 | 학술 공식 + 일반 기법 | **기존 `CosmicDarkMatter` 개선**: 보라 안개 축소, 공허 중심 암부 대비 + 청백 아인슈타인 별빛 호 밝기·시차 회전 강화 |
| **생명 꽃 3D 메시·호흡** | Blender `bmesh` 절차적 연꽃/꽃잎 생성 + 기존 `ambientCG Leaf001` CC0 텍스처 | CC0 + 자체 Blender 스크립트 | **자체 제작(`Tools/Art/element_life_flower.py`)**: 잎·겹꽃잎·꽃술 LOD0/LOD1 FBX 생성, 정점 채널에 꽃잎 끝 가중치·위상 베이크 → 버텍스 셰이더 호흡 모션 |
| **자기장 3D 쌍극자** | 쌍극자 자력선 방정식 $r = L\cos^2\lambda$, $\mathbf{B}(\mathbf{r}) \propto (3(\mathbf{m}\cdot\hat{\mathbf{r}})\hat{\mathbf{r}}-\mathbf{m})/r^3$ | 물리 공식(기존 `MagnetismLoops` 확장) | **기존 `CosmicMagnetism` 재설계**: 핑크/초록 오로라 커튼 제거, 금속 구체 코어 확대 + N(블루)/S(크림슨) 극점 + 3D 기울기 쌍극자 자력선 다발·유동 펄스 |
| **붕괴 다조각 독립 모션** | Epic *Pivot Painter* 원리; MIT Unity VAT 참고([maxartz15/VertexAnimation](https://github.com/maxartz15/VertexAnimation)) | MIT / 일반 정점 피벗 베이크 기법(외부 패키지 도입 불필요) | **자체 제작(`Tools/Art/element_decay_fracture.py`) + 독자 HLSL**: 조각별 피벗 중심을 정점 UV2/UV3에 베이크해 **단일 GPU 인스턴싱 드로콜**에서 6~8개 조각이 각자 독립 회전·부유 |
| **HDR 발광·블룸·톤매핑** | Jorge Jimenez, *"Next Generation Post Processing in Call of Duty: Advanced Warfare"*, SIGGRAPH 2014; Unity URP ACES 가이드 | 학술 발표 + Unity 내장 URP 기능 | **기존 `ElementalVisuals.Glow`/`LocalLighting` 고도화**: URP `Bloom.highQualityFiltering = true`(13-tap 파이어플라이 억제), `maxIterations = 5`, 색 보존 HDR 발광 곡선, 원소별 실제 발광색 점광원 연결 |

---

## 3. 공통 시스템 설계: 유동 모션 & 빛을 내는 파이프라인

### 3.1 빛을 내는 작업 (HDR Emission · Bloom · LocalLighting)
1. **URP Bloom 고품질화 (`ElementalVisuals.Glow.cs`)**:
   - `bloom.highQualityFiltering.value = true` 활성화 (13-tap 가중 다운샘플링으로 작은 20~30px 전투 유닛 발광의 픽셀 깜빡임·파이어플라이 제거).
   - `bloom.maxIterations.value = 5`, `glowThreshold` / `glowIntensity` / `glowScatter` 재조율(인스펙터 노출 유지).
   - `ColorAdjustments.saturation` 기본값(`-3`)을 `0` 부근으로 조정해 자수정·우라늄·꽃술·자기장 발광 채도가 칙칙하게 눌리지 않도록 개선.
2. **ACES 색 보존 HDR 발광 규율 (전 셰이더 공통)**:
   - 알베도를 네온으로 칠하지 않고 **어두운 PBR 베이스 + 발광 마스크(심지/핵/극점)에만 HDR 강도(`1.4 ~ 4.5`)**를 실어 ACES 통과 후에도 중심은 백열, 주변 블룸은 선명한 원색(우라늄 초록·자수정 보라·황금·코발트 블루)으로 번지게 한다.
3. **실제 발광색 기반 점광원 (`ElementalVisuals.LocalLighting.cs`)**:
   - **기존 버그 수정**: 현재 `decay`가 `_BaseColor`(베이지)를 광원 색으로 쓰고 있어 녹색 빛이 아닌 회백색 빛을 내고 있음 → 발광 원소별 실제 광원색(`_SecondColor` 또는 명시적 발광색 프로퍼티)을 사용하도록 수정.
   - 발광 원소 대상을 `fire`, `lightning`, `light`, `decay`에 더해 **`life`(따뜻한 황금 꽃술), `magnetism`(코발트 블루), `crystal`(은은한 자수정), `water`(은은한 청록)**까지 확장(가중치 차등 적용: `light`/`fire`/`decay`/`lightning` > `magnetism`/`life` > `crystal`/`water`).
   - `maxLocalLights` 인스펙터 상한을 `0~8`(기본 `6`)로 넓혀 여러 원소가 섞인 분대에서도 빛 반사가 자연스럽게 보이게 한다.

### 3.2 유동 모션 파이프라인 (`ElementalVisuals.Motion.cs`, `BodyParticles.cs`, `ElementBody.shader`)
- `MotionState`에 `Vector3 TrailLag` 추가 (할당 0, 지수 스프링 감쇠로 이동 시작·선회·정지 시 지연 오프셋 추적).
- `BodyParticles`에 단위별 `TrailLag`를 전달해 **바람(`style == 2`)** 입자가 높이 비율 `h`에 따라 `offset += TrailLag * (h * h)`로 상단이 자연스럽게 끌려오도록 구현.
- `ElementBody.shader` 버텍스 셰이더에서 원소별 물리 변형 분기 확장:
  - **물(`_Element == 0`)**: 기존 `WaterDropletOscillation`의 유휴 진폭을 가시적 수준(`0.008 → 0.032`)으로 올리고, 2중 위상 파동으로 공중 넘실거림 구현.
  - **생명(`_Element == 13`)**: 정점에 구운 꽃잎 끝 가중치(`uv2.x`)·꽃잎 위상(`color.g`)으로 꽃잎이 호흡하듯 부드럽게 개폐·살랑거리는 버텍스 애니메이션.
  - **붕괴(`_Element == 9`)**: 정점에 구운 조각 피벗(`uv2`/`uv3`/`color`)을 중심으로 각 파쇄암 조각이 독립된 축·주파수로 미세 부유·회전·떨림을 수행(중앙 우라늄 코어는 역위상 맥동).

---

## 4. 원소 8종 세부 구현 명세

### 4.1 결정 (`crystal` — 자수정 보라)
- **자산**: 기존 `CrystalDetail.fbx` / `CrystalBattle.fbx` 유지.
- **머티리얼/셰이더** (`crystalLiveBody.mat`, `crystalSolidBody.mat`, `ElementBodyRealism.hlsl` `CrystalOptics`, `crystal.asset`):
  - Beer 흡수색·기저색을 깊은 자수정 보라(`#4C1D95` ~ `#9333EA`)로 전환, 내부 존(zoning)과 투과색에 바이올렛-마젠타 광채 부여.
  - 모서리 스페큘러·프레넬에 라벤더-화이트 반짝임 + 결정별 고유 위상(`color.g`) 기반 느린 반짝임 맥동(미세 시머) 추가.
  - 어두운 모암은 짙은 흑요석 톤으로 눌러 자수정 기둥 대비 강조.

### 4.2 물 (`water` — 넘실거리는 청록 코스틱 + 물방울 궤도)
- **머티리얼/셰이더** (`waterLiveBody.mat`, `ElementBody.shader`, `ElementBodyRealism.hlsl` `WaterOptics`):
  - `WaterDropletOscillation` 유휴 넘실거림 강화 + 표면에 흐르는 미세 리플 노멀 강화.
  - `WaterOptics`에 어두운 우주 배경에서도 투명한 물로 읽히도록 **내부 2-옥타브 청록 코스틱 산란광(HDR ~1.4) + 선명한 백청색 Fresnel 림 + 또렷한 주광 스페큘러 하이라이트** 결합.
  - 궤도 물방울 입자(`water.asset` / `BodyParticle` style 0)가 물구슬 주위를 반짝이며 공전하도록 밝기·궤도 링 선명도 보강.

### 4.3 바람 (`wind` — 은백/연청 리본 소용돌이 + 상단 관성 지연)
- **머티리얼/셰이더/입자** (`windLiveParticles.mat`, `windParticles.mat`, `wind.asset`, `ElementMatterParticles.shader`, `ElementalVisuals.BodyParticles.cs`, `ElementalVisuals.Motion.cs`):
  - 갈회색 먼지 색조(`float3(1.08, .98, .84)`)를 제거하고 **선명한 은백색~연하늘색 공기 응축 리본(`#E8F7FF` / `#93DCFA`)**으로 교체.
  - `DustBody`를 고속 와류 리본 + 선명한 은빛 아크 엣지 중심으로 개편해 전투 줌에서도 날카로운 소용돌이 실루엣이 즉시 읽히도록 개선.
  - `MotionState.TrailLag` 연동: 하단 중심(코어)은 유닛 위치를 즉시 따라가고, 위로 올라갈수록(`h²`) 이동 반대 방향으로 기울어지며 지연 추종, 정지 시 탄성 복원.

### 4.4 연기 (`smoke` — 중성 회색 뭉게구름 + 역광 테두리)
- **머티리얼/셰이더/입자** (`smokeLiveParticles.mat`, `smokeParticles.mat`, `smoke.asset`, `ElementMatterParticles.shader`, `ElementalVisuals.BodyParticles.cs`):
  - 사용자 요청 반영: 과한 파랑/먹색 대신 **중성 어두운 회색 중심(`#2D3238`) + 밝은 은회색 외곽(`#B8C0C8`)** 팔레트로 보정.
  - `GasBody` 연기 분기에 **Schneider Nubis Beer-Powder 근사 + Henyey-Greenstein 역광 산란 + 빅뱅 림 라이트**를 강화해 전투 줌(LOD1)에서도 회색 뭉게구름 외곽선이 어두운 배경과 확실히 분리되게 함.
  - 다층 입자의 팽창·느린 회전·수명 곡선을 다듬어 뭉게뭉게 피어오르는 볼륨감 강화.

### 4.5 암흑물질 (`dark_matter` — 칠흑 공허 + 휘어진 청백 별빛 아크)
- **머티리얼/셰이더** (`dark_matter` CosmicBody 재질, `ElementCosmicLightDark.hlsl` `CosmicDarkMatter`):
  - 자수정 결정과 색이 겹치고 배경에 묻히던 보라색 질량 안개를 대폭 줄이고, 중심부에는 배경보다 더 깊은 **칠흑 공허 음영(void contrast core)**을 형성.
  - 아인슈타인 고리 위의 접선 별빛 호(`DarkMatterLensedArcs`)와 얇은 링의 밝기·대비를 **청백색/은백색 HDR(`1.3~2.0`)**로 끌어올려 어두운 배경과 전투 줌에서도 즉시 식별되게 함.
  - 2개 층의 별빛 호가 서로 다른 각속도로 느리게 공전하며, 중력 반경이 미세하게 숨 쉬는 동적 왜곡 유지.

### 4.6 생명 (`life` — 꽃 A안: 코랄-핑크 발광 꽃 + 에메랄드 잎 + 황금 꽃술)
- **Blender 메시 제작 (`Tools/Art/element_life_flower.py`)**:
  - `LifeDetail.fbx`(LOD0, ~2,000 tris)와 `LifeBattle.fbx`(LOD1, ~450 tris) 생성(기존 반경 `0.675m` 이내, 3/4 탑다운 카메라에서 꽃 실루엣이 가장 잘 보이도록 상향 개화 각도).
  - 3부위 구성 및 정점 채널 인코딩:
    - 하단 에메랄드 잎 5장 (`color.r = 0.15`, 기존 CC0 `Leaf001` UV 매핑)
    - 2단 겹꽃잎 12장 (`color.r = 0.55`, `uv2.x` = 기저 0 → 꽃잎 끝 1, `color.g` = 꽃잎별 위상)
    - 중앙 황금 꽃술 코어 (`color.r = 0.95`)
- **셰이더·머티리얼·입자** (`lifeLiveBody.mat`, `lifeSolidBody.mat`, `life.asset`, `ElementBody.shader`, `ElementBodyRealism.hlsl`):
  - 버텍스 셰이더에서 `uv2.x`와 `color.g`를 이용해 꽃잎이 미세하게 열리고 흔들리는 호흡 모션 구현.
  - 잎은 `Leaf001` 질감 + 에메랄드 림, 꽃잎은 코랄-핑크 그라데이션 + 중심부 반투과(SSS) 따뜻한 발광, 꽃술은 HDR 황금 발광(`~2.4`)으로 블룸 형성.
  - 주변 입자(`style 13`)를 황금빛 상승 꽃가루/포자로 튜닝.

### 4.7 자기장 (`magnetism` — A안: 금속 자석 구체 + N/S 극점 + 3D 쌍극자 자력선)
- **셰이더·머티리얼** (`ElementCosmicRiftField.hlsl` `CosmicMagnetism`, `magnetism` CosmicBody 재질):
  - 기존 핑크/초록 오로라 부채꼴(`MagnetismCurtain`) **완전 제거**.
  - 중앙 금속 자석 구체 반경 확대(`0.085 → 0.23`), 방향성 금속 하이라이트·미세 브러시드 메탈 음영·어두운 우주 반사 림으로 입체 구형 코어 구현.
  - 상단 **N극(코발트/시안 블루 HDR `~2.6`)** · 하단 **S극(웜 크림슨-오렌지 HDR `~2.2`)** 양극 광원 배치.
  - `MagnetismLoops`를 시안 A처럼 또렷하고 깔끔한 **3D 원근감 있는 청백색 쌍극자 자력선 아치 다발**로 개편(S극 근처는 미세하게 웜 틴트 그라데이션), 아치 가닥들이 부드럽게 일렁이고 전류 펄스가 N→S로 끊임없이 순환.

### 4.8 붕괴 (`decay` — 어두운 파쇄암 다조각 독립 모션 + 깊은 우라늄 초록 발광)
- **Blender 메시 제작 (`Tools/Art/element_decay_fracture.py`)**:
  - 단일 암석 대신 **중앙 우라늄 발광 핵 + 이를 감싸며 갈라진 어두운 거친 파쇄암 조각 7~8개 + 미세 외부 파편**으로 구성된 `DecayDetail.fbx`(LOD0, ~2,200 tris)와 `DecayBattle.fbx`(LOD1, ~550 tris) 생성.
  - **Pivot Painter 방식 정점 인코딩**:
    - `color.r`: `0.95` = 중앙 우라늄 코어/내부 균열 발광면, `0.15~0.50` = 외부 파쇄암 조각
    - `color.g`: 조각별 고유 위상(`0~1`), `color.b`: 내부 균열 근접도(내부 벽면이 우라늄 초록 간접광을 받도록!)
    - `uv2` + `uv3`: 각 조각의 로컬 피벗 중심 `(px, py, pz)`와 외부 분리 방향 벡터
- **셰이더·머티리얼** (`decayLiveBody.mat`, `decaySolidBody.mat`, `decay.asset`, `ElementBody.shader`, `ElementBodyRealism.hlsl`, `ElementCosmicRiftField.hlsl`):
  - **독립 조각 모션**: 버텍스 셰이더에서 각 조각의 피벗을 기준으로 서로 다른 주기의 미세 공전/부유/기울기 회전 적용 (단일 인스턴싱 드로콜 유지).
  - **시안 3 재질 대비**: `_BaseColor`와 `_AmbientFill`을 대폭 낮춰(`_AmbientFill: 0.47 → 0.14`) 어두운 탄화·검붉은 녹슨 암석(`rust_coarse_01`) 대비 확보.
  - **심층 우라늄 발광**: 중앙 코어는 백열 심지(`float3(1.8, 3.2, 1.4)`) → 주변 균열 벽면(`color.b`)은 선명한 우라늄 초록(`float3(0.25, 2.2, 0.18)`) 간접 조광으로 번지게 하여 시안 3의 강렬한 깊이감 재현.
  - 기존 뻣뻣한 직선 7가닥(`CosmicDecay`)을 제거/교체하고, `decay` 입자를 부드럽게 흩어지는 미세 우라늄 광점·방사능 먼지로 튜닝.

---

## 5. 작업 분할 및 오케스트레이션 단계

1. **Phase 1 — 공통 발광·모션 기반 + 셰이더 기반 6종 (`crystal`, `water`, `wind`, `smoke`, `dark_matter`, `magnetism`)**
   - `ElementalVisuals.Glow.cs`, `ElementalVisuals.LocalLighting.cs`, `ElementalVisuals.Motion.cs`, `ElementalVisuals.BodyParticles.cs`
   - `ElementBody.shader`, `ElementBodyRealism.hlsl`, `ElementMatterParticles.shader`, `ElementCosmicLightDark.hlsl`, `ElementCosmicRiftField.hlsl`
   - 해당 `.mat` 및 `.asset` 프로필 갱신
2. **Phase 2 — Blender 5.2 메시 제작 + 2종 본체 통합 (`life` 꽃 A안, `decay` 다조각 파쇄암)**
   - `Tools/Art/element_life_flower.py` → `LifeDetail.fbx` / `LifeBattle.fbx` 생성
   - `Tools/Art/element_decay_fracture.py` → `DecayDetail.fbx` / `DecayBattle.fbx` 생성
   - `ElementBody.shader`, `ElementBodyRealism.hlsl`, `ElementVisualArtSetup.cs`, `life`/`decay` `.mat`·`.asset` 연결
3. **Phase 3 — 테스트·문서 갱신 및 독립 코드/시각 리뷰**
   - EditMode 테스트(`ElementRealismTests`, `ElementMotionTests`, `ClientAssetTests` 등) 갱신 및 컴파일 확인
   - `Docs/third-party.md` 갱신(참고 기법·기존 CC0 자산 사용처 기록)
   - 독립 리뷰 워커로 셰이더 컴파일·성능(분기/텍스처 샘플/인스턴싱 배치 유지)·인스펙터 노출·기존 작업 보존 검토

---

## 6. 하지 않을 일
- 서버 시뮬레이션·밸런스·`gamedata.json` 수치 변경
- 나머지 6종 원소(`fire`, `ice`, `earth`, `lightning`, `light`, `gravity`)의 형태 변경 (공통 HDR 블룸·로컬 라이트 튜닝의 회귀만 확인)
- 유료 에셋/외부 UPM 패키지 도입, Shadertoy CC BY-NC-SA 코드 직접 복사

## 7. 완료 조건과 검증 방법
- 8종 원소 모두 어두운 우주 배경에서 **근접(LOD0)과 전투 줌(LOD1)** 양쪽의 형태·색·발광이 즉시 구분될 것
- 유동 모션 확인: 물 넘실거림, 바람 이동 시 상단 관성 지연, 연기 회색 뭉게구름, 자수정 반짝임, 꽃 호흡, 자기장 자력선 순환, 붕괴 조각별 독립 부유·회전
- Unity 셰이더·C# 컴파일 오류 0건, 관련 EditMode 테스트 통과
- 성능 예산: 120기 밀집 기준 기존 GPU 인스턴싱 유지 및 드로콜/샘플링 과증가 없음
- 최종 시각·움직임 확인은 사용자가 Unity Editor(`Legion.unity` F1 치트 14종 소환 / `ElementGallery.unity`)에서 직접 플레이 확인

---

## 8. 진행 결과 (2026-12-02)

- Phase 1(공통 발광·모션 + 6종)과 Phase 2A(생명·붕괴 FBX 4개)를 마친 뒤 Phase 2B를 적용했다.
- **FBX 연결:** Life/Decay `.meta`는 `bakeAxisConversion: 1`, `isReadable: 1`. 노멀맵을 쓰려고 접선은 MikkTSpace 계산(`tangentImportMode: 3`)이다. 프로필의 `mesh`는 Battle, `detailMesh`는 Detail.
- **생명:** 꽃잎·잎 개폐 호흡, `Leaf001` 잎, 코랄→황금 꽃잎, 황금 꽃술 HDR, 상승 꽃가루. 쓰지 않게 된 이끼·균사 셰이더 속성은 제거했다.
- **붕괴:** 조각별 피벗 회전·부유(변위 0.035m 이내), 핵 고동, 탄화 현무암·녹, 파단면 우라늄 조광, 미세 방사능 먼지. `_DeformationStrength`는 0.35→1.
- **CosmicDecay 제거:** 후광 대체 대신 직선 7가닥 함수·`decayCosmicBody.mat`·`decay.asset` 참조를 삭제했다. 절차적 본체 원소는 4종이다.
- **`ElementVisualArtSetup.Configure()`:** Phase 1·2B 값을 반영하고, FBX가 있는 원소(결정·얼음·대지·생명·붕괴)의 메시를 생성 메시로 덮지 않게 했다. `LiveBodies/*.mat`은 Configure가 건드리지 않는 수동 조정 자산이다.
- **미확인:** Unity Editor Play에서의 최종 색·발광·움직임(근접/전투 줌)과 120기 밀집 성능 측정.

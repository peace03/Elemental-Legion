# 원소 14종 사실풍 본체 구현과 검증

14종 원소 프로필에 본체 메시 전용 머티리얼 14개를 연결했다. 불·바람·연기는 실제 본체를 이루는 입자에 전용 머티리얼 3개를 추가했다. `ElementBody`와 `ElementMatterParticles`는 이 재질에서만 사실풍 표현을 켠다. 기존 메시·텍스처·반사를 활용하고 유령, 타워 장식, 공격 입자와 파편에는 기존 재질을 사용한다. [시안](../Art/Concepts/2026-11-24-element-photorealism/README.md) · [계획](../Plans/2026-11-24-element-body-photorealism.md)

전투 중에는 몸체 변형에 쓰는 공격·피격·이동의 위상을 인스턴스별 셰이더에도 보낸다. 물마루 반사, 얼음 균열과 서리, 붕괴의 광맥과 생명의 잎맥 중 해당 재질의 부분만 밝아졌다 돌아온다. 불과 연기의 본체 입자도 발원과 충돌 시점에 퍼지거나 모인다. 유닛과 타워의 입자는 같은 기존 상한 안에서 배분한다. [기존 행동 효과](2026-11-23-element-action-vfx.md)

## 검증

- Unity 6000.6.0f1에서 스크립트를 오류·경고 없이 컴파일했고, EditMode 314개를 통과했다. 전용 재질 17개와 기존 타워·유령용 재질을 확인하고, 갤러리에서 몸체 효과와 전투 효과가 같은 위상에 시작하는지 검사했다. [EditMode 결과](../../.artifacts/element-body-photorealism/editmode.json)
- 기존 몸체와 새 몸체를 동일 1920×1080 URP 카메라에서 비교했다. 물과 얼음의 투과 차이, 흙과 붕괴의 밝기 차이, 암흑 물질·중력·자기장의 윤곽을 확인했다. 바람·연기·암흑 물질은 어두운 바탕에서 읽히도록 밝은 부분의 면적을 보정했다. [변경 전](../../.artifacts/element-body-photorealism/baseline/gallery-idle.png) · [변경 후](../../.artifacts/element-body-photorealism/current/gallery-idle.png)
- 2688×768 확대 캡처에서 본체와 기존 공격·이동·피격 효과를 함께 확인했다. [대기](../../.artifacts/element-body-photorealism/detail/gallery-idle.png) · [이동](../../.artifacts/element-body-photorealism/detail/gallery-move.png) · [발사](../../.artifacts/element-body-photorealism/detail/gallery-launch.png) · [피격](../../.artifacts/element-body-photorealism/detail/gallery-hit.png)
- RTX 3060 Ti와 Direct3D 11의 1920×1080 Editor 표본에서 28기 교전을 100틱 진행했다. 서버가 확정한 공격 121회를 재생했고 전체 카메라 GPU 시간 p95는 9.27ms였다. 988개체 대기 표본에서는 같은 카메라에서 재질을 바꿔 GPU 시간 p95를 비교했다. 기존 재질은 8.27ms, 사실풍 재질은 9.05ms였으며 각각 59개 표본을 사용했다. [전투 화면](../../.artifacts/element-body-photorealism/combat.png) · [전투 측정](../../.artifacts/element-body-photorealism/combat.json) · [밀집 비교](../../.artifacts/element-body-photorealism/dense.json)

독립 시각 검토에서 연기의 대비가 가장 낮고, 밀집 교전 중앙의 섬광과 연무가 일부 몸체를 가리는 것을 확인했다. 실제 조작과 Windows Player에서의 가독성과 성능은 별도 확인 범위다.

# 좁은 건물 사이에서 분대 따라가기

반경 2m 시설 두 개를 5m 간격으로 배치하면 1m가 열린다. 방향 이동과 지점 이동에서 분대 중심이 목적지에 도착한 후에도 8기 중 5기가 그 통로에 남았다. 진단에서 아군 간격 보정의 영향을 거의 없애자 같은 배치에 8기 모두 통과했다. 현재 보정은 각 원소가 확보한 이동을 틱 시작점에서 다시 계산한다. 보정된 방향이 건물에 부딪히면 원래 확보한 전진까지 잃을 수 있다.

- 건물을 우회하는 원소의 전진을 간격 보정으로 되돌리지 않는다. 제자리가 한 틱 이동 거리 안에 들어오면 기존 간격 보정을 적용한다.
- 굽은 통로에서는 한 건물에서 여유를 두고 돌려다가 이웃 건물에 막히는 경우도 확인했다. 이때 같은 방향의 접선을 따라 건물과 더 가까이 지나갈 수 있는지 검사한다.
- 우회 중 맞닿은 건물이 진행 방향을 막으면 반대 방향을 검사해 건물 바깥으로 나갈 수 있게 한다.
- 서버의 원형 충돌과 이동 속도 제한을 사용한다. 정상 통과, 막힌 통로의 우회, 방향·지점 이동과 정지 후 합류를 확인한다. 건설 간격은 기존 규칙을 따른다.
- Recast의 경로 통로 방식과 OpenRA의 재탐색을 검토했다. 현재 재현에는 원형 건물 충돌과 간격 보정의 처리 순서를 먼저 활용할 수 있다. [Recast 경로 통로](https://recastnav.com/classdtPathCorridor.html) · [OpenRA 이동 처리](https://github.com/OpenRA/OpenRA/blob/bleed/OpenRA.Mods.Common/Activities/Move/Move.cs)

[1m 통로 재현](../../.artifacts/2026-11-26-narrow-building-squad/baseline-trace.txt) · [간격 보정 비교](../../.artifacts/2026-11-26-narrow-building-squad/baseline-soft-separation.txt)

지점 이동은 건물 배치 9개에서 인원수와 출발 위치를 바꾼 162개 사례에서 분대원이 모두 복귀했다. 방향 이동은 분대 중심이 목적지까지 직진할 수 있던 66개 사례에서 분대원이 모두 복귀했다. 벽 옆에 닿은 원소도 이전 테스트대로 최소 간격을 회복했다. [지점 이동 결과](../../.artifacts/2026-11-26-narrow-building-squad/final-grid.txt) · [방향 이동 결과](../../.artifacts/2026-11-26-narrow-building-squad/final-direct-grid.txt)

추가한 회귀 테스트 네 건은 수정 전 서버에서 실패했고 수정 후 통과했다. 각 틱의 실제 이동량과 건물 관통 여부도 검사했다. 기존 테스트를 포함한 이동 관련 113건과 .NET 솔루션 빌드, Unity Editor 컴파일을 확인했다. [수정 전 테스트](../../.artifacts/2026-11-26-narrow-building-squad/red-final.trx) · [수정 후 테스트](../../.artifacts/2026-11-26-narrow-building-squad/final-movement.trx)

전체 서버 테스트 1,026건 중 1,021건이 통과했다. 시설·인구와 중립 재생성 설정에서 실패한 다섯 건은 변경 전 결과와 같다. Unity 실제 방 플레이는 검증하지 않았다. [전체 테스트](../../.artifacts/2026-11-26-narrow-building-squad/final-full.trx)

# 전장 원소핵과 중립 무리의 출현 빈도 시험

중립 무리가 전멸하면 150초 뒤 재생성을 시도한다. 활동 중인 참가자 한 명당 분당 기본 맵 핵 5묶음과 추가 맵 핵 10묶음을 공급하도록 설정한다. 한 묶음은 4핵이다. 간격을 지킬 자리가 없으면 기본 공급은 다시 시도하고, 추가 공급은 해당 회차를 건너뛴다.

- [x] 일반 전장에는 자연과 에너지 중립 무리를 모두 전장 전체의 유효 좌표에 무작위로 배치한다. 살아 있는 무리 중심끼리 140m를 유지하고, 재생성에는 직전 위치의 주변을 제외한다. 맵 생성 원소핵끼리는 70m를 유지한다.
- [x] 밸런스 인스펙터에서 중립 재생성 대기, 맵 핵 공급 빈도와 최소 보행 시간을 조절할 수 있게 표시한다. 저장할 때 공유 게임 데이터를 검증한다.
- [x] 기존 저장의 위치·원소 종류·예약은 유지한다. 새 재생성 대기가 짧아질 때 대기 중인 중립의 남은 시간이 새 설정을 넘으면 한도에 맞춘다.
- [x] 여러 시드에서 시작·재생성 위치와 거리, 맵 핵 공급 주기와 최대 개체 수, 저장 이관, 인스펙터 편집을 검증한다.

거리 제약을 가진 무작위 샘플링 사례를 참고하고 서버의 기존 난수·거리·충돌 검사를 활용한다. [Bridson의 Poisson disk sampling](https://www.cs.ubc.ca/~rbridson/docs/bridson-siggraph07-poissondisk.pdf)

## 검증

- `dotnet build server/ElementalLegion.sln -m:1 -nodeReuse:false -p:UseSharedCompilation=false`를 경고와 오류 없이 완료했다.
- 첫 병렬 서버 테스트에서 1,000개가 통과했고 방 입장 테스트 한 건에서 WebSocket 연결이 끊겼다. 입장·배치·저장 이관을 따로 실행해 5개가 통과했다. `dotnet test server/ElementalLegion.sln --no-build -m:1 -nodeReuse:false -- xUnit.ParallelizeTestCollections=false`로 다시 실행해 1,001개가 모두 통과했다.
- Unity Editor에서 `FacilityBalanceInspectorTests` EditMode 10개를 통과했다. 설치된 공유 패키지에서 중립 150초·140m, 맵 핵 70m와 분당 기본 5묶음·추가 10묶음을 읽는 것을 확인했다. Unity에서 실제 매치를 플레이하는 검증은 진행하지 않았다.

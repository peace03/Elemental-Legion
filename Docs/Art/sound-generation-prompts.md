# Elemental Legion 사운드 생성 프롬프트

게임 규칙과 성운 생존전 기획을 바탕으로 만든 115개 음원의 생성 명세다. 표에 있는 파일명은 `client/Assets/_Project/Audio/MiDasheng/`을 기준으로 한다. **재생 상황**은 사운드를 붙일 때의 기준이며, Unity에 연결됐는지는 별도로 확인한다. [게임 규칙](../Rules/gameplay.md) · [아트·오디오 기획](../기획서/분야별/11-art-audio.md) · [성운 생존전 기획](../기획서/2026-11-23-nebula-survival.md)

## MiDasheng에서 생성하기

1. 아래 표에서 필요한 음원을 찾고 영어 문장을 복사한다. `audio_scene`의 `operation`을 `generate`로 두고 `caption`에 문장을 넣는다. 첫머리에 `Isolated game audio.`, 끝에 `No speech or voices.`를 덧붙인다. 같은 영어 문장을 표에 지정된 `sfx`, `env`, `music` 중 한 필드에도 넣는다. 대사·화자 필드는 비워 둔다.
2. 한 번에 한 파일을 생성한다. 표의 **길이(초)**는 편집 기준이다. 단발은 소리가 남는 범위에서 상한까지 자르고, 두 3초 시전음은 시전 시간에 맞춘다. 반복음은 처음과 끝이 이어지도록 짧게 겹쳐 편집한다. 음악은 긴 무음 구간을 걷어낸다.
3. 최종 파일은 표의 이름으로 저장한다. 기존 파일과 같은 형식은 16kHz 모노 16비트 PCM WAV다.

`core_picked_up.wav`를 만드는 입력 예시다.

```json
{
  "operation": "generate",
  "caption": "Isolated game audio. A compact satisfying crystalline intake, airy suction into a bright two-note confirming pip. No speech or voices.",
  "sfx": "A compact satisfying crystalline intake, airy suction into a bright two-note confirming pip."
}
```

## 게임에서 사용하는 기준

- UI 클릭은 조작 순간에, 건설·양성·전송·귀환의 성공음은 서버가 해당 상태를 확정한 순간에 재생한다. 본진 경보는 소유자에게만 들리며, 경보음에 공격자 위치를 담지 않는다.
- 아래 `Evacuation`의 후방 후보와 `Siege`의 첫 공성 예고는 기존 빌드용이다. 채택 기획에서는 원하는 시점에 기지 전체를 옮기는 `T`와 즉시 적용되는 원시핵 피해를 기준으로 한다. `R`은 야전 분대의 본진 귀환이다.
- 원소·시너지와 시설의 공간음은 관측 가능한 대상에 맞춘다. 증기와 모래폭풍의 반복음은 영역이 사라질 때 끝낸다. [서버 시야 규칙](../Rules/architecture.md#시야와-전송)

[MiDasheng 생성기](https://github.com/sandraschi/midasheng-gen-mcp/tree/fc401316fd8bb7f33d190a41e630a9a12d547a99) · [사용 모델과 출처](../third-party.md)

## 메뉴·HUD

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `UI/menu_button_click.wav` | 메뉴 버튼을 누를 때 | `sfx` | 0.4 | One very short tactile dry soft switch click, crisp clear attack and no tail, for a sci-fi strategy interface. |
| `UI/menu_selection_changed.wav` | 시작 원소·소유색·설정 항목 선택이 바뀔 때 | `sfx` | 0.6 | A subdued crystalline flick with a tiny rising pitch, quick dry menu navigation tick. |
| `UI/menu_confirm_action.wav` | 선택한 작업을 확인할 때 | `sfx` | 0.8 | A clear short two-note rising glass and sine acceptance chime, warm and restrained. |
| `UI/menu_cancel_back.wav` | 취소하거나 이전 화면으로 돌아갈 때 | `sfx` | 0.7 | One clearly audible foreground electronic button sound, a small mechanical click immediately followed by a short descending digital pip for back or cancel. Clean isolated studio sample. |
| `UI/menu_action_unavailable.wav` | 비활성 항목을 누르거나 현재 사용할 수 없는 동작을 시도할 때 | `sfx` | 0.7 | One quiet short doubled low muted electronic knock, a blocked menu action without aggression. |
| `UI/settings_volume_preview.wav` | 음량 설정에서 소리를 미리 들을 때 | `sfx` | 0.9 | A simple neutral soft chime with clean attack and tail, suitable for auditioning volume. |
| `UI/hud_panel_open.wav` | 현황판·상성표·설정 패널을 열 때 | `sfx` | 0.7 | Short airy upward swish with a small mechanical click as a holographic panel opens. |
| `UI/hud_panel_close.wav` | 현황판·상성표·설정 패널을 닫을 때 | `sfx` | 0.7 | Short airy downward swish and felt-damped tap as a holographic panel closes. |
| `UI/minimap_move_point_set.wav` | 미니맵에서 이동 지점을 지정할 때 | `sfx` | 0.65 | One short bright ping with an exact sharply localized transient for setting a map waypoint. |
| `UI/chat_message_received.wav` | 채팅 메시지를 받았을 때 | `sfx` | 0.8 | Quiet brief rounded two-tone notification, subtle and easily overlooked. |

## 방·대기실

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Lobby/room_created.wav` | 새 방이 생성됐을 때 | `sfx` | 1.2 | A soft sci-fi connection lock with a warm resolving two-note arpeggio. |
| `Lobby/room_joined.wav` | 대기실 입장이 완료됐을 때 | `sfx` | 1.2 | A clear gentle ascending chord as a remote channel synchronizes. |
| `Lobby/room_join_rejected.wav` | 비밀번호·정원 등의 이유로 방 입장이 거절됐을 때 | `sfx` | 1.1 | Two muted descending low digital pulses for a refused room connection. |
| `Lobby/player_joined_lobby.wav` | 다른 참가자가 대기실에 들어왔을 때 | `sfx` | 0.8 | A soft high harmonic ping to acknowledge a new presence appearing. |
| `Lobby/player_left_lobby.wav` | 다른 참가자가 대기실을 나갔을 때 | `sfx` | 0.8 | A brief soft falling harmonized ping receding into silence. |
| `Lobby/player_marked_ready.wav` | 참가자가 준비 상태로 바꿨을 때 | `sfx` | 0.8 | A crisp glass click followed by a small bright stable tone. |
| `Lobby/player_cleared_ready.wav` | 참가자가 준비를 해제했을 때 | `sfx` | 0.7 | A quiet soft detent click with a single falling chirp. |
| `Lobby/match_start_announced.wav` | 대기실에서 경기 시작이 확정됐을 때 | `sfx` | 2.5 | Short restrained electronic start signal, three measured pulses and a firm final low chord. |

## 연결·호스트 승계

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Connection/connection_lost.wav` | 전장 또는 대기실 연결이 끊겼을 때 | `sfx` | 1.4 | A smooth sustained electronic tone that fragments into two brief falling pulses, clean and legible. |
| `Connection/reconnection_succeeded.wav` | 기존 세션 연결이 복구됐을 때 | `sfx` | 1.4 | Short soft upward frequency sweep and a stable confirmation tone. |
| `Connection/reconnection_failed.wav` | 재접속 시도가 실패했을 때 | `sfx` | 1.4 | A short intermittent low alert with a final damped downward note. |
| `Connection/host_migration_started.wav` | 인터넷 방에서 새 호스트로 승계하기 시작할 때 | `sfx` | 1.5 | A pulsing electronic handover signal beginning with two alternating notes, slow and calm. |
| `Connection/host_migration_completed.wav` | 승계가 끝나 남은 참가자가 경기 진행을 이어갈 때 | `sfx` | 1.5 | A short rising pair of electronic tones resolve into a unified harmonic connection cue. |

## 분대 명령·증원

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Squads/squad_selected.wav` | 야전 분대 또는 수비대를 선택할 때 | `sfx` | 0.6 | Short precise satisfying electromechanical click and light data ping. |
| `Squads/move_order_accepted.wav` | 지점 이동 명령이 수락됐을 때 | `sfx` | 0.65 | Short forward rising woosh ending in a clear electronic tick. |
| `Squads/stop_order_accepted.wav` | 분대 정지 명령이 수락됐을 때 | `sfx` | 0.65 | Short restrained stopping pulse and a low soft latch sound. |
| `Squads/quick_transfer_dispatched.wav` | 빠른 전송이 확정돼 원소가 출발할 때 | `sfx` | 1.2 | Compact double spatial swoosh with a rising electric pulse, swiftly shifting a few particles to another formation. |
| `Squads/reinforcements_dispatched.wav` | 야전 분대를 향해 증원이 출발할 때 | `sfx` | 1.2 | A brisk ascending double chime and a soft gathering motion as reinforcements depart. |
| `Squads/garrison_return_dispatched.wav` | 야전 병력이 본진 수비대로 복귀하기 시작할 때 | `sfx` | 1.2 | A small descending scanner sweep and a low pulse confirming a unit's return order. |
| `Squads/reinforcements_joined_squad.wav` | 증원이 목적 분대에 합류했을 때 | `sfx` | 1.1 | Two distinct short notes align to a bright stable chord as squads join. |
| `Squads/command_rejected.wav` | 조건 부족으로 분대 명령이 거절됐을 때 | `sfx` | 0.8 | Short soft low two-pulse denial cue, subdued and clean. |

## 양자 이동 R

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Recall/quantum_recall_cast_started.wav` | 선택한 야전 분대의 본진 귀환 시전이 시작될 때 | `sfx` | 0.95 | One clear resonant phase-shift pulse initiating a small-scale teleport, with a clean tail. |
| `Recall/quantum_recall_charging.wav` | 귀환에 필요한 3초 동안 충전할 때 | `sfx` · 고정 | 3.0 | A controlled rising hum from soft wavering energy to focused high resonance across three seconds. Sustain the charge for the full duration. |
| `Recall/quantum_recall_arrived.wav` | 분대가 본진에 도착했을 때 | `sfx` | 1.4 | One quick teleportation snap warming into a small granular shimmer as a squad arrives. |
| `Recall/quantum_recall_interrupted.wav` | 시전 중 피격 또는 이동 명령으로 귀환이 중단됐을 때 | `sfx` | 1.2 | An ascending electrical charge cuts abruptly into a soft downward sputter. |
| `Recall/quantum_recall_failed.wav` | 본진 생존·도착 공간 등의 조건 때문에 귀환에 실패했을 때 | `sfx` | 1.1 | One subdued hollow downshift and short low denial tone, dissolving without a teleport. |

## 양자 철수 T · 기존 빌드

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Evacuation/retreat_site_discovered.wav` | 야전 분대가 후방을 정찰해 철수 후보가 열렸을 때 | `sfx` | 1.2 | A short soft scanning sweep and two crystalline tones revealing a safe location. |
| `Evacuation/quantum_evacuation_cast_started.wav` | 공성 중 후방 후보를 선택해 철수 시전이 시작될 때 | `sfx` | 1.4 | A distinctive heavy but controlled low spatial pulse and metallic resonance beginning a large quantum relocation. |
| `Evacuation/quantum_evacuation_departed.wav` | 철수한 원시핵과 수비대가 기존 위치를 떠날 때 | `sfx` | 2.6 | A large sci-fi structure folds inward, granular particles accelerate into a tightly focused bass implosion and sudden silence. |
| `Evacuation/quantum_evacuation_arrived.wav` | 원시핵과 수비대가 후방에 다시 나타날 때 | `sfx` | 2.7 | An expansive reverse implosion with deep tonal resonance and discrete matter assembling into a stable structure. |
| `Evacuation/quantum_evacuation_interrupted.wav` | 진행하던 철수 시전이 취소됐을 때 | `sfx` | 1.4 | A large low-frequency energy charge destabilizes and abruptly dissipates into dry crackle. |
| `Evacuation/quantum_evacuation_failed.wav` | 후보 점거·충돌 등으로 철수를 완료하지 못했을 때 | `sfx` | 1.2 | One broad muffled drop in pitch with a short dead electronic click indicating a failed jump. |

## 공격·피격·회복·방벽

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Combat/unit_basic_melee_attack.wav` | 근접 원소가 기본 공격을 시작할 때 | `sfx` | 0.8 | One fast close-range airy slash made of moving particles, dry and brief. |
| `Combat/unit_basic_ranged_attack_launched.wav` | 원거리 원소가 기본 공격을 발사할 때 | `sfx` | 0.9 | A single compressed sci-fi particle bolt launches with a tight air snap and short rising zip. |
| `Combat/unit_took_damage.wav` | 원소에 공격이 적중해 피해가 들어갔을 때 | `sfx` | 0.7 | One compact layered impact like dense granular particles hitting a soft crystalline body, close and dry. |
| `Combat/structure_took_damage.wav` | 시설이나 원시핵이 공격에 맞았을 때 | `sfx` | 1.0 | A short heavy hit on a metal and stone structure with tight mid-low resonance. |
| `Combat/unit_destroyed.wav` | 원소가 전장에서 소멸할 때 | `sfx` | 1.3 | One concise pop followed by dry sparkling particles disintegrating, abstract and non-organic. |
| `Combat/guardian_tower_shot_launched.wav` | 수호 위성이 사거리 내 표적에게 발사할 때 | `sfx` | 1.0 | One compact mechanical charge and crisp energy discharge from a science-fiction defense tower. |
| `Combat/ally_healed.wav` | 아군 원소의 체력이 회복됐을 때 | `sfx` | 1.3 | A short gentle upward glowing resonance with two soft harmonic ripples, healing feedback. |
| `Combat/unit_barrier_applied.wav` | 원소에게 방벽을 새로 부여할 때 | `sfx` | 1.25 | A tiny outward electromagnetic shimmer and tight glassy pulse as a protective field appears. |
| `Combat/unit_barrier_absorbed_hit.wav` | 원소의 방벽이 공격을 흡수할 때 | `sfx` | 0.85 | A compact impact against a transparent energy shield, with a springy damped electric ping. |
| `Combat/unit_barrier_broken.wav` | 원소의 방벽이 파괴됐을 때 | `sfx` | 1.2 | A brittle electrical membrane snaps with small bright shards fading very quickly. |

## 전향·원소핵·포집

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Economy/enemy_or_neutral_converted_to_ally.wav` | 처치한 적 또는 중립 원소가 내 군단으로 전향했을 때 | `sfx` | 1.6 | A short sci-fi phase inversion resolves into a bright harmonic pulse, clearly indicating ownership changed. |
| `Economy/core_dropped_on_ground.wav` | 처치 위치에 원소핵 묶음이 떨어졌을 때 | `sfx` | 1.0 | One small crystalline object drops and lands with two dry bounces and a short ringing tail. |
| `Economy/core_picked_up.wav` | 군단이 바닥의 원소핵 묶음을 획득했을 때 | `sfx` | 1.0 | A compact satisfying crystalline intake, airy suction into a bright two-note confirming pip. |
| `Economy/collector_produced_core.wav` | 포집기가 원소핵을 생산해 잔고에 지급했을 때 | `sfx` | 1.1 | One gentle mechanical intake and a tiny resonant ping signaling successful mineral production. |

## 원소 양성

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Training/training_order_queued.wav` | 서버가 원소 양성 주문을 받아 대기열에 추가했을 때 | `sfx` | 0.8 | Short precise assembly console clack and a reserved soft positive signal. |
| `Training/training_order_cancelled_refunded.wav` | 대기 양성을 취소하고 핵을 돌려받았을 때 | `sfx` | 0.9 | A quick unwinding electronic tick and slight falling confirmation as queued material is returned. |
| `Training/element_unit_training_completed.wav` | 양성이 완료돼 원소 한 기가 출현했을 때 | `sfx` | 1.45 | A clean energetic ignition and soft crystal resonance as a new elemental unit materializes. |

## 시설 건설·강화

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Construction/placement_mode_started.wav` | 시설을 선택해 건설 배치 모드에 들어갈 때 | `sfx` | 0.8 | A brief light holographic mechanical activation with one clear click. |
| `Construction/facility_construction_started.wav` | 서버가 건설 위치와 비용을 확인하고 착공했을 때 | `sfx` | 1.45 | Short heavy anchoring clamp and a tiny energy activation hum rising off a building foundation. |
| `Construction/facility_construction_completed.wav` | 시설이 완공돼 작동을 시작했을 때 | `sfx` | 1.45 | Two heavy precision parts lock and a short steady electronic resonance confirms the finished structure. |
| `Construction/facility_construction_rejected.wav` | 비용·해금·건설 범위·자리 문제로 건설을 거절했을 때 | `sfx` | 0.9 | A quick restrained series of two blunt negative clicks and a low damped tone. |
| `Construction/facility_upgrade_completed.wav` | 완공 시설의 강화 단계가 올랐을 때 | `sfx` | 1.55 | A compact ascending motor and bright metallic harmonic lock as a device powers up. |
| `Construction/primordial_core_level_up.wav` | 원시핵 레벨이 올랐을 때 | `sfx` | 2.2 | A deep brightening resonant chord blooms upward with subtle stardust, a clearly important upgrade cue. |

## 본진 경보·공성

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Siege/own_base_under_attack_alert.wav` | 내 본진이나 시설에 실제 피해가 들어가 소유자 경보가 발생했을 때 | `sfx` | 1.6 | Distinct readable two-tone player warning, high-low-high restrained synthesized alarm, urgent without siren or distortion. |
| `Siege/first_siege_warning.wav` | 기존 빌드에서 적의 첫 유효 원시핵 타격으로 공성 예고가 열렸을 때 | `sfx` | 2.2 | A measured warning double pulse with a tense low resonance announcing a critical siege; distinctly not a victory melody. |
| `Siege/magnetosphere_absorbed_hit.wav` | 자기권이 원시핵에 들어갈 피해를 흡수할 때 | `sfx` | 1.2 | One weighty impact on an enormous base energy field, force rebounds in a low electromagnetic ripple. |
| `Siege/magnetosphere_destroyed.wav` | 자기권이 파괴됐을 때 | `sfx` | 2.1 | A large electrical dome collapses with brief breaking plasma, falling pitch and a short bass aftershock. |
| `Siege/outer_facility_destroyed.wav` | 외곽 시설이 파괴됐을 때 | `sfx` | 2.2 | Heavy metal and mineral machinery collapsing into coarse fragments, one defined impact and quick decay. |
| `Siege/primordial_core_destroyed.wav` | 원시핵이 파괴됐을 때 | `sfx` | 3.7 | A giant fictional crystalline energy core fractures then collapses in a deep tight implosion with a short granular cascade. |

## 전장 진입·경기 결과

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Results/battlefield_entered.wav` | 접속을 마치고 전장 화면에 들어갈 때 | `sfx` | 1.8 | A brief cosmic transition, gentle low impact and descending stardust followed by a clear opening tone. |
| `Results/match_won.wav` | 경기 승리가 확정됐을 때 | `music` | 5.0 | Brief original instrumental science fiction victory stinger, warm rising harmonic resolution, three phrases of crystalline synth, no vocals. |
| `Results/match_lost_or_eliminated.wav` | 내 패배 또는 탈락이 확정됐을 때 | `music` | 4.0 | Brief subdued instrumental defeat stinger, descending hollow glass chords and quiet low synth, no vocals. |
| `Results/results_screen_opened.wav` | 결과 화면을 열 때 | `sfx` | 1.1 | A subtle smooth results panel activation with soft short descending shiver and a clear glass click. |
| `Results/play_again_confirmed.wav` | 결과 화면에서 다시 시작을 선택할 때 | `sfx` | 1.0 | Short forward-facing upward sci-fi pulse, small clean reset chime and dry finish. |

## 원소 14종

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Elements/earth_attack_heavy_impact.wav` | 흙의 공격이 적중할 때 | `sfx` | 1.15 | One compact impact of hard stone and dense dry soil, a tactile gravel tail under a low thump. |
| `Elements/ice_attack_chill_applied.wav` | 얼음의 공격이 적에게 냉기를 적용할 때 | `sfx` | 1.4 | A sharp clean ice crack followed by a short frosty spreading crystalline shimmer. |
| `Elements/fire_attack_burn_applied.wav` | 불의 공격이 적에게 화상을 적용할 때 | `sfx` | 1.45 | A single sudden flame ignition whoosh with a brief bright crackling scorch tail. |
| `Elements/smoke_range_aura_activated.wav` | 연기 원소의 사거리 감소 효과를 표현할 때 | `sfx` | 1.45 | A soft pressure release and dark filtered exhalation spreading as fine smoke, no breathing voice. |
| `Elements/water_attack_wet_applied.wav` | 물의 공격이 적에게 젖음 상태를 적용할 때 | `sfx` | 1.3 | One clean splash with well-defined impact droplets and light short spray, natural but stylized. |
| `Elements/wind_attack_gust.wav` | 바람 원소가 공격할 때 | `sfx` | 1.15 | A short dry focused gust slices through the air, fast attack and smooth taper without thunder. |
| `Elements/lightning_attack_chain_discharge.wav` | 번개의 방전이 다음 적에게 이어질 때 | `sfx` | 1.5 | One sharp lightning bolt crack with one short secondary electric branching zap. |
| `Elements/dark_matter_lifesteal_triggered.wav` | 암흑 물질의 공격이 흡혈을 일으킬 때 | `sfx` | 1.45 | A compact low reverse suction and muted harmonic transfer moving energy from a target toward a dark source. |
| `Elements/magnetism_ally_shield_pulse.wav` | 자기장이 아군에게 방벽을 펼칠 때 | `sfx` | 1.4 | An electromagnetic field pulse with little metallic harmonics spiraling outward, ending cleanly. |
| `Elements/crystal_attack_speed_aura_activated.wav` | 결정의 공격 속도 증가 효과를 표현할 때 | `sfx` | 1.35 | A short arrangement of several clear high crystalline harmonics establishing an accelerating resonant field. |
| `Elements/gravity_attack_area_impact.wav` | 중력 공격의 광역 피해가 발동할 때 | `sfx` | 1.6 | A falling pressure sweep precedes a single dense low thump and a close circular ripple. |
| `Elements/light_attack_piercing_ray.wav` | 빛의 공격이 적을 관통할 때 | `sfx` | 1.4 | One focused narrow luminous ray emits a high bright streak with small precise subsequent strikes. |
| `Elements/decay_radiation_damage_applied.wav` | 붕괴의 방사 피해 효과가 시작될 때 | `sfx` | 1.5 | Short irregular dry radiation ticks and dull electrical degradation, granular but controlled. |
| `Elements/life_healing_pulse.wav` | 생명이 부상한 아군을 회복시킬 때 | `sfx` | 1.35 | A soft rising natural bloom of luminous rounded notes and a tiny sparkling release. |

## 분대 시너지 6종

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Reactions/electrocute_reaction_triggered.wav` | 젖은 적에 번개가 적중해 감전이 발동할 때 | `sfx` | 1.55 | A harsh but short electric arc hits soaked material, sharp branched zaps and a tight wet crackle. |
| `Reactions/freeze_reaction_triggered.wav` | 젖은 적에 얼음이 적중해 빙결이 발동할 때 | `sfx` | 1.65 | Water abruptly crystallizes with a moisture snap, a sharp spreading sheet ice crack and glittering stop. |
| `Reactions/steam_reaction_triggered.wav` | 젖은 적에 불이 적중해 증기 영역이 생성될 때 | `sfx` | 1.4 | A sudden contact between water and heat, one sharp sizzling puff of steam quickly dissipating. |
| `Reactions/steam_area_active_loop.wav` | 증기 영역이 남아 있는 동안 | `env` · 반복 | 4 | Continuous light pressurized steam hiss, a stable texture throughout, isolated for a seamless world ambience. |
| `Reactions/burn_spread_reaction_triggered.wav` | 화상 상태의 적에 바람이 적중해 주변으로 화염이 번질 때 | `sfx` | 1.75 | Flames rapidly spread in a short outward rush with several dry crackling ignition points and quick settling. |
| `Reactions/sandstorm_reaction_triggered.wav` | 흙이 먼저 맞힌 적에 바람이 적중해 모래폭풍이 생길 때 | `sfx` | 1.75 | A short accelerating wind gust lifts coarse sand in a dense swishing granular impact. |
| `Reactions/sandstorm_area_active_loop.wav` | 모래폭풍 영역이 남아 있는 동안 | `env` · 반복 | 4 | Continuous controlled swirling dry sand and low wind with soft fluttering grit, stable texture throughout. |
| `Reactions/plasma_burst_reaction_triggered.wav` | 연기 효과를 받은 적에 번개가 적중해 플라즈마 폭발이 일어날 때 | `sfx` | 1.9 | A high-voltage snap triggers one brief compressed plasma burst and a granular electric aftershock. |

## 전장 배경음·시설 작동음

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Ambience/nebula_battlefield_background_loop.wav` | 성운 전장의 배경에 낮은 음량으로 유지할 때 | `env` · 반복 | 12 | Quiet stylized cosmic soundscape, very soft layered low drifting pressure, airy granular haze and tiny distant star-like textures, continuous, without melody or distinct events. |
| `Ambience/volcanic_map_lava_and_geothermal_loop.wav` | 화산 지형을 쓰는 MapTest의 용암·지열 배경에 유지할 때 | `env` · 반복 | 12 | Continuous subdued volcanic ambience with gentle viscous lava stirring, distant geothermal rumble and soft steam, constant level. |
| `Ambience/collector_running_loop.wav` | 완공된 포집기 주변에서 작동을 표현할 때 | `env` · 반복 | 5 | Steady quiet small fictional mineral machine, soft revolving gear texture with a light harmonic hum, continuous. |
| `Ambience/nature_forge_running_loop.wav` | 응집로 주변에서 양성 시설의 작동을 표현할 때 | `env` · 반복 | 5 | Steady low warm pulsing furnace with a subtle particle bubbling texture, controlled and continuous. |
| `Ambience/energy_forge_running_loop.wav` | 점화로 주변에서 양성 시설의 작동을 표현할 때 | `env` · 반복 | 5 | A continuous soft fluctuating plasma coil resonance in a compact energy forge, with no prominent events. |
| `Ambience/magnetosphere_running_loop.wav` | 활성 자기권 주변에서 방어장이 유지되는 동안 | `env` · 반복 | 5 | Continuous airy electromagnetic shield hum, low smooth tone and gentle overtones with no sharp pulses. |

## 배경 음악

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `Music/title_menu_background_music.wav` | 타이틀과 시작 메뉴에 머무는 동안 | `music` | 24 | Original instrumental science fiction strategy title theme, spacious warm synthesizer, clear slow memorable melodic cells and soft bass, instrumental without vocals, no percussion dominance. |
| `Music/lobby_waiting_background_music.wav` | 대기실에서 준비나 참가자를 기다리는 동안 | `music` | 24 | Original quiet science fiction lobby underscore, restrained arpeggios and a steady low celestial pad, very little percussion, relaxed suspense, instrumental no vocals. |
| `Music/battlefield_exploration_music.wav` | 전장에서 탐색과 이동을 하는 동안 | `music` | 24 | Original instrumental exploratory strategy game music, remote shimmer and soft sustained synth over a sparse measured pulse, a sense of scale, no vocals. |
| `Music/battlefield_combat_music.wav` | 전장에서 교전 중인 구간 | `music` | 24 | Original instrumental strategy combat underscore, measured low electronic percussion with a distinctive pulsing bass ostinato and tense cosmic harmony, no vocals. |

## 성운 생존전 · 채택 기획

| 파일 | 재생 상황 | 입력 필드 | 길이(초) | 영어 생성 프롬프트 |
| --- | --- | --- | ---: | --- |
| `NebulaSurvival/whole_base_quantum_evacuation_cast.wav` | 원시핵이 살아 있는 동안 기지 전체의 양자 철수를 3초간 시전할 때 | `sfx` · 고정 | 3.0 | A large science fiction colony begins relocation. A controlled power resonance rises over three seconds and ends focused. Sustain the charge for the full duration. |
| `NebulaSurvival/whole_base_quantum_evacuation_departed.wav` | 철수에 성공한 기지 전체가 기존 위치를 떠날 때 | `sfx` | 3.4 | A complete cosmic base folds through a spatial discontinuity with a broad descending sweep and strong concise implosion. |
| `NebulaSurvival/whole_base_quantum_evacuation_arrived.wav` | 원시핵과 시설이 배치를 유지한 채 무작위 빈 위치에 나타날 때 | `sfx` | 3.6 | A large science fiction base reappears with short bass expansion and a series of descending bright granular assembly details. |
| `NebulaSurvival/destroyed_core_loot_scattered.wav` | 원시핵 파괴 위치에 누구나 주울 수 있는 원소핵이 흩어질 때 | `sfx` | 2.5 | A large cracked crystal drops its remaining resource fragments, several distinct mineral impacts spreading over the ground and settling. |
| `NebulaSurvival/last_survivor_confirmed.wav` | 마지막으로 살아남은 씨앗 하나의 승리가 확정될 때 | `sfx` | 2.3 | A clear prestigious positive cosmic signal, two wider spacious tones and a bright final resonance declaring the last surviving seed. |
| `NebulaSurvival/matter_accretes_into_planet.wav` | 승자의 원시핵에 물질이 모여 시작 원소를 테마로 한 행성이 만들어질 때 | `sfx` | 8 | A cinematic cosmic event in which small particles spiral and join into a planet, airy dust tones gather into a full warm low resonance, one coherent progression. |
| `NebulaSurvival/final_planet_victory_music.wav` | 행성이 완성되고 최종 승리 연출을 마무리할 때 | `music` | 24 | Original triumphant instrumental celestial finale, opening delicate crystalline motifs expand into a broad victorious synth and orchestral resolution, no voices. |

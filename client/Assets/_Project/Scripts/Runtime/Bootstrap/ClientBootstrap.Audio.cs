using System;
using System.Collections.Generic;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;

namespace ElementalLegion.Client.Bootstrap
{
    public sealed partial class ClientBootstrap
    {
        // 서버가 UnitView.StatusMask에 넣는 연기 사거리 감소와 결정 공격 속도 증가 비트다.
        private const ushort ObservedSmokeAuraMask = 1 << 6;
        private const ushort ObservedHasteAuraMask = 1 << 7;
        private const ushort RadiationAudioMask = 1 << (int)StatusKind.Radiation;
        private static readonly (ushort Mask, string Cue)[] StatusAudio =
        {
            (1 << (int)StatusKind.Wet, "water_attack_wet_applied"),
            (1 << (int)StatusKind.Chill, "ice_attack_chill_applied"),
            (1 << (int)StatusKind.Burn, "fire_attack_burn_applied"),
            (RadiationAudioMask, "decay_radiation_damage_applied"),
            (ObservedSmokeAuraMask, "smoke_range_aura_activated"),
            (ObservedHasteAuraMask, "crystal_attack_speed_aura_activated")
        };
        private const int ObservedAudioStatusMask = (1 << (int)StatusKind.Wet) | (1 << (int)StatusKind.Chill) |
            (1 << (int)StatusKind.Burn) | RadiationAudioMask | ObservedSmokeAuraMask | ObservedHasteAuraMask;
        private readonly HashSet<ObservedEntityId> activeAudioLoops = new();
        private readonly HashSet<ObservedEntityId> seenAudioLoops = new();
        private Dictionary<int, BuildingView> previousAudioBuildings = new();
        private Dictionary<int, BuildingView> currentAudioBuildings = new();
        private Dictionary<int, NetworkUnit> previousAudioUnits = new();
        private Dictionary<int, NetworkUnit> currentAudioUnits = new();
        private HashSet<ulong> previousAudioOrders = new();
        private HashSet<ulong> currentAudioOrders = new();
        private long audioFrameTick = -1, audioUnitTick = -1, lastGarrisonArrival;
        private readonly Dictionary<int, long> lastTrainingStarts = new();
        private int lastRallyingCount;
        private byte audioRecallSquad;
        private long audioRecallEnd, audioRecallReady;
        private ulong audioRecallCastSequence;
        private (ulong Sequence, long EndTick) audioEvacuationCast;
        private EvacuationView lastAudioEvacuation;
        private System.Numerics.Vector2 lastAudioBase;
        private (ulong Sequence, byte Mask, string Cue) pendingMoveAudio;
        private bool audioMigrating;

        private static Vector3 SoundPoint(System.Numerics.Vector2 point) => new(point.X, 0, point.Y);

        private void PlayBattleUiCue(string cue)
        {
            if (connection?.State == ConnectionState.Connected && !connection.IsMigrating && !OpeningHidesBattlefieldUi)
                audioPool.PlayUi(cue);
        }

        private void BeginBattleAudio(bool firstConnection)
        {
            if (!BattlefieldAudioEnabled || OpeningHidesBattlefieldUi) return;
            audioPool.SetAmbience(FindFirstObjectByType<MapTestTerrain>() is { isActiveAndEnabled: true }
                ? "volcanic_map_lava_and_geothermal_loop" : "nebula_battlefield_background_loop");
            if (firstConnection) audioPool.PlayUi("battlefield_entered");
        }

        private void ResetObservedAudio()
        {
            audioFrameTick = audioUnitTick = -1;
            activeAudioLoops.Clear(); seenAudioLoops.Clear();
            previousAudioBuildings.Clear(); currentAudioBuildings.Clear();
            previousAudioUnits.Clear(); currentAudioUnits.Clear();
            previousAudioOrders.Clear(); currentAudioOrders.Clear();
            audioRecallCastSequence = 0;
            audioEvacuationCast = default;
            pendingMoveAudio = default;
        }

        private void ObserveAudioMovement(LegionPose pose)
        {
            if (pendingMoveAudio.Cue == null || pose.AppliedSequence < pendingMoveAudio.Sequence ||
                (pendingMoveAudio.Mask & (1 << (pose.SquadId - 1))) == 0) return;
            if (pose.AppliedSequence == pendingMoveAudio.Sequence) audioPool.PlayUi(pendingMoveAudio.Cue);
            pendingMoveAudio = default;
        }

        private void ObserveAudioUnits(UnitSnapshotAssembler snapshot)
        {
            bool playLegacy = BattlefieldAudioEnabled && audioPool.Catalog != null;
            bool playElemental = audioPool.ElementalAttackSoundsEnabled;
            if ((!playLegacy && !playElemental) || connection.IsMigrating || OpeningHidesBattlefieldUi || snapshot.Tick <= audioUnitTick) return;
            int statusMask = playLegacy ? ObservedAudioStatusMask : RadiationAudioMask;
            Vector3 listener = legionCamera.View.transform.position;
            Span<int> nearest = stackalloc int[StatusAudio.Length];
            Span<float> distances = stackalloc float[StatusAudio.Length];
            nearest.Fill(-1);
            distances.Fill(float.PositiveInfinity);
            for (int index = 0; index < snapshot.Count; index++)
            {
                NetworkUnit unit = snapshot.Units[index];
                currentAudioUnits[unit.Id] = unit;
                if (!previousAudioUnits.TryGetValue(unit.Id, out NetworkUnit before) || unit.OwnerId != before.OwnerId ||
                    unit.Converted != before.Converted || unit.Ghost || before.Ghost) continue;
                if (playLegacy)
                {
                    string cue = unit.Shield > 0 && before.Shield == 0 ? "unit_barrier_applied" :
                        before.Shield <= unit.Shield ? null : unit.Shield == 0 ? "unit_barrier_broken" : "unit_barrier_absorbed_hit";
                    if (cue != null) audioPool.PlayWorld(cue, SoundPoint(unit.Position), new ObservedEntityId(ObservedEntityKind.Unit, unit.Id));
                }
                int appeared = unit.StatusMask & ~before.StatusMask & statusMask;
                if (appeared == 0) continue;
                // 여러 원소에 같은 효과가 붙으면 현재 관측에서 가장 가까운 원소 한 기에서 재생한다.
                float distance = (SoundPoint(unit.Position) - listener).sqrMagnitude;
                for (int status = 0; status < StatusAudio.Length; status++)
                {
                    if ((appeared & StatusAudio[status].Mask) == 0 || distance >= distances[status]) continue;
                    nearest[status] = index;
                    distances[status] = distance;
                }
            }
            for (int status = 0; status < StatusAudio.Length; status++)
            {
                if (nearest[status] < 0) continue;
                NetworkUnit unit = snapshot.Units[nearest[status]];
                Vector3 point = SoundPoint(unit.Position);
                var entity = new ObservedEntityId(ObservedEntityKind.Unit, unit.Id);
                (ushort mask, string cue) = StatusAudio[status];
                if (playElemental && mask == RadiationAudioMask) audioPool.PlayElementalAttack(cue, point, entity);
                else audioPool.PlayWorld(cue, point, entity);
            }
            (previousAudioUnits, currentAudioUnits) = (currentAudioUnits, previousAudioUnits);
            currentAudioUnits.Clear();
            audioUnitTick = snapshot.Tick;
        }

        private void ObserveAudioFrame(GameplayFrame frame)
        {
            if (!frame.SpatialReady || connection.IsMigrating || OpeningHidesBattlefieldUi || frame.Tick <= audioFrameTick || audioPool.Catalog == null) return;
            bool afterBaseline = audioFrameTick >= 0;
            ObserveAudioOrders(frame, afterBaseline);
            ObserveAudioRecall(frame, afterBaseline);
            ObserveAudioEvacuation(frame, afterBaseline);
            ObserveAudioFacilities(frame, afterBaseline);
            audioFrameTick = frame.Tick;
        }

        private void ObserveAudioOrders(GameplayFrame frame, bool afterBaseline)
        {
            // 비어 있던 양성소가 양성을 시작하면 새 주문이다. 양성소 건물마다 따로 본다.
            bool newOrder = false;
            foreach (TrainingLaneView lane in frame.TrainingLanes)
                newOrder |= lane.Active && lastTrainingStarts.TryGetValue(lane.BuildingId, out long start) && start == 0;
            for (int index = 0; index < frame.TrainingQueue.Count; index++)
            {
                ulong id = frame.TrainingQueue[index].Id;
                currentAudioOrders.Add(id);
                newOrder |= !previousAudioOrders.Contains(id);
            }
            // 새 예약이 있는 틱의 양성 시작과 대기열 추가를 하나로 알린다.
            if (afterBaseline && newOrder) audioPool.PlayUi("training_order_queued");
            (previousAudioOrders, currentAudioOrders) = (currentAudioOrders, previousAudioOrders);
            currentAudioOrders.Clear();
            lastTrainingStarts.Clear();
            foreach (TrainingLaneView lane in frame.TrainingLanes) lastTrainingStarts[lane.BuildingId] = lane.StartTick;

            if (afterBaseline)
            {
                if (frame.RallyingCount > lastRallyingCount) audioPool.PlayUi("reinforcements_dispatched");
                if (frame.GarrisonArrivals > lastGarrisonArrival) audioPool.PlayUi("reinforcements_joined_squad");
            }
            lastRallyingCount = frame.RallyingCount;
            lastGarrisonArrival = frame.GarrisonArrivals;
        }

        private void ObserveAudioRecall(GameplayFrame frame, bool afterBaseline)
        {
            if (frame.RecallSquad != 0 && (!afterBaseline || frame.RecallSquad != audioRecallSquad || frame.RecallEndTick != audioRecallEnd))
            {
                if (recallCommand != 0) audioRecallCastSequence = recallCommand;
                if (afterBaseline)
                {
                    audioPool.PlayUi("quantum_recall_cast_started");
                    audioPool.PlayUi("quantum_recall_charging");
                }
            }
            else if (afterBaseline && audioRecallSquad != 0 && frame.RecallSquad == 0)
            {
                audioPool.StopCue("quantum_recall_charging");
                if (ElementalVisuals.IsRecallSuccess(audioFrameTick, audioRecallSquad, audioRecallEnd, audioRecallReady,
                    frame.Tick, frame.RecallSquad, frame.RecallReadyTick))
                {
                    audioPool.PlayWorld("quantum_recall_arrived", SoundPoint(frame.BasePosition));
                    audioRecallCastSequence = 0;
                }
                else if (audioRecallCastSequence == 0) audioPool.PlayUi("quantum_recall_interrupted");
            }
            audioRecallSquad = frame.RecallSquad;
            audioRecallEnd = frame.RecallEndTick;
            audioRecallReady = frame.RecallReadyTick;
        }

        private void ObserveAudioEvacuation(GameplayFrame frame, bool afterBaseline)
        {
            EvacuationView current = frame.Evacuation;
            bool started = current.IsCasting && (!afterBaseline || current.EndTick != lastAudioEvacuation.EndTick);
            if (started) audioEvacuationCast = (evacuationCommand, current.EndTick);
            if (afterBaseline)
            {
                if (current.WarningEndTick > frame.Tick && current.WarningEndTick != lastAudioEvacuation.WarningEndTick)
                    audioPool.PlayUi("first_siege_warning");
                if (started) audioPool.PlayUi("quantum_evacuation_cast_started");
                if (current.Used && !lastAudioEvacuation.Used)
                {
                    audioPool.PlayWorld("quantum_evacuation_departed", SoundPoint(lastAudioBase));
                    audioPool.PlayWorld("quantum_evacuation_arrived", SoundPoint(frame.BasePosition));
                    audioEvacuationCast = default;
                }
                else if (lastAudioEvacuation.IsCasting && !current.IsCasting && audioEvacuationCast.Sequence == 0 && evacuationCancelCommand == 0)
                    audioPool.PlayUi("quantum_evacuation_interrupted");
            }
            lastAudioEvacuation = current;
            lastAudioBase = frame.BasePosition;
        }

        private void ObserveAudioFacilities(GameplayFrame frame, bool afterBaseline)
        {
            seenAudioLoops.Clear();
            foreach (BuildingView building in frame.Buildings)
            {
                currentAudioBuildings[building.Id] = building;
                var entity = new ObservedEntityId(ObservedEntityKind.Building, building.Id);
                if (!building.IsUnderConstruction && !building.Abandoned && building.GhostEndTick == 0)
                {
                    string loop = building.Kind switch
                    {
                        BuildingKind.Collector => "collector_running_loop",
                        BuildingKind.NatureForge => "nature_forge_running_loop",
                        BuildingKind.EnergyForge => "energy_forge_running_loop",
                        BuildingKind.Dome => "magnetosphere_running_loop",
                        _ => null
                    };
                    if (loop != null)
                    {
                        seenAudioLoops.Add(entity);
                        audioPool.SetLoop(entity, loop, SoundPoint(building.Position));
                    }
                }
                if (!afterBaseline || !previousAudioBuildings.TryGetValue(building.Id, out BuildingView before)) continue;
                if (before.IsUnderConstruction && !building.IsUnderConstruction && !building.Abandoned)
                    audioPool.PlayWorld("facility_construction_completed", SoundPoint(building.Position), entity);
                if (building.Kind == BuildingKind.Dome && building.Health < before.Health)
                    audioPool.PlayWorld("magnetosphere_absorbed_hit", SoundPoint(building.Position), entity);
            }
            foreach (AreaView area in frame.Areas)
            {
                if (area.EndTick <= frame.Tick) continue;
                string loop = area.Kind == ReactionKind.Steam ? "steam_area_active_loop" :
                    area.Kind == ReactionKind.Sandstorm ? "sandstorm_area_active_loop" : null;
                if (loop == null) continue;
                var entity = new ObservedEntityId(ObservedEntityKind.Area, area.Id);
                seenAudioLoops.Add(entity);
                audioPool.SetLoop(entity, loop, SoundPoint(area.Position));
            }
            foreach (ObservedEntityId entity in activeAudioLoops)
                if (!seenAudioLoops.Contains(entity)) audioPool.StopLoop(entity);
            activeAudioLoops.Clear();
            activeAudioLoops.UnionWith(seenAudioLoops);

            if (afterBaseline)
                foreach (BuildingView before in previousAudioBuildings.Values)
                {
                    // 다른 소유자의 관측 해제만으로는 파괴를 판정할 수 없다.
                    if (before.OwnerId != frame.PlayerId || before.IsUnderConstruction || before.Abandoned ||
                        before.Kind == BuildingKind.Base || currentAudioBuildings.ContainsKey(before.Id)) continue;
                    audioPool.PlayWorld(before.Kind == BuildingKind.Dome ? "magnetosphere_destroyed" : "outer_facility_destroyed",
                        SoundPoint(before.Position));
                }
            (previousAudioBuildings, currentAudioBuildings) = (currentAudioBuildings, previousAudioBuildings);
            currentAudioBuildings.Clear();
        }
    }
}

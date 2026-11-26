using System;
using System.Collections.Generic;
using ElementalLegion.Client.Camera;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class LegionPresentation
    {
        private const float OpeningDurationSeconds = MatchOpeningProtocol.DurationMilliseconds / 1000f;
        private const float UnitTimingReferenceSeconds = 2f;

        [Header("경기 시작 연출")]
        [SerializeField, Tooltip("공통 우주 구도에서 개인 전장 구도로 전환할 카메라입니다.")] private LegionCamera openingCamera;
        [SerializeField, Min(1), Tooltip("원시핵에서 먼지를 끌어오는 범위(m)입니다.")] private float dustRadius = 12;
        [SerializeField, Min(0), Tooltip("먼지 회오리의 회전량입니다. 1이면 별이 만들어질 때와 같은 만큼 회전합니다.")] private float dustTurns = 1.15f;
        [SerializeField, Tooltip("원시핵 근처 먼지의 응집 진행률입니다.")] private AnimationCurve dustCollapse = AnimationCurve.EaseInOut(0, 0, 1, 1);
        [SerializeField, Range(.42f, .70f), Tooltip("카메라가 도착한 뒤 먼지가 한 점으로 모이는 데 걸리는 시간(초)입니다.")] private float nucleusGatherSeconds = .60f;
        [SerializeField, Range(.32f, .55f), Tooltip("흰 섬광이 시작되고 원시핵이 제 크기에 도달하기까지의 시간(초)입니다.")] private float nucleusRevealSeconds = .45f;
        [SerializeField, Min(0), Tooltip("원시핵 중심에서 터지는 흰 섬광의 강도입니다.")] private float nucleusFlashStrength = 4.25f;
        [SerializeField, Tooltip("섬광 속에서 외피가 나타나 제 크기까지 자라는 속도입니다.")] private AnimationCurve shellGrowth = AnimationCurve.EaseInOut(0, 0, 1, 1);
        [SerializeField, Tooltip("시설이 나타날 때 외피 안에서 결정이 켜지는 속도입니다.")] private AnimationCurve crystalGrowth = AnimationCurve.EaseInOut(0, 0, 1, 1);
        [SerializeField, Range(.015f, .3f), Tooltip("배치 시간이 2초일 때 한 기씩 나오는 간격(초)입니다. 남은 연출 시간에 맞춰 조절합니다.")] private float spawnInterval = .1f;
        [SerializeField, Range(.15f, 1.4f), Tooltip("배치 시간이 2초일 때 한 기가 핵에서 자기 자리까지 이동하는 시간(초)입니다. 남은 연출 시간에 맞춰 조절합니다.")] private float arrivalTime = .8f;
        [SerializeField, Min(0), Tooltip("원소가 핵에서 나올 때 그리는 호의 높이(m)입니다.")] private float arrivalArc = 2.6f;
        [SerializeField, Range(0, 1), Tooltip("SFX 믹서로 보내는 시작 연출의 음량입니다.")] private float openingVolume = .78f;

        private NetworkUnit[] openingUnits = Array.Empty<NetworkUnit>();
        private BuildingView openingNucleus;
        private Bounds openingFormation;
        private System.Numerics.Vector2 openingPlayCenter;
        private int openingUnitCount;
        private bool openingActive, openingPrepared;
        private AudioSource openingSource;
        private AudioClip overtone, burst, contraction, pop;
        private float previousSeconds;

        internal bool OpeningReady(SnapshotTimeline timeline, int owner, GameplayFrame view)
        {
            if (openingPrepared) return true;
            if (owner < 0 || timeline == null || timeline.LatestTick < 0 || view == null || view.PlayerId != owner ||
                !view.SpatialReady || view.BaseLevel <= 0 || view.Population <= 0 || !visuals.OpeningModelsReady || openingCamera == null ||
                visuals.OpeningSpace == null || !SystemInfo.supportsComputeShaders) return false;
            BuildingView? nucleus = null;
            foreach (var building in view.Buildings)
                if (building.OwnerId == owner && building.Kind == BuildingKind.Base && building.GhostEndTick == 0)
                {
                    nucleus = building;
                    break;
                }
            if (!nucleus.HasValue) return false;

            if (openingUnits.Length < view.Population) openingUnits = new NetworkUnit[view.Population];
            int count = 0;
            Span<int> squadCounts = stackalloc int[4];
            squadCounts.Clear();
            for (int index = 0; index < timeline.Count; index++)
            {
                var unit = timeline.GetLatest(index);
                if (unit.OwnerId != owner || unit.Ghost) continue;
                if (count == view.Population || unit.SquadId < 1 || unit.SquadId > 4) return false;
                openingUnits[count++] = unit;
                squadCounts[unit.SquadId - 1]++;
            }
            if (count != view.Population) return false;
            foreach (var squad in view.Squads)
                if (squad.Id < 1 || squad.Id > 4 || squadCounts[squad.Id - 1] != squad.MemberCount) return false;
            // 수비대부터 보여 주되 같은 무리 안에서는 패킷 순서와 무관하게 같은 원소가 먼저 나온다.
            Array.Sort(openingUnits, 0, count, OpeningUnitOrder.Instance);
            openingUnitCount = count;
            openingNucleus = nucleus.Value;
            openingFormation = new Bounds(visuals.OpeningNucleusCenter(openingNucleus), Vector3.one * (2 * openingNucleus.Radius));
            for (int index = 0; index < count; index++)
            {
                var position = openingUnits[index].Position;
                openingFormation.Encapsulate(new Vector3(position.X, openingFormation.center.y, position.Y));
            }
            openingPlayCenter = view.BasePosition;
            foreach (var squad in view.Squads)
                if (squad.Id == view.FocusAnchor && squad.Id != 4) openingPlayCenter = squad.Position;
            PrepareOpeningAudio();
            openingPrepared = true;
            return true;
        }

        private sealed class OpeningUnitOrder : IComparer<NetworkUnit>
        {
            internal static readonly OpeningUnitOrder Instance = new();
            public int Compare(NetworkUnit left, NetworkUnit right)
            {
                int group = right.Garrison.CompareTo(left.Garrison);
                return group != 0 ? group : left.Id.CompareTo(right.Id);
            }
        }

        private void PrepareOpeningAudio()
        {
            if (openingSource != null) return;
            openingSource = gameObject.AddComponent<AudioSource>();
            openingSource.playOnAwake = false;
            openingSource.spatialBlend = 0;
            openingSource.volume = openingVolume;
            LegionAudioMixer.Route(openingSource, LegionAudioMixer.Effects);
            var sounds = visuals.OpeningSounds;
            overtone = sounds?.Find("quantum_recall_cast_started");
            burst = sounds?.Find("gravity_attack_area_impact");
            contraction = sounds?.Find("quantum_recall_charging");
            pop = sounds?.Find("core_dropped_on_ground");
        }

        internal void RenderOpening(SnapshotTimeline timeline, int owner, GameplayFrame view, float seconds)
        {
            var space = visuals != null ? visuals.OpeningSpace : null;
            if (openingCamera == null || space == null) return;
            if (!openingActive)
            {
                openingActive = true;
                markers.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                grid.gameObject.SetActive(false);
                visuals.ClearOpeningBodies();
            }
            if (!openingPrepared) OpeningReady(timeline, owner, view);
            seconds = Mathf.Clamp(seconds, 0, OpeningDurationSeconds);
            float shot = openingPrepared ? seconds : 0;
            Vector3 nucleus = openingPrepared ? visuals.OpeningNucleusCenter(openingNucleus) : default;
            float gatherStart = openingCamera.OpeningApproachEnd;
            float flashTime = gatherStart + Mathf.Clamp(nucleusGatherSeconds, .42f, .70f);
            float unitStart = flashTime + Mathf.Clamp(nucleusRevealSeconds, .32f, .55f);
            space.SetOpeningSeconds(shot, openingCamera.OpeningApproachProgress(shot));
            openingCamera.FrameOpening(space.OpeningOrigin, nucleus, openingFormation, openingPlayCenter, shot, unitStart);
            if (!openingPrepared) return;

            float unitTimeScale = (OpeningDurationSeconds - unitStart) / UnitTimingReferenceSeconds;
            float interval = Mathf.Min(spawnInterval, (UnitTimingReferenceSeconds - arrivalTime) / Mathf.Max(1, openingUnitCount - 1)) * unitTimeScale;
            if (shot >= gatherStart)
            {
                if (shot < unitStart)
                    RenderNucleusAssembly(space, nucleus, shot, gatherStart, flashTime, unitStart);
                else
                {
                    visuals.DrawOpeningNucleus(openingNucleus, nucleus, 1f, 1f);
                    visuals.DrawOpeningUnits(openingUnits, openingUnitCount, nucleus, shot - unitStart,
                        interval, arrivalTime * unitTimeScale, arrivalArc);
                }
            }
            PlayOpeningBeat(shot, interval, gatherStart, flashTime, unitStart);
            previousSeconds = shot;
        }

        private void RenderNucleusAssembly(MapTestSpacePreview space, Vector3 nucleus, float shot,
            float gatherStart, float flashTime, float unitStart)
        {
            float gather = Mathf.InverseLerp(gatherStart, flashTime, shot);
            float progress = gather >= 1f ? 1f : Mathf.Clamp01(dustCollapse.Evaluate(gather));
            float reveal = Mathf.InverseLerp(flashTime, unitStart, shot);
            float flash = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .09f, reveal)) *
                Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.12f, .95f, reveal));
            space.SetOpeningNucleus(nucleus, dustRadius, progress, dustTurns, flash * nucleusFlashStrength, reveal);

            // 섬광이 밝아지는 동안 원시핵이 모습을 드러내고 병력이 나오기 전에 제 크기에 도달한다.
            float scale = Mathf.InverseLerp(.055f, 1f, reveal);
            if (scale <= 0f) return;
            float shell = Mathf.Clamp01(shellGrowth.Evaluate(scale));
            float crystal = Mathf.Clamp01(crystalGrowth.Evaluate(scale));
            if (shell > .001f) visuals.DrawOpeningNucleus(openingNucleus, nucleus, shell, crystal);
        }

        private void PlayOpeningBeat(float shot, float interval, float gatherStart, float flashTime, float unitStart)
        {
            // 늦게 접속하거나 오래 멈춘 프레임에서 지나간 소리를 한꺼번에 재생하지 않는다.
            float from = Mathf.Max(previousSeconds, shot - .15f);
            if (from <= 0 && shot > 0 && overtone != null) openingSource.PlayOneShot(overtone, .52f);
            if (from < .7f && shot >= .7f && burst != null) openingSource.PlayOneShot(burst);
            if (from < gatherStart && shot >= gatherStart && contraction != null) openingSource.PlayOneShot(contraction, .64f);
            if (from < flashTime && shot >= flashTime && pop != null) openingSource.PlayOneShot(pop, .92f);
            if (previousSeconds < unitStart && shot >= unitStart) openingSource.Stop();
            if (shot < unitStart || pop == null) return;
            int latest = Mathf.Min(openingUnitCount - 1, Mathf.FloorToInt((shot - unitStart) / interval));
            float beat = unitStart + latest * interval;
            if (beat > from && beat <= shot) openingSource.PlayOneShot(pop, .7f);
        }

        internal void EndOpening()
        {
            if (!openingActive && !openingPrepared) return;
            if (openingSource != null) openingSource.Stop();
            if (visuals != null)
            {
                visuals.OpeningSpace?.SetOpeningSeconds(null);
                visuals.ClearOpeningBodies();
            }
            if (openingCamera != null) openingCamera.EndOpening();
            if (grid != null) grid.gameObject.SetActive(showGrid);
            openingPrepared = openingActive = false;
            openingUnitCount = 0;
            previousSeconds = 0;
        }

        private void OnDisable() => EndOpening();
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using LiteNetLib;
using LiteNetLib.Utils;

namespace ElementalLegion.Shared.Net
{
    /// <summary>
    /// 소켓 없이 클라이언트 프로세스 안에서 동작하는 서버 쪽 역할이다.
    /// 인터넷 방과 같은 NetworkWorld·BotBrain·MatchOpening을 쓰고, 결과는 기존 패킷 인코더로 메모리 큐에 넣어
    /// ClientConnection의 수신 경로가 그대로 처리하게 한다. 치트는 이 클래스의 메서드로만 존재하며 패킷 경로가 없다.
    /// </summary>
    internal sealed class LocalSingleplayerSession : IDisposable
    {
        internal const string LobbyTitle = "싱글플레이";
        /// <summary>프레임 급등 뒤 한 번에 따라잡는 최대 틱 수. 이를 넘는 시간은 버려 폭주를 막는다.</summary>
        internal const int MaxStepsPerUpdate = 5;

        internal readonly struct Packet
        {
            internal readonly byte[] Data;
            internal readonly byte Channel;
            internal readonly DeliveryMethod Method;
            internal Packet(byte[] data, byte channel, DeliveryMethod method) { Data = data; Channel = channel; Method = method; }
        }

        private readonly GameRules rules;
        private readonly NetworkSettings settings;
        private readonly string nickname;
        private readonly Queue<Packet> outbox = new Queue<Packet>();
        private readonly NetDataWriter writer = new NetDataWriter();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly MatchOpening opening = new MatchOpening();
        private readonly List<AiDifficulty> aiDifficulties = new List<AiDifficulty>();
        private readonly List<int> aiColors = new List<int>();
        private int element;
        private int hostColor;
        private bool ready;
        private bool openingEnabled;
        private NetworkWorld network;
        private FogReplicationState fog;
        private GameplayReplicationState gameplay;
        private int owner;
        private double lastUpdate, accumulator;
        private bool forcePublish, ended;
        private JourneyResultView journey;
        /// <summary>튜토리얼 세션일 때만 있다. 단계 판정·안전장치·승리 시점을 맡는다.</summary>
        private TutorialDirector tutorial;
        private readonly bool tutorialMode;
        /// <summary>로컬 진행에서 해금한 원소 비트다. 0이면 제한하지 않는다.</summary>
        private ulong allowedElements;
        private double startedAt = -1, endedAt = -1;

        /// <summary>대기실 단계가 끝나고 월드가 만들어졌는지 나타낸다.</summary>
        internal bool Started => network != null;
        /// <summary>복제 한도 초과 같은 치명 오류가 생기면 사유를 담는다.</summary>
        internal string Failure { get; private set; }
        internal int Owner => owner;
        internal NetworkWorld Network => network;
        internal int Capacity => Math.Min(rules.MaxPlayers, PlayerPalette.Count);
        internal bool IsTutorial => tutorialMode;
        internal int Element => element;
        /// <summary>전장이 만들어진 뒤 끝날 때까지(또는 지금까지) 흐른 시간이다. 시작 전이면 0이다.</summary>
        internal TimeSpan Played => startedAt < 0 ? TimeSpan.Zero
            : TimeSpan.FromSeconds(Math.Max(0, (endedAt >= 0 ? endedAt : clock.Elapsed.TotalSeconds) - startedAt));
        /// <summary>튜토리얼 진행 상태다. 튜토리얼이 아니거나 아직 시작하지 않았으면 기본값이다.</summary>
        internal TutorialStatus TutorialStatus => tutorial?.Status ?? default;

        internal LocalSingleplayerSession(GameRules rules, NetworkSettings settings, int element, string nickname, int aiCount, bool openingEnabled,
            bool tutorialMode = false, ulong allowedElements = 0)
        {
            this.tutorialMode = tutorialMode;
            this.allowedElements = allowedElements;
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.element = element;
            this.nickname = nickname;
            this.openingEnabled = openingEnabled;
            hostColor = LobbyColors.FirstAvailable(Array.Empty<int>(), aiColors);
            aiCount = Math.Max(0, Math.Min(aiCount, Capacity - 1));
            for (int index = 0; index < aiCount; index++) AddAi();
        }

        /// <summary>대기실에서 새로 해금한 원소를 허용한다. 제한이 없던 세션(0)은 그대로 둔다.</summary>
        internal void AllowElements(ulong unlocked)
        {
            if (allowedElements != 0 && !Started) allowedElements |= unlocked;
        }

        internal bool TryDequeue(out Packet packet)
        {
            if (outbox.Count > 0) { packet = outbox.Dequeue(); return true; }
            packet = default;
            return false;
        }

        private void AddAi()
        {
            aiColors.Add(LobbyColors.FirstAvailable(new[] { hostColor }, aiColors));
            aiDifficulties.Add(AiDifficulty.Normal);
        }

        private void Enqueue(byte channel, DeliveryMethod method)
            => outbox.Enqueue(new Packet(writer.CopyData(), channel, method));

        // ---- 대기실 ----

        internal void PublishLobby()
        {
            var members = new[] { new LobbyMember(nickname, element, ready, hostColor) };
            M5Protocol.WriteLobbyState(writer, LobbyTitle, 0, 2, Capacity, members, aiDifficulties.Count, aiDifficulties, aiColors, openingEnabled);
            Enqueue(0, DeliveryMethod.ReliableOrdered);
        }

        private void LobbyFailure(LobbyError error)
        {
            M5Protocol.WriteLobbyError(writer, error);
            Enqueue(0, DeliveryMethod.ReliableOrdered);
        }

        /// <summary>클라이언트가 쓴 패킷을 서버와 같은 읽기 함수로 해석한다.</summary>
        internal void Receive(byte[] data)
        {
            if (data == null || data.Length == 0 || ended) return;
            var reader = new NetDataReader(data);
            PacketKind kind = (PacketKind)reader.PeekByte();
            if (!Started) { ReceiveLobby(reader, kind); return; }
            if (kind == PacketKind.OpeningReady)
            {
                if (opening.BlocksPlay && MatchOpeningProtocol.TryReadReady(reader, out ulong id, out long echo) && id == opening.Id)
                {
                    long now = MatchOpeningProtocol.NowMilliseconds;
                    bool scheduled = opening.Ready(owner, id, now);
                    PublishOpening(now, echo);
                    if (scheduled) PublishOpening(now);
                }
                return;
            }
            if (kind == PacketKind.LobbyChatSend || kind == PacketKind.LobbyOpening) return;
            ulong sequence = 0;
            CommandAdmission admission = CommandAdmission.InvalidInput;
            if (Protocol.TryReadCommand(reader, network.Rules, out SimCommand command))
            {
                sequence = command.Sequence;
                if (!opening.BlocksPlay) admission = network.Command(owner, command);
                if (admission == CommandAdmission.Accepted) tutorial?.OnCommandAccepted(command);
            }
            writer.Reset();
            if (admission == CommandAdmission.Accepted) { writer.Put((byte)PacketKind.Accepted); writer.Put(sequence); }
            else { writer.Put((byte)PacketKind.Rejected); writer.Put(sequence); writer.Put((byte)admission); }
            Enqueue(0, DeliveryMethod.ReliableOrdered);
        }

        private void ReceiveLobby(NetDataReader reader, PacketKind kind)
        {
            if (kind == PacketKind.LobbyOpening && M5Protocol.TryReadLobbyOpening(reader, out bool enabled))
            {
                openingEnabled = enabled;
                PublishLobby();
            }
            else if (kind == PacketKind.LobbyReady && M5Protocol.TryReadLobbyReady(reader, rules, out int chosen, out bool isReady))
            {
                // 대기실에서 바꾸는 원소도 로컬 진행에서 해금한 범위 안이어야 한다.
                if (allowedElements != 0 && (allowedElements & (1UL << chosen)) == 0) { LobbyFailure(LobbyError.InvalidState); return; }
                element = chosen; ready = isReady;
                PublishLobby();
            }
            else if (kind == PacketKind.LobbyColor && M5Protocol.TryReadLobbyColor(reader, out int colorId))
            {
                if (ready) { LobbyFailure(LobbyError.InvalidState); return; }
                LobbyError? error = LobbyColors.Select(colorId, Array.Empty<int>(), aiColors);
                if (error.HasValue) { LobbyFailure(error.Value); return; }
                hostColor = colorId;
                PublishLobby();
            }
            else if (kind == PacketKind.LobbyAiCount && M5Protocol.TryReadLobbyAiCount(reader, out int count))
            {
                if (count + 1 > Capacity) { LobbyFailure(LobbyError.RoomFull); return; }
                if (count < aiDifficulties.Count)
                {
                    aiColors.RemoveRange(count, aiColors.Count - count);
                    aiDifficulties.RemoveRange(count, aiDifficulties.Count - count);
                }
                while (aiDifficulties.Count < count) AddAi();
                PublishLobby();
            }
            else if (kind == PacketKind.LobbyAiDifficulty && M5Protocol.TryReadLobbyAiDifficulty(reader, out int aiIndex, out AiDifficulty difficulty))
            {
                if (aiIndex >= aiDifficulties.Count) { LobbyFailure(LobbyError.InvalidState); return; }
                aiDifficulties[aiIndex] = difficulty;
                PublishLobby();
            }
            else if (kind == PacketKind.LobbyStart && M5Protocol.TryReadLobbyStart(reader))
            {
                // 혼자 하는 대기실이므로 준비 표시는 요구하지 않고 총 인원만 확인한다.
                if (1 + aiDifficulties.Count < 2) { LobbyFailure(LobbyError.NotEnoughPlayers); return; }
                if (!TryStart()) LobbyFailure(LobbyError.SpawnFailed);
            }
            else LobbyFailure(LobbyError.InvalidPacket);
        }

        // ---- 경기 시작 ----

        /// <summary>대기실을 거치지 않고 현재 설정으로 바로 전장을 만든다.</summary>
        internal bool StartImmediately()
        {
            if (tutorialMode) return TryStartTutorial();
            if (aiDifficulties.Count == 0) { AddAi(); }
            return TryStart();
        }

        /// <summary>대기실·AI 없이 튜토리얼 전용 배치로 전장을 만든다. 상대는 명령을 내지 않는다.</summary>
        private bool TryStartTutorial()
        {
            var scenario = new TutorialScenario(rules, element, nickname, hostColor);
            network = new NetworkWorld(scenario.Rules, settings, scenario.Setup, TutorialScenario.Seed, new[] { TutorialScenario.HumanId });
            owner = TutorialScenario.HumanId;
            tutorial = new TutorialDirector(network, scenario);
            fog = new FogReplicationState(network.Rules);
            gameplay = new GameplayReplicationState(network.Rules);
            lastUpdate = clock.Elapsed.TotalSeconds;
            accumulator = 0;
            try { Begin(); }
            catch (ReplicationOverflowException) { Fail("관측 복제 한도를 초과했습니다."); }
            return true;
        }

        private bool TryStart()
        {
            NetworkWorld candidate;
            int total = 1 + aiDifficulties.Count;
            try { candidate = new NetworkWorld(rules.ForRoom(total), settings, "normal", false, true); }
            catch (ArgumentException) { return false; }
            if (candidate.TryJoin(element, out int joined, nickname, hostColor) != JoinFailure.None ||
                candidate.AddAiOpponents(aiDifficulties.Count, element, aiDifficulties, aiColors) != JoinFailure.None) return false;
            network = candidate;
            owner = joined;
            fog = new FogReplicationState(network.Rules);
            gameplay = new GameplayReplicationState(network.Rules);
            lastUpdate = clock.Elapsed.TotalSeconds;
            accumulator = 0;
            try { Begin(); }
            catch (ReplicationOverflowException) { Fail("관측 복제 한도를 초과했습니다."); }
            return true;
        }

        private void Begin()
        {
            startedAt = clock.Elapsed.TotalSeconds;
            if (openingEnabled) opening.Begin(new[] { owner }, MatchOpeningProtocol.NowMilliseconds);
            if (opening.Id != 0) PublishOpening(MatchOpeningProtocol.NowMilliseconds);
            Protocol.WriteWelcome(writer, owner, network.Rules.MapSize, false, null, network.Rules.RoomPlayers,
                network.World.MapLayout == null ? (byte)0 : WorldMapLayout.CurrentVersion);
            Enqueue(0, DeliveryMethod.ReliableOrdered);
            WorldView view = network.World.GetView(owner);
            journey = view.Journey;
            PublishReliable(view);
            if (opening.BlocksPlay)
            {
                // 연출 대기 중에는 월드가 멈추므로 첫 위치와 유닛을 신뢰 전송해 화면을 먼저 구성한다.
                PublishPose(view, DeliveryMethod.ReliableOrdered);
                PublishUnits(view, DeliveryMethod.ReliableOrdered);
            }
        }

        private void PublishOpening(long now, long echo = 0)
        {
            MatchOpeningProtocol.WriteState(writer, opening.State(now, echo));
            Enqueue(0, DeliveryMethod.ReliableOrdered);
        }

        // ---- 틱 진행 ----

        /// <summary>벽시계 경과 시간만큼 고정 틱을 진행한다. 한 번에 따라잡는 틱 수는 제한한다.</summary>
        internal void Update()
        {
            if (!Started || ended) return;
            double now = clock.Elapsed.TotalSeconds;
            double delta = Math.Max(0, now - lastUpdate);
            lastUpdate = now;
            if (opening.BlocksPlay)
            {
                // 연출 중에는 월드 시간을 쌓지 않는다.
                accumulator = 0;
                if (opening.Advance(MatchOpeningProtocol.NowMilliseconds)) PublishOpening(MatchOpeningProtocol.NowMilliseconds);
                return;
            }
            double step = rules.DeltaTime;
            accumulator = Math.Min(accumulator + delta, step * MaxStepsPerUpdate);
            for (int steps = 0; accumulator >= step && steps < MaxStepsPerUpdate && !ended; steps++)
            {
                accumulator -= step;
                StepOnce();
            }
        }

        /// <summary>장면 전환처럼 클라이언트가 받을 수 없는 동안 월드 시간을 쌓지 않는다.</summary>
        internal void SkipTime()
        {
            lastUpdate = clock.Elapsed.TotalSeconds;
        }

        /// <summary>검증용으로 벽시계와 무관하게 지정한 틱 수만큼 진행한다. 연출 대기 중에는 진행하지 않는다.</summary>
        internal void StepTicks(int count)
        {
            for (int index = 0; index < count && Started && !ended && !opening.BlocksPlay; index++) StepOnce();
        }

        private void StepOnce()
        {
            try
            {
                network.Step();
                tutorial?.AfterStep();
                long tick = network.World.Metrics.Tick;
                if (!network.World.TryGetView(owner, out WorldView view))
                {
                    End(SessionEndReason.BaseDestroyed);
                    return;
                }
                journey = view.Journey;
                if (network.HasWinner && (tutorial == null || tutorial.AllowsVictory))
                {
                    End(SessionEndReason.Victory);
                    return;
                }
                gameplay.Capture(view);
                bool force = forcePublish;
                forcePublish = false;
                if (force || tick % settings.LegionEveryTicks == 0) PublishPose(view, DeliveryMethod.Unreliable);
                if (force || tick % settings.UnitsEveryTicks == 0)
                {
                    PublishReliable(view);
                    PublishUnits(view, DeliveryMethod.Unreliable);
                }
            }
            catch (ReplicationOverflowException) { Fail("관측 복제 한도를 초과했습니다."); }
        }

        private void End(SessionEndReason reason)
        {
            ended = true;
            MarkEnded();
            Protocol.WriteSessionEnded(writer, reason, journey);
            Enqueue(0, DeliveryMethod.ReliableOrdered);
        }

        private void Fail(string reason)
        {
            ended = true;
            MarkEnded();
            Failure = reason;
        }

        private void PublishPose(WorldView view, DeliveryMethod method)
        {
            Protocol.WritePose(writer, view);
            Enqueue(0, method);
        }

        private void PublishUnits(WorldView view, DeliveryMethod method)
        {
            for (int part = 0; part < Protocol.ChunkCount(view.Units.Count); part++)
            {
                Protocol.WriteUnits(writer, view, network.Rules.MapSize, part, fog.Revision);
                Enqueue(0, method);
            }
        }

        /// <summary>시야 변화와 신뢰 관측 결과를 서버와 같은 순서·채널로 보낸다.</summary>
        private void PublishReliable(WorldView view)
        {
            fog.Prepare(view);
            for (int part = 0; part < fog.ForgetChunkCount; part++)
            { fog.WriteForget(writer, part); Enqueue(1, DeliveryMethod.ReliableOrdered); }
            for (int part = 0; part < fog.ChunkCount; part++)
            { fog.WriteChunk(writer, part); Enqueue(1, DeliveryMethod.ReliableOrdered); }
            fog.Commit();
            gameplay.Prepare(view, fog.Revision, GameplayCodec.MaxBytes);
            for (int part = 0; part < gameplay.ChunkCount; part++)
            { gameplay.WriteChunk(writer, part); Enqueue(2, DeliveryMethod.ReliableOrdered); }
            gameplay.Commit();
        }

        // ---- 개발자 치트 (싱글플레이 전용, 패킷 경로 없음) ----

        internal bool TryCheatAddCores(int amount)
        {
            if (tutorialMode || !Started || ended || !network.World.TryCheatAddCores(owner, amount)) return false;
            RequestImmediatePublish();
            return true;
        }

        internal bool TryCheatSpawnAllElements(out int spawnedCount)
        {
            spawnedCount = 0;
            if (tutorialMode || !Started || ended || !network.World.TryCheatSpawnAllElementsToSquad1(owner, out spawnedCount)) return false;
            RequestImmediatePublish();
            return true;
        }

        // ---- 튜토리얼 (패킷 경로 없음) ----

        /// <summary>카메라·선택처럼 서버가 볼 수 없는 조작을 기록한다. 튜토리얼이 아니면 false다.</summary>
        internal bool ReportTutorial(TutorialObjective objective)
            => tutorial != null && !ended && tutorial.Report(objective);

        /// <summary>현재 튜토리얼 단계를 건너뛴다. 단계 시작 때 놓는 대상이 바로 보이게 즉시 한 틱을 전송한다.</summary>
        internal bool SkipTutorialStage()
        {
            if (tutorial == null || ended || !tutorial.Skip()) return false;
            RequestImmediatePublish();
            return true;
        }

        /// <summary>같은 틱의 재전송은 클라이언트가 버리므로, 다음 Update가 바로 한 틱을 진행해 변경을 전송하게 한다.</summary>
        private void RequestImmediatePublish()
        {
            forcePublish = true;
            accumulator = Math.Max(accumulator, rules.DeltaTime);
        }

        private void MarkEnded()
        {
            if (startedAt >= 0 && endedAt < 0) endedAt = clock.Elapsed.TotalSeconds;
        }

        public void Dispose()
        {
            outbox.Clear();
            ended = true;
            MarkEnded();
            network = null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Diagnostics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using LiteNetLib;
using LiteNetLib.Utils;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("ElementalLegion.Tests")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("ElementalLegion.Server")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("ElementalLegion.Bots")]

namespace ElementalLegion.Shared.Net
{
    public enum ConnectionState { Disconnected, Connecting, Connected, Lobby }

    /// <summary>UDP와 온라인 WSS 연결에서 게임 패킷과 복제 상태를 함께 처리한다.</summary>
    public sealed class ClientConnection : IDisposable
    {
        private const double WelcomeTimeoutSeconds = 10;
        private readonly GameRules rules;
        private readonly NetworkSettings settings;
        private readonly NetManager manager;
        private readonly NetDataWriter writer = new NetDataWriter();
        private UnitSnapshotAssembler units, migrationUnits;
        private NetPeer peer;
        private WebSocketClientTransport webSocket;
        private LocalSingleplayerSession local;
        private bool pumpingLocal;
        private readonly NetDataReader localReader = new NetDataReader();
        private bool supportsChatReports;
        private readonly List<LobbyChatMessage> lobbyChat = new List<LobbyChatMessage>(M5Protocol.LobbyChatHistoryLimit);
        private LobbyChatMessage[] lobbyChatReplay;
        private int lobbyChatReplayCount;
        private long? lastLobbyChatSentAt;
        private readonly NetDataReader packetReader = new NetDataReader();
        private readonly Queue<(byte[] Data, byte Channel, DeliveryMethod Method)> deferred = new Queue<(byte[], byte, DeliveryMethod)>();
        private int deferredBytes;
        private double deferredSince;
        private long latestPose = -1;
        private VisibilityFrameBuffer visibilityFrames;
        private readonly int[] forgotten = new int[Protocol.MaxUnits];
        private readonly ObservedEntityId[] entitiesForgotten = new ObservedEntityId[FogProtocol.ForgetPerChunk];
        private readonly Dictionary<ObservedEntityId, long> migrationForgotten = new Dictionary<ObservedEntityId, long>();
        private const int MaxMigrationForgotten = Protocol.MaxUnits + GameplayCodec.MaxBuildings + GameplayCodec.MaxObjects * 2 + GameplayCodec.MaxCandidates;
        private readonly Stopwatch clock = new Stopwatch();
        public GameRules WorldRules { get; private set; }
        private GameplayReplica gameplay, displayedGameplay;
        private FogStateReplica fog, displayedFog;
        private LegionPose? stagedPose;
        private readonly LegionPose[] poseBuffer = new LegionPose[4];
        private readonly LegionPose[] stagedPoses = new LegionPose[4];
        private int stagedPoseCount;
        private bool stagingMigration, stagedUnits, stagedGameplay, hostingCapable;
        private long nextPingAt, pongAt;
        private int roundTripMs = -1;
        private bool? advertisedHosting;
        private ulong advertisedGeneration;
        private double lastPoseAt, terminalLeaveUntil;
        private int migrationBackupAgeMs = -1;
        private long openingReadySentAt;
        private double openingClockOffset;
        private bool openingClockSampled;
        public GameplayReplica Gameplay => displayedGameplay ?? gameplay;
        public FogStateReplica Fog => displayedFog ?? fog;
        public ulong HostGeneration { get; private set; }
        public MigrationPhase MigrationStatus { get; private set; }
        public bool IsHostServer { get; private set; }
        /// <summary>패배한 방장은 중계의 인계 완료 응답을 받을 때까지 서버와 연결을 유지한다.</summary>
        public bool AwaitingHostLeave { get; private set; }
        public bool IsMigrating => AwaitingHostLeave || MigrationStatus == MigrationPhase.Recovering || MigrationStatus == MigrationPhase.Resyncing || MigrationStatus == MigrationPhase.Failed;
        public double LastPoseAgeSeconds => State == ConnectionState.Connected ? clock.Elapsed.TotalSeconds - lastPoseAt : 0;
        public bool HostingCapable
        {
            get => hostingCapable;
            set { hostingCapable = value; AdvertiseHosting(); }
        }
        public event Action<HostStandbyOffer> HostStandbyRequested;
        public event Action<HostMigrationNotice> MigrationChanged;
        public ConnectionState State { get; private set; }
        public int PlayerId { get; private set; } = -1;
        public JoinFailure JoinFailure { get; private set; }
        public bool Defeated { get; private set; }
        public bool Victorious { get; private set; }
        public JourneyResultView FinalJourney { get; private set; }
        public LobbyState? Lobby { get; private set; }
        public IReadOnlyList<LobbyChatMessage> LobbyChatHistory { get; }
        public MatchOpeningState Opening { get; private set; }
        public double OpeningElapsedSeconds => Opening.Phase == MatchOpeningPhase.Scheduled
            ? Math.Clamp(MatchOpeningProtocol.NowMilliseconds + openingClockOffset - Opening.StartMilliseconds,
                0, MatchOpeningProtocol.DurationMilliseconds) / 1000d
            : 0;
        public bool OpeningBlocksPlay => Opening.IsHolding &&
            (Opening.Phase != MatchOpeningPhase.Scheduled || OpeningElapsedSeconds < MatchOpeningProtocol.DurationMilliseconds / 1000d);
        public byte MapLayoutVersion { get; private set; }
        public LobbyError? LastLobbyError { get; private set; }
        public byte[] IssuedAccountKey { get; private set; }
        public bool Resumed { get; private set; }
        public bool IsOnline => webSocket != null;
        /// <summary>소켓 없이 프로세스 안의 로컬 세션에 연결된 경우에만 true다. UDP·WSS 연결에서는 항상 false다.</summary>
        public bool IsSingleplayer => local != null;
        internal LocalSingleplayerSession LocalSession => local;
        public bool CanReportChat => IsOnline && supportsChatReports;
        public bool DeferGameplay { get; set; }
        /// <summary>서버 왕복 지연을 재는 간격(초)이다. 0 이하면 측정하지 않는다.</summary>
        public double PingIntervalSeconds { get; set; }
        /// <summary>마지막 서버 왕복 지연(ms)이다. 싱글플레이·미측정·응답이 끊긴 상태에서는 -1이다.</summary>
        public int RoundTripMs => State == ConnectionState.Connected && !IsMigrating &&
            clock.ElapsedMilliseconds - pongAt <= Math.Max(3000, PingIntervalSeconds * 3000) ? roundTripMs : -1;
        public long SentPayloadBytes { get; private set; }
        public long ReceivedPayloadBytes { get; private set; }
        public string Error { get; private set; } = string.Empty;
        public CommandAdmission LastCommandFailure { get; private set; } = CommandAdmission.Accepted;
        public event Action<LegionPose> PoseReceived;
        public event Action<UnitSnapshotAssembler> UnitsReceived;
        public event Action<FogStateReplica> FogChanged;
        public event Action<GameplayFrame> GameplayReceived;
        public event Action<ulong, CommandAdmission> CommandResponse;
        public event Action<ChatMessage> ChatReceived;
        public event Action LobbyChatChanged;
        public event Action<GameRules> WorldConfigured;
        public event Action<long, ObservedEntityId[], int> EntitiesForgotten;
        /// <summary>버퍼는 재사용되므로 구독자는 콜백 안에서 ID를 소비한다.</summary>
        public event Action<long, int[], int> UnitsForgotten;

        public ClientConnection(GameRules rules, NetworkSettings settings)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            LobbyChatHistory = lobbyChat.AsReadOnly();
            ConfigureWorld(rules);
            var listener = new EventBasedNetListener();
            manager = new NetManager(listener) { AutoRecycle = true, ChannelsCount = M5Protocol.ChatChannel + 1 };
            listener.PeerDisconnectedEvent += (source, info) =>
            {
                if (source != peer) return;
                if(info.Reason==DisconnectReason.RemoteConnectionClose&&State==ConnectionState.Connected&&info.AdditionalData!=null&&
                    Protocol.TryReadSessionEndData(info.AdditionalData,PlayerId,out var reason,out var journey))
                {
                    FinalJourney=journey;Defeated=reason==SessionEndReason.BaseDestroyed;Victorious=reason==SessionEndReason.Victory;
                }
                else if (info.AdditionalData != null && info.AdditionalData.AvailableBytes == 1)
                {
                    byte code = info.AdditionalData.GetByte();
                    if (info.Reason == DisconnectReason.ConnectionRejected && code <= (byte)JoinFailure.StorageUnavailable)
                        JoinFailure = (JoinFailure)code;
                }
                else if (info.AdditionalData != null && info.AdditionalData.AvailableBytes == 2 &&
                    info.AdditionalData.GetByte() == (byte)PacketKind.JoinError)
                {
                    byte code = info.AdditionalData.GetByte();
                    if (code <= (byte)JoinFailure.StorageUnavailable) JoinFailure = (JoinFailure)code;
                }
                ResetSession(info.Reason.ToString());
            };
            listener.NetworkErrorEvent += (_, error) => { Error = error.ToString(); };
            listener.NetworkReceiveEvent += OnReceive;
        }

        public void Connect(string host, int element, string nickname = PlayerNickname.Default) => Connect(host, settings.Port, element, nickname);

        /// <summary>통합 검증처럼 임시 포트에 연결할 때 사용한다. 게임 실행은 JSON 포트를 사용한다.</summary>
        public void Connect(string host, int port, int element, string nickname = PlayerNickname.Default,
            byte[] resumeKey = null, byte[] hostProof = null, bool requestAccount = false)
        {
            if (port <= 0 || port > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(port));
            if (string.IsNullOrWhiteSpace(host)) throw new ArgumentException("서버 주소가 필요합니다.", nameof(host));
            BeginConnection();
            try
            {
                Protocol.WriteHello(writer, rules.DataHash, element, nickname, resumeKey, hostProof, requestAccount);
                if (!manager.Start()) throw new InvalidOperationException("클라이언트 UDP 소켓을 열지 못했습니다.");
                peer = manager.Connect(host, port, writer) ?? throw new InvalidOperationException("UDP 연결을 시작하지 못했습니다.");
            }
            catch { Disconnect(); throw; }
        }

        public void ConnectOnline(Uri endpoint, byte[] ticket, bool supportsReports = true)
        {
            if (endpoint == null || !endpoint.IsAbsoluteUri || endpoint.Scheme != "wss" ||
                endpoint.UserInfo.Length > 0 || endpoint.Query.Length > 0 || endpoint.Fragment.Length > 0)
                throw new ArgumentException("보안 WebSocket 주소가 필요합니다.", nameof(endpoint));
            if (ticket == null || ticket.Length != 32) throw new ArgumentException("입장권 형식이 잘못됐습니다.", nameof(ticket));
            BeginConnection();
            webSocket = new WebSocketClientTransport(endpoint, ticket);
            supportsChatReports = supportsReports;
        }

        /// <summary>
        /// 별도 서버 프로세스 없이 인프로세스 싱글플레이를 시작한다.
        /// startImmediately가 false면 대기실(Lobby)로 들어가고, true면 대기실 없이 메인 전장에 바로 들어간다.
        /// allowedElements는 로컬 진행에서 해금한 원소 비트다. 0이면 제한하지 않고, 있으면 시작·대기실 원소를 이 범위로 제한한다.
        /// </summary>
        public void ConnectSingleplayer(int element, string nickname = PlayerNickname.Default, bool startImmediately = false,
            int initialAiCount = 1, bool openingEnabled = true, ulong allowedElements = 0)
        {
            BeginConnection();
            if (!rules.StartingElements.Contains(element) || !ElementAllowed(allowedElements, element))
            { JoinFailure = JoinFailure.InvalidElement; State = ConnectionState.Disconnected; return; }
            if (!PlayerNickname.IsValid(nickname)) { JoinFailure = JoinFailure.InvalidNickname; State = ConnectionState.Disconnected; return; }
            gameplay.AllowOverPopulationCap = true;
            local = new LocalSingleplayerSession(rules, settings, element, nickname, startImmediately ? Math.Max(1, initialAiCount) : initialAiCount, openingEnabled,
                allowedElements: allowedElements);
            if (startImmediately)
            {
                if (!local.StartImmediately()) { JoinFailure = JoinFailure.WorldFull; Disconnect(); return; }
            }
            else local.PublishLobby();
            PumpLocal();
        }

        /// <summary>
        /// 대기실·AI 없이 튜토리얼 전장에 바로 들어간다. 판정과 안전장치는 인프로세스 로컬 세션이 맡고,
        /// 진행 상태·조작 보고·건너뛰기는 아래 메서드로만 주고받는다(패킷 경로 없음).
        /// allowedElements가 있고 고른 원소가 잠겨 있으면 튜토리얼이 막히지 않도록 기본 해금 원소로 대신 진행한다.
        /// </summary>
        public void ConnectTutorial(int element, string nickname = PlayerNickname.Default, ulong allowedElements = 0)
        {
            BeginConnection();
            if (!rules.StartingElements.Contains(element)) { JoinFailure = JoinFailure.InvalidElement; State = ConnectionState.Disconnected; return; }
            if (!ElementAllowed(allowedElements, element)) element = rules.ProgressionDefaultUnlocked[0];
            if (!PlayerNickname.IsValid(nickname)) { JoinFailure = JoinFailure.InvalidNickname; State = ConnectionState.Disconnected; return; }
            gameplay.AllowOverPopulationCap = true;
            local = new LocalSingleplayerSession(rules, settings, element, nickname, 0, openingEnabled: false, tutorialMode: true);
            if (!local.StartImmediately()) { JoinFailure = JoinFailure.WorldFull; Disconnect(); return; }
            PumpLocal();
        }

        /// <summary>
        /// 로컬 대기실에서 새로 해금한 원소를 세션 허용 범위에 더한다. 넓히기만 하며 대기실 단계의 로컬 세션에서만 효과가 있다.
        /// </summary>
        public void UpdateLocalAllowedElements(ulong allowedElements) => local?.AllowElements(allowedElements);

        private static bool ElementAllowed(ulong allowedElements, int element) =>
            allowedElements == 0 || (allowedElements & (1UL << element)) != 0;

        /// <summary>로컬 전장(싱글플레이·튜토리얼)이 시작된 뒤 흐른 시간이다. 로컬 진행 경험치 계산에 쓴다.</summary>
        public TimeSpan LocalPlayed => local?.Played ?? lastLocalPlayed;
        private TimeSpan lastLocalPlayed;
        private bool localPlayedClaimed;

        /// <summary>
        /// 끝난(또는 끝내는) 로컬 전장의 시간을 경험치 지급용으로 꺼낸다. 시작한 로컬 전장마다 한 번만 0보다 큰 값을 돌려주고,
        /// 그 뒤와 대기실만 거친 세션·온라인 연결에서는 0이다. 승리·패배·중도 이탈 어느 경로로 끝나도 중복 지급이 없게 한다.
        /// </summary>
        public TimeSpan ClaimLocalPlayed()
        {
            if (localPlayedClaimed) return TimeSpan.Zero;
            TimeSpan played = LocalPlayed;
            if (played <= TimeSpan.Zero) return TimeSpan.Zero;
            localPlayedClaimed = true;
            return played;
        }

        /// <summary>로컬 세션이 실제로 쓴 주력 원소다. 튜토리얼 대체 원소 확인에 쓴다. 로컬이 아니면 -1이다.</summary>
        public int LocalElement => local?.Element ?? -1;

        /// <summary>튜토리얼 로컬 세션에 연결된 경우에만 true다.</summary>
        public bool IsTutorial => local?.IsTutorial == true;

        /// <summary>튜토리얼 진행 상태다. 튜토리얼이 아니면 IsActive가 false인 기본값이다.</summary>
        public TutorialStatus Tutorial => local?.TutorialStatus ?? default;

        /// <summary>카메라·선택·창 열기처럼 서버가 볼 수 없는 조작을 튜토리얼에 알린다. 다른 연결에서는 아무 일도 하지 않는다.</summary>
        public bool ReportTutorialAction(TutorialObjective objective)
            => IsTutorial && State == ConnectionState.Connected && local.ReportTutorial(objective);

        /// <summary>튜토리얼의 현재 단계를 건너뛴다. 공성 단계와 다른 연결에서는 false다.</summary>
        public bool SkipTutorialStage()
        {
            if (!IsTutorial || State != ConnectionState.Connected || !local.SkipTutorialStage()) return false;
            PumpLocal();
            return true;
        }

        /// <summary>싱글플레이 중에만 원소핵을 더한다. 멀티플레이 연결에서는 항상 false다.</summary>
        public bool TryApplySingleplayerCheatAddCores(int amount = 100)
            => IsSingleplayer && State == ConnectionState.Connected && !IsMigrating && local.TryCheatAddCores(amount);

        /// <summary>싱글플레이 중에만 모든 원소를 1기씩 1분대로 소환한다. 멀티플레이 연결에서는 항상 false다.</summary>
        public bool TryApplySingleplayerCheatSpawnAllElementsSquad1(out int spawnedCount)
        {
            spawnedCount = 0;
            return IsSingleplayer && State == ConnectionState.Connected && !IsMigrating && local.TryCheatSpawnAllElements(out spawnedCount);
        }

        private void PollLocal()
        {
            if (local == null) return;
            if (local.Started)
            {
                if (DeferGameplay || deferred.Count > 0 || State != ConnectionState.Connected) local.SkipTime();
                else local.Update();
            }
            PumpLocal();
        }

        /// <summary>로컬 세션이 만든 패킷을 UDP 수신과 같은 처리 경로로 넘긴다.</summary>
        private void PumpLocal()
        {
            if (pumpingLocal) return;
            pumpingLocal = true;
            try
            {
                LocalSingleplayerSession session = local;
                while (session != null && ReferenceEquals(local, session) && session.TryDequeue(out LocalSingleplayerSession.Packet packet))
                {
                    ReceivedPayloadBytes += packet.Data.Length;
                    localReader.SetSource(packet.Data);
                    ReceivePacket(localReader, packet.Channel, packet.Method);
                }
                if (session != null && ReferenceEquals(local, session) && session.Failure != null)
                { string reason = session.Failure; Disconnect(); Error = reason; }
            }
            finally { pumpingLocal = false; }
        }

        private void BeginConnection()
        {
            Disconnect();
            lastLocalPlayed = TimeSpan.Zero;
            localPlayedClaimed = false;
            gameplay.AllowOverPopulationCap = false;
            JoinFailure = JoinFailure.None;
            Defeated = Victorious = Resumed = false;
            FinalJourney=default;
            if (IssuedAccountKey != null) Array.Clear(IssuedAccountKey, 0, IssuedAccountKey.Length);
            IssuedAccountKey = null;
            State = ConnectionState.Connecting;
            clock.Restart();
        }

        public void Poll()
        {
            if (deferred.Count > 0 && !Opening.IsHolding && clock.Elapsed.TotalSeconds - deferredSince > 2)
            {
                Disconnect(); Error = "전투 씬 전환 중 동기화 대기 시간이 초과됐습니다.";
                return;
            }
            if (!DeferGameplay && State == ConnectionState.Connected)
            {
                for (int i = 0; i < 256 && deferred.Count > 0; i++)
                {
                    var packet = deferred.Dequeue();
                    deferredBytes -= packet.Data.Length;
                    packetReader.SetSource(packet.Data);
                    ReceivePacket(packetReader, packet.Channel, packet.Method, draining: true);
                }
                if (deferred.Count > 0) return;
            }
            if (manager.IsRunning) manager.PollEvents(256);
            PollLocal();
            if (webSocket != null)
            {
                for (int i = 0; i < 256 && webSocket != null && webSocket.TryReceive(out byte[] packet); i++)
                {
                    ReceivedPayloadBytes += packet.Length;
                    if (!OnlineFrame.TryRead(packet, packet.Length, out ulong generation, out byte[] body))
                    { Disconnect(); Error = "인터넷 프레임 형식이 잘못됐습니다."; return; }
                    PacketKind framedKind = (PacketKind)body[0];
                    if (framedKind != PacketKind.HostMigration)
                    {
                        if (State == ConnectionState.Connecting && HostGeneration == 0) HostGeneration = generation;
                        if (generation != HostGeneration) continue;
                    }
                    else
                    {
                        if (generation < HostGeneration || !HostMigrationProtocol.TryReadMigration(new NetDataReader(body), out HostMigrationNotice envelope)) continue;
                        bool nextRecovery = envelope.Phase == MigrationPhase.Recovering && generation != ulong.MaxValue && envelope.Generation == generation + 1;
                        if (envelope.Generation != generation && !nextRecovery) continue;
                    }
                    packet = body;
                    packetReader.SetSource(packet);
                    PacketKind kind = (PacketKind)packet[0];
                    byte channel = kind == PacketKind.ChatMessage ? M5Protocol.ChatChannel : kind == PacketKind.Gameplay ? (byte)2 :
                        kind == PacketKind.FogBaseline || kind == PacketKind.FogDelta || kind == PacketKind.Forget ? (byte)1 : (byte)0;
                    DeliveryMethod method = kind == PacketKind.Pose || kind == PacketKind.Units
                        ? DeliveryMethod.Unreliable : DeliveryMethod.ReliableOrdered;
                    ReceivePacket(packetReader, channel, method);
                }
                if (webSocket?.Failure is string failure)
                { Disconnect(); Error = failure; }
            }
            if (State == ConnectionState.Connecting && clock.Elapsed.TotalSeconds > WelcomeTimeoutSeconds)
            {
                Disconnect();
                Error = "서버 입장 응답을 받지 못했습니다.";
                return;
            }
            SendPingIfDue();
            if (AwaitingHostLeave && clock.Elapsed.TotalSeconds >= terminalLeaveUntil) Disconnect();
            if (!AwaitingHostLeave && gameplay.HasExpired(clock.Elapsed.TotalSeconds))
            { string reason=gameplay.FailureReason; Disconnect(); Error = reason.Length>0?reason:"신뢰 동기화 대기가 2초 또는 1MiB를 초과했습니다."; }
        }

        private void SendPingIfDue()
        {
            if (local != null || PingIntervalSeconds <= 0 || State != ConnectionState.Connected || IsMigrating) return;
            long now = clock.ElapsedMilliseconds;
            if (now < nextPingAt) return;
            nextPingAt = now + (long)(Math.Max(0.25, PingIntervalSeconds) * 1000);
            Protocol.WritePing(writer, now); Send();
        }

        private void ResetPing()
        {
            nextPingAt = pongAt = 0; roundTripMs = -1;
        }

        public void SendTrain(ulong sequence, int element)
            => SendTrain(sequence,element,1,4);
        public void SendTrain(ulong sequence,int element,int count,byte targetSquad,int forge=TrainingForgeChoice.Auto)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteTrain(writer, sequence, element,count,targetSquad,forge); Send();
        }

        public void SendCancelTraining(ulong sequence, ulong orderId)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteCancelTraining(writer, sequence, orderId);
            Send();
        }

        public void SendRally(ulong sequence) => SendRally(sequence, 1, 0);
        public void SendRally(ulong sequence, byte target, int count)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteRally(writer, sequence, target, count); Send();
        }

        public void SendBuild(ulong sequence, BuildingKind kind, int cellX, int cellZ, int towerElement = -1)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteBuild(writer, sequence, kind, cellX, cellZ, towerElement);
            Send();
        }

        public void SendUpgradeBase(ulong sequence)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteUpgradeBase(writer, sequence);
            Send();
        }

        public void SendUpgradeFacility(ulong sequence, int buildingId, FacilityUpgradeBranch branch, byte targetRank)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteUpgradeFacility(writer, sequence, buildingId, branch, targetRank);
            Send();
        }

        public void SendDemolish(ulong sequence, int buildingId)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteDemolish(writer, sequence, buildingId);
            Send();
        }

        public void SendMove(ulong sequence, Vector2 direction) => SendMove(sequence, 1, direction);
        public void SendMove(ulong sequence, byte mask, Vector2 direction)
        {
            if (State != ConnectionState.Connected || AwaitingHostLeave || (MigrationStatus == MigrationPhase.Recovering || MigrationStatus == MigrationPhase.Failed)) return;
            Protocol.WriteMove(writer, sequence, mask, direction);
            Send();
        }

        public void SendMoveTo(ulong sequence, byte mask, Vector2 destination, RouteMode route = RouteMode.Replace)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteMoveTo(writer, sequence, mask, destination, route); Send();
        }

        public void SendTransfer(ulong sequence, byte from, byte to, int count)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteTransfer(writer, sequence, from, to, count); Send();
        }

        public void SendQuickTransfer(ulong sequence, byte from, byte to)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteQuickTransfer(writer, sequence, from, to); Send();
        }

        public void SendEvacuate(ulong sequence)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteEvacuate(writer, sequence);
            Send();
        }

        public void SendCancelEvacuation(ulong sequence)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteCancelEvacuation(writer, sequence);
            Send();
        }

        public void SendFocus(ulong sequence, byte anchor)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteFocus(writer, sequence, anchor); Send();
        }

        public void SendRecall(ulong sequence,byte squad)
        {
            if(State!=ConnectionState.Connected||IsMigrating)return;
            Protocol.WriteRecall(writer,sequence,squad);Send();
        }

        public void SendFormation(ulong sequence, FormationMode mode)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteFormation(writer, sequence, mode); Send();
        }

        public void SendSplit(ulong sequence, byte squad, Vector2 target)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            Protocol.WriteSplit(writer, sequence, squad, target); Send();
        }

        public void SendAcknowledgeJourney(ulong sequence)
        {
            if(State!=ConnectionState.Connected||IsMigrating)return;
            Protocol.WriteAcknowledgeJourney(writer,sequence);Send();
        }

        public void SetLobbyReady(int element, bool ready)
        {
            if (State != ConnectionState.Lobby || IsMigrating) return;
            M5Protocol.WriteLobbyReady(writer, element, ready);
            LastLobbyError = null;
            Send();
        }

        public void SetLobbyColor(int colorId)
        {
            if (State != ConnectionState.Lobby || IsMigrating || !Lobby.HasValue ||
                Lobby.Value.Members[Lobby.Value.SelfIndex].Ready || !PlayerPalette.IsValid(colorId)) return;
            M5Protocol.WriteLobbyColor(writer, colorId);
            LastLobbyError = null;
            Send();
        }

        public void SetLobbyOpening(bool enabled)
        {
            if (State != ConnectionState.Lobby || IsMigrating || Lobby?.SelfIndex != 0 || Opening.IsHolding) return;
            M5Protocol.WriteLobbyOpening(writer, enabled);
            LastLobbyError = null;
            Send();
        }

        public void ConfirmOpeningReady()
        {
            if (State != ConnectionState.Connected || Resumed || IsMigrating || Opening.Phase != MatchOpeningPhase.Preparing ||
                openingReadySentAt != 0) return;
            openingReadySentAt = MatchOpeningProtocol.NowMilliseconds;
            MatchOpeningProtocol.WriteReady(writer, Opening.Id, openingReadySentAt);
            Send();
        }

        public void StartRoom()
        {
            if (State != ConnectionState.Lobby || IsMigrating) return;
            M5Protocol.WriteLobbyStart(writer);
            LastLobbyError = null;
            Send();
        }

        public void SetLobbyAiCount(int count)
        {
            if (State != ConnectionState.Lobby || IsMigrating || count < 0 || count >= rules.MaxPlayers) return;
            M5Protocol.WriteLobbyAiCount(writer, count);
            LastLobbyError = null;
            Send();
        }

        public void SetLobbyAiDifficulty(int aiIndex, AiDifficulty difficulty)
        {
            if (State != ConnectionState.Lobby || IsMigrating || !Lobby.HasValue ||
                aiIndex < 0 || aiIndex >= Lobby.Value.AiCount || difficulty > AiDifficulty.Hard) return;
            M5Protocol.WriteLobbyAiDifficulty(writer, aiIndex, difficulty);
            LastLobbyError = null;
            Send();
        }

        public bool SendLobbyChat(string text)
        {
            if (State != ConnectionState.Lobby || IsMigrating || peer == null && webSocket == null) return false;
            text = text?.Trim();
            long now = clock.ElapsedMilliseconds;
            if (!M5Protocol.IsSafeText(text, settings.ChatMaxLength) ||
                lastLobbyChatSentAt.HasValue && now - lastLobbyChatSentAt.Value < 1000L * settings.ProximityChatCooldown) return false;
            M5Protocol.WriteLobbyChatSend(writer, text);
            Send();
            lastLobbyChatSentAt = now;
            return true;
        }

        private void ReceiveLobbyChat(NetDataReader reader, PacketKind kind)
        {
            if (kind == PacketKind.LobbyChatHistory)
            {
                if (!M5Protocol.TryReadLobbyChatHistory(reader, out int count)) return;
                if (count == 0) ClearLobbyChat();
                else
                {
                    lobbyChatReplay = new LobbyChatMessage[count];
                    lobbyChatReplayCount = 0;
                }
                return;
            }
            if (!M5Protocol.TryReadLobbyChatMessage(reader, settings, out LobbyChatMessage message)) return;
            if (lobbyChatReplay != null)
            {
                lobbyChatReplay[lobbyChatReplayCount++] = message;
                if (lobbyChatReplayCount < lobbyChatReplay.Length) return;
                lobbyChat.Clear();
                lobbyChat.AddRange(lobbyChatReplay);
                lobbyChatReplay = null;
            }
            else
            {
                if (lobbyChat.Count == M5Protocol.LobbyChatHistoryLimit) lobbyChat.RemoveAt(0);
                lobbyChat.Add(message);
            }
            LobbyChatChanged?.Invoke();
        }

        private void ClearLobbyChat()
        {
            lobbyChatReplay = null;
            lobbyChatReplayCount = 0;
            if (lobbyChat.Count == 0) return;
            lobbyChat.Clear();
            LobbyChatChanged?.Invoke();
        }

        public void SendChat(bool global, string text)
        {
            if (State != ConnectionState.Connected || IsMigrating) return;
            M5Protocol.WriteChat(writer, global, text); Send(M5Protocol.ChatChannel);
        }

        public void ReportChat(ulong id, string reason)
        {
            if (State != ConnectionState.Connected || IsMigrating || !CanReportChat) return;
            M5Protocol.WriteChatReport(writer, id, reason); Send();
        }

        private void Send(byte channel = 0)
        {
            if (local != null)
            {
                SentPayloadBytes += writer.Length;
                local.Receive(writer.CopyData());
                PumpLocal();
                return;
            }
            if (webSocket != null)
            {
                byte[] bytes = OnlineFrame.Wrap(HostGeneration, writer.CopyData());
                SentPayloadBytes += bytes.Length;
                webSocket.Send(bytes);
            }
            else { SentPayloadBytes += writer.Length; peer?.Send(writer, channel, DeliveryMethod.ReliableOrdered); }
        }

        public void Disconnect()
        {
            local?.Dispose();
            if (local != null) lastLocalPlayed = local.Played;
            local = null;
            webSocket?.Dispose();
            webSocket = null;
            peer = null;
            if (manager.IsRunning) manager.Stop();
            ResetSession(string.Empty);
        }

        private void ConfigureWorld(GameRules worldRules)
        {
            gameplay?.Dispose();
            displayedGameplay?.Dispose(); displayedGameplay = null; displayedFog = null;
            WorldRules = worldRules;
            units = new UnitSnapshotAssembler(worldRules);
            visibilityFrames = new VisibilityFrameBuffer(worldRules);
            fog = new FogStateReplica(worldRules);
            gameplay = new GameplayReplica(worldRules, local != null);
        }

        private void ResetSession(string error)
        {
            State = ConnectionState.Disconnected;
            PlayerId = -1;
            peer = null;
            Error = error;
            Lobby = null;
            lastLobbyChatSentAt = null;
            ClearLobbyChat();
            Opening = default;
            openingReadySentAt = 0;
            openingClockOffset = 0;
            openingClockSampled = false;
            MapLayoutVersion = 0;
            LastLobbyError = null;
            latestPose = -1;
            HostGeneration = 0; IsHostServer = false; MigrationStatus = MigrationPhase.None;
            advertisedHosting = null; advertisedGeneration = 0;
            migrationBackupAgeMs = -1;
            ResetPing();
            AwaitingHostLeave = false; terminalLeaveUntil = 0;
            stagingMigration = stagedUnits = stagedGameplay = false; stagedPose = null; stagedPoseCount = 0;
            migrationForgotten.Clear();
            displayedGameplay?.Dispose(); displayedGameplay = null; displayedFog = null;
            deferred.Clear();
            deferredBytes = 0;
            units.Reset();
            fog.Reset(); visibilityFrames.Reset(); gameplay.Reset(); clock.Reset();
        }

        private void AdvertiseHosting()
        {
            if (webSocket == null || HostGeneration == 0 ||
                State != ConnectionState.Connected && State != ConnectionState.Lobby) return;
            if (advertisedHosting == hostingCapable && advertisedGeneration == HostGeneration) return;
            HostMigrationProtocol.WriteCapability(writer, hostingCapable); Send();
            advertisedHosting = hostingCapable; advertisedGeneration = HostGeneration;
        }

        public void RequestHostLeave()
        {
            if (webSocket == null || !IsHostServer || State == ConnectionState.Disconnected) return;
            HostMigrationProtocol.WriteLeave(writer); Send();
        }

        private void AcceptMigration(HostMigrationNotice notice)
        {
            if (notice.Generation < HostGeneration) return;
            migrationBackupAgeMs = notice.BackupAgeMs;
            bool commit = notice.Phase == MigrationPhase.None || notice.Phase == MigrationPhase.Resyncing;
            bool changed = notice.Generation > HostGeneration;
            if (commit && changed)
            {
                HostGeneration = notice.Generation;
                ResetPing();
                if (State == ConnectionState.Connected && !AwaitingHostLeave && notice.Reason != "left") BeginMigrationBaseline();
                else if (State == ConnectionState.Lobby)
                {
                    State = ConnectionState.Lobby;
                    lobbyChatReplay = null;
                    lobbyChatReplayCount = 0;
                    MigrationStatus = MigrationPhase.Resyncing;
                }
            }
            IsHostServer = notice.IsHost;
            if (stagingMigration && commit) MigrationStatus = MigrationPhase.Resyncing;
            else if (!(State == ConnectionState.Lobby && changed && commit)) MigrationStatus = notice.Phase;
            MigrationChanged?.Invoke(new HostMigrationNotice(MigrationStatus, notice.Generation, notice.Tick, notice.IsHost, notice.Reason, notice.BackupAgeMs));
            if (notice.Phase == MigrationPhase.Failed) Error = "서버를 복구하지 못했습니다. " + notice.Reason;
            if (AwaitingHostLeave && (notice.Reason == "left" || notice.Phase == MigrationPhase.Failed)) Disconnect();
        }

        private void BeginMigrationBaseline()
        {
            if (displayedGameplay == null) { displayedGameplay = gameplay; displayedFog = fog; }
            else gameplay.Dispose();
            gameplay = new GameplayReplica(WorldRules); gameplay.BindPlayer(PlayerId);
            fog = new FogStateReplica(WorldRules); fog.BindPlayer(PlayerId);
            units = new UnitSnapshotAssembler(WorldRules); migrationUnits = new UnitSnapshotAssembler(WorldRules);
            visibilityFrames = new VisibilityFrameBuffer(WorldRules);
            latestPose = -1; stagedPose = null; stagedPoseCount = 0; stagedUnits = stagedGameplay = false; stagingMigration = true;
            migrationForgotten.Clear();
            deferred.Clear(); deferredBytes = 0;
        }

        private void PublishUnits(UnitSnapshotAssembler snapshot)
        {
            if (stagingMigration)
            {
                migrationUnits.CopyCompletedFrom(snapshot); stagedUnits = true; TryCompleteMigration();
            }
            else UnitsReceived?.Invoke(snapshot);
        }

        private void TryCompleteMigration()
        {
            if (!stagingMigration || !stagedPose.HasValue || !stagedUnits || !stagedGameplay || !fog.Ready ||
                !gameplay.State.SpatialReady || migrationUnits.Revision != fog.Revision) return;
            stagingMigration = false; MigrationStatus = MigrationPhase.None;
            if (Opening.IsHolding)
                Opening = new MatchOpeningState(Opening.Id, MatchOpeningPhase.Finished, MatchOpeningProtocol.NowMilliseconds, 0);
            displayedGameplay?.Dispose(); displayedGameplay = null; displayedFog = null;
            MigrationChanged?.Invoke(new HostMigrationNotice(MigrationPhase.None, HostGeneration, stagedPose.Value.Tick, IsHostServer, "ready", migrationBackupAgeMs));
            // 이전 표시를 초기화한 뒤 제거 기록을 적용해야 롤백된 새 유닛 프레임에서 되살아나지 않는다.
            foreach (var item in migrationForgotten)
            {
                if (item.Key.Kind == ObservedEntityKind.Unit)
                { forgotten[0] = item.Key.Id; UnitsForgotten?.Invoke(item.Value, forgotten, 1); }
                entitiesForgotten[0] = item.Key; EntitiesForgotten?.Invoke(item.Value, entitiesForgotten, 1);
            }
            migrationForgotten.Clear();
            for(int index=0;index<stagedPoseCount;index++)PoseReceived?.Invoke(stagedPoses[index]);
            UnitsReceived?.Invoke(migrationUnits); FogChanged?.Invoke(fog);
            GameplayReceived?.Invoke(gameplay.State); stagedPose = null;
        }

        private void CompleteLobbyMigration()
        {
            MigrationStatus = MigrationPhase.None;
            MigrationChanged?.Invoke(new HostMigrationNotice(MigrationPhase.None, HostGeneration, 0, IsHostServer, "ready", migrationBackupAgeMs));
        }

        public void Dispose()
        {
            Disconnect();
            if (IssuedAccountKey != null) Array.Clear(IssuedAccountKey, 0, IssuedAccountKey.Length);
            IssuedAccountKey = null;
        }

        private void OnReceive(NetPeer source, NetPacketReader reader, byte channel, DeliveryMethod method)
        {
            if (source != peer) return;
            ReceivedPayloadBytes += reader.AvailableBytes;
            ReceivePacket(reader, channel, method);
        }

        private void AcceptOpeningState(MatchOpeningState state)
        {
            if (Opening.Id == 0 && State == ConnectionState.Connected ||
                Opening.Id != 0 && Opening.Id != state.Id || state.Phase < Opening.Phase) return;
            if (Opening.Phase == MatchOpeningPhase.Scheduled && state.Phase == MatchOpeningPhase.Scheduled &&
                Opening.StartMilliseconds != state.StartMilliseconds) return;

            long now = MatchOpeningProtocol.NowMilliseconds;
            if (openingReadySentAt != 0 && state.EchoMilliseconds == openingReadySentAt && now >= openingReadySentAt)
            {
                // 왕복 구간의 중간 시각으로 서버 시계와의 차이를 추정한다.
                openingClockOffset = state.ServerMilliseconds - (openingReadySentAt + (now - openingReadySentAt) * 0.5d);
                openingClockSampled = true;
            }
            else if (!openingClockSampled) openingClockOffset = (double)state.ServerMilliseconds - now;
            if (Opening.IsHolding && !state.IsHolding)
            {
                lastPoseAt = clock.Elapsed.TotalSeconds;
                if (deferred.Count > 0) deferredSince = lastPoseAt;
            }
            Opening = state;
        }

        internal void ReceivePacket(NetDataReader reader, byte channel, DeliveryMethod method, bool draining = false)
        {
            if (reader.AvailableBytes < 1 || reader.AvailableBytes > WebSocketClientTransport.MaxPacketBytes) return;
            PacketKind kind = (PacketKind)reader.PeekByte();
            if (AwaitingHostLeave && kind != PacketKind.HostMigration) return;
            // UDP 채널 순서와 씬 로딩에 관계없이 Welcome의 크기를 먼저 적용한다.
            if (!draining && (DeferGameplay || State != ConnectionState.Connected || deferred.Count > 0) &&
                (channel == 1 || channel == 2 || kind == PacketKind.Pose || kind == PacketKind.Units || kind == PacketKind.ChatMessage))
            {
                if (deferred.Count == 0) deferredSince = clock.Elapsed.TotalSeconds;
                deferredBytes += reader.AvailableBytes;
                if (deferredBytes > WebSocketClientTransport.MaxPendingBytes || deferred.Count >= 4096)
                { Disconnect(); Error = "전투 씬 전환 중 동기화 대기 한도를 초과했습니다."; return; }
                deferred.Enqueue((reader.GetRemainingBytes(), channel, method));
                return;
            }
            if (channel == 2)
            {
                if (method == DeliveryMethod.ReliableOrdered && kind == PacketKind.Gameplay)
                { gameplay.TryAccept(reader, clock.Elapsed.TotalSeconds); DrainGameplay(); }
                return;
            }
            if (channel == 1)
            {
                if (method != DeliveryMethod.ReliableOrdered) return;
                if (kind == PacketKind.FogBaseline || kind == PacketKind.FogDelta)
                {
                    if (fog.TryAccept(reader))
                    {
                        if (!stagingMigration) FogChanged?.Invoke(fog);
                        if (State == ConnectionState.Connected && visibilityFrames.Release(fog, out var ready)) PublishUnits(ready);
                        DrainGameplay();
                    }
                }
                else if (kind == PacketKind.Forget && FogProtocol.TryReadEntityForget(reader, entitiesForgotten, out long tick, out _, out int owner, out int count) && (PlayerId<0||owner==PlayerId) && gameplay.BindPlayer(owner))
                {
                    int unitCount = 0;
                    for (int index = 0; index < count; index++)
                    {
                        ObservedEntityId entity = entitiesForgotten[index]; gameplay.Forget(entity, tick);
                        if (stagingMigration)
                        {
                            if (!migrationForgotten.TryGetValue(entity, out long previous) || tick > previous)
                            {
                                if (migrationForgotten.Count >= MaxMigrationForgotten && !migrationForgotten.ContainsKey(entity))
                                { Disconnect(); Error = "승계 중 관측 제거 대기 한도를 초과했습니다."; return; }
                                migrationForgotten[entity] = tick;
                            }
                        }
                        if (entity.Kind == ObservedEntityKind.Unit) forgotten[unitCount++] = entity.Id;
                    }
                    if (!stagingMigration)
                    {
                        if (unitCount > 0) UnitsForgotten?.Invoke(tick, forgotten, unitCount);
                        EntitiesForgotten?.Invoke(tick, entitiesForgotten, count);
                    }
                }
                return;
            }
            if (channel == M5Protocol.ChatChannel)
            {
                if (kind == PacketKind.ChatMessage && method == DeliveryMethod.ReliableOrdered && State == ConnectionState.Connected &&
                    M5Protocol.TryReadChatMessage(reader, settings, out ChatMessage chat)) ChatReceived?.Invoke(chat);
                return;
            }
            if (channel != 0) return;
            if (kind == PacketKind.LobbyChatHistory || kind == PacketKind.LobbyChatMessage)
            {
                if (State == ConnectionState.Lobby && method == DeliveryMethod.ReliableOrdered) ReceiveLobbyChat(reader, kind);
                return;
            }
            if (kind == PacketKind.OpeningState)
            {
                if (State != ConnectionState.Disconnected && method == DeliveryMethod.ReliableOrdered &&
                    MatchOpeningProtocol.TryReadState(reader, out var opening)) AcceptOpeningState(opening);
                return;
            }
            if (kind == PacketKind.HostStandbyOffer && HostMigrationProtocol.TryReadStandby(reader, out HostStandbyOffer offer))
            { if (hostingCapable && offer.Generation > HostGeneration) HostStandbyRequested?.Invoke(offer); return; }
            if (kind == PacketKind.HostMigration && HostMigrationProtocol.TryReadMigration(reader, out HostMigrationNotice notice))
            { AcceptMigration(notice); return; }
            if (kind == PacketKind.Welcome && method == DeliveryMethod.ReliableOrdered && (State != ConnectionState.Connected || stagingMigration) &&
                Protocol.TryReadWelcome(reader, out int player, out bool resumed, out byte[] accountKey, out int roomPlayers, out float mapSize,
                    out byte mapLayoutVersion))
            {
                if (roomPlayers > rules.MaxPlayers || mapSize > rules.MapSize) return;
                bool changed = roomPlayers != WorldRules.RoomPlayers || mapSize != WorldRules.MapSize || mapLayoutVersion != MapLayoutVersion;
                if (stagingMigration && changed) { Disconnect(); Error = "승계 중 전장 배치가 변경됐습니다."; return; }
                if (changed) ConfigureWorld(rules.ForRoom(roomPlayers, mapSize));
                MapLayoutVersion = mapLayoutVersion;
                if (player <= 0 || !fog.BindPlayer(player) || !gameplay.BindPlayer(player)) return;
                if (stagingMigration && PlayerId != player) { Disconnect(); Error = "승계 중 플레이어 ID가 변경됐습니다."; return; }
                PlayerId = player;
                Resumed = resumed;
                IssuedAccountKey = accountKey;
                Lobby = null;
                State = ConnectionState.Connected;
                ClearLobbyChat();
                lastPoseAt = clock.Elapsed.TotalSeconds;
                if (MigrationStatus == MigrationPhase.Resyncing && !stagingMigration) CompleteLobbyMigration();
                AdvertiseHosting();
                if (changed) WorldConfigured?.Invoke(WorldRules);
                DrainGameplay();
            }
            else if (kind == PacketKind.LobbyState && method == DeliveryMethod.ReliableOrdered && State != ConnectionState.Connected &&
                M5Protocol.TryReadLobbyState(reader, rules, out LobbyState lobby))
            {
                Lobby = lobby; State = ConnectionState.Lobby; AdvertiseHosting();
                if (MigrationStatus == MigrationPhase.Resyncing) CompleteLobbyMigration();
            }
            else if (kind == PacketKind.LobbyError && method == DeliveryMethod.ReliableOrdered &&
                M5Protocol.TryReadLobbyError(reader, out LobbyError lobbyError)) LastLobbyError = lobbyError;
            else if (kind == PacketKind.JoinError && method == DeliveryMethod.ReliableOrdered &&
                State == ConnectionState.Connecting && reader.AvailableBytes == 2)
            {
                reader.GetByte();
                byte failure = reader.GetByte();
                if (failure == 0 || failure > (byte)JoinFailure.StorageUnavailable) return;
                JoinFailure = (JoinFailure)failure;
                Disconnect();
            }
            else if (kind == PacketKind.SessionEnded && method == DeliveryMethod.ReliableOrdered && State == ConnectionState.Connected &&
                Protocol.TryReadSessionEnded(reader,PlayerId,out var reason,out var journey))
            {
                FinalJourney=journey;
                Defeated = reason == SessionEndReason.BaseDestroyed;
                Victorious = reason == SessionEndReason.Victory;
                if (Defeated && IsHostServer)
                {
                    // 패배는 개인 세션 종료다. 방장 프로세스는 남은 참가자에게 최종 상태를 넘긴 뒤 정리한다.
                    AwaitingHostLeave = true;
                    terminalLeaveUntil = clock.Elapsed.TotalSeconds + settings.MigrationDeadlineSeconds;
                    deferred.Clear(); deferredBytes = 0;
                    RequestHostLeave();
                }
                else if (Defeated || Victorious) Disconnect();
            }
            else if (State == ConnectionState.Connected && kind == PacketKind.Pose && IsPoseOrUnitDelivery(method) &&
                Protocol.TryReadPoses(reader, WorldRules, poseBuffer, out int poseCount))
            {
                if (poseBuffer[0].PlayerId != PlayerId || poseBuffer[0].Tick <= latestPose) return;
                latestPose = poseBuffer[0].Tick; lastPoseAt = clock.Elapsed.TotalSeconds;
                if (stagingMigration)
                {
                    Array.Copy(poseBuffer,stagedPoses,poseCount);stagedPoseCount=poseCount;
                    stagedPose=poseBuffer[0];TryCompleteMigration();
                }
                else for(int index=0;index<poseCount;index++)PoseReceived?.Invoke(poseBuffer[index]);
            }
            else if (State == ConnectionState.Connected && kind == PacketKind.Units && IsPoseOrUnitDelivery(method))
            {
                if (units.TryAccept(reader) && units.PlayerId == PlayerId && visibilityFrames.Accept(units, fog, out var visible)) PublishUnits(visible);
            }
            else if (kind == PacketKind.Rejected && method == DeliveryMethod.ReliableOrdered && reader.AvailableBytes == 10)
            {
                reader.GetByte(); ulong sequence = reader.GetULong(); byte code = reader.GetByte();
                if (code <= (byte)CommandAdmission.QueueFull) { LastCommandFailure = (CommandAdmission)code; CommandResponse?.Invoke(sequence, LastCommandFailure); }
            }
            else if (kind == PacketKind.Pong && method == DeliveryMethod.ReliableOrdered && State == ConnectionState.Connected &&
                Protocol.TryReadPong(reader, out long sentAt))
            {
                long now = clock.ElapsedMilliseconds;
                if (sentAt < 0 || sentAt > now) return;
                pongAt = now;
                roundTripMs = (int)Math.Min(now - sentAt, int.MaxValue);
            }
            else if (kind == PacketKind.Accepted && method == DeliveryMethod.ReliableOrdered && reader.AvailableBytes == 9)
            { reader.GetByte(); ulong sequence = reader.GetULong(); LastCommandFailure = CommandAdmission.Accepted; CommandResponse?.Invoke(sequence, LastCommandFailure); }
        }

        private bool IsPoseOrUnitDelivery(DeliveryMethod method)
            => method == DeliveryMethod.Unreliable || (Opening.Id != 0 || Resumed) && method == DeliveryMethod.ReliableOrdered;

        private void DrainGameplay()
        {
            if (State != ConnectionState.Connected) return;
            while (gameplay.TryPublish(fog, out GameplayFrame frame))
            {
                if (stagingMigration) { stagedGameplay = true; TryCompleteMigration(); }
                else GameplayReceived?.Invoke(frame);
            }
        }
    }
}

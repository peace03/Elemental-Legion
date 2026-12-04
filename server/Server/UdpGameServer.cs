using System.Diagnostics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using LiteNetLib;
using LiteNetLib.Utils;

namespace ElementalLegion.Server;

/// <summary>소켓 콜백과 월드를 한 실행 스레드에서 갱신하고 관측 가능한 상태만 전송한다.</summary>
public sealed partial class UdpGameServer : IDisposable
{
    internal NetworkLoadTrace? LoadTrace { get; init; }
    private readonly GameRules rules;
    private readonly NetworkSettings settings;
    private readonly bool mainMapEnabled;
    private readonly NetManager manager;
    private readonly NetDataWriter writer = new();
    private sealed class Session
    {
        public readonly int Owner;
        public readonly NetPeer Peer;
        public readonly FogReplicationState Fog;
        public readonly NetworkTrafficCounter Traffic;
        public readonly GameplayReplicationState Gameplay;
        public readonly WorldView LastView;
        public readonly ReliableSendWindow Window = new();
        public bool SentGameplay;
        public bool Resumed;
        public long NextOpeningEcho;
        public long? LastPongAt;
        public byte[]? AccountKey;
        public bool TrafficReported, GameplayReported;
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        public Session(int owner, NetPeer peer, GameRules rules, WorldView view)
        { Owner = owner; Peer = peer; Fog = new FogReplicationState(rules); Gameplay = new GameplayReplicationState(rules); Traffic = new NetworkTrafficCounter(owner); LastView = view; }
    }
    private readonly Dictionary<int, Session> sessions = new();
    private readonly Dictionary<int, NetworkTrafficReport> finished = new();
    private readonly Queue<int> finishedOrder = new();
    private readonly Queue<NetworkTrafficReport> reports = new();
    private readonly Dictionary<int, GameplayReport> finishedGameplay = new();
    private readonly Queue<GameplayReport> gameplayReports = new();
    public NetworkWorld Simulation { get; private set; }
    public int Port => manager.LocalPort;
    public long SentPayloadBytes { get; private set; }
    public string LastSocketError { get; private set; } = string.Empty;

    public UdpGameServer(GameRules rules, NetworkSettings settings, string scenario = "normal",
        NetworkWorld? restored = null, IAccountStore? accounts = null, Dictionary<string, int>? owners = null,
        bool mainMap = false)
    {
        this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
        mainMapEnabled = mainMap && scenario == "normal";
        Simulation = restored ?? new NetworkWorld(rules, settings, scenario, waitingRoom: false, mainMap: mainMapEnabled);
        accountStore = accounts;
        accountOwners = owners ?? new Dictionary<string, int>();
        chat = new ChatRouter(settings);
        var listener = new EventBasedNetListener();
        manager = new NetManager(listener) { AutoRecycle = true, ChannelsCount = 4, EnableStatistics = true };
        listener.DeliveryEvent += (peer, tag) => { if (TrySession(peer, out Session? session)) session.Window.Delivered(tag); };
        listener.ConnectionRequestEvent += request =>
        {
            int helloBytes = request.Data.AvailableBytes;
            JoinFailure failure = Protocol.ReadHello(request.Data, rules, out int element, out string nickname,
                out byte[]? resumeKey, out byte[]? hostProof, out bool requestAccount);
            if (failure == JoinFailure.None && accounts != null && (requestAccount || resumeKey != null))
            {
                QueueAdmission(request, element, nickname, resumeKey, hostProof, helloBytes);
                return;
            }
            int player = -1;
            if (failure == JoinFailure.None) failure = Simulation.TryJoin(element, out player, nickname);
            if (failure != JoinFailure.None)
            {
                writer.Reset(); writer.Put((byte)failure); request.Reject(writer); return;
            }
            NetPeer peer = request.Accept();
            var session = new Session(player, peer, Simulation.Rules, Simulation.World.GetView(player));
            session.Traffic.RecordReceived(helloBytes, session.Clock.Elapsed.TotalSeconds);
            sessions.Add(peer.Id, session);
        };
        listener.PeerConnectedEvent += peer =>
        {
            if (!TrySession(peer, out Session? session)) return;
            Welcome(session);
        };
        listener.PeerDisconnectedEvent += (peer, _) =>
        {
            if (pending.TryGetValue(peer.Id, out var entry) && ReferenceEquals(entry.Peer, peer))
            {
                pending.Remove(peer.Id);
                DiscardAdmission(entry);
            }
            if (TrySession(peer, out Session? session)) { sessions.Remove(peer.Id); Finish(session); }
        };
        listener.NetworkErrorEvent += (_, error) => LastSocketError = error.ToString();
        listener.NetworkReceiveEvent += (peer, reader, channel, method) =>
        {
            if (!TrySession(peer, out Session? session)) return;
            session.Traffic.RecordReceived(reader.AvailableBytes, session.Clock.Elapsed.TotalSeconds);
            if (channel == M5Protocol.ChatChannel && method == DeliveryMethod.ReliableOrdered)
            {
                if (M5Protocol.TryReadChat(reader, settings, out var request))
                    chat.Send(Simulation, session.Owner, request, DeliverChat);
                return;
            }
            ulong sequence = 0;
            CommandAdmission admission = CommandAdmission.InvalidInput;
            try
            {
                if (channel == 0 && method == DeliveryMethod.ReliableOrdered && reader.AvailableBytes > 0)
                {
                    PacketKind kind = (PacketKind)reader.PeekByte();
                    if (kind is PacketKind.LobbyChatSend or PacketKind.LobbyOpening or PacketKind.OpeningReady) return;
                    if (kind == PacketKind.Ping)
                    {
                        if (Protocol.TryReadPing(reader, out long stamp) &&
                            AllowPing(ref session.LastPongAt, session.Clock.ElapsedMilliseconds))
                        { Protocol.WritePong(writer, stamp); Send(session, DeliveryMethod.ReliableOrdered); }
                        return;
                    }
                }
                if (channel == 0 && method == DeliveryMethod.ReliableOrdered && Protocol.TryReadCommand(reader, Simulation.Rules, out SimCommand command))
                { sequence = command.Sequence; admission = Simulation.Command(session.Owner, command); }
                writer.Reset();
                if (admission == CommandAdmission.Accepted) { writer.Put((byte)PacketKind.Accepted); writer.Put(sequence); }
                else { writer.Put((byte)PacketKind.Rejected); writer.Put(sequence); writer.Put((byte)admission); }
                Send(session, DeliveryMethod.ReliableOrdered);
            }
            catch (ReplicationOverflowException) { manager.DisconnectPeerForce(peer); }
        };
    }

    // 정상 클라이언트의 핑 주기는 최소 250ms(기본 1초)라 100ms면 지연 흔들림에도 여유가 있다.
    private const long MinPongIntervalMs = 100;

    /// <summary>연결별 Pong 빈도를 제한한다. 직접 접속과 중계 방이 함께 쓰며, 초과 핑은 조용히 버린다.</summary>
    internal static bool AllowPing(ref long? lastPongAt, long nowMs)
    {
        if (nowMs - lastPongAt < MinPongIntervalMs) return false;
        lastPongAt = nowMs;
        return true;
    }

    public void Start(int? port = null)
    {
        if (!manager.Start(port ?? settings.Port)) throw new IOException("서버 UDP 포트를 열지 못했습니다.");
    }

    public void Poll()
    {
        manager.PollEvents(Math.Max(1, rules.MaxPlayers * rules.CommandRateLimit));
        ProcessAdmissions();
    }

    public void Step()
    {
        Simulation.Step();
        long tick = Simulation.World.Metrics.Tick;
        for (int peerIndex = manager.ConnectedPeerList.Count - 1; peerIndex >= 0; peerIndex--)
        {
            NetPeer peer = manager.ConnectedPeerList[peerIndex];
            if (!TrySession(peer, out Session? session)) continue;
            if (!Simulation.World.TryGetView(session.Owner, out WorldView view))
            {
                EndSession(session, SessionEndReason.BaseDestroyed);
                continue;
            }
            if (Simulation.HasWinner)
            {
                EndSession(session, SessionEndReason.Victory);
                continue;
            }
            if (session.Window.HasExpired(session.Clock.Elapsed.TotalSeconds)) { manager.DisconnectPeerForce(peer); continue; }
            try
            {
            session.Gameplay.Capture(view);
            if (tick % settings.LegionEveryTicks == 0)
            { Protocol.WritePose(writer, view); Send(session, DeliveryMethod.Unreliable); }
            if (tick % settings.UnitsEveryTicks == 0)
            {
                SendFog(session, view);
                SendGameplay(session, view);
                for (int part = 0; part < Protocol.ChunkCount(view.Units.Count); part++)
                { Protocol.WriteUnits(writer, view, Simulation.Rules.MapSize, part, session.Fog.Revision); Send(session, DeliveryMethod.Unreliable); }
            }
            SampleTransport(session);
            }
            catch (ReplicationOverflowException) { manager.DisconnectPeerForce(peer); }
        }
    }

    public NetworkTrafficReport GetTraffic(int playerId)
    {
        foreach (Session session in sessions.Values)
            if (session.Owner == playerId) { SampleTransport(session); return session.Traffic.Snapshot(session.Clock.Elapsed.TotalSeconds); }
        if (finished.TryGetValue(playerId, out NetworkTrafficReport? report)) return report;
        throw new ArgumentOutOfRangeException(nameof(playerId));
    }

    public void WriteNetworkReport(TextWriter output)
    {
        DrainReports(output);
        foreach (Session session in sessions.Values)
        {
            if (session.TrafficReported) continue;
            GetTraffic(session.Owner).Write(output);
            session.TrafficReported = true;
        }
    }

    public GameplayReport GetGameplayReport(int playerId)
    {
        foreach (Session session in sessions.Values)
            if (session.Owner == playerId) return new GameplayReport(session.LastView, rules.TargetConvertedShare);
        if (finishedGameplay.TryGetValue(playerId, out GameplayReport? report)) return report;
        throw new ArgumentOutOfRangeException(nameof(playerId));
    }

    public void WriteGameplayReport(TextWriter output)
    {
        DrainGameplayReports(output);
        foreach (Session session in sessions.Values)
        {
            if (session.GameplayReported) continue;
            GetGameplayReport(session.Owner).Write(output);
            session.GameplayReported = true;
        }
    }

    public void Run(CancellationToken cancellation, TextWriter? reportOutput = null, TextWriter? gameplayOutput = null,
        Action? afterStep = null)
    {
        var clock = Stopwatch.StartNew(); double deadline = clock.Elapsed.TotalSeconds;
        while (!cancellation.IsCancellationRequested)
        {
            Poll();
            // 출력은 틱 및 소켓 콜백 밖에서만 수행한다.
            if (reportOutput != null) DrainReports(reportOutput);
            if (gameplayOutput != null) DrainGameplayReports(gameplayOutput);
            double now = clock.Elapsed.TotalSeconds;
            if (now < deadline) { cancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(Math.Min(deadline - now, rules.DeltaTime))); continue; }
            long previousTick = Simulation.World.Metrics.Tick;
            long started = LoadTrace == null ? 0 : Stopwatch.GetTimestamp();
            Step();
            if (Simulation.World.Metrics.Tick != previousTick) LoadTrace?.Record(Simulation, started);
            afterStep?.Invoke(); deadline += rules.DeltaTime;
            // 장시간 일시 중단 뒤 월드 시간을 건너뛰지 않고 대기 기준만 다시 맞춘다.
            if (clock.Elapsed.TotalSeconds - deadline > rules.DeltaTime * rules.TickRate) deadline = clock.Elapsed.TotalSeconds;
        }
    }

    public void Dispose()
    {
        manager.Stop();
        foreach (var admission in pending.Values) DiscardAdmission(admission);
        foreach (Session session in sessions.Values) Finish(session);
        sessions.Clear();
    }

    private void SendFog(Session session, WorldView view)
    {
        session.Fog.Prepare(view);
        // 표시 해제는 큰 변경분보다 먼저 도착해 즉시 표현을 제거한다.
        for (int part = 0; part < session.Fog.ForgetChunkCount; part++)
        { session.Fog.WriteForget(writer, part); Send(session, DeliveryMethod.ReliableOrdered, 1); }
        for (int part = 0; part < session.Fog.ChunkCount; part++)
        { session.Fog.WriteChunk(writer, part); Send(session, DeliveryMethod.ReliableOrdered, 1); }
        session.Fog.Commit();
    }

    private void SendGameplay(Session session, WorldView view)
    {
        session.Gameplay.Prepare(view, session.Fog.Revision, GameplayCodec.MaxBytes - session.Window.PendingBytes);
        for (int part = 0; part < session.Gameplay.ChunkCount; part++)
        { session.Gameplay.WriteChunk(writer, part); Send(session, DeliveryMethod.ReliableOrdered, 2, !session.SentGameplay); }
        session.Gameplay.Commit(); session.SentGameplay = true;
    }

    private void Send(Session session, DeliveryMethod method, byte channel = 0, bool initialSync = false)
    {
        if (method == DeliveryMethod.ReliableOrdered)
            session.Peer.SendWithDeliveryEvent(writer, channel, method, session.Window.Record(writer.Length, session.Clock.Elapsed.TotalSeconds));
        else session.Peer.Send(writer, channel, method);
        session.Traffic.RecordSent(writer.Length, (PacketKind)writer.Data[0], session.Clock.Elapsed.TotalSeconds, initialSync);
        SentPayloadBytes += writer.Length;
    }

    private static void SampleTransport(Session session)
    {
        NetStatistics stats = session.Peer.Statistics;
        session.Traffic.SampleTransport(stats.BytesSent, stats.BytesReceived, stats.PacketsSent, stats.PacketsReceived, session.Clock.Elapsed.TotalSeconds);
    }

    private bool TrySession(NetPeer peer, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Session? session)
        => sessions.TryGetValue(peer.Id, out session) && ReferenceEquals(session.Peer, peer);

    private void EndSession(Session session, SessionEndReason reason)
    {
        Protocol.WriteSessionEndData(writer,reason,session.LastView.Journey);
        byte[] result=writer.CopyData();
        sessions.Remove(session.Peer.Id);
        Finish(session);
        manager.DisconnectPeer(session.Peer, result);
    }

    private void Finish(Session session)
    {
        SampleTransport(session);
        NetworkTrafficReport report = session.Traffic.Snapshot(session.Clock.Elapsed.TotalSeconds);
        var gameplay = new GameplayReport(session.LastView, rules.TargetConvertedShare);
        finished[session.Owner] = report;
        finishedGameplay[session.Owner] = gameplay;
        finishedOrder.Enqueue(session.Owner);
        if (finishedOrder.Count > rules.MaxPlayers)
        {
            int expired = finishedOrder.Dequeue();
            finished.Remove(expired);
            finishedGameplay.Remove(expired);
        }
        if (!session.TrafficReported)
        {
            if (reports.Count == rules.MaxPlayers) reports.Dequeue();
            reports.Enqueue(report);
        }
        if (!session.GameplayReported)
        {
            if (gameplayReports.Count == rules.MaxPlayers) gameplayReports.Dequeue();
            gameplayReports.Enqueue(gameplay);
        }
        session.Window.Clear();
        Simulation.Leave(session.Owner);
    }

    private void DrainReports(TextWriter output)
    {
        while (reports.Count > 0)
            reports.Dequeue().Write(output);
    }

    private void DrainGameplayReports(TextWriter output)
    {
        while (gameplayReports.Count > 0)
            gameplayReports.Dequeue().Write(output);
    }
}

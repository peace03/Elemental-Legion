using System.Diagnostics;
using System.Net.WebSockets;
using System.Threading.Channels;
using ElementalLegion.Shared.Sim;
using ElementalLegion.Shared.Net;
using LiteNetLib.Utils;

namespace ElementalLegion.Server;

/// <summary>소켓 작업과 방 틱 사이의 입력, 신뢰 출력, 최신 위치 묶음을 제한한다.</summary>
internal sealed class OnlinePeer(AccountIdentity account, int element)
{
    private const int MaxPendingBytes = 1024 * 1024;
    private static readonly TimeSpan MaxPendingAge = TimeSpan.FromSeconds(2);
    private readonly object outputGate = new();
    private readonly Queue<(byte[] Data, long At)> reliable = new();
    private readonly Channel<byte> outputReady = Channel.CreateBounded<byte>(1);
    private readonly CancellationTokenSource abort = new();
    private byte[]? pose;
    private byte[][]? units;
    private int pendingBytes;
    private bool finishing;
    private long sendingAt;
    private int sendingBytes;
    internal int PendingBytes { get { lock (outputGate) return pendingBytes; } }

    public AccountIdentity Account { get; } = account;
    public Channel<byte[]> Input { get; } = Channel.CreateBounded<byte[]>(32);
    public bool Disconnected => abort.IsCancellationRequested;
    public int Element { get; set; } = element;
    public bool Ready { get; set; }
    /// <summary>대기실에서 고를 수 있는 주력 원소 비트. 0이면 제한하지 않는다(계정 진행이 없는 로컬 경로).</summary>
    public ulong AllowedElements { get; set; }
    internal long? LastLobbyChatAt;
    internal long? LastPongAt;
    public bool OpeningParticipant { get; set; }
    public int ColorId { get; set; }
    public bool JoinFresh { get; init; }
    public bool UseOnlineFrames { get; set; }
    public int Owner { get; set; }
    public FogReplicationState? Fog { get; set; }
    public GameplayReplicationState? Gameplay { get; set; }
    public WorldView? LastView { get; set; }

    public void Send(NetDataWriter writer)
    {
        lock (outputGate)
        {
            if (!CheckOutputBudget(writer.Length)) return;
            reliable.Enqueue((writer.CopyData(), Stopwatch.GetTimestamp()));
            pendingBytes += writer.Length;
            // 전송 작업이 기다리는 경우는 큐가 비어 있었을 때뿐이다.
            if (reliable.Count == 1) outputReady.Writer.TryWrite(0);
        }
    }

    /// <summary>Gameplay 조각을 기존 신뢰 큐에 순서대로 넣고, 전송 완료는 조각마다 정산한다.</summary>
    internal (int Count, int Bytes, int MaxPacket, int Pending) SendGameplay(GameplayReplicationState gameplay, NetDataWriter writer)
    {
        lock (outputGate)
        {
            int bytes = gameplay.PacketBytes;
            if (!CheckOutputBudget(bytes)) return (0, 0, 0, pendingBytes);
            int count = gameplay.ChunkCount;
            bool wake = reliable.Count == 0;
            reliable.EnsureCapacity(reliable.Count + count);
            long at = Stopwatch.GetTimestamp();
            for (int part = 0; part < count; part++)
                reliable.Enqueue((gameplay.CopyChunk(writer, part), at));
            pendingBytes += bytes;
            if (wake) outputReady.Writer.TryWrite(0);
            return (count, bytes, count > 1 ? Protocol.MaxDatagramBytes : bytes, pendingBytes);
        }
    }

    private bool CheckOutputBudget(int requested)
    {
        if (finishing || Disconnected) return false;
        if (requested <= MaxPendingBytes - pendingBytes) return true;
        OnlineGameServer.RecordRejected("slowConnection");
        Abort();
        return false;
    }

    public void ReplaceSnapshot(byte[]? latestPose, byte[][]? latestUnits)
    {
        lock (outputGate)
        {
            if (finishing || Disconnected) return;
            if (latestPose != null) pose = latestPose;
            if (latestUnits != null) units = latestUnits;
            outputReady.Writer.TryWrite(0);
        }
    }

    public bool IsSlow()
    {
        lock (outputGate)
            return (sendingAt != 0 && Stopwatch.GetElapsedTime(sendingAt) > MaxPendingAge) ||
                (reliable.TryPeek(out var next) && Stopwatch.GetElapsedTime(next.At) > MaxPendingAge);
    }

    public void Finish()
    {
        lock (outputGate)
        {
            finishing = true;
            pose = null;
            units = null;
            outputReady.Writer.TryWrite(0);
        }
    }

    public void Abort() => abort.Cancel();

    public async Task Run(WebSocket socket, int maxMessagesPerSecond, CancellationToken requestAborted)
    {
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(abort.Token, requestAborted);
        Task receive = Receive(socket, maxMessagesPerSecond, connection.Token);
        Task send = Send(socket, connection.Token);
        try { await Task.WhenAny(receive, send); }
        finally
        {
            await connection.CancelAsync();
            try { await Task.WhenAll(receive, send); }
            finally { Abort(); }
        }
    }

    private async Task Receive(WebSocket socket, int limit, CancellationToken cancellation)
    {
        long interval = Stopwatch.GetTimestamp();
        int received = 0;
        var buffer = new byte[Protocol.MaxDatagramBytes + (UseOnlineFrames ? OnlineFrame.HeaderBytes : 0) + 1];
        while (!cancellation.IsCancellationRequested)
        {
            int length = await ReceiveBinary(socket, buffer, cancellation);
            if (length <= 0) return;
            if (Stopwatch.GetElapsedTime(interval) >= TimeSpan.FromSeconds(1))
            {
                interval = Stopwatch.GetTimestamp();
                received = 0;
            }
            byte[] packet;
            if (UseOnlineFrames)
            {
                if (!OnlineFrame.TryRead(buffer, length, out ulong generation, out packet) || generation != 0)
                    throw new InvalidDataException("invalidPacket");
            }
            else packet = buffer[..length];
            if (++received > limit || !Input.Writer.TryWrite(packet))
                throw new InvalidDataException("rateLimited");
        }
    }

    private async Task Send(WebSocket socket, CancellationToken cancellation)
    {
        while (!cancellation.IsCancellationRequested)
        {
            bool available = TryTakeOutput(out byte[]? packet, out byte[][]? batch, out bool close);
            if (close)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", cancellation);
                return;
            }
            if (packet != null)
            {
                byte[] sent = UseOnlineFrames ? OnlineFrame.Wrap(0, packet) : packet;
                await socket.SendAsync(sent.AsMemory(), WebSocketMessageType.Binary, true, cancellation);
            }
            else if (batch != null)
            {
                foreach (byte[] part in batch)
                    await socket.SendAsync((UseOnlineFrames ? OnlineFrame.Wrap(0, part) : part).AsMemory(), WebSocketMessageType.Binary, true, cancellation);
            }
            else if (!available) { await outputReady.Reader.ReadAsync(cancellation); continue; }
            CompleteOutput();
        }
    }

    /// <summary>전송 중인 신뢰 데이터도 한도에 포함하고, 실제 전송 완료 뒤에만 정산한다.</summary>
    internal bool TryTakeOutput(out byte[]? packet, out byte[][]? batch, out bool close)
    {
        packet = null; batch = null; close = false;
        lock (outputGate)
        {
            if (sendingAt != 0) throw new InvalidOperationException("이전 전송이 완료되지 않았습니다.");
            if (reliable.TryDequeue(out var next))
            { packet = next.Data; sendingAt = next.At; sendingBytes = packet.Length; }
            else if (pose != null)
            { packet = pose; pose = null; sendingAt = Stopwatch.GetTimestamp(); }
            else if (units != null)
            { batch = units; units = null; sendingAt = Stopwatch.GetTimestamp(); }
            else if (finishing)
            { close = true; sendingAt = Stopwatch.GetTimestamp(); }
            else return false;
            return true;
        }
    }

    internal void CompleteOutput()
    {
        lock (outputGate)
        {
            if (sendingAt == 0) throw new InvalidOperationException("전송 중인 데이터가 없습니다.");
            pendingBytes -= sendingBytes; sendingBytes = 0; sendingAt = 0;
        }
    }

    public static async ValueTask<int> ReceiveBinary(WebSocket socket, Memory<byte> buffer, CancellationToken cancellation)
    {
        int length = 0;
        for (int fragments = 0; fragments < buffer.Length; fragments++)
        {
            ValueWebSocketReceiveResult result = await socket.ReceiveAsync(buffer[length..], cancellation);
            if (result.MessageType == WebSocketMessageType.Close) return 0;
            if (result.MessageType != WebSocketMessageType.Binary)
                throw new InvalidDataException("invalidPacket");
            length += result.Count;
            if (length == buffer.Length) throw new InvalidDataException("packetTooLarge");
            if (result.EndOfMessage) return length;
        }
        throw new InvalidDataException("invalidPacket");
    }
}

using ElementalLegion.Shared.Net;
using LiteNetLib.Utils;

namespace ElementalLegion.Server;

/// <summary>대기 중인 한 방의 최근 메시지를 유지한다.</summary>
internal sealed class LobbyChat(NetworkSettings settings)
{
    private readonly Queue<LobbyChatMessage> history = new(M5Protocol.LobbyChatHistoryLimit);

    internal bool TryReceive(NetDataReader reader, string nickname, ref long? lastSentAt, long now, out LobbyChatMessage message)
    {
        message = default;
        if (lastSentAt.HasValue && now - lastSentAt.Value < 1000L * settings.ProximityChatCooldown ||
            !M5Protocol.TryReadLobbyChatSend(reader, settings, out string text)) return false;
        lastSentAt = now;
        message = new LobbyChatMessage(nickname, text);
        if (history.Count == M5Protocol.LobbyChatHistoryLimit) history.Dequeue();
        history.Enqueue(message);
        return true;
    }

    internal void SendHistory(NetDataWriter writer, Action<NetDataWriter> send)
    {
        M5Protocol.WriteLobbyChatHistory(writer, history.Count);
        send(writer);
        foreach (LobbyChatMessage message in history)
        {
            M5Protocol.WriteLobbyChatMessage(writer, message);
            send(writer);
        }
    }

    internal LobbyChatBackupMessage[] Capture() =>
        history.Select(message => new LobbyChatBackupMessage(message.Nickname, message.Text)).ToArray();

    internal void Restore(LobbyChatBackupMessage[] snapshot)
    {
        if (snapshot.Any(message => !M5Protocol.IsSafeText(message.Text, settings.ChatMaxLength)))
            throw new InvalidDataException("승계 대기실 채팅의 길이가 잘못됐습니다.");
        history.Clear();
        foreach (LobbyChatBackupMessage message in snapshot) history.Enqueue(new LobbyChatMessage(message.Nickname, message.Text));
    }

    internal void Clear() => history.Clear();
}
